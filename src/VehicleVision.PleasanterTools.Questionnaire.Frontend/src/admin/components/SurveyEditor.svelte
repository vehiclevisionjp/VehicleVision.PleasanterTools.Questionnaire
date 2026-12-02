<script lang="ts">
  import { tick } from 'svelte';
  import SurveyPreview from './SurveyPreview.svelte';
  import SurveyFlowchart from './SurveyFlowchart.svelte';
  import QuestionImportPanel from './QuestionImportPanel.svelte';
  import {
    loadColumnAvailability,
    loadAssetOptions,
    loadDraft,
    listVersions,
    loadEmbedOptions,
    loadVersion,
    revertToDraft,
    publish,
    testPublish,
    saveDraft,
    uploadContentAsset,
    type ColumnAvailabilityResponse,
  } from '../lib/api';
  import {
    displayText,
    problemKey,
    text,
    withText,
    type MappingDefinition,
    type MappingProblem,
    type Page,
    type PageButtonCondition,
    type PageButtons,
    type PageLinkButton,
    type Question,
    type QuestionImportResult,
    type SurveyDefinition,
    type SurveyVersionSummary,
  } from '../lib/types';
  import {
    flowKey,
    hasChoiceTransitions,
    staleTargetId,
    toTransition,
    transitionValue,
    validateFlow,
    type FlowProblem,
  } from '../lib/flow';
  import { autoReplyKey, validateAutoReply } from '../lib/autoReply';
  import {
    LANGUAGE_NAMES,
    SUPPORTED_LANGUAGES,
    type Language,
  } from '../../lib/i18n/language';
  import { formatDateTime, language, t } from '../lib/i18n/state.svelte';
  import MappingEditor from './MappingEditor.svelte';
  import QuestionEditor from './QuestionEditor.svelte';
  import ConditionEditor from './ConditionEditor.svelte';
  import AutoReplyEditor from './AutoReplyEditor.svelte';
  import LookupEditor from './LookupEditor.svelte';
  import ThemeEditor from './ThemeEditor.svelte';
  import PublishPanel from './PublishPanel.svelte';
  import { adminAssetUrl } from '../lib/api';
  import { addQuestionAssignment } from '../lib/mappingSelection';
  import { assetMarkup as markupForAsset } from '../lib/asset';
  import { requiredPortCount } from '../lib/columnBudget';
  import { confirmAction, confirmActionWithChoice } from '../lib/confirmation.svelte';
  import {
    canPublish as statusAllowsPublish,
    isTestPublishChecked,
    needsReflectChoice,
    showsTestPublishCheck,
  } from '../lib/publishFlow';
  import { shouldGoBackOnEscape } from '../lib/escapeKey';
  import {
    movePageTo,
    moveQuestionTo,
    type QuestionDestination,
  } from '../lib/reorder';
  import { hasUnsavedQuestion } from '../lib/questionUnsaved';

  const standardButtonKinds = ['previous', 'next', 'submit'] as const;

  function standardButtonTitle(kind: (typeof standardButtonKinds)[number]): string {
    if (kind === 'previous') {return t('pageButtons.previous');}
    if (kind === 'next') {return t('pageButtons.next');}
    return t('pageButtons.submit');
  }

  interface Props {
    surveyId: string;
    /** サーバ側でメールを送れる状態か（Issue #189）。**自動返信の欄で知らせる。** */
    mailEnabled: boolean;
    /** 試し送信の宛先。**ログイン中の管理者自身に固定する。** */
    testRecipient: string;
    /** ログイン ID をメールアドレスとして使えるか。 */
    testRecipientAvailable: boolean;
    /** 公開設定を保存してよい相手か（`surveys.publish`）。「公開」タブを読み取り専用にするかを決める。 */
    canPublish: boolean;
    /** ルックアップの設定・API キー・接続試験をしてよい相手か（`lookups.manage`）。無ければ読み取り専用。 */
    canManageLookups: boolean;
    onback: () => void;
    onbreadcrumbchange: (title: string | null) => void;
    onnavigationguardchange: (guard: (() => Promise<boolean>) | null) => void;
  }

  let {
    surveyId,
    mailEnabled,
    testRecipient,
    testRecipientAvailable,
    canPublish,
    canManageLookups,
    onback,
    onbreadcrumbchange,
    onnavigationguardchange,
  }: Props = $props();

  /**
    * 入力欄が書き込む言語。
    *
    * **管理画面の表示言語とは別。** 日本語の画面で英語の設問を書くことがある。
    * 初期値は表示言語に合わせる（たいていは同じ言語を編集する）。
    *
    * **`LocalizedText` の器は変えない。** 編集していない言語の文言はそのまま残る
    * （`_documents/多言語対応方針.md` 5 章）。
    */
  let editing = $state<Language>(language());

  let definition = $state<SurveyDefinition>();
  let savedDefinition = $state<SurveyDefinition>();

  /** プレビューを開いているか。**保存前の下書きをそのまま見る。** */
  let previewing = $state(false);
  /** 分岐の全体図を開いているか。**保存前の下書きを読み取り専用で見る。** */
  let flowcharting = $state(false);
  type ReorderRequest =
    | { kind: 'question'; questionId: string }
    | { kind: 'page'; pageId: string };
  type ReorderDestination = QuestionDestination & { label: string };

  let reorder = $state<ReorderRequest | null>(null);
  let reorderReturnFocus = $state<HTMLElement | null>(null);

  $effect(() => {
    // **開いている間は下敷きを巻き取らせない。**
    // 重ねて出しているのに背後が動くと、どちらを操作しているのか分からなくなる
    if (!previewing && !flowcharting && !reorder) {
      return;
    }

    const previous = document.body.style.overflow;
    document.body.style.overflow = 'hidden';

    // **Esc で閉じられるようにする。** 重ねて出すものの約束
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        previewing = false;
        flowcharting = false;
        closeReorder();
      }
    };

    window.addEventListener('keydown', onKey);

    return () => {
      document.body.style.overflow = previous;
      window.removeEventListener('keydown', onKey);
    };
  });
  let mapping = $state<MappingDefinition>({ assignments: [] });
  let savedMapping = $state<MappingDefinition>({ assignments: [] });
  let assetHistorySiteId = $state(0);
  let savedAssetHistorySiteId = $state(0);
  let assetHistoryMapping = $state<MappingDefinition>({ assignments: [] });
  let savedAssetHistoryMapping = $state<MappingDefinition>({ assignments: [] });
  let revision = $state(0);
  /**
   * 公開状態。0 下書き / 1 本公開 / 2 停止中 / 3 テスト公開中。
   *
   * **編集は下書きにしか効かない。** 下書き以外では「テスト公開する」を出さない
   * （サーバは下書き以外を断る）。
   */
  let status = $state(0);
  let hasUnpublishedChanges = $state(false);
  /**
   * 公開設定（Issue #580）。**定義ではなく運用の設定**なので、下書きの保存・未保存の判定
   * （`hasUnsavedChanges`）とは切り離し、「公開」タブの保存ボタンで別に保存する。
   * 既定値はサーバと同じ（上限なし・proof-of-work 有効・下書き無効・埋め込み無効）。
   */
  let publicId = $state('');
  let publishSettings = $state({
    responseLimit: null as number | null,
    requireProofOfWork: true,
    allowDraft: false,
    allowEmbedding: false,
    acceptFrom: null as string | null,
    acceptTo: null as string | null,
  });
  let columnAvailability = $state<ColumnAvailabilityResponse>({
    source: 'standard',
    availableByPrefix: {},
  });

  let loading = $state(true);
  let saving = $state(false);
  let error = $state('');
  let notice = $state('');
  let importWarnings = $state<string[]>([]);
  let conflict = $state(false);
  let warnings = $state<MappingProblem[]>([]);
  let selectedQuestionId = $state<string | null>(null);

  /**
   * 開いているタブ（Issue #546）。**見せ方だけで、編集の内容・保存・公開は変わらない。**
   * 設問と割り当てを同じ画面に置き、基本設定と見た目・自動返信は別のタブへ分ける。
   */
  let tab = $state<'settings' | 'questions' | 'mapping' | 'lookups' | 'extras' | 'publish'>('questions');
  /** 開いているページのタブ。**無い・消えた ID のときは先頭のページ。** */
  let activePageId = $state<string | null>(null);
  const currentPageId = $derived(
    definition?.pages.some((page) => page.pageId === activePageId)
      ? activePageId
      : (definition?.pages[0]?.pageId ?? null),
  );
  let assetUploading = $state(false);
  let assetMarkup = $state('');
  let assetError = $state('');
  let assetExtensions = $state([
    '.pdf',
    '.docx',
    '.xlsx',
    '.pptx',
    '.png',
    '.jpg',
    '.jpeg',
    '.gif',
    '.webp',
  ]);
  let assetMaxBytes = $state(10 * 1024 * 1024);
  let assetMaxCount = $state(20);

  /** 公開が断られたときにサーバが返した分岐の不備。**サーバが最後の判定者。** */
  let publishFlow = $state<FlowProblem[]>([]);

  const allQuestions = $derived(definition?.pages.flatMap((page) => page.questions) ?? []);
  const savedQuestionsById = $derived(
    new Map(
      (savedDefinition?.pages.flatMap((page) => page.questions) ?? []).map((question) => [
        question.questionId,
        question,
      ]),
    ),
  );
  const hasUnsavedChanges = $derived(
    definition !== undefined &&
      (JSON.stringify(definition) !== JSON.stringify(savedDefinition) ||
      JSON.stringify(mapping) !== JSON.stringify(savedMapping) ||
      assetHistorySiteId !== savedAssetHistorySiteId ||
      JSON.stringify(assetHistoryMapping) !== JSON.stringify(savedAssetHistoryMapping)),
  );
  const breadcrumbTitle = $derived(
    definition ? displayText(definition.title, language()) || null : null,
  );
  const estimatedRequiredColumns = $derived(
    definition ? requiredPortCount(definition) : 0,
  );

  $effect(() => {
    onbreadcrumbchange(breadcrumbTitle);
  });

  $effect(() => {
    void (async () => {
      const result = await loadAssetOptions();
      if (result.ok) {
        assetExtensions = result.value.allowedExtensions;
        assetMaxBytes = result.value.maxFileSizeBytes;
        assetMaxCount = result.value.maxFileCount;
      }
    })();
  });

  $effect(() => {
    onnavigationguardchange(hasUnsavedChangesGuard);
    return () => onnavigationguardchange(null);
  });

  /**
   * 編集中の分岐の不備。
   *
   * **公開して初めて弾かれると作り直しになる**ので、編集中にも出す（Issue #44）。
   * **サーバ側の検査を緩める代わりではない。** 公開の口が改めて同じことを見る。
   */
  const flowProblems = $derived(definition ? validateFlow(definition) : []);

  /** 自動返信の不備（Issue #189）。**公開して初めて弾かれると作り直しになる。** */
  const autoReplyProblems = $derived(definition ? validateAutoReply(definition) : []);

  $effect(() => {
    void load(surveyId);
  });

  /**
   * 埋め込みを許す配信元（Issue #104 / #107）。
   *
   * **運用側の設定なので、アンケートを開くたびに 1 度読めばよい。**
   * 取れなくても編集は続けられる（保存の時点でサーバが弾く）。
   */
  let allowedEmbedHosts = $state<string[]>([]);

  $effect(() => {
    void (async () => {
      const result = await loadEmbedOptions();
      if (result.ok) {
        allowedEmbedHosts = result.value.allowedHosts;
      }
    })();
  });

  /** 過去の版の一覧を開いているか（Issue #544）。 */
  let versionsOpen = $state(false);
  let versions = $state<SurveyVersionSummary[]>([]);
  let versionsLoading = $state(false);

  async function toggleVersions() {
    versionsOpen = !versionsOpen;
    if (!versionsOpen) {return;}

    versionsLoading = true;
    const result = await listVersions(surveyId);
    versionsLoading = false;
    if (!result.ok) {
      error = result.message;
      versionsOpen = false;
      return;
    }

    versions = result.value;
  }

  /**
   * 過去の版を、編集へ読み込む。
   *
   * **読み込むだけで、保存はしない。** 保存するまで下書きは変わらず、
   * 読み込みを取り消すなら、保存せずに読み直せばよい。
   * **版は不変**なので固めた版は書き換わらない。保存して、テスト公開すると次の版になる。
   * **版番号（次に固める版）は今の下書きのものを残す。**
   * 過去の版の番号を持ち込むと、固める版が重なる
   */
  async function restoreVersion(version: number) {
    if (!definition) {return;}

    const confirmed = await confirmAction({
      title: t('editor.versionLoad'),
      message: t('editor.versionLoadConfirm', { version }),
      confirmLabel: t('editor.versionLoad'),
      danger: hasUnsavedChanges,
    });
    if (!confirmed) {return;}

    error = '';
    notice = '';
    const result = await loadVersion(surveyId, version);
    if (!result.ok) {
      error = result.message;
      return;
    }

    definition = { ...result.value.definition, version: definition.version };
    mapping = result.value.mapping;
    assetHistorySiteId = result.value.assetHistorySiteId ?? 0;
    assetHistoryMapping = result.value.assetHistoryMapping ?? { assignments: [] };
    selectedQuestionId = null;
    versionsOpen = false;
    notice = t('editor.versionLoaded', { version });
  }

  function formatVersionTime(value: string): string {
    // **保存されているのは UTC。** 見る人の時間帯で出す
    const parsed = new Date(value.endsWith('Z') ? value : `${value}Z`);
    return Number.isNaN(parsed.getTime()) ? value : formatDateTime(parsed);
  }

  async function load(id: string) {
    loading = true;
    conflict = false;
    const result = await loadDraft(id);
    loading = false;

    if (!result.ok) {
      error = result.message;
      return;
    }

    error = '';
    definition = result.value.definition;
    savedDefinition = result.value.definition;
    mapping = result.value.mapping;
    savedMapping = result.value.mapping;
    assetHistorySiteId = result.value.assetHistorySiteId ?? 0;
    savedAssetHistorySiteId = assetHistorySiteId;
    assetHistoryMapping = result.value.assetHistoryMapping ?? { assignments: [] };
    savedAssetHistoryMapping = assetHistoryMapping;
    selectedQuestionId = null;
    importWarnings = [];
    revision = result.value.revision;
    status = result.value.status ?? 0;
    hasUnpublishedChanges = result.value.hasUnpublishedChanges ?? false;
    publicId = result.value.publicId ?? '';
    publishSettings = {
      responseLimit: result.value.responseLimit ?? null,
      requireProofOfWork: result.value.requireProofOfWork ?? true,
      allowDraft: result.value.allowDraft ?? false,
      allowEmbedding: result.value.allowEmbedding ?? false,
      acceptFrom: result.value.acceptFrom ?? null,
      acceptTo: result.value.acceptTo ?? null,
    };
    await refreshColumnAvailability(id);
  }

  async function uploadAsset(file: File | undefined) {
    if (!file || assetUploading) {return;}

    assetUploading = true;
    assetError = '';
    assetMarkup = '';
    const result = await uploadContentAsset(surveyId, file);
    assetUploading = false;

    if (!result.ok) {
      assetError = result.message;
      return;
    }

    assetMarkup = markupForAsset(file.name, result.value.assetId, result.value.isImage);
  }

  async function refreshColumnAvailability(id = surveyId) {
    const result = await loadColumnAvailability(id);
    if (!result.ok || id !== surveyId) {
      // **編集を止めない。** Pleasanter が落ちていても標準構成なら正しく数えられる。
      columnAvailability = { source: 'standard', availableByPrefix: {} };
      return;
    }

    columnAvailability = result.value;
  }

  /** その設問が書き込まれる列。 */
  function columnsFor(questionId: string): string[] {
    return mapping.assignments
      .filter((assignment) => assignment.sources.some((source) => source.questionId === questionId))
      .map((assignment) => assignment.targetColumn)
      .filter((column) => column !== '');
  }

  function updatePage(index: number, patch: Partial<Page>) {
    if (!definition) {return;}
    definition = {
      ...definition,
      pages: definition.pages.map((page, i) => (i === index ? { ...page, ...patch } : page)),
    };
  }

  function updatePageButtons(index: number, patch: Partial<PageButtons>) {
    const page = definition?.pages[index];
    if (!page) {return;}
    updatePage(index, { buttons: { ...(page.buttons ?? {}), ...patch } });
  }

  function updateStandardButton(
    pageIndex: number,
    kind: 'submit' | 'next' | 'previous',
    patch: Partial<PageButtonCondition>,
  ) {
    const current = definition?.pages[pageIndex]?.buttons?.[kind] ?? {};
    updatePageButtons(pageIndex, { [kind]: { ...current, ...patch } });
  }

  function updateLinkButton(pageIndex: number, linkIndex: number, patch: Partial<PageLinkButton>) {
    const links = definition?.pages[pageIndex]?.buttons?.links ?? [];
    updatePageButtons(pageIndex, {
      links: links.map((link, index) => index === linkIndex ? { ...link, ...patch } : link),
    });
  }

  function addLinkButton(pageIndex: number) {
    const links = definition?.pages[pageIndex]?.buttons?.links ?? [];
    updatePageButtons(pageIndex, {
      links: [
        ...links,
        {
          buttonId: newId('button'),
          label: withText(undefined, t('pageButtons.defaultLinkLabel'), editing),
          url: 'https://',
          sortOrder: links.length,
        },
      ],
    });
  }

  function addPage() {
    if (!definition) {return;}
    const pageId = newId('page');
    definition = {
      ...definition,
      pages: [...definition.pages, { pageId, questions: [] }],
    };
    // **足したページをすぐ開く。** タブの外に追加されると、追加したのに見えない
    activePageId = pageId;
  }

  function removePage(index: number) {
    if (!definition) {return;}
    const remaining = definition.pages.filter((_, i) => i !== index);
    // **消したページの隣を開く。** 先頭へ飛ばすと、続きの作業の位置を見失う
    activePageId = (remaining[index] ?? remaining[index - 1] ?? remaining[0])?.pageId ?? null;
    definition = { ...definition, pages: remaining };
  }

  function addQuestion(pageIndex: number) {
    const page = definition?.pages[pageIndex];
    if (!page) {return;}

    const question: Question = {
      questionId: newId('q'),
      type: 'Text',
      // **空の器で作る。** 文言は編集中の言語へ入る
      title: {},
      isRequired: false,
      choices: [],
      settings: {},
    };

    updatePage(pageIndex, { questions: [...page.questions, question] });
  }

  function addImportedQuestions(pageIndex: number, result: QuestionImportResult) {
    const page = definition?.pages[pageIndex];
    if (!page || !definition) {return;}

    const nextDefinition = {
      ...definition,
      pages: definition.pages.map((entry, index) =>
        index === pageIndex
          ? { ...entry, questions: [...entry.questions, ...result.questions] }
          : entry,
      ),
    };
    definition = nextDefinition;
    selectedQuestionId = result.questions.at(-1)?.questionId ?? null;
    notice = t('questionImport.done', {
      count: result.questions.length,
      columns: requiredPortCount(nextDefinition),
    });
    importWarnings = [
      ...(result.removedChoiceTransitions > 0 || result.removedVisibilityConditions > 0
        ? [
            t('questionImport.removedBranching', {
              transitions: result.removedChoiceTransitions,
              conditions: result.removedVisibilityConditions,
            }),
          ]
        : []),
      ...(result.removedAssetReferences > 0
        ? [
            t('questionImport.removedAssets', {
              count: result.removedAssetReferences,
            }),
          ]
        : []),
    ];
  }

  function updateQuestion(pageIndex: number, questionIndex: number, next: Question) {
    const page = definition?.pages[pageIndex];
    if (!page) {return;}
    updatePage(pageIndex, {
      questions: page.questions.map((q, i) => (i === questionIndex ? next : q)),
    });
  }

  function removeQuestion(pageIndex: number, questionIndex: number) {
    const page = definition?.pages[pageIndex];
    if (!page) {return;}
    if (page.questions[questionIndex]?.questionId === selectedQuestionId) {
      selectedQuestionId = null;
    }
    updatePage(pageIndex, { questions: page.questions.filter((_, i) => i !== questionIndex) });
  }

  function assignQuestion(questionId: string) {
    mapping = addQuestionAssignment(mapping, questionId);
    void showMapping(questionId);
  }

  /**
   * 割り当てタブを開き、その設問の割り当ての行までスクロールして強調する（Issue #582）。
   *
   * **タブを分けたので、行は開くまで DOM に無い。** 先に開いて描かせてから探す。
   * 入力内容は `definition` / `mapping` が持っているので、タブを往復しても消えない。
   */
  async function showMapping(questionId: string) {
    selectedQuestionId = questionId;
    tab = 'mapping';
    await tick();
    const row = document.querySelector<HTMLElement>('.mapping-panel tr.selected');
    row?.scrollIntoView({ behavior: 'smooth', block: 'center' });
  }

  function moveQuestion(pageIndex: number, questionIndex: number, direction: -1 | 1) {
    const page = definition?.pages[pageIndex];
    if (!page) {return;}

    const target = questionIndex + direction;
    if (target < 0 || target >= page.questions.length) {return;}

    const questions = [...page.questions];
    const moved = questions[questionIndex];
    const swapped = questions[target];
    if (!moved || !swapped) {return;}

    questions[questionIndex] = swapped;
    questions[target] = moved;
    updatePage(pageIndex, { questions });
  }

  function openQuestionReorder(questionId: string) {
    reorderReturnFocus = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    reorder = { kind: 'question', questionId };
    void tick().then(() => document.getElementById('reorder-first-destination')?.focus());
  }

  function openPageReorder(pageId: string) {
    reorderReturnFocus = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    reorder = { kind: 'page', pageId };
    void tick().then(() => document.getElementById('reorder-first-destination')?.focus());
  }

  function closeReorder() {
    if (reorder === null) {return;}
    reorder = null;
    void tick().then(() => reorderReturnFocus?.focus());
  }

  function questionDestinations(questionId: string): ReorderDestination[] {
    if (!definition) {return [];}

    return definition.pages.flatMap((page, pageIndex) => {
      const questions = page.questions.filter((question) => question.questionId !== questionId);
      return Array.from({ length: questions.length + 1 }, (_, questionIndex) => ({
        pageId: page.pageId,
        questionIndex,
        label:
          questionIndex === 0
            ? `${pageLabel(pageIndex)}: ${t('reorder.atStart')}`
            : questionIndex === questions.length
              ? `${pageLabel(pageIndex)}: ${t('reorder.atEnd')}`
              : `${pageLabel(pageIndex)}: ${t('reorder.before', {
                  item: questionLabel(questions[questionIndex]?.questionId ?? ''),
                })}`,
      }));
    });
  }

  function pageDestinations(pageId: string): { pageIndex: number; label: string }[] {
    if (!definition) {return [];}

    const currentDefinition = definition;
    const pages = currentDefinition.pages.filter((page) => page.pageId !== pageId);
    return Array.from({ length: pages.length + 1 }, (_, pageIndex) => ({
      pageIndex,
      label:
        pageIndex === 0
          ? t('reorder.atStart')
          : pageIndex === pages.length
            ? t('reorder.atEnd')
            : t('reorder.before', {
                item: pageLabel(currentDefinition.pages.indexOf(pages[pageIndex]!)),
              }),
    }));
  }

  function reorderWarnings(next: SurveyDefinition): FlowProblem[] {
    return validateFlow(next).filter(
      (problem) =>
        problem.code === 'BackwardTransition' ||
        problem.code === 'SelfTransition' ||
        problem.code === 'ForwardConditionReference',
    );
  }

  function questionWarnings(questionId: string, destination: QuestionDestination): FlowProblem[] {
    return definition
      ? reorderWarnings(moveQuestionTo(definition, questionId, destination))
      : [];
  }

  function pageWarnings(pageId: string, pageIndex: number): FlowProblem[] {
    return definition ? reorderWarnings(movePageTo(definition, pageId, pageIndex)) : [];
  }

  function moveQuestionToDestination(questionId: string, destination: QuestionDestination) {
    if (!definition) {return;}
    definition = moveQuestionTo(definition, questionId, destination);
    activePageId = destination.pageId;
    notice = t('reorder.done');
    closeReorder();
  }

  function movePageToDestination(pageId: string, pageIndex: number) {
    if (!definition) {return;}
    definition = movePageTo(definition, pageId, pageIndex);
    activePageId = pageId;
    notice = t('reorder.done');
    closeReorder();
  }

  function handleReorderKeydown(event: KeyboardEvent) {
    if (event.key === 'Escape') {
      event.preventDefault();
      closeReorder();
      return;
    }

    if (event.key !== 'Tab') {return;}

    const dialog = event.currentTarget as HTMLElement;
    const focusable = Array.from(
      dialog.querySelectorAll<HTMLElement>('button:not([disabled]), [href], input, select, textarea'),
    );
    const first = focusable[0];
    const last = focusable.at(-1);
    if (!first || !last) {return;}

    if (event.shiftKey && document.activeElement === first) {
      event.preventDefault();
      last.focus();
    } else if (!event.shiftKey && document.activeElement === last) {
      event.preventDefault();
      first.focus();
    }
  }

  /**
   * 新しい識別子。
   *
   * **アンケートの中でだけ一意であればよい**（DB の主キーはアンケートとの複合）。
   * それでも衝突しにくい値にしておく。
   */
  function newId(prefix: string): string {
    return `${prefix}-${crypto.randomUUID().slice(0, 8)}`;
  }

  /** 下書きを保存する。**保存できたかを返す。** */
  async function save(): Promise<boolean> {
    if (!definition) {return false;}

    saving = true;
    error = '';
    notice = '';

    const result = await saveDraft(
      surveyId,
      definition,
      mapping,
      revision,
      assetHistorySiteId,
      assetHistoryMapping,
    );
    saving = false;

    if (!result.ok) {
      if (result.status === 409) {
        // **黙って上書きしない。** 読み直させる
        conflict = true;
      }
      error = result.message;
      // **テスト公開中の保存は、版へ反映できないと保存ごと断られる**（Issue #1057）。
      // サーバが返した不備をそのまま出す
      showProblems(result.body);
      return false;
    }

    revision = result.value.revision;
    savedDefinition = definition;
    savedMapping = mapping;
    savedAssetHistorySiteId = assetHistorySiteId;
    savedAssetHistoryMapping = assetHistoryMapping;
    hasUnpublishedChanges = status === 1 || status === 2 || status === 3;

    if (result.value.reflected === true) {
      // **テスト公開中の保存は、自動で次の版を固めた**（Issue #1057）
      hasUnpublishedChanges = false;
      warnings = result.value.warnings ?? [];
      notice = t('editor.testPublished', { version: result.value.version ?? 0 });
    } else if (result.value.reflected === false) {
      // 保存はできたが、版を固める段で失敗した。状態はテスト公開のまま、未反映の表示が出る
      error = result.value.reflectError ?? '';
    } else {
      notice = t('editor.saved');
    }

    return true;
  }

  /** サーバが返した不備（割り当て・分岐）を表示へ載せる。値が無い項目は落として返ってくる。 */
  function showProblems(body: unknown) {
    const problems = body as { problems?: MappingProblem[]; flow?: FlowProblem[] } | undefined;
    if (problems?.problems) {
      warnings = problems.problems;
    }

    if (problems?.flow) {
      publishFlow = problems.flow;
    }
  }

  async function hasUnsavedChangesGuard(): Promise<boolean> {
    return hasUnsavedChanges;
  }

  function back() {
    onback();
  }

  function handleKeydown(event: KeyboardEvent) {
    // **入力中・変換中・別の処理が受け持った Esc では戻らない**（Issue #903）
    if (shouldGoBackOnEscape(event) && !previewing && !flowcharting) {
      back();
    }
  }

  /**
   * 版を固める操作（テスト公開・本公開）を呼び、結果を表示へ載せる。**成功したかを返す。**
   * 成功したら読み直す（状態・版・未反映の表示が変わるため）。
   */
  async function runPublish(
    call: () => Promise<
      | { ok: true; value: { version: number; warnings?: MappingProblem[] } }
      | { ok: false; message: string; body?: unknown }
    >,
    doneKey: 'editor.testPublished' | 'publishFlow.published',
  ): Promise<boolean> {
    saving = true;
    error = '';
    notice = '';
    warnings = [];
    publishFlow = [];

    const result = await call();
    saving = false;

    if (!result.ok) {
      error = result.message;
      showProblems(result.body);
      return false;
    }

    warnings = result.value.warnings ?? [];
    notice = t(doneKey, { version: result.value.version });
    await load(surveyId);
    return true;
  }

  /**
   * テスト公開のチェックを切り替える（Issue #1057）。
   *
   * - ON: 下書きをテスト公開する（公開 URL が付く）。**未保存の編集は先に保存する**
   * - OFF: 下書きへ戻す。回答画面は閉じる（テスト公開は本番の回答を受けていない）。
   *   **未保存の編集は先に保存する**（戻した後の読み直しで消えるため）
   *
   * 保存できなかったり断られたりしたら、チェックを元へ戻す（状態が変わらないため）。
   */
  async function toggleTestPublish(checked: boolean, box: HTMLInputElement) {
    const restore = () => {
      box.checked = isTestPublishChecked(status);
    };

    if (hasUnsavedChanges && !(await save())) {
      restore();
      return;
    }

    if (checked) {
      if (!(await runPublish(() => testPublish(surveyId), 'editor.testPublished'))) {
        restore();
      }

      return;
    }

    saving = true;
    error = '';
    notice = '';
    const reverted = await revertToDraft(surveyId);
    saving = false;
    if (!reverted.ok) {
      error = reverted.message;
      restore();
      return;
    }

    notice = t('publishFlow.testOff');
    await load(surveyId);
  }

  /**
   * 本公開する（Issue #1057）。**下書きからも、テスト公開中からも押せる。**
   *
   * - 下書きから: その場で版を固めて本公開する
   * - テスト公開中: 固めた版のまま本公開する。下書きに版へ入っていない変更があるときは、
   *   **「下書きを反映して本公開」を選べる**（既定は反映する）
   *
   * **未保存の編集は、確認の前に保存する**（保存できなかったら先へ進まない）。
   * テスト公開中の保存は版へ自動で反映されるので、保存の後に食い違いが残るのは、
   * 別の経路で保存された分だけになる。
   */
  async function publishLive() {
    if (hasUnsavedChanges && !(await save())) {return;}

    const diverged = needsReflectChoice(status, hasUnpublishedChanges, false);
    const result = await confirmActionWithChoice({
      title: t('publishFlow.confirmTitle'),
      message: diverged
        ? `${t('publishFlow.confirmTest')} ${t('publishFlow.confirmDiverged')}`
        : status === 3
          ? t('publishFlow.confirmTest')
          : t('publishFlow.confirmDraft'),
      confirmLabel: t('publishFlow.publish'),
      checkbox: diverged ? { label: t('publishFlow.reflect'), checked: true } : undefined,
    });
    if (!result.confirmed) {return;}

    // 反映の選択はテスト公開中だけで効く（下書きからは、サーバが常に固める）
    await runPublish(
      () => publish(surveyId, diverged && result.checked),
      'publishFlow.published',
    );
  }

  /**
   * 本公開中・停止中のアンケートを下書きへ戻す（Issue #542）。
   *
   * **回答画面が閉じる**ので確認を挟む。戻したあと、直してテスト公開すると次の版ができる。
   * **未保存の編集は先に保存する。** 戻した後の読み直しで消えるため。
   * 保存できなかったら先へ進まない
   */
  async function revertLive() {
    const confirmed = await confirmAction({
      title: t('list.revertToDraft'),
      message: t('editor.revertLiveConfirm'),
      confirmLabel: t('list.revertToDraft'),
      danger: true,
    });
    if (!confirmed) {return;}

    if (hasUnsavedChanges && !(await save())) {return;}

    saving = true;
    error = '';
    notice = '';
    const reverted = await revertToDraft(surveyId);
    saving = false;

    if (!reverted.ok) {
      error = reverted.message;
      return;
    }

    await load(surveyId);
  }

  function describe(problem: MappingProblem): string {
    // **知らない符号でも落とさない。** 符号そのものを出す
    const key = problemKey(problem.code);
    const base = key ? t(key) : problem.code;
    const where = problem.targetColumn ? `[${problem.targetColumn}] ` : '';

    // ⚠️ **detail は設問の ID。そのまま出しても何のことか分からない**（Issue #248）。
    // 「Pleasanter に保存されません」と言われても、どの設問かが分からなければ直せない。
    // **分岐の不備と同じように、見出しへ直して出す**
    const detail = problem.detail ? `（${questionLabel(problem.detail)}）` : '';
    return `${where}${base}${detail}`;
  }

  // ---- 分岐 -----------------------------------------------------------------

  /** ページの見出し。**見出しが無ければ何ページ目かで呼ぶ。** */
  function pageLabel(index: number): string {
    const title = displayText(definition?.pages[index]?.title, editing);
    return title === ''
      ? t('branching.pageNumber', { number: index + 1 })
      : t('branching.pageWithTitle', { number: index + 1, title });
  }

  /**
   * そのページから飛べる先。
   *
   * **後ろのページだけを出す。** 前を向いた行き先は無限に回るアンケートになるので、
   * 選ばせてから公開で弾くのではなく、はじめから一覧に出さない。
   */
  function jumpTargets(pageIndex: number): { pageId: string; label: string }[] {
    return (definition?.pages ?? [])
      .map((page, index) => ({ page, index }))
      .filter((entry) => entry.index > pageIndex)
      .map((entry) => ({ pageId: entry.page.pageId, label: pageLabel(entry.index) }));
  }

  /** その設問より前にある設問。**表示条件で見に行けるのはここだけ。** */
  function priorQuestions(pageIndex: number, questionIndex: number): Question[] {
    const pages = definition?.pages ?? [];
    return [
      ...pages.slice(0, pageIndex).flatMap((page) => page.questions),
      ...(pages[pageIndex]?.questions.slice(0, questionIndex) ?? []),
    ];
  }

  /**
   * 同じページで既に行き先を持っている、別の設問の文言。無ければ `null`。
   *
   * **1 ページに行き先を持てる設問は 1 つだけ。** 2 つ目は付けさせない。
   */
  function branchTakenBy(pageIndex: number, questionIndex: number): string | null {
    const questions = definition?.pages[pageIndex]?.questions ?? [];
    const other = questions.find(
      (question, index) => index !== questionIndex && hasChoiceTransitions(question),
    );

    return other ? displayText(other.title, editing) || other.questionId : null;
  }

  function describeFlow(problem: FlowProblem): string {
    // **知らない符号でも落とさない。** 符号そのものを出す
    const key = flowKey(problem.code);
    const base = key ? t(key) : problem.code;
    const where = whereOf(problem);
    const detail = problem.detail ? `（${problem.detail}）` : '';
    return where === '' ? `${base}${detail}` : `[${where}] ${base}${detail}`;
  }

  /** その不備がどこのものか。 */
  function whereOf(problem: FlowProblem): string {
    const pageIndex = definition?.pages.findIndex((page) => page.pageId === problem.pageId) ?? -1;
    const page = pageIndex >= 0 ? pageLabel(pageIndex) : (problem.pageId ?? '');
    const question = problem.questionId ? questionLabel(problem.questionId) : '';

    if (page === '') {return question;}
    if (question === '') {return page;}
    return t('flow.where', { page, question });
  }

  /** 設問の見出し。**見出しが無ければ ID で呼ぶ。** */
  function questionLabel(questionId: string): string {
    const question = allQuestions.find((entry) => entry.questionId === questionId);
    return question
      ? displayText(question.title, editing) || questionId
      : t('mapping.missingQuestion', { questionId });
  }

  /** 全体図から該当ページの編集位置へ戻る。 */
  async function editPageFromFlowchart(pageId: string) {
    flowcharting = false;
    // **移動先のページは、開いていないと DOM に無い。** 先に開く
    tab = 'questions';
    activePageId = pageId;
    await tick();
    const page = document.getElementById(`page-${pageId}`);
    page?.scrollIntoView({ behavior: 'smooth', block: 'start' });
    page?.focus();
  }
</script>

<svelte:window onkeydown={handleKeydown} />

<header class="bar">

  <div class="right">
    <span class="revision">{t('editor.revision', { revision })}</span>
    <button
      type="button"
      class="secondary"
      onclick={() => (previewing = true)}
      disabled={loading || definition === undefined}
    >
      {t('preview.open')}
    </button>
    <button
      type="button"
      class="secondary"
      onclick={() => (flowcharting = true)}
      disabled={loading || definition === undefined}
    >
      {t('flowchart.open')}
    </button>
    <button type="button" class="secondary" onclick={save} disabled={saving || loading}>
      {saving
        ? t('editor.working')
        : isTestPublishChecked(status)
          ? t('publishFlow.saveAndReflect')
          : t('editor.saveDraft')}
    </button>
    {#if status === 0}
      <button type="button" class="secondary" onclick={toggleVersions} disabled={saving || loading}>
        {t('editor.versions')}
      </button>
    {/if}
    <!--
      **公開は「下書き → 本公開」の 2 ステップ**（Issue #1057）。
      テスト公開は段階ではなく、下書きに付けるチェック。ON の間の保存は、版へ自動で反映される
    -->
    {#if showsTestPublishCheck(status)}
      <label class="test-publish-check" title={t('publishFlow.testCheckHint')}>
        <input
          type="checkbox"
          checked={isTestPublishChecked(status)}
          disabled={saving || loading}
          onchange={(event) => toggleTestPublish(event.currentTarget.checked, event.currentTarget)}
        />
        <span>{t('publishFlow.testCheck')}</span>
      </label>
    {/if}
    {#if statusAllowsPublish(status)}
      <button type="button" onclick={publishLive} disabled={saving || loading}>
        {t('publishFlow.publish')}
      </button>
    {:else if status === 1 || status === 2}
      <button type="button" onclick={revertLive} disabled={saving || loading}>
        {t('list.revertToDraft')}
      </button>
    {/if}
  </div>
</header>

{#if status !== 0}
  <p class:unpublished-changes-warning={hasUnpublishedChanges} class="notice" role={hasUnpublishedChanges ? 'alert' : 'status'}>
    {#if hasUnpublishedChanges}
      {status === 3 ? t('editor.unpublishedChangesTest') : t('editor.unpublishedChangesLive')}
    {:else}
      {status === 3 ? t('editor.draftOnlyTest') : t('editor.draftOnlyLive')}
    {/if}
  </p>
{/if}

{#if versionsOpen}
  <section class="versions" aria-label={t('editor.versions')}>
    <h3>{t('editor.versionsTitle')}</h3>
    {#if versionsLoading}
      <p class="status">{t('app.loading')}</p>
    {:else if versions.length === 0}
      <p class="status">{t('editor.versionsEmpty')}</p>
    {:else}
      <ul>
        {#each versions as item (item.version)}
          <li>
            <span>{t('editor.versionLabel', { version: item.version, publishedAt: formatVersionTime(item.publishedAt) })}</span>
            <button type="button" class="secondary" onclick={() => restoreVersion(item.version)}>
              {t('editor.versionLoad')}
            </button>
          </li>
        {/each}
      </ul>
    {/if}
  </section>
{/if}

{#if conflict}
  <div class="conflict" role="alert">
    <p><strong>{t('editor.conflictTitle')}</strong> {t('editor.conflictLead')}</p>
    <p class="small">{t('editor.conflictDetail')}</p>
    <button type="button" class="secondary" onclick={() => load(surveyId)}>
      {t('editor.reload')}
    </button>
  </div>
{/if}

{#if error && !conflict}<p class="error" role="alert">{error}</p>{/if}
{#if notice}<p class="notice">{notice}</p>{/if}

{#if importWarnings.length > 0}
  <section class="import-warnings" role="status">
    <strong>{t('questionImport.changedTitle')}</strong>
    <ul>
      {#each importWarnings as warning (warning)}
        <li>{warning}</li>
      {/each}
    </ul>
  </section>
{/if}

{#if warnings.length > 0}
  <ul class="problems">
    {#each warnings as problem, index (index)}
      <li class:blocking={problem.isBlocking}>{describe(problem)}</li>
    {/each}
  </ul>
{/if}

<!-- **公開して初めて弾かれると作り直しになる。** 編集中にも同じことを出す -->
{#if flowProblems.length > 0}
  <section class="flow-problems" role="alert">
    <p><strong>{t('flow.title')}</strong> {t('flow.lead')}</p>
    <ul>
      {#each flowProblems as problem, index (index)}
        <li>{describeFlow(problem)}</li>
      {/each}
    </ul>
  </section>
{/if}

<!-- **自動返信も公開の前に出す**（Issue #189）。
     有効にしたのに送れない設定のままだと、送ったつもりで 1 通も出ない -->
{#if autoReplyProblems.length > 0}
  <section class="flow-problems" role="alert">
    <p><strong>{t('autoReply.title')}</strong> {t('autoReply.publishBlocked')}</p>
    <ul>
      {#each autoReplyProblems as problem, index (index)}
        {@const key = autoReplyKey(problem.code)}
        <li>{key ? t(key) : problem.code}</li>
      {/each}
    </ul>
  </section>
{/if}

<!-- **最後に判定するのはサーバ。** 断られた理由をそのまま出す -->
{#if publishFlow.length > 0}
  <section class="flow-problems from-server" role="alert">
    <p><strong>{t('flow.fromServer')}</strong></p>
    <ul>
      {#each publishFlow as problem, index (index)}
        <li>{describeFlow(problem)}</li>
      {/each}
    </ul>
  </section>
{/if}

{#if loading}
  <p class="status">{t('app.loading')}</p>
{:else if definition}
  <!-- **入力欄が書き込む言語を選ぶ。**
       他の言語の文言は触らない（`_documents/多言語対応方針.md` 5 章） -->
  <section class="editing-language">
    <label>
      {t('editor.editingLanguage')}
      <select
        value={editing}
        onchange={(event) => (editing = event.currentTarget.value as Language)}
      >
        {#each SUPPORTED_LANGUAGES as option (option)}
          <option value={option}>{LANGUAGE_NAMES[option]}</option>
        {/each}
      </select>
    </label>
    <p class="hint">{t('editor.editingLanguageHint')}</p>
    <label>
      {t('editor.fallbackLanguage')}
      <select
        value={definition.fallbackLanguage}
        onchange={(event) =>
          (definition = {
            ...definition!,
            fallbackLanguage: event.currentTarget.value as Language,
          })}
      >
        {#each SUPPORTED_LANGUAGES as option (option)}
          <option value={option}>{LANGUAGE_NAMES[option]}</option>
        {/each}
      </select>
    </label>
    <p class="hint">{t('editor.fallbackLanguageHint')}</p>
  </section>

  <!-- **タブで分ける。** 1 枚に全部並べると縦に長く、設問と割り当てが離れる（Issue #546） -->
  <div class="tabs" role="tablist" aria-label={t('editor.tabs')}>
    {#each [['questions', 'editor.tabQuestions'], ['mapping', 'editor.tabMapping'], ['lookups', 'editor.tabLookups'], ['settings', 'editor.tabSettings'], ['extras', 'editor.tabExtras'], ['publish', 'editor.tabPublish']] as const as [key, label] (key)}
      <button
        type="button"
        role="tab"
        class="tab"
        class:active={tab === key}
        aria-selected={tab === key}
        onclick={() => (tab = key)}
      >
        {t(label)}
      </button>
    {/each}
  </div>

  {#if tab === 'settings'}
  <section class="survey">
    <label class="big">
      {t('editor.title')}
      <input
        type="text"
        value={text(definition.title, editing)}
        oninput={(event) =>
          (definition = {
            ...definition!,
            title: withText(definition!.title, event.currentTarget.value, editing),
          })}
      />
    </label>

    <label>
      {t('editor.description')}
      <textarea
        rows="5"
        maxlength="4000"
        value={text(definition.description, editing)}
        oninput={(event) =>
          (definition = {
            ...definition!,
            description: withText(definition!.description, event.currentTarget.value, editing),
          })}
      ></textarea>
    </label>

    <label>
      {t('editor.confirmationMessage')}
      <textarea
        rows="5"
        maxlength="4000"
        value={text(definition.confirmationMessage, editing)}
        oninput={(event) =>
          (definition = {
            ...definition!,
            confirmationMessage: withText(
              definition!.confirmationMessage,
              event.currentTarget.value,
              editing,
            ),
          })}
      ></textarea>
    </label>
    <p class="hint">{t('editor.confirmationMarkupHint')}</p>

    <fieldset>
      <legend>{t('editor.assetTicketExpiration')}</legend>
      <label class="inline">
        <input
          type="radio"
          name="asset-ticket-expiration"
          checked={definition.assetDelivery?.expiration === 'CompletedOnly'}
          onchange={() =>
            (definition = {
              ...definition!,
              assetDelivery: {
                expiration: 'CompletedOnly',
                days: definition!.assetDelivery?.days ?? 30,
              },
            })}
        />
        {t('editor.assetTicketCompletedOnly')}
      </label>
      {#if definition.assetDelivery?.expiration === 'CompletedOnly'}
        <p class="warning">{t('editor.assetTicketCompletedOnlyWarning')}</p>
      {/if}
      <label class="inline">
        <input
          type="radio"
          name="asset-ticket-expiration"
          checked={(definition.assetDelivery?.expiration ?? 'AcceptTo') === 'AcceptTo'}
          onchange={() =>
            (definition = {
              ...definition!,
              assetDelivery: {
                expiration: 'AcceptTo',
                days: definition!.assetDelivery?.days ?? 30,
              },
            })}
        />
        {t('editor.assetTicketAcceptTo')}
      </label>
      <label class="inline">
        <input
          type="radio"
          name="asset-ticket-expiration"
          checked={(definition.assetDelivery?.expiration ?? 'AcceptTo') === 'DaysAfterResponse'}
          onchange={() =>
            (definition = {
              ...definition!,
              assetDelivery: {
                expiration: 'DaysAfterResponse',
                days: definition!.assetDelivery?.days ?? 30,
              },
            })}
        />
        {t('editor.assetTicketDaysAfterResponse')}
      </label>
      {#if (definition.assetDelivery?.expiration ?? 'AcceptTo') === 'DaysAfterResponse'}
        <label>
          {t('editor.assetTicketDays')}
          <input
            type="number"
            min="1"
            max="365"
            value={definition.assetDelivery?.days ?? 30}
            oninput={(event) =>
              (definition = {
                ...definition!,
                assetDelivery: {
                  expiration: 'DaysAfterResponse',
                  days: Number(event.currentTarget.value) || 30,
                },
              })}
          />
        </label>
      {/if}
      <p class="hint">{t('editor.assetTicketExpirationHint')}</p>
    </fieldset>

    <div class="asset-upload">
      <label>
        {t('editor.contentAsset')}
        <input
          type="file"
          accept={assetExtensions.join(',')}
          disabled={assetUploading}
          onchange={(event) => void uploadAsset(event.currentTarget.files?.[0])}
        />
      </label>
      <p class="hint">
        {t('editor.contentAssetHint', {
          extensions: assetExtensions.join(', '),
          megabytes: Math.floor(assetMaxBytes / (1024 * 1024)),
          count: assetMaxCount,
        })}
      </p>
      {#if assetMarkup}
        <label>
          {t('editor.contentAssetMarkup')}
          <input type="text" readonly value={assetMarkup} onclick={(event) => event.currentTarget.select()} />
        </label>
      {/if}
      {#if assetError}
        <p class="error" role="alert">{assetError}</p>
      {/if}
    </div>

    <div class="toggles">
      <label class="inline">
        <input
          type="checkbox"
          checked={definition.showProgress}
          onchange={(event) => (definition = { ...definition!, showProgress: event.currentTarget.checked })}
        />
        {t('editor.showProgress')}
      </label>

      <label class="inline">
        <input
          type="checkbox"
          checked={definition.allowEditingAfterSubmit}
          onchange={(event) =>
            (definition = { ...definition!, allowEditingAfterSubmit: event.currentTarget.checked })}
        />
        {t('editor.allowEditingAfterSubmit')}
      </label>

      <span class="next-version">{t('editor.nextVersion', { version: definition.version })}</span>
    </div>
  </section>
  {/if}

  {#if tab === 'lookups'}
  <!-- **ルックアップは定義の一部**（保存・競合検知は設問とまとめて）。専用 API キーだけは別にその場で送る -->
  <LookupEditor
    {surveyId}
    {definition}
    {editing}
    canManage={canManageLookups}
    savedRevision={revision}
    onchange={(next) => (definition = { ...definition!, lookups: next.length > 0 ? next : null })}
  />
  {/if}

  {#if tab === 'extras'}
  <!-- **見た目は設問と同じく定義の一部**（Issue #56）。
       保存も公開も、設問とまとめてこの画面のボタンで行う -->
  <ThemeEditor
    {surveyId}
    theme={definition.theme}
    onchange={(next) => (definition = { ...definition!, theme: next })}
  />

  <!-- **自動返信も定義の一部**（Issue #189）。件名と本文は公開した版で固定される。
       ⚠️ **既定は送らない。** 明示的に有効にしたときだけ 1 通出る -->
  <AutoReplyEditor
    {surveyId}
    {definition}
    allowEditing={definition.allowEditingAfterSubmit}
    autoReply={definition.autoReply}
    questions={definition.pages.flatMap((page) => page.questions)}
    {editing}
    {mailEnabled}
    {testRecipient}
    {testRecipientAvailable}
    onchange={(next) => (definition = { ...definition!, autoReply: next })}
  />

  {/if}

  {#if tab === 'publish'}
  <PublishPanel
    {surveyId}
    title={displayText(definition.title, language())}
    {publicId}
    {status}
    {canPublish}
    responseLimit={publishSettings.responseLimit}
    requireProofOfWork={publishSettings.requireProofOfWork}
    allowDraft={publishSettings.allowDraft}
    allowEmbedding={publishSettings.allowEmbedding}
    acceptFrom={publishSettings.acceptFrom}
    acceptTo={publishSettings.acceptTo}
    onsaved={(values) => (publishSettings = values)}
  />
  {/if}

  {#if tab === 'questions'}
  <!-- **ページの境目はタブ。** 開いているページだけを出す -->
  <div class="page-tabs" role="tablist" aria-label={t('editor.pageTabs')}>
    {#each definition.pages as page, pageIndex (page.pageId)}
      <button
        type="button"
        role="tab"
        class="page-tab"
        class:active={page.pageId === currentPageId}
        aria-selected={page.pageId === currentPageId}
        onclick={() => (activePageId = page.pageId)}
      >
        {displayText(page.title, editing) || t('editor.pageTab', { number: pageIndex + 1 })}
      </button>
    {/each}
    <button type="button" class="page-tab add" onclick={addPage}>＋ {t('editor.addPage')}</button>
  </div>

  {#each definition.pages as page, pageIndex (page.pageId)}
    {@const targets = jumpTargets(pageIndex)}
    {@const stale = staleTargetId(page.next, targets.map((target) => target.pageId))}
    {@const hasVisibility = page.questions.some((question) => question.visibleWhen)}
    {#if page.pageId === currentPageId}
    <section class="page" id={`page-${page.pageId}`} tabindex="-1">
      <div class="page-head">
        <!-- **ページの区切りがそのまま改ページになる** -->
        <input
          class="page-title"
          type="text"
          placeholder={t('editor.pageTitlePlaceholder', { number: pageIndex + 1 })}
          value={text(page.title, editing)}
          oninput={(event) =>
            updatePage(pageIndex, {
              title: withText(page.title, event.currentTarget.value, editing),
            })}
        />
        <button
          type="button"
          class="icon danger"
          onclick={() => removePage(pageIndex)}
          aria-label={t('editor.removePage')}
        >
          ×
        </button>
        <button type="button" class="secondary small" onclick={() => openPageReorder(page.pageId)}>
          {t('editor.move')}
        </button>
      </div>

      {#each page.questions as question, questionIndex (question.questionId)}
        <QuestionEditor
          {question}
          {editing}
          unsaved={hasUnsavedQuestion(question, savedQuestionsById.get(question.questionId))}
          selected={selectedQuestionId === question.questionId}
          mappedColumns={columnsFor(question.questionId)}
          canMoveUp={questionIndex > 0}
          canMoveDown={questionIndex < page.questions.length - 1}
          jumpTargets={targets}
          priorQuestions={priorQuestions(pageIndex, questionIndex)}
          branchTakenBy={branchTakenBy(pageIndex, questionIndex)}
          {allowedEmbedHosts}
          onselect={() => showMapping(question.questionId)}
          onassign={() => assignQuestion(question.questionId)}
          onchange={(next) => updateQuestion(pageIndex, questionIndex, next)}
          onremove={() => removeQuestion(pageIndex, questionIndex)}
          onmove={(direction) => moveQuestion(pageIndex, questionIndex, direction)}
          onreorder={() => openQuestionReorder(question.questionId)}
        />
      {/each}

      <div class="question-actions">
        <button type="button" class="secondary small" onclick={() => addQuestion(pageIndex)}>
          {t('editor.addQuestion')}
        </button>
        <QuestionImportPanel
          {surveyId}
          existingQuestionIds={allQuestions.map((entry) => entry.questionId)}
          {editing}
          onimport={(result) => addImportedQuestions(pageIndex, result)}
        />
      </div>

      <!-- **選択肢の行き先が優先される。** そちらが無いときにここへ落ちる -->
      <div class="page-next">
        <label class="inline">
          {t('branching.pageNext')}
          <select
            value={transitionValue(page.next) || 'Next'}
            onchange={(event) => {
              const value = event.currentTarget.value;
              // **「次のページへ」は行き先を持たないことにする。** 既定と同じ意味
              updatePage(pageIndex, { next: value === 'Next' ? null : toTransition(value) });
            }}
          >
            <option value="Next">{t('branching.toNextPage')}</option>
            {#each targets as target, targetIndex (targetIndex)}
              <option value={`page:${target.pageId}`}>{target.label}</option>
            {/each}
            <option value="Submit">{t('branching.toSubmit')}</option>
            {#if stale !== null}
              <!-- **今は選べない飛び先も出す。** 黙って別の行き先に変えない -->
              <option value={`page:${stale}`}>{t('branching.staleTarget', { pageId: stale })}</option>
            {/if}
          </select>
        </label>

        {#if targets.length === 0}
          <span class="hint">{t('branching.noLaterPage')}</span>
        {/if}
      </div>

      <!-- **設問の順序を回答者ごとに入れ替える**（Issue #103） -->
      <div class="page-shuffle">
        <label class="inline">
          <input
            type="checkbox"
            checked={page.shuffleQuestions ?? false}
            disabled={hasVisibility}
            onchange={(event) =>
              updatePage(pageIndex, {
                shuffleQuestions: event.currentTarget.checked ? true : undefined,
              })}
          />
          {t('editor.shuffleQuestions')}
        </label>
        <!-- **出し分けの条件と併用できない。** 条件が参照できるのは自分より前の設問だけで、
             入れ替えると参照先が後ろへ回って成立しなくなる -->
        <span class="hint">
          {hasVisibility ? t('editor.shuffleBlockedByVisibility') : t('editor.shuffleQuestionsHint')}
        </span>
      </div>

      <details class="page-buttons">
        <summary>{t('pageButtons.title')}</summary>
        <p class="hint">{t('pageButtons.hint')}</p>
        <label>
          <input
            type="checkbox"
            checked={page.buttons?.showNextAtTop ?? false}
            onchange={(event) => updatePageButtons(pageIndex, { showNextAtTop: event.currentTarget.checked })}
          />
          {t('pageButtons.showNextAtTop')}
        </label>


        {#each standardButtonKinds as kind (kind)}
          {@const button = page.buttons?.[kind]}
          <section class="button-settings">
            <h3>{standardButtonTitle(kind)}</h3>
            {#if kind !== 'submit'}
              <label>
                {t('pageButtons.navigationLabel')}
                <input
                  type="text"
                  value={text(button?.label, editing)}
                  oninput={(event) =>
                    updateStandardButton(pageIndex, kind, {
                      label: withText(button?.label, event.currentTarget.value, editing),
                    })}
                />
              </label>
            {/if}
            <ConditionEditor
              title={t('pageButtons.visibleWhen')}
              condition={button?.visibleWhen}
              priorQuestions={priorQuestions(pageIndex, page.questions.length)}
              {editing}
              onchange={(visibleWhen) =>
                updateStandardButton(pageIndex, kind, { visibleWhen })}
            />
            <ConditionEditor
              title={t('pageButtons.enabledWhen')}
              condition={button?.enabledWhen}
              priorQuestions={priorQuestions(pageIndex, page.questions.length)}
              {editing}
              onchange={(enabledWhen) =>
                updateStandardButton(pageIndex, kind, { enabledWhen })}
            />
          </section>
        {/each}

        <h3>{t('pageButtons.links')}</h3>
        <p class="hint">{t('pageButtons.linksHint')}</p>
        {#each page.buttons?.links ?? [] as link, linkIndex (link.buttonId)}
          <section class="button-settings link-settings">
            <label>
              {t('pageButtons.linkLabel')}
              <input
                type="text"
                value={text(link.label, editing)}
                oninput={(event) =>
                  updateLinkButton(pageIndex, linkIndex, {
                    label: withText(link.label, event.currentTarget.value, editing),
                  })}
              />
            </label>
            <label>
              {t('pageButtons.linkUrl')}
              <input
                type="url"
                value={link.url}
                oninput={(event) => updateLinkButton(pageIndex, linkIndex, { url: event.currentTarget.value })}
              />
            </label>
            <label class="inline">
              <input
                type="checkbox"
                checked={link.openInNewTab ?? false}
                onchange={(event) =>
                  updateLinkButton(pageIndex, linkIndex, { openInNewTab: event.currentTarget.checked })}
              />
              {t('pageButtons.openInNewTab')}
            </label>
            <ConditionEditor
              title={t('pageButtons.visibleWhen')}
              condition={link.visibleWhen}
              priorQuestions={priorQuestions(pageIndex, page.questions.length)}
              {editing}
              onchange={(visibleWhen) => updateLinkButton(pageIndex, linkIndex, { visibleWhen })}
            />
            <ConditionEditor
              title={t('pageButtons.enabledWhen')}
              condition={link.enabledWhen}
              priorQuestions={priorQuestions(pageIndex, page.questions.length)}
              {editing}
              onchange={(enabledWhen) => updateLinkButton(pageIndex, linkIndex, { enabledWhen })}
            />
            <button
              type="button"
              class="secondary small danger"
              onclick={() =>
                updatePageButtons(pageIndex, {
                  links: (page.buttons?.links ?? []).filter((_, index) => index !== linkIndex),
                })}
            >
              {t('pageButtons.removeLink')}
            </button>
          </section>
        {/each}
        <button type="button" class="secondary small" onclick={() => addLinkButton(pageIndex)}>
          {t('pageButtons.addLink')}
        </button>
      </details>
    </section>
    {/if}
  {/each}
  {/if}

  {#if tab === 'mapping'}
    <!-- **全幅で 1 本のスクロールに乗せる。** 設問と並べて貼り付けると二重スクロールになる（Issue #582） -->
    <div class="mapping-panel">
      <p class="column-estimate" role="status">
        {t('questionImport.columnEstimate', { count: estimatedRequiredColumns })}
      </p>
      <MappingEditor
        {mapping}
        questions={allQuestions}
        {editing}
        {selectedQuestionId}
        availability={columnAvailability}
        onrefresh={() => refreshColumnAvailability()}
        onchange={(next) => (mapping = next)}
      />
      <section class="history-settings">
        <h2>{t('history.title')}</h2>
        <p class="hint">{t('history.lead')}</p>
        <label>
          <span>{t('history.siteId')}</span>
          <input
            type="number"
            min="0"
            value={assetHistorySiteId || ''}
            placeholder="0"
            oninput={(event) => {
              assetHistorySiteId = Math.max(0, Number(event.currentTarget.value) || 0);
            }}
          />
        </label>
        {#if assetHistorySiteId > 0}
          <p class="hint">{t('history.referenceIdHint')}</p>
          <!-- **忘れても投射は成功する。** 気付けないので設定方法まで書く -->
          <p class="hint">{t('history.referenceIdSetupHint')}</p>
          <MappingEditor
            mapping={assetHistoryMapping}
            questions={[]}
            {editing}
            selectedQuestionId={null}
            availability={{ source: 'standard', availableByPrefix: {} }}
            onrefresh={() => {}}
            title={t('history.mappingTitle')}
            systemSources={[
              { value: 'EventType', label: t('history.source.EventType') },
              { value: 'OccurredAt', label: t('history.source.OccurredAt') },
              { value: 'AssetFileName', label: t('history.source.AssetFileName') },
              { value: 'AssetId', label: t('history.source.AssetId') },
              { value: 'ReferenceId', label: t('history.source.ReferenceId') },
              { value: 'SurveyTitle', label: t('history.source.SurveyTitle') },
            ]}
            onchange={(next) => (assetHistoryMapping = next)}
          />
        {/if}
      </section>
    </div>
  {/if}
{/if}

<!--
  **編集画面の上に重ねる。** 別の経路にすると保存前の下書きを渡せない。
  **開いている間は編集の続きを触らせない**（下敷きの入力に触れると
  見ているものと食い違う）
-->
{#if previewing && definition}
  <div class="overlay" role="dialog" aria-modal="true" aria-label={t('preview.title')}>
    <div class="sheet">
      <!-- **ヘッダ画像は管理画面の口から見る。**
           公開前の画像は回答画面の口からは出ない -->
      <SurveyPreview
        {definition}
        {surveyId}
        assetUrl={(assetId) => adminAssetUrl(surveyId, assetId)}
        headerImageUrl={definition.theme?.headerImageId
          ? adminAssetUrl(surveyId, definition.theme.headerImageId)
          : null}
        onclose={() => (previewing = false)}
      />
    </div>
  </div>
{/if}

{#if flowcharting && definition}
  <div class="overlay" role="dialog" aria-modal="true" aria-label={t('flowchart.title')}>
    <div class="sheet">
      <SurveyFlowchart
        {definition}
        {flowProblems}
        language={editing}
        onclose={() => (flowcharting = false)}
        onpage={editPageFromFlowchart}
      />
    </div>
  </div>
{/if}

{#if reorder && definition}
  <div class="reorder-backdrop" role="presentation" onclick={(event) => event.target === event.currentTarget && closeReorder()}>
    <div
      class="reorder-dialog"
      role="dialog"
      aria-modal="true"
      aria-labelledby="reorder-dialog-title"
      aria-describedby="reorder-dialog-description"
      tabindex="-1"
      onkeydown={handleReorderKeydown}
    >
      <h2 id="reorder-dialog-title">
        {reorder.kind === 'question' ? t('reorder.questionTitle') : t('reorder.pageTitle')}
      </h2>
      <p id="reorder-dialog-description">{t('reorder.chooseDestination')}</p>
      <div class="reorder-destinations">
        {#if reorder.kind === 'question'}
          {@const questionId = reorder.questionId}
          {#each questionDestinations(questionId) as destination, index (`${destination.pageId}-${destination.questionIndex}`)}
            {@const warnings = questionWarnings(questionId, destination)}
            <div class="reorder-destination">
              <button
                type="button"
                class="secondary"
                id={index === 0 ? 'reorder-first-destination' : undefined}
                onclick={() => moveQuestionToDestination(questionId, destination)}
              >
                {destination.label}
              </button>
              {#if warnings.length > 0}
                <p class="reorder-warning" role="status">
                  {t('reorder.warning')} {warnings.map(describeFlow).join(' / ')}
                </p>
              {/if}
            </div>
          {/each}
        {:else}
          {@const pageId = reorder.pageId}
          {#each pageDestinations(pageId) as destination, index (destination.pageIndex)}
            {@const warnings = pageWarnings(pageId, destination.pageIndex)}
            <div class="reorder-destination">
              <button
                type="button"
                class="secondary"
                id={index === 0 ? 'reorder-first-destination' : undefined}
                onclick={() => movePageToDestination(pageId, destination.pageIndex)}
              >
                {destination.label}
              </button>
              {#if warnings.length > 0}
                <p class="reorder-warning" role="status">
                  {t('reorder.warning')} {warnings.map(describeFlow).join(' / ')}
                </p>
              {/if}
            </div>
          {/each}
        {/if}
      </div>
      <div class="reorder-actions">
        <button type="button" class="secondary" onclick={closeReorder}>
          {t('list.cancel')}
        </button>
      </div>
    </div>
  </div>
{/if}

<style lang="scss">
  .overlay {
    position: fixed;
    inset: 0;
    z-index: 10;
    overflow-y: auto;
    background: var(--overlay-bg);
  }

  .sheet {
    max-width: 56rem;
    margin: var(--space-8) auto;
    padding: var(--space-6);
    background: var(--bg);
    border-radius: var(--radius-md);
  }

  .bar {
    display: flex;
    align-items: center;
    justify-content: space-between;
    flex-wrap: wrap;
    gap: var(--space-3);
    margin-bottom: 1.25rem;
  }

  .right {
    display: flex;
    align-items: center;
    flex-wrap: wrap;
    gap: 0.6rem;
  }

  .revision {
    color: var(--muted);
    font-size: 0.82rem;
  }

  .test-publish-check {
    display: inline-flex;
    align-items: center;
    gap: var(--space-2);
    margin: 0;
    font-size: 0.9rem;
    white-space: nowrap;
  }

  .editing-language {
    display: flex;
    align-items: baseline;
    gap: var(--space-4);
    flex-wrap: wrap;
    padding: var(--space-3) 1.25rem;
    margin-bottom: var(--space-4);
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: var(--radius-md);
    font-size: 0.85rem;

    label {
      display: inline-flex;
      align-items: center;
      gap: var(--space-2);
      margin: 0;
    }

    select {
      min-height: var(--control-h-sm);
      padding: var(--space-1) var(--space-2);
    }

    .hint {
      margin: 0;
      color: var(--muted);
    }
  }

  .survey,
  .page {
    padding: 1.25rem;
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: var(--radius-md);
    margin-bottom: var(--space-4);
  }

  .page {
    background: var(--bg);
  }

  .tabs,
  .page-tabs {
    display: flex;
    flex-wrap: wrap;
    gap: var(--space-1);
    margin: 0 0 var(--space-4);
    border-bottom: 2px solid var(--border);
  }

  .tab,
  .page-tab {
    margin-bottom: -2px;
    padding: var(--space-2) var(--space-4);
    border: 0;
    border-bottom: 2px solid transparent;
    border-radius: var(--radius-md) var(--radius-md) 0 0;
    background: transparent;
    color: var(--muted);
    font: inherit;
    cursor: pointer;

    &.active {
      border-bottom-color: var(--accent, currentColor);
      background: var(--surface, transparent);
      color: inherit;
      font-weight: 600;
    }
  }

  .page-tab.add {
    color: var(--accent, inherit);
  }

  .page-tabs {
    margin-top: 0;
    border-bottom-width: 1px;
  }

  label {
    display: block;
    margin-bottom: var(--space-3);
    font-size: 0.85rem;
    color: var(--muted);
  }

  .big input {
    font-size: 1.1rem;
    font-weight: 600;
  }

  input[type='text'],
  textarea {
    display: block;
    width: 100%;
    margin-top: 0.2rem;
  }

  /*
    ⚠️ **textarea が抜けていた**（Issue #416）。指定が無いと既定のインライン表示になり、
    **ラベルの右へ小さな枠が出る**。題名や説明と並べたときに、ここだけ形が違って見えていた。
    縦だけ伸ばせるようにする（横へ伸ばすと 2 カラムの組みが崩れる）
  */
  textarea {
    resize: vertical;
  }

  input[type='file'] {
    display: block;
    margin-top: 0.3rem;
    font: inherit;
    color: var(--text);
  }

  /*
    ⚠️ **`.hint` が入れ子の中にしか無かった**（Issue #416）。
    アンケート直下の `<p class="hint">` に当たらず、**ただの本文として大きく出ていた。**
    ここで土台を決め、入れ子側は色の上書きだけにする
  */
  .hint {
    margin: var(--space-1) 0 var(--space-3);
    font-size: 0.85rem;
    line-height: 1.5;
    color: var(--muted);
  }

  .toggles {
    display: flex;
    align-items: center;
    gap: 1.25rem;
    flex-wrap: wrap;
    font-size: 0.85rem;
  }

  .inline {
    display: inline-flex;
    align-items: center;
    gap: 0.35rem;
    margin: 0;
  }

  .next-version {
    color: var(--muted);
    margin-left: auto;
  }

  .page-head {
    display: flex;
    gap: var(--space-2);
    align-items: center;
    margin-bottom: var(--space-3);
  }

  .page-title {
    flex: 1;
    margin-top: 0;
    font-weight: 600;
  }

  .conflict {
    padding: var(--space-4);
    margin-bottom: var(--space-4);
    background: var(--error-surface);
    border: 1px solid var(--error);
    border-radius: var(--radius-md);

    p {
      margin: 0 0 var(--space-2);
    }

    .small {
      font-size: 0.85rem;
      color: var(--muted);
    }
  }

  .flow-problems {
    margin: 0 0 var(--space-4);
    padding: var(--space-3) var(--space-4);
    background: var(--error-surface);
    border: 1px solid var(--error);
    border-radius: var(--radius-md);
    font-size: 0.85rem;

    p {
      margin: 0 0 0.4rem;
    }

    ul {
      margin: 0;
      padding-left: 1.25rem;
    }

    &.from-server {
      background: var(--warning-surface);
      border-color: var(--warning-border);
    }
  }

  .import-warnings {
    margin: 0 0 var(--space-4);
    padding: var(--space-3) var(--space-4);
    background: var(--warning-surface);
    border: 1px solid var(--warning-border);
    border-radius: var(--radius-md);
    font-size: 0.85rem;

    ul {
      margin: 0.4rem 0 0;
      padding-left: 1.25rem;
    }
  }

  .question-actions {
    display: flex;
    align-items: flex-start;
    gap: var(--space-2);
    flex-wrap: wrap;
  }

  .column-estimate {
    margin: 0 0 var(--space-3);
    padding: 0.65rem 0.8rem;
    color: var(--muted);
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: var(--radius-md);
    font-size: 0.85rem;
  }

  .page-next {
    display: flex;
    align-items: center;
    gap: var(--space-3);
    flex-wrap: wrap;
    margin-top: var(--space-3);
    padding-top: var(--space-3);
    border-top: 1px dashed var(--border);
    font-size: 0.85rem;
    color: var(--muted);

    select {
      min-height: var(--control-h-sm);
      padding: var(--space-1) var(--space-2);
    }

    .hint {
      color: var(--muted);
    }
  }

  .page-shuffle {
    display: flex;
    align-items: center;
    gap: var(--space-3);
    flex-wrap: wrap;
    margin-top: var(--space-2);
    font-size: 0.85rem;
    color: var(--muted);

    .hint {
      color: var(--muted);
    }
  }

  .page-buttons {
    margin-top: var(--space-4);
    padding-top: var(--space-3);
    border-top: 1px solid var(--border);

    summary {
      cursor: pointer;
      font-weight: 600;
    }
  }

  .button-settings {
    margin-top: var(--space-3);
    padding: var(--space-3);
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: var(--radius-md);

    h3 {
      margin: 0;
      font-size: 0.95rem;
    }
  }

  .link-settings {
    display: grid;
    gap: var(--space-2);
  }

  .problems {
    margin: 0 0 var(--space-4);
    padding: var(--space-3) var(--space-4) var(--space-3) var(--space-8);
    background: var(--warning-surface);
    border: 1px solid var(--warning-border);
    border-radius: var(--radius-md);
    font-size: 0.85rem;

    .blocking {
      color: var(--error);
      font-weight: 600;
    }
  }

  .notice {
    color: var(--success);
  }

  .unpublished-changes-warning {
    margin: 0 0 var(--space-4);
    padding: var(--space-3) var(--space-4);
    color: var(--warning-text);
    background: var(--warning-surface);
    border: 1px solid var(--warning-border);
    border-radius: var(--radius-md);
    font-weight: 600;
  }

  .versions {
    margin: 0 0 var(--space-4);
    padding: var(--space-3) var(--space-4);
    border: 1px solid var(--border);
    border-radius: var(--radius-md);

    h3 {
      margin: 0 0 var(--space-2);
      font-size: 1rem;
    }

    ul {
      margin: 0;
      padding: 0;
      list-style: none;
    }

    li {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: var(--space-4);
      padding: var(--space-1) 0;
    }
  }

  .error {
    color: var(--error);
  }

  .status {
    color: var(--muted);
  }

  .icon {
    width: 1.9rem;
    height: 1.9rem;
    flex: none;
    padding: 0;
    line-height: 1;
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: var(--radius-sm);
    cursor: pointer;

    &.danger {
      color: var(--error);
    }
  }

  .small {
    font-size: 0.85rem;
    padding: 0.35rem var(--space-3);
  }

  .reorder-backdrop {
    position: fixed;
    inset: 0;
    z-index: 1000;
    display: grid;
    place-items: center;
    padding: var(--space-4);
    background: var(--overlay-bg);
  }

  .reorder-dialog {
    width: min(42rem, 100%);
    max-height: min(42rem, 100%);
    overflow-y: auto;
    padding: var(--space-6);
    border: 1px solid var(--border);
    border-radius: var(--radius-md);
    background: var(--surface);
    box-shadow: var(--shadow-lg);

    h2 {
      margin: 0;
      font-size: 1.15rem;
    }

    > p {
      margin: var(--space-3) 0 0;
    }
  }

  .reorder-destinations {
    display: grid;
    gap: 0.6rem;
    margin-top: var(--space-4);
  }

  .reorder-destination {
    padding: 0.65rem;
    border: 1px solid var(--border);
    border-radius: var(--radius-md);
  }

  .reorder-warning {
    margin: var(--space-2) 0 0;
    color: var(--warning-text);
    font-size: 0.85rem;
  }

  .reorder-actions {
    display: flex;
    justify-content: flex-end;
    margin-top: var(--space-6);
  }
</style>
