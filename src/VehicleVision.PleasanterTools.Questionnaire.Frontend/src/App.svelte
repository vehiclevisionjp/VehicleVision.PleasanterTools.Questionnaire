<script lang="ts">
  import { tick } from 'svelte';
  import { focusFirstError, focusPageHeading, focusSubmitResult as focusSubmitResultIn } from './lib/focusError';
  import { appRoute, appUrl } from './lib/basePath';
  import QuestionField from './components/QuestionField.svelte';
  import NoteContent from './components/NoteContent.svelte';
  import LookupControl from './components/LookupControl.svelte';
  import ReadabilityControls from './components/ReadabilityControls.svelte';
  import {
    forgetSubmission,
    hasSubmitted,
    loadForm,
    activateAssetTicket,
    redeemAssetTicket,
    redeemEditLink,
    loadPendingAnswers,
    requestTicket,
    submitAnswers,
  } from './lib/api';
  import type { Attachment, UnavailableKind } from './lib/api';
  import {
    DISABLED_ANALYTICS,
    fetchAnalyticsSettings,
    installAnalytics,
    type AnalyticsSettings,
  } from './lib/analytics';
  import { solveAltcha } from './lib/altcha';
  import { renewSubmitCredentials } from './lib/submitCredentials';
  import { maintenanceNotices, type MaintenanceNotice } from './lib/submitUnavailable';
  import {
    renderCaptcha,
    usesExternalCaptcha,
    type CaptchaChallenge,
    type CaptchaWidget,
  } from './lib/captcha';
  import {
    answerWithValue,
    LookupSessionHolder,
    lookupWarningId,
    parsePublicLookups,
    type LookupPublicDefinition,
  } from './lib/lookup';
  import { conditionSatisfied, isAllowedButtonUrl, toSteps, tracePath } from './lib/flow';
  import { applyShuffle, createShuffleSeed } from './lib/shuffle';
  import type {
    AnswerState,
    PageButtonCondition,
    PayloadAnswer,
    Question,
    RejectionReason,
    SurveyDefinition,
  } from './lib/types';
  import { isDisplayOnly, text } from './lib/types';
  import { embedHost, embedSource } from './lib/embed';
  import { validatePage } from './lib/validation';
  import { availableLanguages } from './lib/surveyLanguages';
  import {
    applyDocumentLanguage,
    browserLanguages,
    LANGUAGE_NAMES,
    negotiateLanguage,
    type Language,
  } from './lib/i18n/language';
  import { serverValidationKey, translator, type MessageKey } from './lib/i18n/messages';
  import { applyTheme, headerImageUrl, type ThemeColorScheme } from './lib/theme';
  import { clearDraft, hasDraft, readDraft, saveDraft } from './lib/draft';
  import { noteBlocks } from './lib/note';
  import { heightReportTargetOrigin, isFramed, shouldReportHeight } from './lib/framed';
  import {
    applyReadability,
    readReadabilityPreferences,
    resolvedColorMode,
    resolveReadabilityPreferences,
    saveReadabilityPreferences,
    systemReadabilityPreferences,
    type ReadabilityPreferenceName,
    type ReadabilityPreferences,
  } from './lib/readability';

  type Screen =
    | 'loading'
    | 'answering'
    | 'answered'
    | 'completed'
    | 'rejected'
    | 'error'
    | 'unavailable';

  /**
    * 画面に出す言語。
    *
    * **URL の `?lang=` → ブラウザの言語設定 → `ja`**
    * （`_documents/多言語対応方針.md` 2 章）。
    * **サーバへは送らず、どこにも保存しない。**
    * 保存すると「回答済みの印」と組み合わさって回答者を絞り込む材料になる。
    */
  let language = $state<Language>(
    negotiateLanguage(new URLSearchParams(location.search).get('lang'), browserLanguages()),
  );

  const t = $derived(translator(language));

  $effect(() => {
    // **読み上げの声と行折り返しが変わる。** `<html lang>` を合わせておく
    applyDocumentLanguage(language);
  });

  /**
   * アクセス解析の設定（Issue #162）。
   *
   * **既定では何も読み込まない。** 運用側が設定したときだけタグを差し込む。
   * **失敗しても回答画面は動かす**（解析は飾りであって、回答の入口ではない）。
   */
  let analytics = $state<AnalyticsSettings>(DISABLED_ANALYTICS);

  $effect(() => {
    void (async () => {
      const settings = await fetchAnalyticsSettings();
      installAnalytics(settings);
      analytics = settings;
    })();
  });

  $effect(() => {
    // **題名も言語に合わせる。** タブに出るのはこれ
    const title = definition
      ? text(definition.title, language, definition.fallbackLanguage)
      : '';
    if (title !== '') {
      document.title = title;
    }
  });

  /**
    * 言語を切り替える。**URL を書き換えるだけ。**
    *
    * Web Storage にも Cookie にもサーバにも残さない。
    * 共有された URL がそのまま言語の指定になる。
    */
  function changeLanguage(next: Language) {
    language = next;
    const url = new URL(location.href);
    url.searchParams.set('lang', next);
    history.replaceState(null, '', url);
  }

  let readability = $state<ReadabilityPreferences>(
    resolveReadabilityPreferences(readReadabilityPreferences(), systemReadabilityPreferences()),
  );
  let systemReadability = $state(systemReadabilityPreferences());

  function changeReadability(
    next: ReadabilityPreferences,
    changed: ReadabilityPreferenceName,
  ) {
    readability = next;
    saveReadabilityPreferences(next, changed);
  }

  let screen = $state<Screen>('loading');
  let rejection = $state<RejectionReason>();

  /**
   * 初回の読み込みで、サーバ側の都合により先へ進めなかった理由（Issue #965）。
   * `pending` は、送信済み・送信待ちの回答を読めなかったとき。**空の回答を出して上書きさせない。**
   */
  let unavailable = $state<{ kind: UnavailableKind; target: 'form' | 'pending' }>();
  let definition = $state<SurveyDefinition>();

  /**
   * アンケートが文言を持つ言語（Issue #592）。**2 つ以上のときだけ切り替えを出す。**
   * 1 言語しか無いのに言語の切り替えが並ぶと、押しても何も変わらないうえ画面がうるさい。
   */
  const languages = $derived(definition ? availableLanguages(definition) : []);
  let colorScheme = $state<ThemeColorScheme>();
  let publicId = $state('');
  let responseToken = $state('');

  /**
   * 回答画面用のルックアップ定義（Issue #871）。**公開用の形だけを受け取る。**
   * 無ければボタンは出ない（既定は無効のまま）。
   */
  let lookups = $state<LookupPublicDefinition[]>([]);
  /** 検索用トークンの入れ物。**メモリだけ。長期保存しない。** */
  let lookupSessions = $state<LookupSessionHolder>();
  const lookupQuestions = $derived(
    new Map<string, Question>(
      (definition?.pages ?? []).flatMap((page) =>
        page.questions.map((question) => [question.questionId, question] as const),
      ),
    ),
  );

  /**
   * 警告が出ている入力先（定義の ID → 設問 ID）。入力先の `aria-describedby` へ警告を関連付ける（Issue #884）。
   */
  let lookupWarned = $state<Record<string, string[]>>({});

  function setLookupWarnings(lookupId: string, questionIds: string[]) {
    const current = lookupWarned[lookupId] ?? [];
    if (current.length === questionIds.length && current.every((id, i) => id === questionIds[i])) {
      return;
    }
    lookupWarned = { ...lookupWarned, [lookupId]: questionIds };
  }

  /** その設問へ関連付ける、ルックアップの警告の要素 ID。 */
  function lookupWarningIdsFor(questionId: string): string[] {
    return Object.entries(lookupWarned).flatMap(([lookupId, ids]) =>
      ids.includes(questionId) ? [lookupWarningId(lookupId, questionId)] : [],
    );
  }

  function lookupsFor(questionId: string): LookupPublicDefinition[] {
    return lookups.filter((lookup) => lookup.anchorQuestionId === questionId);
  }

  /** 検索結果を、通常の入力と同じ回答の状態へコピーする。**検証の誤り表示は、書いた設問だけ外す。** */
  function applyLookup(changes: { questionId: string; value: string }[]) {
    for (const { questionId, value } of changes) {
      answers[questionId] = answerWithValue(value);
      if (errors[questionId] !== undefined) {
        const { [questionId]: _removed, ...rest } = errors;
        errors = rest;
      }
    }
  }

  $effect(() => {
    const queries = [
      window.matchMedia('(prefers-color-scheme: dark)'),
      window.matchMedia('(prefers-contrast: more)'),
      window.matchMedia('(prefers-reduced-motion: reduce)'),
    ];
    const update = () => (systemReadability = systemReadabilityPreferences());
    queries.forEach((query) => query.addEventListener('change', update));
    return () => queries.forEach((query) => query.removeEventListener('change', update));
  });

  $effect(() => {
    readability = resolveReadabilityPreferences(
      readReadabilityPreferences(),
      systemReadability,
      definition?.theme?.colorScheme ?? colorScheme,
    );
  });

  $effect(() => {
    const targetOrigin = heightReportTargetOrigin(isFramed(), document.referrer);
    if (publicId === '' || targetOrigin === null) {
      return;
    }

    let previousHeight: number | null = null;
    const reportHeight = () => {
      const height = Math.ceil(document.body.getBoundingClientRect().height);
      if (!shouldReportHeight(previousHeight, height)) {
        return;
      }

      window.parent.postMessage({ type: 'questionnaire:height', publicId, height }, targetOrigin);
      previousHeight = height;
    };

    const observer = new ResizeObserver(reportHeight);
    observer.observe(document.body);
    reportHeight();

    return () => observer.disconnect();
  });
  /** 送信チケット。**画面を開いたときにサーバから受け取る。** */
  let ticket = $state('');
  /** ハニーポット項目。**人が触らない場所に置いてあるので、空のままのはず。** */
  let trap = $state('');
  /**
   * proof-of-work の解答（Issue #55）。
   *
   * **画面を開いた時点から解き始める。** 書き終えるころには計算が済んでいるので、
   * 送信の時に待たせない。
   */
  let altcha = $state('');
  /**
   * このアンケートが proof-of-work を要るとしているか（Issue #66）。
   *
   * **要らないアンケートでは解かない。** 課題は要否に関わらず届く
   * （出し分けると公開 ID の実在が漏れる）ので、**解くかどうかはここで決める。**
   *
   * **これは待ち時間の話でしかない。** 受け付けるかどうかを決めるのはサーバ側で、
   * ここを false にしても送信が通るようにはならない。
   */
  let requiresProofOfWork = $state(true);

  /**
   * 外部の CAPTCHA（Issue #164）。
   *
   * **既定では使わない。** 運用側が選んだときだけ部品を描く。
   * ⚠️ **解答を持っているだけでは通らない。** サーバが検証先へ問い合わせて確かめる。
   */
  let captchaChallenge = $state<CaptchaChallenge | null>(null);
  let captchaToken = $state('');
  let captchaContainer = $state<HTMLElement | null>(null);
  let captchaWidget: CaptchaWidget | null = null;

  const usesCaptcha = $derived(requiresProofOfWork && usesExternalCaptcha(captchaChallenge));

  $effect(() => {
    // **描く場所が出てから描く。** 送信の直前に置いてあるので、最後の頁で現れる
    if (!usesCaptcha || captchaContainer === null || captchaWidget !== null) {
      return;
    }

    void (async () => {
      captchaWidget = await renderCaptcha(captchaChallenge!, captchaContainer!, (response) => {
        captchaToken = response;
      });
    })();
  });

  /**
   * 下書きを端末へ残してよいか（Issue #59）。
   *
   * ⚠️ **分からなければ残さない。** 端末は共有され得るので、
   * 判断が付かないときは残さない側へ倒す。
   */
  let allowsDraft = $state(false);
  /** テスト公開中か。**回答者へ必ず明示する。** */
  let isTest = $state(false);
  let recordsAssetHistory = $state(false);
  /** 端末に前回の下書きがあるか。**勝手には戻さない。** */
  let draftFound = $state(false);
  /** 下書きから戻したことの知らせ。 */
  let draftNotice = $state('');
  /** 今どの区切りを見ているか。**ページではなく「区切り」の番号**（1 問 1 ページ表示があるため） */
  let stepIndex = $state(0);
  let answers = $state<Record<string, AnswerState>>({});
  let errors = $state<Record<string, string>>({});
  let submitting = $state(false);
  let submitError = $state('');
  /** 前に送った回答を読めたか。**読めなければ編集を出せない。** */
  let canEdit = $state(false);
  /** 添付を受け付けなかった理由。**どのファイルが駄目かを出す。** */
  let attachmentMessages = $state<string[]>([]);
  /** メンテナンス中の案内（7 言語ぶん。現在の言語が先頭）。 */
  let maintenanceMessages = $state<MaintenanceNotice[]>([]);
  /** 引換券のリンクから完了画面だけを開いたか。 */
  let assetTicketVisit = $state(false);

  /**
   * 回答から辿る経路。**答えを変えると変わる。**
   *
   * **正はサーバ側**（`Core/Flow/SurveyFlow.cs`）。ここはそのコピーで、
   * 画面を進めるためだけのもの（`lib/flow.ts`）。
   */
  const path = $derived(tracePath(definition, answers));

  $effect(() => {
    const target = document.documentElement;

    if (resolvedColorMode(readability.colorMode, systemReadability) === 'default') {
      // **先に前回の上書きを消し、その後で作成者のテーマを戻す。**
      applyReadability(target, readability, systemReadability);
      applyTheme(target, definition?.theme);
    } else {
      // **見る人の選択を最後に当てる。** 作成者のテーマより必ず優先する。
      applyTheme(target, definition?.theme);
      applyReadability(target, readability, systemReadability);
    }
  });

  /** ヘッダ画像の URL。**本アプリの口だけを指す**（外部へ取りに行かない）。 */
  const headerImage = $derived(definition ? headerImageUrl(publicId, definition.theme) : null);
  const contentAssetUrl = (assetId: string) =>
    appUrl(`/api/forms/${encodeURIComponent(publicId)}/assets/${encodeURIComponent(assetId)}`);

  /** 画面に出す区切り。**1 問 1 ページ表示なら 1 設問で 1 区切り。** */
  const steps = $derived(toSteps(path, definition?.displayMode ?? 'Paged'));

  const currentStep = $derived(steps[Math.min(stepIndex, Math.max(steps.length - 1, 0))]);
  const currentPage = $derived(currentStep?.page);
  const nextLabel = $derived(
    text(currentPage?.buttons?.next?.label, language, definition?.fallbackLanguage).trim() || t('form.next'),
  );
  const isLastStep = $derived(stepIndex >= steps.length - 1);

  function buttonVisible(button: PageButtonCondition | null | undefined): boolean {
    return conditionSatisfied(button?.visibleWhen, answers, path.visible);
  }

  function buttonEnabled(button: PageButtonCondition | null | undefined): boolean {
    return conditionSatisfied(button?.enabledWhen, answers, path.visible);
  }

  const linkButtons = $derived(
    (currentPage?.buttons?.links ?? [])
      .filter((link) => isAllowedButtonUrl(link.url) && buttonVisible(link))
      .slice()
      .sort((left, right) => (left.sortOrder ?? 0) - (right.sortOrder ?? 0)),
  );

  /**
   * この回答ぶんの並べ替えの種（Issue #103）。
   *
   * **1 回の回答の中で変えない。** `$state` に置いて初期化を 1 度きりにしているのは、
   * 都度引き直すと再描画のたびに並びが変わり、**選ぼうとした選択肢が動く**ため。
   */
  let shuffleSeed = $state(createShuffleSeed());

  /** 並べ替えを掛けた設問。**指定が無ければ元のまま。** */
  const currentQuestions = $derived(
    currentStep ? applyShuffle(currentStep.page, currentStep.questions, shuffleSeed) : [],
  );

  /**
   * この区切りで繋がる第三者のホスト（Issue #107）。
   *
   * **今出している設問だけを見る。** 条件で隠れている埋め込みは通信しないので、
   * 出しても回答者を戸惑わせるだけ。
   */
  const embedHosts = $derived(
    [
      ...new Set(
        currentQuestions
          .map((question) => embedSource(question))
          .filter((embed) => embed !== undefined)
          .map((embed) => embedHost(embed)),
      ),
    ].filter((host) => host !== ''),
  );

  // **進みは経路の長さで測る。** 全ページ数で測ると、飛ばした先で 100% にならない
  const progress = $derived(
    steps.length === 0 ? 0 : Math.round(((Math.min(stepIndex, steps.length - 1) + 1) / steps.length) * 100),
  );
  let progressBar = $state<HTMLElement | null>(null);

  $effect(() => {
    progressBar?.style.setProperty('width', `${progress}%`);
  });

  /** URL の `/f/{publicId}` から公開 ID を取る。**サブパスは除いて見る**（Issue #465）。 */
  function readPublicId(): string {
    const match = /^\/f\/([^/]+)/.exec(appRoute(location.pathname) ?? '');
    return match?.[1] ?? '';
  }

  function emptyAnswer(): AnswerState {
    return { values: [], otherText: '' };
  }

  $effect(() => {
    void start();
  });

  $effect(() => {
    // **経路が縮んだら、行き過ぎた位置を戻す。**
    // 前の答えを変えると、今いた区切りが無くなることがある
    if (steps.length > 0 && stepIndex > steps.length - 1) {
      stepIndex = steps.length - 1;
    }
  });

  $effect(() => {
    // **通らなくなった設問の入力を消す。**
    // 残すと「見えないのに送られる」ことになり、サーバ側で落ちて食い違う
    // （`ResponseIntake` が隠れた回答を落とす）。
    // **消した結果で経路がさらに変わっても、消す対象は増えるだけなので落ち着く。**
    for (const [questionId, answer] of Object.entries(answers)) {
      if (path.visible.has(questionId)) {
        continue;
      }

      const hasInput =
        answer.values.length > 0 || answer.otherText !== '' || (answer.files?.length ?? 0) > 0;

      if (hasInput) {
        answers[questionId] = emptyAnswer();
      }
    }
  });

  async function start() {
    publicId = readPublicId();
    if (publicId === '') {
      screen = 'error';
      return;
    }

    // **配布リンクは受付終了後も使える。** 通常の公開判定より先に引き換える
    const ticketForm = await redeemAssetTicket(publicId);
    if (ticketForm) {
      definition = ticketForm.definition;
      colorScheme = ticketForm.colorScheme;
      recordsAssetHistory = ticketForm.recordsAssetHistory ?? false;
      assetTicketVisit = true;
      screen = 'completed';
      return;
    }

    const result = await loadForm(publicId);
    if (result.unavailable) {
      // **一時的な失敗を「見つからない」にしない**（Issue #965）。再読み込みを促す
      unavailable = { kind: result.unavailable, target: 'form' };
      screen = 'unavailable';
      return;
    }
    if (!result.form) {
      rejection = result.rejection ?? 'notFound';
      screen = 'rejected';
      return;
    }

    definition = result.form.definition;
    colorScheme = result.form.colorScheme;

    // **形が違うものは捨てる。** 起点・キー・入力先が定義に無いものも使わない
    const known = new Set(definition.pages.flatMap((page) => page.questions.map((q) => q.questionId)));
    lookups = parsePublicLookups(result.form.lookups).filter(
      (lookup) =>
        [lookup.anchorQuestionId, ...lookup.keyQuestionIds, ...lookup.targetQuestionIds].every((id) =>
          known.has(id),
        ),
    );
    lookupSessions = new LookupSessionHolder(publicId);

    // **サーバが null の項目を落として返す**ので、`?? true` で受ける。
    // **分からなければ解く側に倒す**（解かずに送って断られる方が重い）
    requiresProofOfWork = result.form.requiresProofOfWork ?? true;

    // **分からなければ残さない側へ倒す**（Issue #59）
    allowsDraft = result.form.allowsDraft ?? false;
    isTest = result.form.isTest ?? false;
    recordsAssetHistory = result.form.recordsAssetHistory ?? false;

    // **メールの再編集リンクから来たなら、先に引き換える**（Issue #202）。
    // ここで端末の回答トークンを差し替えてから、いつもの流れへ入る
    await redeemEditLink(publicId);

    // **回答トークンと送信チケットをサーバから受け取る。**
    // チケットが無いと送信できないので、ここで失敗したら回答させない
    const { ticket: issued, unavailable: ticketUnavailable } = await requestTicket(publicId);
    if (ticketUnavailable) {
      // **一時的な失敗は「URL が正しくない」にしない**（Issue #965）
      unavailable = { kind: ticketUnavailable, target: 'form' };
      screen = 'unavailable';
      return;
    }
    if (!issued) {
      screen = 'error';
      return;
    }

    responseToken = issued.responseToken;
    ticket = issued.ticket;

    // **どの課題を課されているかは、チケットの応答で分かる**（Issue #164）
    captchaChallenge = {
      provider: issued.captchaProvider ?? 'Altcha',
      siteKey: issued.captchaSiteKey ?? null,
      scriptUrl: issued.captchaScriptUrl ?? null,
    };

    // **待たない。** 解けたら入るだけで、入力は先に進められる。
    // **要らないアンケートでは解かない**（Issue #66）
    if (requiresProofOfWork && issued.altcha) {
      void solveAltcha(issued.altcha).then((solved) => {
        altcha = solved ?? '';
      });
    }

    for (const page of definition.pages) {
      for (const question of page.questions) {
        answers[question.questionId] = emptyAnswer();
      }
    }

    // **送信待ちを先に見る。** 未送信の回答は Pleasanter にまだ無い
    const pending = await loadPendingAnswers(publicId, responseToken);
    if (pending.unavailable) {
      // **「無い」ではなく「今は読めない」。** 空の回答で回答画面を開くと、
      // 未送信の回答を上書きして送ってしまう。回答画面へ進まず、再読み込みを促す（Issue #965）。
      // 端末の下書きは `answering` のときしか書かないので、ここでは触れない
      unavailable = { kind: pending.unavailable, target: 'pending' };
      screen = 'unavailable';
      return;
    }
    if (pending.answers) {
      canEdit = true;
      for (const answer of pending.answers) {
        answers[answer.questionId] = {
          values: answer.values ?? [],
          otherText: answer.otherText ?? '',
          // **グリッドの回答は rows にしか入っていない**（Issue #908）。落とすと再編集で空に戻る
          ...(answer.rows ? { rows: answer.rows } : {}),
        };
      }
    }

    // **下書きは勝手に戻さない**（Issue #59）。
    // 共有の端末では、前に使った人の回答をそのまま見せることになる。
    // **サーバから読めた回答（編集）の方が確かなので、そちらがあれば下書きは出さない**
    draftFound = allowsDraft && !canEdit && hasDraft(publicId);

    // **この端末から回答済みなら、いきなり空のフォームを出さない**
    // （`_documents/画面設計.md` 1 章「既に回答済み」）。
    // **消されたら分からない。** これは防止ではなく抑止
    screen = hasSubmitted(publicId) ? 'answered' : 'answering';
  }

  /**
   * 書いた内容を端末へ残す（Issue #59）。
   *
   * **許可されたアンケートで、回答中のときだけ。**
   * 完了画面や停止中の画面で書き足すことはない。
   *
   * **打つたびに書く。** 落ちる直前まで残っていてほしいので、間引かない。
   * 書く先は端末の Web Storage で、通信は起きない。
   */
  $effect(() => {
    // **中身を読んでから判定する。** 先に return すると、
    // 回答の変化を見張る対象から外れて 2 度と走らない
    const snapshot = $state.snapshot(answers) as Record<string, AnswerState>;

    if (!allowsDraft || screen !== 'answering') {return;}

    // ⚠️ **戻すかどうかを聞いている間は書かない。**
    // 読み込み直後の回答は空なので、書くと「全部消した」と見なして
    // **置いてある下書きを、戻す前に消してしまう**
    if (draftFound) {return;}

    saveDraft(publicId, snapshot);
  });

  /** 下書きから戻す。**回答者が押したときだけ。** */
  function restoreDraft() {
    const draft = readDraft(publicId);
    draftFound = false;

    if (draft === null) {
      // 期限切れなどで消えていた
      return;
    }

    for (const [questionId, answer] of Object.entries(draft)) {
      // **今の定義に無い設問は戻さない。** 公開し直しで設問が消えていることがある
      if (answers[questionId] === undefined) {continue;}

      answers[questionId] = { ...answer };
    }

    draftNotice = t('draft.restored');
    void focusPageTop();
  }

  /** 下書きを捨てる。**共有の端末で、前の人の回答を消せる口。** */
  function discardDraft() {
    clearDraft(publicId);
    draftFound = false;
    draftNotice = t('draft.discarded');
    void focusPageTop();
  }

  /**
   * 区切りを移るときに、その区切り分だけ見る。
   *
   * **出している設問だけを見る。** 条件で隠れている設問の必須を求めると、
   * 答えようのない設問で止まる。
   */
  function checkCurrentStep(): boolean {
    if (!currentStep) {return true;}
    errors = validatePage(
      currentStep.questions,
      answers,
      t,
      language,
      definition?.fallbackLanguage,
    );
    return Object.keys(errors).length === 0;
  }

  /** ページが変わったあと、描き直しを待ってから見出しへフォーカスを移す（Issue #900）。 */
  async function focusPageTop() {
    await tick();
    focusPageHeading(document);
  }

  /** 送信のあと、フォーカスが落ちていたら戻す（Issue #900）。 */
  async function focusSubmitResult() {
    await tick();
    focusSubmitResultIn(document);
  }

  /** 描き直しを待ってから、最初の誤りへフォーカスを移す。 */
  async function focusErrors() {
    await tick();
    focusFirstError();
  }

  function goNext() {
    if (!checkCurrentStep()) {
      void focusErrors();
      return;
    }
    stepIndex = Math.min(stepIndex + 1, Math.max(steps.length - 1, 0));
    errors = {};
    window.scrollTo({ top: 0 });
    void focusPageTop();
  }

  function goBack() {
    stepIndex = Math.max(stepIndex - 1, 0);
    errors = {};
    window.scrollTo({ top: 0 });
    void focusPageTop();
  }

  /** 選ばれた添付を、設問と組にして取り出す。 */
  function toAttachments(): Attachment[] {
    return Object.entries(answers).flatMap(([questionId, answer]) =>
      (answer.files ?? []).map((file) => ({ questionId, file })),
    );
  }

  /** 添付が受け付けられなかった理由。**符号を文言へ当てるだけ。** */
  const ATTACHMENT_MESSAGES: Record<string, MessageKey> = {
    extensionNotAllowed: 'attachment.extensionNotAllowed',
    contentDoesNotMatchExtension: 'attachment.contentDoesNotMatchExtension',
    tooLarge: 'attachment.tooLarge',
    totalTooLarge: 'attachment.totalTooLarge',
    tooMany: 'attachment.tooMany',
    invalidFileName: 'attachment.invalidFileName',
  };

  /** 添付が受け付けられなかった理由を、回答者に分かる言葉にする。 */
  function attachmentMessage(reason: string, fileName?: string): string {
    const name = fileName ?? t('attachment.defaultName');

    // **検出したことは伝えない**（サーバ側も理由を丸めて返す）
    return t(ATTACHMENT_MESSAGES[reason] ?? 'attachment.unknown', { name });
  }

  /** サーバが返した検証エラーの符号を文言へ当てる。 */
  function serverValidationMessage(code: string): string {
    return t(serverValidationKey(code));
  }

  /** 何も選んでいない行を落とす。**全部空なら行そのものを送らない。** */
  function compactRows(
    rows: Record<string, string[]> | undefined,
  ): Record<string, string[]> | undefined {
    if (rows === undefined) {return undefined;}

    const kept = Object.entries(rows).filter(([, values]) =>
      values.some((value) => value.trim() !== ''),
    );

    return kept.length === 0 ? undefined : Object.fromEntries(kept);
  }

  function toPayload(): PayloadAnswer[] {
    return Object.entries(answers)
      .filter(([questionId]) => {
        // **出していない設問は送らない。** サーバ側でも落とすが、
        // 送らない方が「見えないのに送られた」を作らずに済む
        if (!path.visible.has(questionId)) {
          return false;
        }

        const question = path.pages
          .flatMap((page) => page.questions)
          .find((candidate) => candidate.questionId === questionId);

        return question !== undefined && !isDisplayOnly(question);
      })
      .map(([questionId, answer]) => ({
        questionId,
        values: answer.values,
        otherText: answer.otherText === '' ? undefined : answer.otherText,
        // **空の行は送らない。** 何も選んでいない行まで送ると、
        // 正本 JSON に空の入れ物が並ぶ
        rows: compactRows(answer.rows),
      }));
  }

  /**
   * 次の送信のために、チケットと proof-of-work の解答（と外部の CAPTCHA）を取り直す。
   *
   * **送信が受け付けられなかったときは毎回呼ぶ**（Issue #959）。
   * 取り直せなければ、いまの値を残す。
   */
  async function renewCredentials() {
    const fresh = await renewSubmitCredentials(publicId, requiresProofOfWork);
    if (!fresh) {
      return;
    }

    responseToken = fresh.responseToken;
    ticket = fresh.ticket;
    altcha = fresh.altcha;

    // **外部の CAPTCHA も描き直す**（Issue #164）。同じ解答は 2 度通らない
    if (usesCaptcha) {
      captchaToken = '';
      captchaWidget?.reset();
    }
  }

  async function submit() {
    if (!checkCurrentStep()) {
      void focusErrors();
      return;
    }

    submitting = true;
    submitError = '';
    attachmentMessages = [];
    maintenanceMessages = [];

    try {
      const result = await submitAnswers(
        publicId,
        responseToken,
        toPayload(),
        { ticket, trap, altcha, captcha: captchaToken },
        toAttachments(),
      );
      if (result.accepted) {
        await activateAssetTicket(publicId, result.assetTicket);
        assetTicketVisit = false;
        canEdit = true;
        // **送れたら下書きは要らない**（Issue #59）。端末へ残し続けない
        clearDraft(publicId);
        draftFound = false;
        screen = 'completed';
        return;
      }

      // **受付そのものを断られた場合だけ画面を切り替える。**
      // それ以外は入力内容を残したまま、その場でやり直させる
      if (result.rejection === 'rejected' || result.rejection === 'tooManyRequests') {
        submitError =
          result.rejection === 'tooManyRequests'
            ? t('submit.tooManyRequests')
            : t('submit.rejected');
        await renewCredentials();
        return;
      }

      // **サーバ側の都合（メンテナンス・一時的な 5xx）も画面は切り替えない**（Issue #961）。
      // 「見つからない」へ切り替えると、入力中の回答が失われたように見える
      if (result.unavailable) {
        if (result.unavailable === 'maintenance') {
          // **7 言語の固定文言を並べる。** 画面とサーバの言語判定の食い違いに依存しない
          maintenanceMessages = maintenanceNotices(language);
        } else {
          submitError = t('submit.unavailable');
        }
        // **サーバが解答を使い切っていることがある**（Issue #959）。取り直す
        await renewCredentials();
        return;
      }

      if (result.rejection) {
        rejection = result.rejection;
        screen = 'rejected';
        return;
      }

      // **入力内容は消さない。** 失われたら再入力してもらう以外に手が無い
      submitError = t('submit.failed');
      if (result.attachmentErrors) {
        attachmentMessages = result.attachmentErrors.map((error) =>
          attachmentMessage(error.reason, error.fileName ?? undefined),
        );
      }
      if (result.errors) {
        const mapped: Record<string, string> = {};
        for (const [questionId, codes] of Object.entries(result.errors)) {
          if (codes.includes('SubmitButtonConditionNotMet')) {
            submitError = serverValidationMessage('SubmitButtonConditionNotMet');
            continue;
          }
          // **設問に結び付かない理由（`''`）は送信ボタンの近くへ出す。**
          // 鍵が `''` のままでは、どの設問にも表示されず、回答者へ届かない
          if (questionId === '') {
            submitError = codes.map(serverValidationMessage).join(' / ');
            continue;
          }
          mapped[questionId] = codes.map(serverValidationMessage).join(' / ');
        }
        errors = mapped;
        void focusErrors();
      }

      // **422・503 のあとも取り直す**（Issue #959）。サーバは解答を受付の前に使い切るので、
      // 直して押し直したときに同じ解答では 403 になる
      await renewCredentials();
    } catch {
      submitError = t('submit.failed');

      // **通信が切れた場合も取り直す。** 要求がサーバへ届いていれば、解答は使い切られている。
      // 取り直せなければ（まだ切れている）、いまの値を残す
      await renewCredentials();
    } finally {
      submitting = false;
      void focusSubmitResult();
    }
  }

  /** 別の回答として新しく登録する。**この端末の記録は捨てる。** */
  function answerAgain() {
    forgetSubmission(publicId);
    location.reload();
  }

  const REJECTION_MESSAGES: Record<RejectionReason, MessageKey> = {
    notStarted: 'rejected.notStarted',
    closed: 'rejected.closed',
    suspended: 'rejected.suspended',
    embeddingNotAllowed: 'rejected.embeddingNotAllowed',
    notFound: 'rejected.notFound',
    rejected: 'rejected.rejected',
    tooManyRequests: 'rejected.tooManyRequests',
  };
</script>

{#snippet nextAction(next: PageButtonCondition | null | undefined, label: string)}
  <span class="action-item">
    <button
      type="button"
      onclick={goNext}
      disabled={!buttonEnabled(next)}
    >{label}</button>
    {#if !buttonEnabled(next)}
      <span class="disabled-reason">{t('form.buttonDisabled')}</span>
    {/if}
  </span>
{/snippet}

<main>
  <div class="display-settings">
    <ReadabilityControls
      id="answer-readability"
      compact
      preferences={readability}
      onchange={changeReadability}
      labels={{
        group: t('readability.group'),
        fontSize: t('readability.fontSize'),
        fontSizes: {
          standard: t('readability.fontSize.standard'),
          large: t('readability.fontSize.large'),
          extraLarge: t('readability.fontSize.extraLarge'),
        },
        colorMode: t('readability.colorMode'),
        colorModes: {
          system: t('readability.colorMode.system'),
          default: t('readability.colorMode.light'),
          highContrast: t('readability.colorMode.highContrast'),
          dark: t('readability.colorMode.dark'),
        },
      }}
    />
  </div>

  {#if isTest}
    <p class="status test-banner" role="status">{t('test.banner')}</p>
  {/if}

  {#if screen === 'loading'}
    <p class="status">{t('status.loading')}</p>
  {:else if screen === 'rejected'}
    <!-- **理由を明示する。「エラー」で済ませない** -->
    <h1>
      {rejection === 'notFound'
        ? t('rejected.notFound.title')
        : rejection === 'embeddingNotAllowed'
          ? t('rejected.embeddingNotAllowed.title')
          : t('rejected.closed.title')}
    </h1>
    <p class="status">{t(REJECTION_MESSAGES[rejection ?? 'notFound'])}</p>
    {#if rejection === 'embeddingNotAllowed'}
      <a href={location.href} target="_blank" rel="noreferrer">
        {t('rejected.embeddingNotAllowed.open')}
      </a>
    {/if}
  {:else if screen === 'unavailable' && unavailable}
    <!-- **一時的な失敗。** 「見つからない」「URL が正しくない」とは区別し、再読み込みを促す（Issue #965） -->
    <h1>{t('unavailable.title')}</h1>
    {#if unavailable.kind === 'maintenance'}
      <!-- **7 言語の固定文言を並べる。** 送信時のメンテナンス（Issue #961）と同じ方式 -->
      <ul class="status maintenance-notices" role="alert">
        {#each maintenanceNotices(language, 'unavailable.maintenance') as notice (notice.language)}
          <li lang={notice.language}><strong>{notice.name}</strong> {notice.text}</li>
        {/each}
      </ul>
    {:else}
      <p class="status" role="alert">
        {t(unavailable.target === 'pending' ? 'unavailable.pending' : 'unavailable.temporary')}
      </p>
    {/if}
    <button type="button" onclick={() => location.reload()}>{t('unavailable.reload')}</button>
  {:else if screen === 'error'}
    <h1>{t('error.badUrl.title')}</h1>
    <p class="status">{t('error.badUrl')}</p>
  {:else if screen === 'answered' && definition}
    <!-- **同じ端末からの再訪**（`_documents/画面設計.md` 1 章）。
         編集するか、新しく回答するかを選ばせる -->
    <h1>{t('answered.title')}</h1>
    {#if definition.allowEditingAfterSubmit && canEdit}
      <p class="status">{t('answered.canEdit')}</p>
      <button type="button" onclick={() => (screen = 'answering')}>{t('completed.edit')}</button>
    {:else if definition.allowEditingAfterSubmit}
      <!-- **前の回答が読めない。** 送信済みで Pleasanter へ渡った後や、
           トークンだけ消えた後はこちらになる -->
      <p class="status">{t('answered.cannotRead')}</p>
    {:else}
      <p class="status">{t('answered.editingNotAllowed')}</p>
    {/if}
    <button type="button" class="secondary" onclick={answerAgain}>
      {t('answered.answerAgain')}
    </button>
    <p class="note">{t('answered.answerAgainNote')}</p>
  {:else if screen === 'completed' && definition}
    <h1>{t('completed.title')}</h1>
    {#if recordsAssetHistory}
      <p class="status" role="note">{t('assetHistory.notice')}</p>
    {/if}
    {@const confirmation = noteBlocks(
      definition.confirmationBlocks,
      language,
      definition.fallbackLanguage,
    )}
    {#if confirmation.length > 0}
      <div class="status"><NoteContent blocks={confirmation} assetUrl={contentAssetUrl} /></div>
    {:else}
      <p class="status">
        {text(definition.confirmationMessage, language, definition.fallbackLanguage) ||
          t('completed.thanks')}
      </p>
    {/if}
    {#if definition.allowEditingAfterSubmit && !assetTicketVisit}
      <button type="button" onclick={() => (screen = 'answering')}>{t('completed.edit')}</button>
    {/if}
    {#if !assetTicketVisit}
      <button type="button" class="secondary" onclick={answerAgain}>
        {t('completed.answerAgain')}
      </button>
    {/if}
  {:else if definition && currentPage}
    <header>
      <!-- **飾り。** 意味は題名が伝えるので `alt` は空にする
           （読み上げに「ヘッダ画像」と挟まる方が邪魔になる） -->
      {#if headerImage}
        <img class="header-image" src={headerImage} alt="" />
      {/if}
      {#if currentPage.buttons?.showNextAtTop && !isLastStep && buttonVisible(currentPage.buttons.next)}
        <div class="top-next">
          {@render nextAction(currentPage.buttons.next, nextLabel)}
        </div>
      {/if}
      <h1>{text(definition.title, language, definition.fallbackLanguage)}</h1>
      {#if definition.description}
        {@const description = noteBlocks(
          definition.descriptionBlocks, language, definition.fallbackLanguage,
        )}
        {#if description.length > 0}
          <div class="lead"><NoteContent blocks={description} /></div>
        {:else}
          <p class="lead">{text(definition.description, language, definition.fallbackLanguage)}</p>
        {/if}
      {/if}

      {#if definition.showProgress && steps.length > 1}
        <div
          class="progress"
          role="progressbar"
          aria-valuenow={progress}
          aria-valuemin="0"
          aria-valuemax="100"
          aria-label={t('form.progressLabel')}
        >
          <div class="bar" bind:this={progressBar}></div>
        </div>
        <p class="progress-text">
          {t('form.pageCount', { current: Math.min(stepIndex, steps.length - 1) + 1, total: steps.length })}
        </p>
      {/if}
    </header>

    <!--
      **勝手に戻さない**（Issue #59）。共有の端末では、
      前に使った人の回答をそのまま見せることになる
    -->
    {#if draftFound}
      <div class="draft" role="status">
        <p>{t('draft.found')}</p>
        <p class="draft-note">{t('draft.foundNote')}</p>
        <div class="draft-actions">
          <button type="button" onclick={restoreDraft}>{t('draft.restore')}</button>
          <button type="button" class="secondary" onclick={discardDraft}>
            {t('draft.discard')}
          </button>
        </div>
      </div>
    {:else if draftNotice !== ''}
      <p class="draft-notice" role="status">{draftNotice}</p>
    {/if}

    {#if currentPage.title}
      <h2>{text(currentPage.title, language, definition.fallbackLanguage)}</h2>
    {/if}
    {#if currentPage.description}
      <p class="lead">{text(currentPage.description, language, definition.fallbackLanguage)}</p>
    {/if}

    <!--
      **第三者へ通信が出ることを黙って行わない**（Issue #107）。
      完全匿名を掲げている以上、**IP や User-Agent が別の相手へ渡る**なら
      回答者に分かる形で伝える。**繋がる先も出す**
    -->
    {#if embedHosts.length > 0}
      <p class="embed-notice" role="note">
        {t('embed.notice', { hosts: embedHosts.join(', ') })}
      </p>
    {/if}

    <form onsubmit={(event) => event.preventDefault()}>
      <!-- **出している設問だけを描く。** 条件で隠れているものは経路に含まれない -->
      {#each currentQuestions as question (question.questionId)}
        <QuestionField
          {question}
          {language}
          fallbackLanguage={definition.fallbackLanguage}
          assetUrl={contentAssetUrl}
          bind:answer={answers[question.questionId]}
          error={errors[question.questionId]}
          describedBy={lookupWarningIdsFor(question.questionId)}
        >
          {#snippet extra()}
            {#each lookupsFor(question.questionId) as lookup (lookup.lookupId)}
              {#if lookupSessions && definition}
                <LookupControl
                  {lookup}
                  version={definition.version}
                  {publicId}
                  {language}
                  fallbackLanguage={definition.fallbackLanguage}
                  questions={lookupQuestions}
                  {answers}
                  visible={path.visible}
                  sessions={lookupSessions}
                  onapply={applyLookup}
                  onwarnings={setLookupWarnings}
                />
              {/if}
            {/each}
          {/snippet}
        </QuestionField>
      {/each}

      <!-- **ハニーポット。** 画面にも読み上げにも出さず、キーボードでも辿れない場所に置く。
           人には触れないので、埋まっていたら bot（`Services/SubmissionGuard.cs`）。
           **自動入力に拾われない名前にすること。** 拾われると正規の回答者を弾く -->
      <div class="trap" aria-hidden="true">
        <label for="q-extra">{t('form.trapLabel')}</label>
        <input
          id="q-extra"
          name="q-extra"
          type="text"
          tabindex="-1"
          autocomplete="off"
          bind:value={trap}
        />
      </div>

      {#if usesCaptcha}
        <!-- **送信の直前に置く**（Issue #164）。ここまで書いてから確認させる -->
        <div class="captcha">
          <div bind:this={captchaContainer}></div>
          <p class="captcha-notice">
            {t('captcha.notice', { provider: captchaChallenge?.provider ?? '' })}
          </p>
        </div>
      {/if}

      {#if maintenanceMessages.length > 0}
        <ul class="error maintenance-notices" role="alert">
          {#each maintenanceMessages as notice (notice.language)}
            <li lang={notice.language}><strong>{notice.name}</strong> {notice.text}</li>
          {/each}
        </ul>
      {:else if attachmentMessages.length > 0}
        <ul class="error" role="alert">
          {#each attachmentMessages as message (message)}
            <li>{message}</li>
          {/each}
        </ul>
      {:else if submitError}
        <p class="error" role="alert">{submitError}</p>
      {/if}

      <nav class="actions">
        {#if stepIndex > 0 && buttonVisible(currentPage.buttons?.previous)}
          <span class="action-item">
            <button
              type="button"
              class="secondary"
              onclick={goBack}
              disabled={!buttonEnabled(currentPage.buttons?.previous)}
            >{text(currentPage.buttons?.previous?.label, language, definition.fallbackLanguage).trim() || t('form.back')}</button>
            {#if !buttonEnabled(currentPage.buttons?.previous)}
              <span class="disabled-reason">{t('form.buttonDisabled')}</span>
            {/if}
          </span>
        {/if}
        {#each linkButtons as link (link.buttonId)}
          <span class="action-item">
            {#if buttonEnabled(link)}
              <a
                class="button-link secondary"
                href={link.url}
                target={link.openInNewTab ? '_blank' : undefined}
                rel="noopener noreferrer"
              >
                {text(link.label, language, definition.fallbackLanguage)}
              </a>
            {:else}
              <span class="button-link secondary disabled" role="link" aria-disabled="true">
                {text(link.label, language, definition.fallbackLanguage)}
              </span>
              <span class="disabled-reason">{t('form.buttonDisabled')}</span>
            {/if}
          </span>
        {/each}
        {#if isLastStep && buttonVisible(currentPage.buttons?.submit)}
          <span class="action-item">
            <button
              type="button"
              onclick={submit}
              disabled={submitting || !buttonEnabled(currentPage.buttons?.submit)}
            >
              {submitting ? t('form.submitting') : t('form.submit')}
            </button>
            {#if !submitting && !buttonEnabled(currentPage.buttons?.submit)}
              <span class="disabled-reason">{t('form.buttonDisabled')}</span>
            {/if}
          </span>
        {:else if !isLastStep && buttonVisible(currentPage.buttons?.next)}
          {@render nextAction(currentPage.buttons?.next, nextLabel)}
        {/if}
      </nav>
    </form>
  {/if}

  <!-- **言語の切り替えは画面の下に、言語自身の名前のリンクで並べる**（Issue #592）。
       URL を書き換えるだけで、どこにも保存しない。回答者を追う材料にならない
       （`_documents/多言語対応方針.md` 3 章）。**文言を持つ言語が 2 つ以上のときだけ出す** -->
  {#if languages.length > 1}
    <nav class="languages" aria-label={t('form.languageLabel')}>
      {#each languages as option (option)}
        <a
          href={`?lang=${option}`}
          lang={option}
          hreflang={option}
          aria-current={option === language ? 'true' : undefined}
          onclick={(event) => {
            event.preventDefault();
            changeLanguage(option);
          }}
        >
          {LANGUAGE_NAMES[option]}
        </a>
      {/each}
    </nav>
  {/if}

  {#if analytics.showNotice}
    <!-- **外部へ送っていることを伏せない**（Issue #162） -->
    <p class="analytics-notice">
      {t('analytics.notice', { provider: analytics.provider })}
    </p>
  {/if}
</main>

<style lang="scss">
  /* **テーマで差し替わる名前（--accent など）の既定値は styles/base.css に移した**（Issue #776）。
     値は DesignReference のトークン（styles/tokens.css）から引く。
     何も指定されなければその値＝既定の見た目。アンケートの作成者のテーマは lib/theme.ts が上書きする */

  :global(body) {
    margin: 0;
    background: var(--bg);
    font-family: var(--font);
    color: var(--text);
    line-height: 1.7;
  }

  main {
    max-width: 46rem;
    margin: 0 auto;
    padding: var(--space-8) var(--space-4) 4rem;
  }

  h1 {
    font-size: 1.5rem;
    margin: 0 0 var(--space-2);
  }

  h2 {
    font-size: 1.15rem;
    margin: var(--space-6) 0 var(--space-2);
  }

  .lead {
    color: var(--muted);
    margin: 0 0 var(--space-4);
  }

  /* ---- 埋め込みの知らせ（Issue #107）--------------------------------------- */

  .embed-notice {
    margin: 0 0 var(--space-4);
    padding: var(--space-2) var(--space-3);
    border-left: 3px solid var(--muted);
    color: var(--muted);
    font-size: 0.9rem;
  }

  /* ---- 下書き（Issue #59）------------------------------------------------- */

  .draft {
    border: 1px solid var(--border);
    /* **色だけに頼らない。** 左端の太い線でも「いつもと違う」が分かる */
    border-left: 4px solid var(--accent);
    border-radius: var(--radius-md);
    padding: var(--space-3) var(--space-4);
    margin: 0 0 var(--space-4);
  }

  .draft p {
    margin: 0 0 var(--space-1);
  }

  .draft-note {
    color: var(--muted);
    font-size: 0.85rem;
  }

  .draft-actions {
    display: flex;
    flex-wrap: wrap;
    gap: var(--space-2);
    margin-top: var(--space-2);
  }

  .draft-notice {
    color: var(--muted);
    font-size: 0.9rem;
    margin: 0 0 var(--space-4);
  }

  .status {
    color: var(--muted);
  }

  .progress {
    height: 6px;
    background: var(--border);
    border-radius: var(--radius-sm);
    overflow: hidden;
    margin: var(--space-4) 0 var(--space-1);
  }

  .bar {
    height: 100%;
    background: var(--accent);
    transition: width var(--motion-duration) ease;
  }

  /* 強制カラー（Windows のコントラストテーマ）では背景色が OS の色に置き換わり、進捗バーが消える（Issue #902）。
     枠と、システムカラーの塗りで示す */
  @media (forced-colors: active) {
    .progress {
      border: 1px solid CanvasText;
    }

    .bar {
      forced-color-adjust: none;
      background: Highlight;
    }
  }

  .progress-text {
    color: var(--muted);
    font-size: 0.85rem;
    margin: 0 0 var(--space-6);
  }

  .actions {
    display: flex;
    gap: var(--space-3);
    justify-content: flex-end;
    margin-top: var(--space-6);
  }

  .top-next {
    display: flex;
    justify-content: flex-end;
    margin-bottom: var(--space-4);
  }

  .action-item {
    display: inline-flex;
    flex-direction: column;
    align-items: stretch;
  }

  .disabled-reason {
    color: var(--muted);
    font-size: 0.75rem;
    margin-top: 0.2rem;
    text-align: center;
  }

  .button-link {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    box-sizing: border-box;
    min-height: var(--control-h);
    font: inherit;
    font-weight: 700;
    padding: 0 var(--space-4);
    border-radius: var(--radius-md);
    border: 1px solid var(--accent);
    text-decoration: none;
    text-align: center;
  }

  .button-link.secondary {
    background: var(--surface);
    color: var(--accent);
  }

  /* **無効は、色を落として枠だけにする**（透過にしない。DesignReference の部品の決まり） */
  .button-link.disabled {
    background: var(--bg);
    color: var(--muted);
    border-color: var(--border);
    cursor: not-allowed;
  }

  /* **横幅に収める。** 縦横比は保つ（縦長の画像で画面が埋まらないよう上限を置く） */
  .header-image {
    display: block;
    width: 100%;
    max-height: 14rem;
    object-fit: cover;
    border-radius: var(--radius-md);
    margin-bottom: var(--space-4);
  }

  .display-settings {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: flex-end;
    gap: var(--space-3) var(--space-4);
    margin-bottom: var(--space-4);
    font-size: 0.85rem;
    color: var(--muted);
  }

  /* **画面の下に横並び。** 今の言語は印を付け、リンクにしない見た目で示す */
  .languages {
    display: flex;
    flex-wrap: wrap;
    justify-content: center;
    gap: var(--space-2) var(--space-4);
    margin-top: var(--space-8);
    padding-top: var(--space-4);
    border-top: 1px solid var(--border);
    font-size: 0.85rem;

    a {
      color: var(--accent);
    }

    a[aria-current='true'] {
      color: var(--text);
      font-weight: 600;
      text-decoration: none;
    }
  }

  button {
    box-sizing: border-box;
    min-height: var(--control-h);
    font: inherit;
    font-weight: 700;
    padding: 0 var(--space-4);
    border-radius: var(--radius-md);
    border: 1px solid var(--accent);
    background: var(--accent);
    color: var(--accent-text);
    cursor: pointer;

    /* **無効は、色を落として枠だけにする**（透過にしない） */
    &:disabled {
      background: var(--bg);
      color: var(--muted);
      border-color: var(--border);
      cursor: not-allowed;
    }

    &.secondary {
      background: var(--surface);
      color: var(--accent);
    }

    &.secondary:disabled {
      background: var(--bg);
      color: var(--muted);
    }
  }

  .error {
    color: var(--error);
  }

  .maintenance-notices {
    margin: 0;
    padding: 0;
    list-style: none;
  }

  .maintenance-notices li + li {
    margin-top: 0.4rem;
  }

  .note {
    color: var(--muted);
    font-size: 0.85rem;
    margin-top: var(--space-3);
  }

  /* **CAPTCHA は送信の直前に置く**（Issue #164） */
  .captcha {
    margin: var(--space-6) 0 0;
  }

  .captcha-notice {
    margin: var(--space-2) 0 0;
    color: var(--muted);
    font-size: 0.8rem;
  }

  /* **告知は小さく、でも読める大きさで**（Issue #162） */
  .analytics-notice {
    margin: var(--space-8) 0 0;
    color: var(--muted);
    font-size: 0.8rem;
  }

  /* **ハニーポットを画面から外す。** `display: none` にしないのは、
     それだけを見て無視する bot が居るため */
  .trap {
    position: absolute;
    left: -9999px;
    width: 1px;
    height: 1px;
    overflow: hidden;
  }
</style>
