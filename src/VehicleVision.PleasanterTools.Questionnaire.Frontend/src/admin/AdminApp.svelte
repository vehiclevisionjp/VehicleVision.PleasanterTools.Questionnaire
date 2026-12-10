<script lang="ts">
  import { appUrl } from '../lib/basePath';
  import AdminUserList from './components/AdminUserList.svelte';
  import ConfirmationDialog from './components/ConfirmationDialog.svelte';
  import AppSettingsPanel from './components/AppSettingsPanel.svelte';
  import AuditLogList from './components/AuditLogList.svelte';
  import EnrollPanel from './components/EnrollPanel.svelte';
  import HelpPanel from './components/HelpPanel.svelte';
  import InvitationAcceptPanel from './components/InvitationAcceptPanel.svelte';
  import MyAccountPanel from './components/MyAccountPanel.svelte';
  import MaintenanceModePanel from './components/MaintenanceModePanel.svelte';
  import NotificationList from './components/NotificationList.svelte';
  import OutboxStatusPanel from './components/OutboxStatusPanel.svelte';
  import SignInPanel from './components/SignInPanel.svelte';
  import SamlSettingsPanel from './components/SamlSettingsPanel.svelte';
  import PleasanterSsoSettingsPanel from './components/PleasanterSsoSettingsPanel.svelte';
  import SurveyEditor from './components/SurveyEditor.svelte';
  import SurveyList from './components/SurveyList.svelte';
  import ReadabilityControls from '../components/ReadabilityControls.svelte';
  import {
    getApplicationVersion,
    getMaintenanceMode,
    getSession,
    listNotifications,
    logout,
    saveLanguage,
    type ApplicationVersion,
    type MaintenanceModeStatus,
  } from './lib/api';
  import type { AdminPermission, AdminSession } from './lib/types';
  import { LANGUAGE_NAMES, SUPPORTED_LANGUAGES, type Language } from '../lib/i18n/language';
  import { formatDateTime, language, resolveLanguage, t } from './lib/i18n/state.svelte';
  import {
    buildBreadcrumbs,
    truncateBreadcrumbTitle,
    type AdminPage,
  } from './lib/breadcrumbs';
  import {
    applyReadability,
    readReadabilityPreferences,
    resolveReadabilityPreferences,
    saveReadabilityPreferences,
    systemReadabilityPreferences,
    type ReadabilityPreferenceName,
    type ReadabilityPreferences,
  } from '../lib/readability';
  import { confirmAction } from './lib/confirmation.svelte';
  import { adminRoute, adminUrl } from './lib/adminPath';
  import { isSafeBrowserUrl, writeSuppressed } from './lib/pleasanterSso';

  let session = $state<AdminSession>();
  let applicationVersion = $state<ApplicationVersion>();
  let maintenance = $state<MaintenanceModeStatus>();
  let loading = $state(true);
  let failed = $state(false);
  let surveyBreadcrumbTitle = $state<string | null>(null);
  let navigationGuard = $state<(() => Promise<boolean>) | null>(null);
  let readability = $state<ReadabilityPreferences>(
    resolveReadabilityPreferences(readReadabilityPreferences(), systemReadabilityPreferences()),
  );
  let systemReadability = $state(systemReadabilityPreferences());

  $effect(() => {
    applyReadability(document.documentElement, readability, systemReadability);
  });

  function changeReadability(
    next: ReadabilityPreferences,
    changed: ReadabilityPreferenceName,
  ) {
    readability = next;
    saveReadabilityPreferences(next, changed);
  }

  /** 開いているアンケート。**URL に出す**（再読み込みで戻れるように） */
  let openSurveyId = $state(readSurveyId());

  /** 操作の記録を開いているか。**これも URL に出す。** */
  let openAuditLog = $state(readAuditLog());

  /** 送信状況を開いているか。**これも URL に出す。** */
  let openOutbox = $state(readOutbox());

  /** お知らせを開いているか。**これも URL に出す。**（Issue #80） */
  let openNotifications = $state(readNotifications());

  /** 管理者の管理を開いているか。**これも URL に出す。**（Issue #156） */
  let openUsers = $state(readUsers());

  /** 自分のアカウントを開いているか。**これも URL に出す。**（Issue #156） */
  let openAccount = $state(readAccount());

  /** SAML 設定を開いているか。**特権管理者だけに見せる。** */
  let openSamlSettings = $state(readSamlSettings());

  /** Pleasanter のログイン設定を開いているか（Issue #464）。**特権管理者だけに見せる。** */
  let openPleasanterSsoSettings = $state(readPleasanterSsoSettings());

  /** アプリケーション設定を開いているか。**特権管理者だけに見せる。** */
  let openAppSettings = $state(readAppSettings());

  /** 使い方を開いているか。**これも URL に出す。** */
  let openHelp = $state(readHelp());

  /**
   * 未読の件数。**ヘッダのバッジに出す。**
   *
   * **管理画面を開いた時点で数える。** ログを見張っていなくても、
   * 何かあったことに気付けるようにするための仕組みなので、
   * お知らせの画面を開くまで分からないのでは意味が無い。
   */
  let unreadCount = $state(0);

  $effect(() => {
    void refresh();
  });

  $effect(() => {
    // **タブの題名も言語に合わせる**
    document.title = t('app.title');
  });

  $effect(() => {
    // 戻る・進むに追従する
    const onPop = () => {
      openSurveyId = readSurveyId();
      openAuditLog = readAuditLog();
      openOutbox = readOutbox();
      openNotifications = readNotifications();
      openUsers = readUsers();
      openAccount = readAccount();
      openSamlSettings = readSamlSettings();
      openPleasanterSsoSettings = readPleasanterSsoSettings();
      openAppSettings = readAppSettings();
      openHelp = readHelp();
    };
    window.addEventListener('popstate', onPop);
    return () => window.removeEventListener('popstate', onPop);
  });

  function readSurveyId(): string | null {
    const match = /^\/surveys\/([0-9a-f-]{36})/i.exec(adminRoute(location.pathname) ?? '');
    return match?.[1] ?? null;
  }

  function readAuditLog(): boolean {
    return adminRoute(location.pathname) === '/audit-logs';
  }

  function readOutbox(): boolean {
    return adminRoute(location.pathname) === '/outbox';
  }

  function readNotifications(): boolean {
    return adminRoute(location.pathname) === '/notifications';
  }

  function readUsers(): boolean {
    return adminRoute(location.pathname) === '/users';
  }

  function readAccount(): boolean {
    return adminRoute(location.pathname) === '/me';
  }

  function readSamlSettings(): boolean {
    return adminRoute(location.pathname) === '/saml-settings';
  }

  function readPleasanterSsoSettings(): boolean {
    return adminRoute(location.pathname) === '/pleasanter-sso-settings';
  }

  function readAppSettings(): boolean {
    return adminRoute(location.pathname) === '/settings';
  }

  function readHelp(): boolean {
    return adminRoute(location.pathname) === '/help';
  }

  /** 画面を 1 つだけ開く。**出し分けの取りこぼしを防ぐ。** */
  function only(path: string, flags: Partial<Record<string, boolean>> = {}) {
    openSurveyId = null;
    openAuditLog = false;
    openOutbox = false;
    openNotifications = false;
    openUsers = flags.users ?? false;
    openAccount = flags.account ?? false;
    openSamlSettings = flags.samlSettings ?? false;
    openPleasanterSsoSettings = flags.pleasanterSsoSettings ?? false;
    openAppSettings = flags.appSettings ?? false;
    openHelp = flags.help ?? false;
    history.pushState(null, '', path);
  }

  async function navigate(
    path: string,
    flags: Partial<Record<string, boolean>> = {},
  ): Promise<boolean> {
    if (
      navigationGuard &&
      (await navigationGuard()) &&
      !(await confirmAction({
        title: t('confirmation.unsavedTitle'),
        message: t('editor.confirmDiscardChanges'),
        confirmLabel: t('confirmation.continue'),
      }))
    ) {
      return false;
    }

    only(path, flags);
    return true;
  }

  async function openUserList() {
    if (await navigate(adminUrl('/users'), { users: true })) {
      openUsers = true;
    }
  }

  async function openMyAccount() {
    if (await navigate(adminUrl('/me'), { account: true })) {
      openAccount = true;
    }
  }

  async function openSamlSettingsPanel() {
    if (await navigate(adminUrl('/saml-settings'), { samlSettings: true })) {
      openSamlSettings = true;
    }
  }

  async function openPleasanterSsoSettingsPanel() {
    if (await navigate(adminUrl('/pleasanter-sso-settings'), { pleasanterSsoSettings: true })) {
      openPleasanterSsoSettings = true;
    }
  }

  async function openAppSettingsPanel() {
    if (await navigate(adminUrl('/settings'), { appSettings: true })) {
      openAppSettings = true;
    }
  }

  async function openHelpPanel() {
    if (await navigate(adminUrl('/help'), { help: true })) {
      openHelp = true;
    }
  }

  async function open(surveyId: string) {
    if (await navigate(adminUrl(`/surveys/${surveyId}`))) {
      openSurveyId = surveyId;
    }
  }

  async function openAudit() {
    if (await navigate(adminUrl('/audit-logs'))) {
      openAuditLog = true;
    }
  }

  async function openDelivery() {
    if (await navigate(adminUrl('/outbox'))) {
      openOutbox = true;
    }
  }

  async function openNotificationList() {
    if (await navigate(adminUrl('/notifications'))) {
      openNotifications = true;
    }
  }

  async function back() {
    await navigate(adminUrl());
  }

  const breadcrumbPage = $derived.by<AdminPage>(() => {
    if (openSurveyId) {return 'survey-editor';}
    if (openAuditLog && canSeeAuditLog) {return 'audit-logs';}
    if (openOutbox && canSeeOutbox) {return 'outbox';}
    if (openNotifications && canSeeNotifications) {return 'notifications';}
    if (openUsers && canSeeUsers) {return 'users';}
    if (openAccount) {return 'account';}
    if (openAppSettings && canManageSettings) {return 'app-settings';}
    if (openSamlSettings && canManageSaml) {return 'saml-settings';}
    if (openPleasanterSsoSettings && canManagePleasanterSso) {return 'pleasanter-sso-settings';}
    if (openHelp) {return 'help';}
    return 'surveys';
  });

  function breadcrumbLabel(page: AdminPage): string {
    if (page === 'surveys') {return t('list.title');}
    if (page === 'survey-editor') {
      return t('breadcrumb.surveyEditor', {
        title: truncateBreadcrumbTitle(surveyBreadcrumbTitle ?? ''),
      });
    }
    if (page === 'audit-logs') {return t('breadcrumb.auditLogs');}
    if (page === 'outbox') {return t('breadcrumb.outbox');}
    if (page === 'notifications') {return t('breadcrumb.notifications');}
    if (page === 'users') {return t('breadcrumb.users');}
    if (page === 'app-settings') {return t('breadcrumb.appSettings');}
    if (page === 'saml-settings') {return t('breadcrumb.samlSettings');}
    if (page === 'pleasanter-sso-settings') {return t('breadcrumb.pleasanterSsoSettings');}
    if (page === 'help') {return t('breadcrumb.help');}
    return t('breadcrumb.account');
  }

  async function refresh() {
    const result = await getSession();
    loading = false;

    if (!result.ok) {
      failed = true;
      return;
    }

    failed = false;
    session = result.value;
    applicationVersion = undefined;

    // **利用者ごとの設定 → ブラウザの言語設定 → `ja`**
    // （`_documents/多言語対応方針.md` 2 章）
    resolveLanguage(session.language ?? null);

    // **認証済みになってから読む。** 認証前の画面へ版を出さず、失敗してもログインを妨げない。
    if (session.authenticated) {
      const [version, maintenanceResult] = await Promise.all([
        getApplicationVersion(),
        getMaintenanceMode(),
      ]);
      applicationVersion = version.ok ? version.value : undefined;
      maintenance = maintenanceResult.ok ? maintenanceResult.value : undefined;
    }

    // **未読の件数だけ先に読む**（Issue #80）。
    // **失敗しても管理画面は使える。** 気付くための飾りであって、入口ではない
    if (session.permissions?.includes('notifications.read') ?? false) {
      const notifications = await listNotifications(0, 1);
      unreadCount = notifications.ok ? notifications.value.unreadCount : 0;
    }
  }

  /**
    * 表示言語を切り替える。
    *
    * **画面を先に切り替えてから保存する。** 保存に失敗しても
    * その場の操作は続けられる方がよい（次に開いたときに戻るだけ）。
    */
  async function changeLanguage(next: Language) {
    resolveLanguage(next);
    await saveLanguage(next);
  }

  /**
   * ログアウトする。
   *
   * ⚠️ **SAML で入った人は、IdP 側も落とす**（Issue #191）。
   * こちらの cookie だけ消すと、**IdP のセッションが残っているのでボタンを押し直すだけで
   * 入り直せてしまう。** 共用の端末だとログアウトしたつもりで座席を明け渡すことになる。
   *
   * **行き先はサーバが決める**（`samlSingleLogout`）。画面は行くだけ。
   */
  async function signOut() {
    // **Pleasanter のログインが使える構成では、ログアウトした印を置く**（Issue #464）。
    // Pleasanter のログインは残っているので、印が無いとログイン画面が自動で入り直してしまう
    if (session?.pleasanterSsoEnabled) {
      writeSuppressed(localStorage, true);
    }

    if (session?.samlSingleLogout) {
      window.location.href = appUrl('/api/admin/saml/logout');
      return;
    }

    const pleasanterLogoutUrl = session?.pleasanterSsoLogoutUrl;
    await logout();

    // **Pleasanter のログインで入った人は、設定があれば Pleasanter からもログアウトさせる**
    if (isSafeBrowserUrl(pleasanterLogoutUrl)) {
      window.location.href = pleasanterLogoutUrl;
      return;
    }

    openSurveyId = null;
    openAuditLog = false;
    openOutbox = false;
    openNotifications = false;
    openUsers = false;
    openAccount = false;
    openSamlSettings = false;
    openPleasanterSsoSettings = false;
    openAppSettings = false;
    openHelp = false;
    unreadCount = 0;
    history.replaceState(null, '', adminUrl());
    await refresh();
  }

  /**
   * 2 要素の登録が要るか。
   *
   * **パスワードを通した（＝途中状態の）相手にだけ出す。**
   * 未認証の相手に登録画面を見せない。
   */
  /**
   * Administrator か。
   *
   * **入口を隠すだけでは守りにならない**ので、サーバ側でも同じ判定をしている。
   * ここで隠すのは、押せないボタンを出さないため。
   */
  function can(permission: AdminPermission): boolean {
    return session?.permissions?.includes(permission) ?? false;
  }

  /**
   * 操作の記録を見せてよい相手か。
   *
   * **`audit.read` を持つ相手だけ**（`AdminAuditLogEndpoints` と同じ権限）。
   */
  const canSeeAuditLog = $derived(can('audit.read'));

  /**
   * 送信状況を見せてよい相手か。
   *
   * **`outbox.read` を持つ相手だけ。** 届いていない回答があることも、
   * 送り直すという操作も、誰にでも開く情報ではない。
   * **サーバ側でも同じ権限で判定している**（`AdminOutboxEndpoints`）。
   */
  const canSeeOutbox = $derived(can('outbox.read'));

  /**
   * お知らせを見せてよい相手か（Issue #80）。
   *
   * **`notifications.read` を持つ相手だけ。**
   * **サーバ側でも同じ権限で判定している**（`AdminNotificationEndpoints`）。
   */
  const canSeeNotifications = $derived(can('notifications.read'));

  /**
   * 管理者の管理を見せてよい相手か（Issue #156）。
   *
   * **`users.read` を持つ相手だけ。** 追加・役割変更・停止は `users.write`、
   * 2 要素の解除は `users.resetTwoFactor`、パスキーの復旧は `users.resetPasskeys` で更に絞る。
   * **サーバ側でも同じ権限で判定している**（`AdminUserEndpoints`）。
   */
  const canSeeUsers = $derived(can('users.read'));

  /** 認証の入口を変えられるのは Administrator だけ。 */
  const canManageSaml = $derived(can('settings.saml'));

  /** Pleasanter のログインの設定を変えられるのは Administrator だけ（Issue #464）。 */
  const canManagePleasanterSso = $derived(can('settings.pleasanterSso'));

  /** システム全体の設定を変えられるのは Administrator だけ。 */
  const canManageSettings = $derived(can('settings.manage'));

  const needsEnrollment = $derived(
    session !== undefined &&
      !session.authenticated &&
      session.pending === true &&
      session.needsEnrollment === true,
  );

  let acceptingInvitation = $state(
    adminRoute(location.pathname) === '/invitations/accept',
  );

  function finishInvitation() {
    acceptingInvitation = false;
    void refresh();
  }
</script>

<!--
  **ページの幅はここ 1 か所で決める**（Issue #433）。
  ⚠️ **パンくず・帯・本体がそれぞれ別の幅を持っていた**（80rem / 77rem / 56rem）ため、
  同じ画面で左右の端が階段状にずれていた。
-->
<div class="shell">
  {#if loading}
    <p class="status">{t('app.loading')}</p>
  {:else if failed}
    <p class="status">{t('app.loadFailed')}</p>
  {:else if session?.authenticated}
    <header class="top">
      <span class="brand">{t('app.title')}</span>
      <span class="who">{session.accountDisplayName ?? session.loginId}</span>

      <!-- **利用者ごとの設定として残す。** 端末を変えても付いてくる -->
      <label class="language">
        <span class="visually-hidden">{t('app.language')}</span>
        <select
          value={language()}
          onchange={(event) => changeLanguage(event.currentTarget.value as Language)}
        >
          {#each SUPPORTED_LANGUAGES as option (option)}
            <option value={option}>{LANGUAGE_NAMES[option]}</option>
          {/each}
        </select>
      </label>

      <div class="readability">
        <ReadabilityControls
          id="admin-readability"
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

      {#if canSeeNotifications}
        <button type="button" class="link" onclick={openNotificationList}>
          {t('notifications.open')}
          {#if unreadCount > 0}
            <!-- **数字も出す。** 印だけだと「1 件」と「300 件」の区別が付かない -->
            <span class="badge">{unreadCount}</span>
          {/if}
        </button>
      {/if}

      {#if canSeeOutbox}
        <button type="button" class="link" onclick={openDelivery}>{t('outbox.open')}</button>
      {/if}

      {#if canSeeAuditLog}
        <button type="button" class="link" onclick={openAudit}>{t('audit.open')}</button>
      {/if}

      {#if canSeeUsers}
        <button type="button" class="link" onclick={openUserList}>{t('users.open')}</button>
      {/if}

      {#if canManageSaml}
        <button type="button" class="link" onclick={openSamlSettingsPanel}>{t('saml.open')}</button>
      {/if}

      {#if canManagePleasanterSso}
        <button type="button" class="link" onclick={openPleasanterSsoSettingsPanel}>
          {t('pleasanterSso.open')}
        </button>
      {/if}

      {#if canManageSettings}
        <button type="button" class="link" onclick={openAppSettingsPanel}>
          {t('appSettings.open')}
        </button>
      {/if}

      <button type="button" class="link" onclick={openHelpPanel}>{t('help.open')}</button>

      <!-- **自分の設定は誰でも開ける。** 役割を問わない -->
      <button type="button" class="link" onclick={openMyAccount}>{t('account.open')}</button>

      <button type="button" class="link" onclick={signOut}>{t('app.signOut')}</button>
    </header>

    <nav class="breadcrumbs" aria-label={t('breadcrumb.label')}>
      <ol>
        {#each buildBreadcrumbs(breadcrumbPage) as breadcrumb, index (breadcrumb.page)}
          <li>
            {#if breadcrumb.path}
              <button
                type="button"
                class="breadcrumb-link"
                onclick={() => void navigate(breadcrumb.path!)}
              >
                {breadcrumbLabel(breadcrumb.page)}
              </button>
            {:else}
              <span aria-current="page">{breadcrumbLabel(breadcrumb.page)}</span>
            {/if}
            {#if index < buildBreadcrumbs(breadcrumbPage).length - 1}
              <span class="breadcrumb-separator" aria-hidden="true">/</span>
            {/if}
          </li>
        {/each}
      </ol>
    </nav>

    {#if applicationVersion?.allowInsecure}
      <aside class="insecure-warning" role="alert">
        <span class="material-icons" aria-hidden="true">warning</span>
        <span>{t('app.insecureMode')}</span>
      </aside>
    {/if}
    {#if applicationVersion?.usesSqlite}
      <aside class="insecure-warning" role="alert">
        <span class="material-icons" aria-hidden="true">warning</span>
        <span>{t('app.sqliteMode')}</span>
      </aside>
    {/if}
    {#if maintenance}
      <MaintenanceModePanel
        status={maintenance}
        canManage={can('maintenance.manage')}
        onchanged={(status) => (maintenance = status)}
      />
    {/if}

    <!--
      **表を出す画面と、2 カラムの編集画面を広く使う。**
      表は列が多くて識別子も入るので、他の画面と同じ幅だと横に流さないと読めない。
      ⚠️ **アンケートの編集は左右 2 カラムなのに 56rem の中へ押し込んでいた**（Issue #416）。
      画面が広いほど 1 列あたりが痩せ、FHD でかえって窮屈になっていた
    -->
    <main>
      {#if openUsers && canSeeUsers}
        <AdminUserList
          ownAdminUserId={session.adminUserId ?? ''}
          canWrite={can('users.write')}
          canReset={can('users.resetTwoFactor')}
          canResetPasskeys={can('users.resetPasskeys')}
          passkeyEnabled={session.passkeyEnabled ?? false}
          apiTokensEnabled={session.apiTokensEnabled ?? false}
          onback={back}
        />
      {:else if openAppSettings && canManageSettings}
        <AppSettingsPanel onback={back} />
      {:else if openSamlSettings && canManageSaml}
        <SamlSettingsPanel onback={back} />
      {:else if openPleasanterSsoSettings && canManagePleasanterSso}
        <PleasanterSsoSettingsPanel onback={back} />
      {:else if openHelp}
        <HelpPanel onback={back} />
      {:else if openAccount}
        <MyAccountPanel {session} onchanged={refresh} onback={back} />
      {:else if openAuditLog && canSeeAuditLog}
        <AuditLogList onback={back} />
      {:else if openNotifications && canSeeNotifications}
        <NotificationList onback={back} onunread={(count) => (unreadCount = count)} />
      {:else if openOutbox && canSeeOutbox}
        <OutboxStatusPanel onback={back} />
      {:else if openSurveyId}
        <SurveyEditor
          surveyId={openSurveyId}
          mailEnabled={session?.mailEnabled ?? false}
          testRecipient={session?.loginId ?? ''}
          testRecipientAvailable={session?.autoReplyTestRecipientAvailable ?? false}
          canPublish={can('surveys.publish')}
          canManageLookups={can('lookups.manage')}
          onback={back}
          onbreadcrumbchange={(title) => (surveyBreadcrumbTitle = title)}
          onnavigationguardchange={(guard) => (navigationGuard = guard)}
        />
      {:else}
        <!--
          **複製は Administrator だけ**（Issue #46）。
          書き込み先のサイトを新しく決める操作であり、
          誤ると別の業務のサイトへ回答が流れ込む。サーバ側でも同じ判定をしている。

          **テンプレートも同じ**（Issue #58）。テンプレートから作るときに
          サイトを決めるので、複製と同じ危なさがある
        -->
        <SurveyList
          onopen={open}
          canDuplicate={can('surveys.publish')}
          canUseTemplates={can('templates.read')}
          canDelete={can('surveys.delete')}
          canDeleteTestResponses={can('surveys.deleteTestResponses')}
        />
      {/if}
    </main>
    {#if applicationVersion}
      <footer class="version">
        <div>
          {t('app.version', {
            version: applicationVersion.version,
            commit: applicationVersion.commit ? ` (${applicationVersion.commit})` : '',
          })}
        </div>
        {#if applicationVersion.databaseMigration}
          <div>
            {t('app.databaseMigration', {
              applied: applicationVersion.databaseMigration.appliedVersion ?? '—',
              latest: applicationVersion.databaseMigration.latestVersion,
              pending: applicationVersion.databaseMigration.pendingCount,
              at: applicationVersion.databaseMigration.lastAppliedAt
                ? formatDateTime(new Date(applicationVersion.databaseMigration.lastAppliedAt))
                : '—',
              result: t(
                `app.databaseMigrationResult.${applicationVersion.databaseMigration.lastResult}`,
              ),
            })}
          </div>
        {/if}
      </footer>
    {/if}
  {:else if acceptingInvitation && session}
    <InvitationAcceptPanel {session} onadvance={finishInvitation} />
  {:else if needsEnrollment}
    <EnrollPanel onadvance={refresh} />
  {:else if session}
    <SignInPanel {session} onadvance={refresh} />
  {/if}
</div>
<ConfirmationDialog />

<style lang="scss">
  /* **色・書体・余白・角丸は DesignReference のトークン**（Issue #776）。
     --accent などの意味名と --font-mono は styles/base.css が持つ（値はトークンから引く） */

  :global(body) {
    margin: 0;
    background: var(--bg);
    /* **同梱した書体を使う**（Issue #152）。端末の書体に依存させない。後ろは DesignReference のフォールバック */
    font-family: var(--font-sans);
    color: var(--text);
    line-height: 1.7;
  }

  /* **見出しとボタンは Zen Maru Gothic（Bold）**（DesignReference 第 2.3 版。--font-heading。Issue #789） */
  :global(h1),
  :global(h2),
  :global(h3) {
    font-family: var(--font-heading);
  }

  :global(button) {
    box-sizing: border-box;
    min-height: var(--control-h);
    font: inherit;
    font-family: var(--font-heading);
    font-size: var(--fs-sm);
    font-weight: 700;
    padding: 0 var(--space-4);
    border-radius: var(--radius-md);
    border: 1px solid var(--accent);
    background: var(--accent);
    color: var(--accent-text);
    cursor: pointer;
  }

  :global(input::placeholder),
  :global(textarea::placeholder) {
    color: var(--muted);
    opacity: 1;
  }

  /*
    **アイコンの下地**（Issue #152）。同梱した Material Icons を使う。

      <span class="material-icons" aria-hidden="true">save</span>

    中身は**アイコンの名前**（リガチャで字形へ置き換わる）。
    **意味は文字でも書くこと。** アイコンだけのボタンは読み上げで何も伝わらない。
    **`aria-hidden="true"` を必ず付ける。** 付けないと 'save' という英単語が読み上げられる。

    **表の中で使うときは `fixed` を足す**（下記）。桁が揃う
  */
  :global(.material-icons) {
    font-family: 'Material Icons';
    font-weight: normal;
    font-style: normal;
    font-size: 1.25em;
    line-height: 1;
    letter-spacing: normal;
    white-space: nowrap;
    vertical-align: -0.15em;
    font-feature-settings: 'liga';
    -webkit-font-smoothing: antialiased;
  }

  /*
    **表の中で桁を揃えるための指定。**
    アイコンの字形は幅が同じでも、**名前が短い字形は詰まって見える**ことがある。
    箱の幅を決めて中央へ置けば、行ごとにずれない
  */
  :global(.material-icons.fixed) {
    display: inline-block;
    width: 1.5em;
    text-align: center;
  }

  /* **表の中・小さいボタンは 32px**（DesignReference の「小」。一覧の行ごとにボタンが並ぶので 40px だと行が伸びる） */
  :global(table button),
  :global(button.small),
  :global(button.icon) {
    min-height: var(--control-h-sm);
    padding: 0 var(--space-3);
    font-size: var(--fs-xs);
  }

  /* **無効は、色を落として枠だけにする**（透過にしない。DesignReference の部品の決まり） */
  :global(button:disabled) {
    background: var(--disabled-surface);
    color: var(--disabled-text);
    border-color: var(--border);
    cursor: not-allowed;
  }

  :global(button.secondary) {
    background: var(--surface);
    color: var(--accent);
  }

  :global(button.secondary:disabled) {
    background: var(--disabled-surface);
    color: var(--disabled-text);
  }

  .top {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: var(--space-4);
    padding: var(--space-3) var(--space-6);
    background: var(--surface);
    border-bottom: 1px solid var(--border);
  }

  .breadcrumbs {
    padding: var(--space-2) var(--space-6);
    background: var(--surface);
    border-bottom: 1px solid var(--border);
    color: var(--muted);
    font-size: 0.85rem;
  }

  .breadcrumbs ol {
    display: flex;
    flex-wrap: wrap;
    gap: var(--space-2);
    max-width: var(--page-max-width);
    padding: 0;
    margin: 0 auto;
    list-style: none;
  }

  .breadcrumbs li {
    display: flex;
    align-items: center;
    gap: var(--space-2);
    min-width: 0;
  }

  .insecure-warning {
    display: flex;
    align-items: flex-start;
    gap: var(--space-2);
    max-width: var(--page-max-width);

    /* ⚠️ **枠と余白を幅の内側へ入れる。** 入れないと帯だけ外へ膨らみ、本体と端がずれる */
    box-sizing: border-box;
    margin: var(--space-4) auto 0;
    padding: var(--space-3) var(--space-4);
    border: 1px solid var(--warning-border);
    border-radius: var(--radius-md);
    background: var(--warning-surface);
    color: var(--warning-text);
  }

  .breadcrumb-link {
    padding: 0;
    border: 0;
    border-radius: 0;
    background: none;
    color: var(--accent);
    text-decoration: underline;
  }

  .breadcrumb-separator {
    color: var(--border);
  }

  .brand {
    font-weight: 600;
  }

  .who {
    margin-left: auto;
    color: var(--muted);
    font-size: 0.85rem;
  }

  .language select {
    font-size: 0.85rem;
    min-height: var(--control-h-sm);
    padding: var(--space-1) var(--space-2);
  }

  .readability {
    color: var(--muted);
    font-size: 0.85rem;
  }

  /* **読み上げには残す。** 目で見れば分かるが、耳では分からない */
  .visually-hidden {
    position: absolute;
    width: 1px;
    height: 1px;
    margin: -1px;
    padding: 0;
    overflow: hidden;
    clip-path: inset(50%);
    white-space: nowrap;
  }

  .link {
    background: none;
    border: none;
    padding: 0;
    color: var(--accent);
    font-size: 0.85rem;
    cursor: pointer;
  }

  /* **未読の件数。** 色だけに頼らず、数字そのものを出す（Issue #80） */
  .badge {
    display: inline-block;
    min-width: 1.25rem;
    padding: 0 0.35rem;
    margin-left: var(--space-1);
    border-radius: 999px;
    background: var(--color-danger);
    color: var(--color-on-fill);
    font-size: var(--fs-xs);
    font-weight: 700;
    text-align: center;
  }

  /*
    **ページの幅は --page-max-width 1 本で決まる**（Issue #433）。
    パンくず・帯・本体が同じ値を見るので、**どの画面でも左右の端が揃う。**
  */
  /*
    **どの画面も同じ幅にする**（Issue #436）。
    ⚠️ **画面ごとに端の位置が変わると、行き来したときに落ち着かない。**
    一覧は 7 桁あり行ごとにボタンが最大 7 つ並ぶ、編集は左右 2 カラムと、
    **広い側に合わせないと成り立たない画面がある**ので、そちらへ揃える。
  */
  .shell {
    --page-max-width: 100rem;
  }

  main {
    max-width: var(--page-max-width);
    margin: 0 auto;
    padding: var(--space-8) var(--space-6) 4rem;
  }

  .status {
    text-align: center;
    color: var(--muted);
    margin-top: 4rem;
  }

  .version {
    padding: 0 var(--space-6) var(--space-6);
    color: var(--muted);
    font-family: var(--font-mono);
    font-size: 0.75rem;
    text-align: right;
  }
</style>
