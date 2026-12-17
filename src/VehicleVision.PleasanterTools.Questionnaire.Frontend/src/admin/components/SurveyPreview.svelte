<script lang="ts">
  import QuestionField from '../../components/QuestionField.svelte';
  import LookupControl from '../../components/LookupControl.svelte';
  import { answerWithValue } from '../../lib/lookup';
  import NoteContent from '../../components/NoteContent.svelte';
  import { conditionSatisfied, toSteps, tracePath } from '../../lib/flow';
  import { applyShuffle, createShuffleSeed } from '../../lib/shuffle';
  import { translator } from '../../lib/i18n/messages';
  import { LANGUAGE_NAMES, SUPPORTED_LANGUAGES, type Language } from '../../lib/i18n/language';
  import type {
    AnswerState,
    NoteBlock,
    Question as AnswerQuestion,
    SurveyDefinition as AnswerDefinition,
  } from '../../lib/types';
  import { text } from '../../lib/types';
  import { validatePage } from '../../lib/validation';
  import { noteBlocks } from '../../lib/note';
  import type { SurveyDefinition } from '../lib/types';
  import { language as adminLanguage, t } from '../lib/i18n/state.svelte';
  import { applyTheme } from '../../lib/theme';
  import { previewNotes, previewSearchLookup } from '../lib/api';
  import { previewDefinitions } from '../lib/lookupAdmin';
  import { listDesignPreviewPages } from '../lib/preview';

  /** 1 度に読んでもらう記法の上限。**サーバ側の上限と揃える。** */
  const MAX_NOTE_PREVIEWS = 100;
  const CONFIRMATION_NOTE_ID = '__confirmation__';
  const DESCRIPTION_NOTE_ID = '__survey_description__';

  /** 打鍵が止まるのを待つ時間（ミリ秒）。 */
  const NOTE_PREVIEW_DELAY_MS = 300;

  /**
   * 公開する前に、回答画面と同じ描き方で確かめる。
   *
   * **回答画面と同じ部品・同じ経路の求め方を使う**
   * （`components/QuestionField.svelte` と `lib/flow.ts`）。
   * 別に描くと「プレビューでは出たのに本番では出ない」が起きる
   * （`_documents/画面設計.md` 2 章「分岐も実際に辿れること」）。
   *
   * **保存も送信もしない。** 回答トークンも送信チケットも取らないので、
   * 送信待ちの行も監査ログも増えない。
   *
   * **下書きをそのまま見る。** 保存前の編集内容で確かめられないと、
   * 「保存して公開してから直す」ことになる。
   */
  interface Props {
    /** 編集中の定義。**保存前のものをそのまま受け取る。** */
    definition: SurveyDefinition;
    /**
     * ヘッダ画像の URL。**無ければ出さない。**
     *
     * **編集画面から渡してもらう。** 回答画面の口は公開中の版が指す画像しか
     * 返さないので、上げたばかりの画像はここからは見えない。
     */
    headerImageUrl?: string | null;
    /** 本文用資産を管理画面の配信口へ変換する。 */
    assetUrl?: (assetId: string) => string;
    /** 検索のプレビューに使う（保存済みの下書きを引く）。 */
    surveyId?: string;
    onclose: () => void;
  }

  let { definition, headerImageUrl = null, assetUrl, surveyId = '', onclose }: Props = $props();

  /**
   * ルックアップのボタン（Issue #880）。**回答画面と同じ部品**で描くが、検索は管理プレビュー専用の別経路
   * （`previewSearchLookup`。保存済みの下書きを引く）。公開用の定義は下書きから作る別のもの（U9）。
   */
  const lookupPreviews = $derived(previewDefinitions(definition));
  const lookupQuestions = $derived(
    new Map(
      definition.pages.flatMap((page) =>
        page.questions.map((question) => [question.questionId, question as unknown as AnswerQuestion] as const),
      ),
    ),
  );

  function applyLookup(changes: { questionId: string; value: string }[]) {
    for (const { questionId, value } of changes) {
      answers[questionId] = answerWithValue(value);
    }
  }

  /**
   * テーマをコピーする枠（Issue #56）。
   *
   * **`:root` へは書かない。** 回答画面と違い、ここは管理画面の中なので、
   * 全体へ書くと編集画面そのものの色まで変わる。
   * **枠へ書けば、その中だけが変わる**（カスタムプロパティは下へ伝わる）。
   */
  let paper = $state<HTMLElement>();

  $effect(() => {
    applyTheme(paper, definition.theme);
  });

  /**
   * 見る言語。
   *
   * **管理画面の言語を初期値にする。** ただし切り替えられるようにする。
   * 訳を入れたつもりで入っていない箇所は、切り替えて見ないと気付けない。
   */
  let language = $state<Language>(adminLanguage());

  let stepIndex = $state(0);
  let answers = $state<Record<string, AnswerState>>({});
  let errors = $state<Record<string, string>>({});
  let previewMode = $state<'response' | 'design'>('response');
  let designTarget = $state<number | 'completed'>(0);
  let previewWidth = $state<'desktop' | 'tablet' | 'mobile'>('desktop');
  let progressBar = $state<HTMLElement | null>(null);

  $effect(() => {
    progressBar?.style.setProperty('width', `${progress}%`);
  });

  /**
   * 説明文ブロックの記法を読んだ結果（Issue #108）。
   *
   * **設問 ID → 言語 → 段落の並び。** サーバから受け取ったものだけを入れる。
   */
  let parsedNotes = $state<Record<string, Record<string, NoteBlock[]>>>({});

  /** 読んでもらう記法の一覧。**言語ごとに 1 件。** */
  const noteSources = $derived(
    [
      ...Object.entries(definition.description ?? {})
        .filter(([, markup]) => markup !== '')
        .map(([language, markup]) => ({ noteId: DESCRIPTION_NOTE_ID, language, markup })),
      ...Object.entries(definition.confirmationMessage ?? {})
        .filter(([, markup]) => markup !== '')
        .map(([language, markup]) => ({
          noteId: CONFIRMATION_NOTE_ID,
          language,
          markup,
        })),
      ...definition.pages.flatMap((page) =>
        page.questions
          .filter(
            (question) =>
              question.type === 'Note' || question.settings.descriptionFormat === 'Markup',
          )
          .flatMap((question) =>
            Object.entries(question.description ?? {})
              .filter(([, markup]) => markup !== '')
              .map(([language, markup]) => ({
                noteId: question.questionId,
                language,
                markup,
              })),
          ),
      ),
    ],
  );

  let lastRequested = '';

  $effect(() => {
    // **同じ内容なら投げ直さない。** 編集のたびに往復すると打鍵が重くなる
    const sources = noteSources.slice(0, MAX_NOTE_PREVIEWS);
    const key = JSON.stringify(sources);
    if (key === lastRequested) {
      return;
    }

    if (sources.length === 0) {
      lastRequested = key;
      parsedNotes = {};
      return;
    }

    // **打ち終わるのを少し待つ。** 1 文字ごとに投げない
    const timer = setTimeout(async () => {
      lastRequested = key;
      const result = await previewNotes(sources.map((source) => source.markup));
      if (!result.ok) {
        // **読めなかったら書式を付けない。** 平文へ落ちるだけで、プレビューは開ける
        return;
      }

      const next: Record<string, Record<string, NoteBlock[]>> = {};
      sources.forEach((source, index) => {
        const blocks = result.value.results[index]?.blocks;
        if (!blocks || blocks.length === 0) {
          return;
        }

        (next[source.noteId] ??= {})[source.language] = blocks;
      });
      parsedNotes = next;
    }, NOTE_PREVIEW_DELAY_MS);

    return () => clearTimeout(timer);
  });

  /**
   * 回答画面の型として見る。
   *
   * **管理画面と回答画面で同じ形の型を別に持っている**（束を分けているため。
   * `_documents/多言語対応方針.md` 4 章）。中身は同じなので、ここで読み替える。
   */
  const answerDefinition = $derived(definition as unknown as AnswerDefinition);

  const formText = $derived(translator(language));
  const path = $derived(tracePath(answerDefinition, answers));
  const steps = $derived(toSteps(path, definition.displayMode));
  const currentStep = $derived(steps[Math.min(stepIndex, Math.max(steps.length - 1, 0))]);
  const isLastStep = $derived(stepIndex >= steps.length - 1);
  const next = $derived(currentStep?.page.buttons?.next);
  const nextVisible = $derived(conditionSatisfied(next?.visibleWhen, answers, path.visible));
  const nextEnabled = $derived(conditionSatisfied(next?.enabledWhen, answers, path.visible));

  /**
   * プレビューでも並べ替えを掛ける（Issue #103）。**回答者が見るとおりに見せるため。**
   *
   * **種はプレビューを開いている間ずっと同じ。** 押すたびに並びが変わると確かめようがない。
   */
  const previewSeed = createShuffleSeed();

  const currentQuestions = $derived(
    currentStep ? applyShuffle(currentStep.page, currentStep.questions, previewSeed) : [],
  );
  const designPages = $derived(
    listDesignPreviewPages(
      definition.pages,
      language,
      (number) => t('preview.page', { number }),
      definition.fallbackLanguage,
    ),
  );
  const designPage = $derived(
    typeof designTarget === 'number' ? answerDefinition.pages[designTarget] : null,
  );
  const designQuestions = $derived(
    designPage ? applyShuffle(designPage, designPage.questions, previewSeed) : [],
  );
  const confirmation = $derived(
    noteBlocks(
      parsedNotes[CONFIRMATION_NOTE_ID] ?? null,
      language,
      definition.fallbackLanguage,
    ),
  );

  const progress = $derived(
    steps.length === 0
      ? 0
      : Math.round(((Math.min(stepIndex, steps.length - 1) + 1) / steps.length) * 100),
  );

  $effect(() => {
    // **経路が縮んだら、行き過ぎた位置を戻す**
    if (steps.length > 0 && stepIndex > steps.length - 1) {
      stepIndex = steps.length - 1;
    }
  });

  $effect(() => {
    // **通らなくなった設問の入力を消す。** 回答画面と同じ振る舞いにする
    for (const [questionId, answer] of Object.entries(answers)) {
      if (path.visible.has(questionId)) {
        continue;
      }

      if (answer.values.length > 0 || answer.otherText !== '') {
        answers[questionId] = { values: [], otherText: '' };
      }
    }
  });

  function ensure(questionId: string): AnswerState {
    answers[questionId] ??= { values: [], otherText: '' };
    return answers[questionId];
  }

  /**
   * 記法を選んだ説明文に、サーバへ読んでもらった書式を添える（Issue #108 / #267）。
   *
   * **記法を読むのはサーバだけ。** ここで同じ実装を持つと、
   * プレビューでは付いた書式が公開後に付かない、という食い違いが起きる。
   */
  function withNoteBlocks(question: AnswerQuestion) {
    const blocks = parsedNotes[question.questionId] ?? null;
    if (question.type === 'Note') {return { ...question, noteBlocks: blocks };}
    if (question.settings.descriptionFormat === 'Markup') {
      return { ...question, descriptionBlocks: blocks };
    }
    return question;
  }

  function goNext() {
    if (currentStep) {
      errors = validatePage(
        currentStep.questions,
        answers,
        formText,
        language,
        definition.fallbackLanguage,
      );
      if (Object.keys(errors).length > 0) {
        return;
      }
    }

    stepIndex = Math.min(stepIndex + 1, Math.max(steps.length - 1, 0));
    errors = {};
  }

  function goBack() {
    stepIndex = Math.max(stepIndex - 1, 0);
    errors = {};
  }

  function restart() {
    stepIndex = 0;
    answers = {};
    errors = {};
  }

  function selectDesignPage(pageIndex: number): void {
    designTarget = pageIndex;
  }
</script>

{#snippet nextAction()}
  <button type="button" onclick={goNext} disabled={!nextEnabled}>
    {text(next?.label, language, definition.fallbackLanguage).trim() || t('preview.next')}
  </button>
{/snippet}

<section class="preview">
  <header class="head">
    <button type="button" class="secondary" onclick={onclose}>{t('preview.close')}</button>
    <h1>{t('preview.title')}</h1>

    <label class="language">
      <span class="visually-hidden">{t('preview.language')}</span>
      <select value={language} onchange={(event) => (language = event.currentTarget.value as Language)}>
        {#each SUPPORTED_LANGUAGES as option (option)}
          <option value={option}>{LANGUAGE_NAMES[option]}</option>
        {/each}
      </select>
    </label>

    {#if previewMode === 'response'}
      <button type="button" class="secondary" onclick={restart}>{t('preview.restart')}</button>
    {/if}
  </header>

  <!-- **保存されないことを画面に出す。** 本物と見分けが付かないと事故になる -->
  <p class="notice" role="status">{t('preview.notice')}</p>

  <div class="preview-options">
    <fieldset>
      <legend>{t('preview.mode')}</legend>
      <label>
        <input type="radio" name="preview-mode" value="response" bind:group={previewMode} />
        {t('preview.mode.response')}
      </label>
      <label>
        <input type="radio" name="preview-mode" value="design" bind:group={previewMode} />
        {t('preview.mode.design')}
      </label>
    </fieldset>
    {#if previewMode === 'design'}
      <label>
        {t('preview.width')}
        <select bind:value={previewWidth}>
          <option value="desktop">{t('preview.width.desktop')}</option>
          <option value="tablet">{t('preview.width.tablet')}</option>
          <option value="mobile">{t('preview.width.mobile')}</option>
        </select>
      </label>
    {/if}
  </div>

  {#if previewMode === 'design'}
    <nav class="design-pages" aria-label={t('preview.pages')}>
      {#each designPages as page (page.pageId)}
        <button
          type="button"
          class:active={designTarget === page.pageIndex}
          aria-pressed={designTarget === page.pageIndex}
          onclick={() => selectDesignPage(page.pageIndex)}
        >
          {page.title}
        </button>
      {/each}
      <button
        type="button"
        class:active={designTarget === 'completed'}
        aria-pressed={designTarget === 'completed'}
        onclick={() => (designTarget = 'completed')}
      >
        {t('preview.completed')}
      </button>
    </nav>
  {/if}

  <div class="paper {previewWidth}" data-theme="light" bind:this={paper}>
    {#if previewMode !== 'design' || designTarget !== 'completed'}
      <!-- **飾り。** 回答画面と同じく `alt` は空にする -->
      {#if headerImageUrl}
        <img class="header-image" src={headerImageUrl} alt="" />
      {/if}
      {#if previewMode === 'response' && currentStep?.page.buttons?.showNextAtTop && !isLastStep && nextVisible}
        <div class="top-next">
          {@render nextAction()}
        </div>
      {/if}
      <h2>{text(definition.title, language, definition.fallbackLanguage)}</h2>
      {#if definition.description}
        {@const description = noteBlocks(
          parsedNotes[DESCRIPTION_NOTE_ID] ?? null, language, definition.fallbackLanguage,
        )}
        {#if description.length > 0}
          <div class="lead"><NoteContent blocks={description} /></div>
        {:else}
          <p class="lead">{text(definition.description, language, definition.fallbackLanguage)}</p>
        {/if}
      {/if}
    {/if}

    {#if previewMode === 'response' && definition.showProgress && steps.length > 1}
      <div
        class="progress"
        role="progressbar"
        aria-valuenow={progress}
        aria-valuemin="0"
        aria-valuemax="100"
      >
        <div class="bar" bind:this={progressBar}></div>
      </div>
      <p class="progress-text">
        {t('preview.stepCount', {
          current: Math.min(stepIndex, steps.length - 1) + 1,
          total: steps.length,
        })}
      </p>
    {/if}

    {#if previewMode === 'design' && designTarget === 'completed'}
      <section class="completed">
        <h3>{t('preview.completedTitle')}</h3>
        {#if confirmation.length > 0}
          <div class="status"><NoteContent blocks={confirmation} {assetUrl} /></div>
        {:else}
          <p class="status">
            {text(
              definition.confirmationMessage,
              language,
              definition.fallbackLanguage,
            ) || t('preview.completedThanks')}
          </p>
        {/if}
        {#if definition.allowEditingAfterSubmit}
          <button type="button" disabled>{t('preview.edit')}</button>
        {/if}
        <button type="button" class="secondary" disabled>{t('preview.answerAgain')}</button>
      </section>
    {:else if previewMode === 'design' && designPage}
      {#if designPage.title}
        <h3>{text(designPage.title, language, definition.fallbackLanguage)}</h3>
      {/if}
      {#if designPage.description}
        <p class="lead">
          {text(designPage.description, language, definition.fallbackLanguage)}
        </p>
      {/if}

      {#each designQuestions as question (question.questionId)}
        <QuestionField
          question={withNoteBlocks(question) as never}
          {language}
          fallbackLanguage={definition.fallbackLanguage}
          {assetUrl}
          bind:answer={
            () => ensure(question.questionId), (value) => (answers[question.questionId] = value)
          }
        />
      {/each}
    {:else if previewMode === 'design'}
      <p class="empty">{t('preview.empty')}</p>
    {:else if steps.length === 0}
      <p class="empty">{t('preview.empty')}</p>
    {:else}
      {#if currentStep?.page.title}
        <h3>{text(currentStep.page.title, language, definition.fallbackLanguage)}</h3>
      {/if}
      {#if currentStep?.page.description}
        <p class="lead">
          {text(currentStep.page.description, language, definition.fallbackLanguage)}
        </p>
      {/if}

      {#each currentQuestions as question (question.questionId)}
        <QuestionField
          question={withNoteBlocks(question) as never}
          {language}
          fallbackLanguage={definition.fallbackLanguage}
          {assetUrl}
          bind:answer={
            () => ensure(question.questionId), (value) => (answers[question.questionId] = value)
          }
          error={errors[question.questionId]}
        >
          {#snippet extra()}
            {#each lookupPreviews.filter((item) => item.anchorQuestionId === question.questionId) as lookup (lookup.lookupId)}
              <LookupControl
                {lookup}
                version={definition.version}
                publicId=""
                {language}
                fallbackLanguage={definition.fallbackLanguage}
                questions={lookupQuestions}
                {answers}
                visible={path.visible}
                search={(keys) => previewSearchLookup(surveyId, lookup.lookupId, keys)}
                onapply={applyLookup}
              />
            {/each}
          {/snippet}
        </QuestionField>
      {/each}
      {#if lookupPreviews.length > 0}
        <p class="lookup-note">{t('lookupAdmin.previewNote')}</p>
      {/if}

      <nav class="actions">
        {#if stepIndex > 0}
          <button type="button" class="secondary" onclick={goBack}>{text(currentStep?.page.buttons?.previous?.label, language, definition.fallbackLanguage).trim() || t('preview.back')}</button>
        {/if}
        {#if isLastStep}
          <!-- **送信のボタンは出さない。** 押せるボタンがあると、押した人は送れたと思う -->
          <span class="end">{t('preview.end')}</span>
        {:else if nextVisible}
          {@render nextAction()}
        {/if}
      </nav>
    {/if}
  </div>
</section>

<style lang="scss">
  .lookup-note {
    margin-block: var(--space-3);
    color: var(--muted);
    font-size: 0.85rem;
  }

  .head {
    display: flex;
    align-items: center;
    gap: var(--space-4);
  }

  h1 {
    font-size: 1.25rem;
    margin: 0;
  }

  .language {
    margin-left: auto;
  }

  .language select {
    font-size: 0.85rem;
    min-height: var(--control-h-sm);
    padding: var(--space-1) var(--space-2);
  }

  /* **本物と見分けが付くようにする** */
  .notice {
    margin: var(--space-3) 0 var(--space-4);
    padding: var(--space-2) var(--space-3);
    border-left: 3px solid var(--accent);
    background: var(--info-surface);
    color: var(--info-text);
    font-size: 0.9rem;
  }

  .paper {
    /* **回答画面の既定値は `data-theme="light"` で引き直す**（Issue #56・#776）。
       意味名（--bg・--accent など）は styles/base.css が DesignReference のライトのトークンから引く。
       テーマがあれば `applyTheme` が同じ名前をこの要素の style へ入れて上書きする
       （要素に直接書いた値が、この規則より強い）。
       **管理画面の値（ダークのときを含む）をそのまま使わない。** 回答画面の既定とは別物になる */
    --font: var(--font-sans);

    max-width: 40rem;
    padding: var(--space-6);
    background: var(--bg);
    color: var(--text);
    font-family: var(--font);
    border: 1px solid var(--border);
    border-radius: var(--radius-md);
  }

  /* **回答画面の見出し・ボタンは、作成者が選んだ書体（--font）にする。** 管理画面の全体に当てた
     Zen Maru Gothic（--font-heading。AdminApp.svelte）を、プレビューの中へは持ち込まない（Issue #789） */
  .paper :global(h1),
  .paper :global(h2),
  .paper :global(h3),
  .paper :global(button) {
    font-family: inherit;
  }

  .paper.tablet {
    max-width: 32rem;
  }

  .paper.mobile {
    max-width: 22rem;
  }

  .preview-options {
    display: flex;
    align-items: end;
    gap: var(--space-4);
    margin-bottom: var(--space-4);
  }

  .preview-options fieldset {
    display: flex;
    gap: var(--space-3);
    margin: 0;
    padding: 0;
    border: 0;
  }

  .preview-options label {
    display: flex;
    align-items: center;
    gap: 0.35rem;
  }

  .design-pages {
    display: flex;
    flex-wrap: wrap;
    gap: var(--space-2);
    margin-bottom: var(--space-4);
  }

  .design-pages button.active {
    background: var(--accent);
    color: var(--accent-text);
  }

  .header-image {
    display: block;
    width: 100%;
    max-height: 10rem;
    object-fit: cover;
    border-radius: var(--radius-md);
    margin-bottom: var(--space-4);
  }

  h2 {
    margin-top: 0;
    font-size: 1.4rem;
  }

  h3 {
    margin-top: var(--space-6);
    font-size: 1.1rem;
  }

  .lead {
    color: var(--muted);
  }

  .progress {
    height: 6px;
    border-radius: var(--radius-sm);
    background: var(--border);
    overflow: hidden;
  }

  .bar {
    height: 100%;
    background: var(--accent);
  }

  .progress-text {
    margin: 0.35rem 0 0;
    color: var(--muted);
    font-size: 0.8rem;
  }

  .top-next {
    display: flex;
    justify-content: flex-end;
    margin-bottom: var(--space-4);
  }

  .actions {
    display: flex;
    align-items: center;
    gap: var(--space-3);
    margin-top: var(--space-6);
  }

  .end {
    color: var(--muted);
    font-size: 0.9rem;
  }

  .empty {
    color: var(--muted);
  }

  .visually-hidden {
    position: absolute;
    width: 1px;
    height: 1px;
    margin: -1px;
    overflow: hidden;
    clip-path: inset(50%);
    white-space: nowrap;
  }
</style>
