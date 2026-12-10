using System.Threading.RateLimiting;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.StaticFiles;
using Scalar.AspNetCore;
using StackExchange.Redis;
using VehicleVision.PleasanterTools.Questionnaire.Core.Attachments;
using VehicleVision.PleasanterTools.Questionnaire.Core.Definitions;
using VehicleVision.PleasanterTools.Questionnaire.Core.Mapping;
using VehicleVision.PleasanterTools.Questionnaire.Data;
using VehicleVision.PleasanterTools.Questionnaire.Mail;
using VehicleVision.PleasanterTools.Questionnaire.Pleasanter;
using VehicleVision.PleasanterTools.Questionnaire.Scripting;
using VehicleVision.PleasanterTools.Questionnaire.Web;
using VehicleVision.PleasanterTools.Questionnaire.Web.Endpoints;
using VehicleVision.PleasanterTools.Questionnaire.Web.Localization;
using VehicleVision.PleasanterTools.Questionnaire.Web.Services;
using VehicleVision.PleasanterTools.Questionnaire.Web.Services.Attachments;
using VehicleVision.PleasanterTools.Questionnaire.Worker;

// **設定に書く鍵を作るための道。** 手で乱数を用意させると、短い値や使い回しが混ざる
if (args.Contains("--generate-secret-key"))
{
    Environment.ExitCode = SecretKeyCommand.Run(args, Console.Out, Console.Error);
    return;
}

if (args.Contains("--generate-token"))
{
    Console.WriteLine(SecretTokens.GenerateToken());
    return;
}

var builder = WebApplication.CreateBuilder(args);

// ---- App_Data/Parameters の設定ファイル --------------------------------------
// **一番先に積む。** 以降の読み取り（DB・Pleasanter・管理者の認証・アクセス解析…）が
// すべてこれを見る。**優先順位は {名前}.local.json ＞ 環境変数 ＞ {名前}.json**
// （App_Data/Parameters/README.md。Issue #158）
builder.Configuration.AddParameterFiles();

// **管理画面の入口は起動時に 1 度だけ決める。**
// 画面から変えると、その場で入口を失って管理者自身を締め出すため外部設定だけにする。
var adminPath = AdminPathOptions.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(adminPath);

// **置き場所のサブパスも起動時に 1 度だけ決める**（Issue #465）。
// 同じホストの Pleasanter と cookie を分け合うため、本アプリを `/questionnaire` のような
// サブパスへ置けるようにする。**未設定なら従来どおり `/`。** 書き間違いは起動時に止める
var pathBase = PathBaseOptions.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(pathBase);
builder.Services.AddSingleton(PublicOriginOptions.FromConfiguration(builder.Configuration));
builder.Services.AddSingleton<HtmlShell>();

// **トップページ（`/`）の案内先も外部設定だけで決める**（Issue #967）。**未設定なら従来どおり入口の HTML。**
// 宛先は設定した人だけが決め、要求の値では変えない。書き間違いは起動時に止める
var rootRedirect = RootRedirectOptions.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(rootRedirect);

// **救済トークンは外部設定だけで決める。** 画面から変えられると、締め出された人の逃げ道を
// 締め出された側が書き換えられてしまうため。
// **合言葉を隠す指定（QUESTIONNAIRE_ADMIN_PASSWORD_SIGNIN）は外部設定が優先で、無ければ管理画面の保存値**
// （Issue #1056。IAdminSignInSettingsProvider）。画面から「隠す」へ変えるときは、SSO が有効で
// 救済トークンが設定済みかを保存時に検査する（締め出しを防ぐ）。
var adminPasswordSignInOptions =
    AdminPasswordSignInOptions.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(adminPasswordSignInOptions);

// **CIDR の書き間違いは起動時に止める。** 無制限へ黙って落ちると、絞ったつもりの口が開く。
var endpointNetworkRestrictions =
    EndpointNetworkRestrictions.FromConfiguration(builder.Configuration);

// **既定は閉じる。** 管理 API を含む仕様から下調べを済ませられるため、
// 明示した環境だけで出す。
var openApiExposure = OpenApiExposureOptions.FromConfiguration(builder.Configuration);

// **HTTP を許す構成は運用者に明示させる。** 未設定や false では従来の保護を変えない。
var transportSecurity = TransportSecurityOptions.FromConfiguration(builder.Configuration);

// **環境変数側は画面から変更しない。** DB の保守中にも確実に受付を止めるための運用者の指定。
var maintenanceOptions = new MaintenanceModeOptions(
    string.Equals(
        builder.Configuration["QUESTIONNAIRE_MAINTENANCE_MODE"],
        "true",
        StringComparison.OrdinalIgnoreCase),
    builder.Configuration["QUESTIONNAIRE_MAINTENANCE_MESSAGE_JA"]
        ?? MaintenanceModeOptions.DefaultMessageJa,
    builder.Configuration["QUESTIONNAIRE_MAINTENANCE_MESSAGE_EN"]
        ?? MaintenanceModeOptions.DefaultMessageEn);

// ---- 複数インスタンスの認証 --------------------------------------------------
// 管理画面の Cookie は ASP.NET Core Data Protection で保護される。AKS で複数 Pod にすると、
// 鍵束を共有しない限り「別 Pod へ振られた途端にログアウト」になる。
// App Service／IIS の既定動作は変えず、共有先を明示した環境だけ永続化する。
var dataProtectionKeysPath = builder.Configuration[DataProtectionKeys.PathSetting];
if (!string.IsNullOrWhiteSpace(dataProtectionKeysPath))
{
    var keysDirectory = new DirectoryInfo(Path.GetFullPath(dataProtectionKeysPath));
    Directory.CreateDirectory(keysDirectory.FullName);
    builder.Services
        .AddDataProtection()
        .SetApplicationName(DataProtectionKeys.ApplicationName)
        .PersistKeysToFileSystem(keysDirectory);
}

// ---- 設定 ------------------------------------------------------------------
// **資格情報の実値はコミットしない。** .local.json・環境変数・Key Vault から読む
// （App_Data/Parameters/README.md）
var provider = StartupSettingValidation.ParseDatabaseProvider(
    builder.Configuration[StartupSettingValidation.DatabaseProviderKey]);
var usesSqlite = provider is DatabaseProvider.Sqlite;
var databaseStartupState = new DatabaseStartupState();
builder.Services.AddSingleton(databaseStartupState);
var connectionString = QuestionnaireDatabase.Instance.ResolveConnectionString(
    provider,
    builder.Configuration["QUESTIONNAIRE_DB_CONNECTIONSTRING"],
    builder.Environment.ContentRootPath);
var sharedStateOptions = SharedStateOptions.FromConfiguration(builder.Configuration);
var sessionStoreKind =
    builder.Configuration["QUESTIONNAIRE_ADMIN_SESSION_STORE"] ?? "Database";
var useRedisSessionStore =
    string.Equals(sessionStoreKind, "Redis", StringComparison.OrdinalIgnoreCase);

// **接続設定と ConnectionMultiplexer は共有状態と管理者セッションで共用する。**
// 別々に持つと、片方だけ接続先や資格情報を更新する事故が起きる。
if (sharedStateOptions.UseRedis || useRedisSessionStore)
{
    var redisConnectionString = StartupSettingValidation.RequireRedisConnectionString(
        builder.Configuration[SharedStateOptions.ConnectionStringKey],
        SharedStateOptions.ConnectionStringKey);

    // **一時的に到達できなくてもアプリ自体は起動する。**
    // 共有状態はプロセス内へ倒し、セッション照合はログアウト扱いにする。
    // **待ち時間は短くする**（既定 1 秒・切断中はすぐ失敗。Issue #899）。
    // 既定の 5 秒のままだと、ルックアップの拒否（503）が約 17 秒後になる
    var redisConfiguration = SharedStateConnection.CreateOptions(
        redisConnectionString,
        StartupSettingValidation.ParseSharedStateTimeoutMilliseconds(
            builder.Configuration[StartupSettingValidation.SharedStateTimeoutKey]));
    builder.Services.AddSingleton<IConnectionMultiplexer>(
        ConnectionMultiplexer.Connect(redisConfiguration));
}

builder.Services.AddSingleton(sharedStateOptions);
if (sharedStateOptions.UseRedis)
{
    builder.Services.AddSingleton<ISharedRateLimitStore, RedisSharedRateLimitStore>();
    builder.Services.AddSingleton<ISharedBacklogStateStore, RedisSharedBacklogStateStore>();
}

// **DB への通信が平文で流れていないかを起動時に見る。**
// 接続文字列は運用者が与えるのでコードからは中身が見えず、
// 暗号化を切った設定のまま本番へ出ても気付けない（CodeQL の cs/insecure-sql-connection）。
// **既定は厳しい側。** 検証環境は自己署名の証明書を使うので明示して緩める
QuestionnaireDatabase.Instance.EnsureSecure(
    provider,
    connectionString,
    allowInsecure: string.Equals(
        builder.Configuration["QUESTIONNAIRE_DB_ALLOW_INSECURE"],
        "true",
        StringComparison.OrdinalIgnoreCase));

// **マイグレーションを手動で当てる口も残す。**
// **当てる道具を別に作らない。** 接続文字列の読み方が二重になり、片方だけ直す事故が起きる
if (MigrationCommand.IsRequested(args))
{
    Environment.ExitCode = await MigrationCommand.RunAsync(
        QuestionnaireDatabase.Instance.Migrator, provider, connectionString, args,
        lockTimeout: TimeSpan.FromSeconds(DatabaseStartupMigration.DefaultLockTimeoutSeconds));
    return;
}

// ---- サービス --------------------------------------------------------------
builder.Services.AddOpenApi(AdminOpenApi.Configure);
builder.Services.AddSingleton<IDbConnectionFactory>(
    new DbConnectionFactory(provider, connectionString));
builder.Services.AddSingleton<IResponseOutbox, ResponseOutbox>();
builder.Services.AddSingleton<IResponseTokenStore, ResponseTokenStore>();
builder.Services.AddSingleton<IAssetTicketStore, AssetTicketStore>();
builder.Services.AddSingleton<IAssetHistoryOutbox, AssetHistoryOutbox>();
builder.Services.AddSingleton<ISurveySnapshotStore, SurveySnapshotStore>();
builder.Services.AddSingleton<ISurveyRepository, SurveyRepository>();
builder.Services.AddSingleton<IMonitoringStore, MonitoringStore>();
builder.Services.AddSingleton<ISurveyDraftStore, SurveyDraftStore>();
builder.Services.AddSurveyAssetStorage(builder.Configuration);
builder.Services.AddSingleton<ISurveyDeletionStore, SurveyDeletionStore>();
builder.Services.AddSingleton<IAuditLogStore, AuditLogStore>();
builder.Services.AddSingleton<IMaintenanceModeStore, MaintenanceModeStore>();
builder.Services.AddSingleton(maintenanceOptions);
builder.Services.AddSingleton<MaintenanceMode>();
builder.Services.AddSingleton<ISamlSettingStore, SamlSettingStore>();
builder.Services.AddSingleton<IAdminSignInSettingStore, AdminSignInSettingStore>();
builder.Services.AddSingleton<IAdminSignInSettingsProvider, AdminSignInSettingsProvider>();
builder.Services.AddSingleton<IPleasanterSsoSettingStore, PleasanterSsoSettingStore>();
builder.Services.AddSingleton<IAppSettingStore, AppSettingStore>();
builder.Services.AddSingleton<BotMitigationOptionsProvider>();

// **添付を弾いた記録は監査ログと別の表**（Issue #39）。
// あちらは IpAddress を持つ。**弾いた記録は回答者側の出来事**なので、
// 同じ表へ入れると「回答者を完全匿名にする」前提と衝突する
builder.Services.AddSingleton<IAttachmentRejectionStore, AttachmentRejectionStore>();

// **異常はログにしか出ていなかった**（Issue #80）。
// **Pleasanter を経由せず本アプリの DB へ溜める。**
// 知らせの多くは「Pleasanter へ届かない」事象そのもので、届け先にはできない
builder.Services.AddSingleton<AdminNotificationStore>();
builder.Services.AddSingleton<IAdminNotificationStore>(
    serviceProvider => serviceProvider.GetRequiredService<AdminNotificationStore>());
builder.Services.AddSingleton<IResponseNotificationStore>(
    serviceProvider => serviceProvider.GetRequiredService<AdminNotificationStore>());
builder.Services.AddSingleton<IAltchaChallengeStore, AltchaChallengeStore>();

// **bot 対策の 4 枚目**（Issue #55）。送信チケット・最短時間・honeypot と重ねる。
// **自前設置なので、回答者の情報を第三者へ送らない**（完全匿名と両立する）
builder.Services.AddSingleton(AltchaOptions.FromConfiguration(builder.Configuration));
builder.Services.AddSingleton(serviceProvider => new AltchaGuard(
    builder.Configuration["QUESTIONNAIRE_SECRET_KEY"]
        ?? throw new InvalidOperationException("QUESTIONNAIRE_SECRET_KEY が設定されていない"),
    serviceProvider.GetRequiredService<AltchaOptions>(),
    serviceProvider.GetRequiredService<IAltchaChallengeStore>()));
builder.Services.AddSingleton(AdminCaptchaOptions.FromConfiguration(builder.Configuration));

builder.Services.AddSingleton<IPleasanterOptionsProvider, PleasanterOptionsProvider>();
builder.Services.AddSingleton(serviceProvider =>
    serviceProvider.GetRequiredService<IPleasanterOptionsProvider>()
        .GetAsync().GetAwaiter().GetResult());
// ⚠️ **ここで DB を読まない**（Issue #404）。
// `app.StartAsync()` は**マイグレーションより前**に走る（起動中も `/healthz` を応答させる設計）。
// その時点で `AppSettingsMonitor` がリスナーを 1 度呼び、ここが解決されるため、
// `PleasanterOptions` を経由すると**まだ存在しない `Core_AppSettings` を読んで落ちる。**
// **空の DB へ初めて起動する経路が丸ごと死ぬ**（#382 で自動適用を既定にしたので、これが既定の道）。
//
// **初期値は設定だけから採れば足りる。** 直後にリスナーが `SetTimeZone` で上書きする。
builder.Services.AddSingleton(new PleasanterDateTime(
    AppSettingsProvider.InitialSnapshot(builder.Configuration)[
        AppSettingsProvider.PleasanterTimeZoneKey]));
builder.Services.AddSingleton<PleasanterRecordBuilder>();
// **変換スクリプトは上限付きで走らせる**（Issue #83、_documents/アーキテクチャ方針.md 8 章）。
// **上限が無いと、書き間違えた `while (true)` 1 つで送信ワーカーが永久に固まる。**
// 打ち切ったものはマッピングの不備になり、回答はデッドレターへ回る
var scriptConverterOptions = ScriptConverterOptions.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(scriptConverterOptions);
builder.Services.AddSingleton<IScriptConverter>(serviceProvider =>
    new JintScriptConverter(serviceProvider.GetRequiredService<ScriptConverterOptions>()));
builder.Services.AddSingleton(serviceProvider =>
    new MappingEvaluator(serviceProvider.GetRequiredService<IScriptConverter>()));
// **リダイレクトを追わない**（API キーは本文に載り、307・308 は本文を転送先へ再送するため。Issue #844）。
// 時間切れは `PleasanterGateway` 側（接続設定の Timeout）で切るので、HttpClient の既定は無制限にする
builder.Services.AddHttpClient("pleasanter", client =>
        client.Timeout = Timeout.InfiniteTimeSpan)
    .ConfigurePrimaryHttpMessageHandler(
        VehicleVision.PleasanterTools.DotNetClient.PleasanterHttp.CreateHandler);
builder.Services.AddTransient(serviceProvider => new PleasanterGateway(
    serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient("pleasanter"),
    serviceProvider.GetRequiredService<IPleasanterOptionsProvider>()));

// **ルックアップ専用の検索クライアント**（Issue #829）。回答保存用とは別の HttpClient。
// **リダイレクトを追わない**（専用の API キーを別のホストへ送らない）。時間切れはクライアント側で 5 秒に絞る。
// 平文の HTTP（ループバックだけ）は開発用の `Lookup:AllowLoopbackHttp` を明示したときだけ
builder.Services.AddHttpClient("pleasanter-lookup", client => client.Timeout = Timeout.InfiniteTimeSpan)
    // 標準のログ（要求の URL・例外の文言を出す）は外す。接続先・証明書の詳細をログへ出さない（Issue #898）
    .RemoveAllLoggers()
    .ConfigurePrimaryHttpMessageHandler(LookupCertificateValidation.CreateHandler);
builder.Services.AddSingleton(new LookupSearchOptions
{
    AllowLoopbackHttp = builder.Configuration.GetValue<bool>("Lookup:AllowLoopbackHttp"),
});
builder.Services.AddSingleton<ILookupCredentialStore, LookupCredentialStore>();
builder.Services.AddTransient(serviceProvider => new LookupSearchClient(
    serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient("pleasanter-lookup"),
    serviceProvider.GetRequiredService<LookupSearchOptions>()));
builder.Services.AddTransient<LookupSearchService>();
// 管理画面の接続試験・列の取得・公開前検証（Issue #879）
builder.Services.AddTransient<ILookupSiteInspectionService, LookupSiteInspectionService>();
builder.Services.AddTransient<LookupPublishValidator>();
builder.Services.AddTransient<ILookupSearchService>(
    serviceProvider => serviceProvider.GetRequiredService<LookupSearchService>());

// **ルックアップの公開 API**（Issue #832）。署名つきの短命トークン・3 つの枠・同時実行数。
// 枠は既存の共有レート制限ストアを再利用し、**ストア障害時は拒否する**（プロセス内へ退避しない）。
// 上限は既定値だけで、環境変数・設定ファイルからは読まない
builder.Services.AddSingleton(new LookupPublicOptions());
// **サーバー全体のスイッチ。既定は無効**（実機の総合判定がそろうまで有効にしない。Issue #883）。
// 書き間違いは設定名つきで起動時に止める。無効でも管理側（定義の編集・保存・接続試験など）は使える
builder.Services.AddSingleton(LookupFeatureOptions.FromConfiguration(builder.Configuration));
builder.Services.AddSingleton<ILookupRateGate>(serviceProvider => new LookupRateGate(
    serviceProvider.GetService<ISharedRateLimitStore>(),
    serviceProvider.GetRequiredService<ILogger<LookupRateGate>>()));
builder.Services.AddSingleton<LookupConcurrencyGate>();
// 参照元の不備（502）の管理者通知（Issue #833）。既存の管理者通知の表へ立てる。窓は LookupPublicOptions の既定値
builder.Services.AddSingleton<ILookupFailureNotifier, LookupFailureNotifier>();

// **溜まりすぎたら受付を止める**（Issue #72、_documents/非機能設計.md 2 章）。
// **WAF が無い導入先を想定した最後の壁。** 分散した相手にはレート制限が効かない。
// 攻撃が無くても、Pleasanter が長く落ちれば同じように溜まる
var backlogGuardOptions = BacklogGuardOptions.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(backlogGuardOptions);
builder.Services.AddSingleton<ResponseBacklogGuard>();

builder.Services.AddSingleton<ResponseIntake>();
builder.Services.AddTransient<ResponseReader>();
builder.Services.AddTransient<TestResponseCleaner>();

// **HTTP でやり取りする JSON も定義と同じ設定にする。**
// 既定のままだと LocalizedText が言語コードのオブジェクトにならず、
// **画面に文言が出ないし、管理画面から送られた定義も読めない**
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Encoder = SurveyJson.Options.Encoder;
    options.SerializerOptions.DefaultIgnoreCondition = SurveyJson.Options.DefaultIgnoreCondition;
    foreach (var converter in SurveyJson.Options.Converters)
    {
        options.SerializerOptions.Converters.Add(converter);
    }
});
// ---- 添付ファイル ----------------------------------------------------------
// **3 層で受ける**（_documents/非機能設計.md 1 章）。
// 1. 拡張子の許可リスト 2. 先頭バイトとの一致 は常に有効。3. ウイルススキャンは既定で無効
var attachmentOptions = AttachmentOptions.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(attachmentOptions);
var assetOptions = AssetOptions.FromConfiguration(
    builder.Configuration, attachmentOptions.VirusScan.Enabled);
builder.Services.AddSingleton(assetOptions);

// **添付と配布資産は multipart で届く。上限を既定値に任せない**
// （_documents/非機能設計.md 1 章）。
// 大きい方に合わせ、個別の入口ではそれぞれの上限まで絞る
builder.Services.Configure<FormOptions>(options =>
    options.MultipartBodyLengthLimit = int.MaxValue);

// **ウイルススキャンは設定で有効にしたときだけ組み込む**（既定は無効）。
// **ClamAV 本体は GPL-2.0 なので別プロセスとして呼ぶだけ**（LICENSING.md）
if (attachmentOptions.VirusScan.Enabled)
{
    switch (attachmentOptions.VirusScan.Provider)
    {
        case VirusScanProvider.ClamAv:
            builder.Services.AddSingleton<IVirusScanner>(serviceProvider =>
                new ClamAvVirusScanner(
                    attachmentOptions.VirusScan,
                    serviceProvider.GetRequiredService<ILogger<ClamAvVirusScanner>>()));
            // ClamAV 有効時だけ監視する。Defender へ定期的なファイル送信は行わない。
            builder.Services.AddSingleton<ClamAvHealthMonitor>();
            builder.Services.AddHostedService<ClamAvHealthMonitorHostedService>();
            break;

        case VirusScanProvider.DefenderForStorage:
            // **判定は非同期で届く。** Event Grid の受け口が要る
            builder.Services.AddSingleton<MalwareScanVerdicts>();
            builder.Services.AddSingleton<IDmzBlobStore>(
                new AzureDmzBlobStore(attachmentOptions.VirusScan));
            builder.Services.AddSingleton<IVirusScanner>(serviceProvider =>
                new DefenderForStorageVirusScanner(
                    attachmentOptions.VirusScan,
                    serviceProvider.GetRequiredService<IDmzBlobStore>(),
                    serviceProvider.GetRequiredService<MalwareScanVerdicts>(),
                    serviceProvider
                        .GetRequiredService<ILogger<DefenderForStorageVirusScanner>>()));
            break;

        default:
            throw new InvalidOperationException(
                $"未対応のウイルススキャン方式: {attachmentOptions.VirusScan.Provider}");
    }
}

// **スキャナが登録されていなければ 3 層目は無効。**
// 「有効なのにスキャナが無い」場合は検査側が添付を拒否する（素通しにしない）
builder.Services.AddSingleton(serviceProvider => new AttachmentInspector(
    attachmentOptions.ToPolicy, serviceProvider.GetService<IVirusScanner>()));
builder.Services.AddSingleton(serviceProvider => new AssetInspector(
    assetOptions, serviceProvider.GetService<IVirusScanner>()));

// ---- アクセス解析（Issue #162）----------------------------------------------
// **既定は無効。** 設定しなければ、回答者の端末から第三者への要求は 1 つも出ない。
var analyticsOptions = AnalyticsOptions.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(analyticsOptions);

// ---- 外部の CAPTCHA（Issue #164）--------------------------------------------
// **既定は自前設置の ALTCHA。** 何も設定しなければ外部通信は出ない
// （インターネットへ出られないイントラでも動く）。
//
// ⚠️ **秘密鍵は設定ファイルへ書かせない。** 環境変数か Key Vault から読む
var captchaOptions = CaptchaOptions.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(captchaOptions);
// 埋め込み先だけを設定スナップショットから要求ごとに解決し、
// アクセス解析と CAPTCHA の許可先は起動時の固定値として保つ。
builder.Services.AddSingleton(new ContentSecurityPolicyBuilder(
    analyticsOptions.CspSources,
    captchaOptions.CspSources));

// **検証の待ち時間に上限を持たせる。** 外部が遅いだけで送信が固まらないように。
// ⚠️ **到達できないときは通さない**（CaptchaVerifier の但し書き）
builder.Services
    .AddHttpClient(CaptchaVerifier.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(5));
builder.Services.AddSingleton<CaptchaVerifier>();

// ---- 管理者の認証 ----------------------------------------------------------
// **共有鍵を復号するための鍵。** 失うと登録済みの 2 要素が全て使えなくなるので、
// **App Service の設定か Key Vault に置き、控えを取っておくこと**
var secretKey = StartupSettingValidation.RequireSecretKey(
    builder.Configuration[StartupSettingValidation.SecretKeyKey]);

// **管理者・復旧コード・セッションは Core.Data の共有ストア**（Core_AdminUsers ほか）。
// TOTP の共有鍵の暗号化は、本アプリの SecretProtector を ISecretCipher に合わせたアダプタで渡す
// （文脈は Core が <appId>:totp:<管理者 ID> で組む）。アンケート固有の設定は AdminUserSettingsStore
builder.Services.AddSingleton<ISecretCipher, SecretCipherAdapter>();
builder.Services.AddSingleton<IAdminUserStore>(serviceProvider => new AdminUserStore(
    serviceProvider.GetRequiredService<IDbConnectionFactory>(),
    serviceProvider.GetRequiredService<ISecretCipher>(),
    serviceProvider.GetRequiredService<TimeProvider>(),
    QuestionnaireDatabase.Instance.AppId));
builder.Services.AddSingleton<IAdminUserSettingsStore, AdminUserSettingsStore>();
builder.Services.AddSingleton<IAdminInvitationStore, AdminInvitationStore>();

// **既定は DB。** 追加の基盤なしで、個別失効と端末一覧を使えるようにする。
// 大規模構成では Redis を選べるが、停止時に cookie だけで通すことはしない。
if (string.Equals(sessionStoreKind, "Database", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<IAdminSessionStore, AdminSessionStore>();
}
else if (string.Equals(sessionStoreKind, "Redis", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<IAdminSessionStore>(serviceProvider =>
        new RedisAdminSessionStore(
            serviceProvider.GetRequiredService<IConnectionMultiplexer>(),
            serviceProvider.GetRequiredService<TimeProvider>(),
            builder.Configuration["QUESTIONNAIRE_ADMIN_SESSION_REDIS_PREFIX"]
                ?? "questionnaire:admin-session:"));
}
else
{
    throw new InvalidOperationException(
        "QUESTIONNAIRE_ADMIN_SESSION_STORE must be Database or Redis "
        + $"(current value: {sessionStoreKind}).");
}

builder.Services.AddSingleton<AdminSessionManager>();
// **パスワードの条件は設定で決める**（Issue #157）。
// 実値は App_Data/Parameters/Security.json（Pleasanter 本体と同じ書き方）。
// **積む場所は上の 1 か所にまとめてある。**
var passwordPolicyOptions = new AdminPasswordPolicyOptions
{
    MinimumLength = int.TryParse(builder.Configuration["PasswordMinimumLength"], out var minimumLength)
        ? minimumLength
        : new AdminPasswordPolicyOptions().MinimumLength,
    AllowSameAsLoginId =
        bool.TryParse(builder.Configuration["PasswordAllowSameAsLoginId"], out var allowSameAsLoginId)
        && allowSameAsLoginId,
    Policies = builder.Configuration.GetSection("PasswordPolicies").Get<List<AdminPasswordRule>>() ?? [],
};

// **組み立てられない正規表現は、ここで落ちる。** 起動前に気付ける
builder.Services.AddSingleton(new AdminPasswordPolicy(passwordPolicyOptions));

builder.Services.AddSingleton<PasswordHasher>();
builder.Services.AddSingleton<TotpService>();
builder.Services.AddSingleton(new SecretProtector(secretKey));
builder.Services.AddSingleton<AppSettingsProvider>();
builder.Services.AddSingleton<IAppSettingsProvider>(services =>
    services.GetRequiredService<AppSettingsProvider>());
builder.Services.AddSingleton<AppSettingsMonitor>();
builder.Services.AddHostedService(
    serviceProvider => serviceProvider.GetRequiredService<AppSettingsMonitor>());
// **2 要素認証をどこまで求めるか**（Issue #154）。**既定は任意。**
//
// **知らない値は落とす。** 黙って既定へ落ちると、必須にしたつもりで任意のまま動く。
var twoFactorPolicy = TwoFactorPolicy.Optional;
if (builder.Configuration[AdminAuthOptions.TwoFactorSetting] is { Length: > 0 } twoFactorSetting)
{
    if (!Enum.TryParse(twoFactorSetting, ignoreCase: true, out twoFactorPolicy)
        || !Enum.IsDefined(twoFactorPolicy))
    {
        throw new InvalidOperationException(
            $"{AdminAuthOptions.TwoFactorSetting} は required / optional / disabled のいずれかにする"
            + $"（今の値: {twoFactorSetting}）");
    }
}

var adminAuthOptions = new AdminAuthOptions { TwoFactor = twoFactorPolicy };
builder.Services.AddSingleton(adminAuthOptions);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<AdminAuthenticator>();
builder.Services.AddSingleton<AdminPasswordSignInPolicy>();

// **管理画面のパスキー（WebAuthn）**（Issue #1082。親 Core#213）。**既定は無効**（QUESTIONNAIRE_ADMIN_PASSKEY）。
// 有効なのに RP ID・Origin（_RPID・_ORIGINS）が未設定・空なら、ここで足りない設定名を挙げて起動を止める。
// **Host ヘッダーから補わない**（偽装されると攻撃者の値になる）。無効の間は検証しない。
// **経路は常に登録し、無効な間は各入口が 404 を返す**（Core.Web。既存の行は消さない）
var passkeyOptions = AdminPasskeySettings.FromConfiguration(builder.Configuration, adminAuthOptions.Issuer);
builder.Services.AddSingleton<IAdminPasskeyStore>(serviceProvider => new AdminPasskeyStore(
    serviceProvider.GetRequiredService<IDbConnectionFactory>(),
    serviceProvider.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<IAdminPasskeyChallengeStore>(serviceProvider => new AdminPasskeyChallengeStore(
    serviceProvider.GetRequiredService<IDbConnectionFactory>(),
    serviceProvider.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<IPasskeyCredentialStore, PasskeyCredentialStoreAdapter>();
builder.Services.AddSingleton<IPasskeyChallengeStore, PasskeyChallengeStoreAdapter>();
builder.Services.AddSingleton<IPasskeyAccounts, PasskeyAccountsAdapter>();
builder.Services.AddSingleton<IPasskeyAuditSink, PasskeyAuditSink>();
builder.Services.AddSingleton<IAdminPasskeyHost, AdminPasskeyHost>();
builder.Services.AddAdminPasskeys(passkeyOptions);

// **外部設定だけで有効にしている従来構成は、起動時の検証も保つ。**
// 書き間違いを 500 応答になるまで見つけられない構成へ後退させない。
_ = SamlOptions.FromConfiguration(builder.Configuration);

// **要求ごとに DB を読む。** 管理画面で変えた設定を再起動なしで反映する（Issue #254）。
// 外部設定に値があれば DB より優先し、動いている構成を更新で変えない。
builder.Services.AddSingleton<ISamlOptionsProvider, SamlOptionsProvider>();
builder.Services.AddSingleton<SamlAuthenticator>();
builder.Services
    .AddHttpClient("SamlMetadata", client => client.Timeout = TimeSpan.FromSeconds(10))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        // **転送先も検査せず追わない。** 内部アドレスへの迂回路にしない。
        AllowAutoRedirect = false,
        UseProxy = false,
        ConnectCallback = SamlMetadataConnection.ConnectAsync,
    });

// **Pleasanter のログインで管理画面へ入る**（Issue #464）。SAML と同じく、
// 外部設定 → DB → 既定値の順で要求ごとに読み、管理画面から再起動なしで変えられる。
// **外部設定の書き間違いは起動時に落とす**（有効・無効は DB 側と組み合わさるので、形だけ確かめる）
_ = PleasanterSsoOptions.FromValues(key =>
    key == PleasanterSsoOptions.EnabledKey ? null : builder.Configuration[key]);
if (builder.Configuration[PleasanterSsoOptions.EnabledKey] is { Length: > 0 } pleasanterSsoEnabled
    && !bool.TryParse(pleasanterSsoEnabled.Trim(), out _))
{
    throw new InvalidOperationException($"{PleasanterSsoOptions.EnabledKey} must be true or false.");
}
builder.Services.AddSingleton<IPleasanterSsoOptionsProvider, PleasanterSsoOptionsProvider>();
// **本人確認は Core.Web の検証器を使う**（Issue #706）。HttpClient（cookie を覚えない・転送を追わない・
// 時間切れは無限で、要求ごとに設定の値で掛ける）も Core.Web が一緒に登録する。
// ⚠️ **本アプリの値（鍵・ログのカテゴリ）は置き換える前のものをそのまま渡す**（PleasanterSessionVerification）
builder.Services.AddQuestionnairePleasanterSessionVerifier();
if (builder.Configuration.GetValue<bool>(SessionLinkVerifier.EnabledSetting))
{
    var tenantId = builder.Configuration.GetValue<int>(SessionLinkVerifier.TenantIdSetting);
    if (tenantId <= 0)
    {
        throw new InvalidOperationException($"{SessionLinkVerifier.TenantIdSetting} must be a positive tenant ID.");
    }

    builder.Services.AddSingleton<IPleasanterSessionVerifier>(services =>
        new SessionLinkVerifier(services.GetRequiredService<IHttpMessageHandlerFactory>(), tenantId));
}
builder.Services.AddSingleton<PleasanterSsoAuthenticator>();
builder.Services.AddSingleton<PleasanterSsoSessionRevalidator>();
builder.Services.AddSingleton<AdminUserService>();

// **管理 API の個人トークン（API キー）**（Issue #1025。親 #1012）。
// 表は本アプリの Data（AdminApiTokens。M0042）。**機能は既定で無効**（QUESTIONNAIRE_ADMIN_API_TOKENS）。
// 値の検証（AdminApiTokenService.ValidateAsync）を Bearer の認証スキーム（Admin.ApiToken。#1026）が呼ぶ
builder.Services.AddSingleton(AdminApiTokenOptions.FromConfiguration(builder.Configuration));
builder.Services.AddSingleton<IAdminApiTokenStore, AdminApiTokenStore>();
builder.Services.AddSingleton<AdminApiTokenService>();
// 枠（認証の失敗は IP ごとの別枠・トークン単位の枠。#1027）と、トークンの出来事の監査（認証の失敗・403・枠の超過）
builder.Services.AddSingleton(serviceProvider => new AdminApiTokenRateGate(
    serviceProvider.GetService<ISharedRateLimitStore>(),
    serviceProvider.GetRequiredService<ILogger<AdminApiTokenRateGate>>()));
builder.Services.AddSingleton<AdminApiTokenAuditor>();

// SAML の管理者が API キーを発行する前の強制再認証（ForceAuthn。Issue #1034）。
// 途中の状態と発行 1 回分の許可は、使い捨ての置き場に預ける。複数のプロセスでは共有状態の Redis を使う
if (sharedStateOptions.UseRedis)
{
    builder.Services.AddSingleton<IAdminReauthStateStore, RedisAdminReauthStateStore>();
}
else
{
    builder.Services.AddSingleton<IAdminReauthStateStore, MemoryAdminReauthStateStore>();
}

builder.Services.AddSingleton<SamlReauthService>();

// ---- bot 対策 --------------------------------------------------------------
// **外部の CAPTCHA を使わない**（_documents/非機能設計.md 1 章）。
// 完全匿名を掲げている以上、回答者の IP や操作の癖を第三者へ送れない。
// 代わりに送信チケット・最短時間・ハニーポットを重ねる（Services/SubmissionGuard.cs）
var submissionGuardOptions = new SubmissionGuardOptions
{
    // **切れるのは検証環境のため。** 本番で切らないこと
    Enabled = !string.Equals(
        builder.Configuration["QUESTIONNAIRE_BOT_MITIGATION"], "off", StringComparison.OrdinalIgnoreCase),
    MinimumElapsed = TimeSpan.FromSeconds(
        int.TryParse(builder.Configuration["QUESTIONNAIRE_SUBMIT_MIN_SECONDS"], out var minSeconds)
            ? minSeconds
            : 3),
    Lifetime = TimeSpan.FromHours(
        int.TryParse(builder.Configuration["QUESTIONNAIRE_SUBMIT_TICKET_HOURS"], out var ticketHours)
            ? ticketHours
            : 24),
};

builder.Services.AddSingleton(submissionGuardOptions);

// 検索用トークンは送信チケットと鍵の派生も版も別（検索に送信権限を持たせない）
builder.Services.AddSingleton(serviceProvider => new LookupSessionTokens(
    secretKey,
    serviceProvider.GetRequiredService<LookupPublicOptions>(),
    serviceProvider.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton(serviceProvider => new SubmissionGuard(
    secretKey, submissionGuardOptions, serviceProvider.GetRequiredService<TimeProvider>()));

// **既定は厳しく。** 緩めるのは検証環境だけにすること。
// 端から端まで通す試験は 1 つの IP から大量に叩くので、既定のままだと自分で枠を使い切る
builder.Services
    // ⚠️ **既定の認証スキームも Admin.Auto（Authorization: Bearer があれば Bearer、無ければ Session）。**
    // Session のままだと、要求の先頭の認証が Bearer の要求でも cookie を読んでしまう（#1026）
    .AddAuthentication(AdminAuthSchemes.Auto)
    .AddPolicyScheme(AdminAuthSchemes.Auto, displayName: null, options =>
        options.ForwardDefaultSelector = context => AdminApiTokenAuthentication.UsesBearer(context.Request)
            ? AdminAuthSchemes.ApiToken
            : AdminAuthSchemes.Session)
    .AddScheme<AuthenticationSchemeOptions, AdminApiTokenAuthenticationHandler>(AdminAuthSchemes.ApiToken, null)
    .AddCookie(AdminAuthSchemes.Session, options =>
    {
        AdminAuthSchemes.Configure(options, "q.admin", AdminAuthSchemes.SessionLifetime);

        // **止めた管理者を、その場で追い出す。** cookie は 8 時間有効なので、
        // これが無いと止めたのに最大 8 時間は操作できてしまう
        options.Events.OnValidatePrincipal = AdminSessionGuard.ValidateAsync;
    })
    .AddCookie(AdminAuthSchemes.Pending, options => AdminAuthSchemes.Configure(
        options, "q.admin.pending", AdminAuthSchemes.PendingLifetime))
    .AddCookie(AdminAuthSchemes.Reenroll, options => AdminAuthSchemes.Configure(
        options, "q.admin.reenroll", AdminAuthSchemes.ReenrollLifetime));

builder.Services.Configure<CookieAuthenticationOptions>(
    AdminAuthSchemes.Pending,
    options => options.Events.OnValidatePrincipal = AdminSessionGuard.ValidatePendingAsync);
builder.Services.Configure<CookieAuthenticationOptions>(
    AdminAuthSchemes.Reenroll,
    options => options.Events.OnValidatePrincipal = AdminSessionGuard.ValidateReenrollAsync);

// **認可の要求は 1 種類。** セッションは役割の権限、トークンは口の許可宣言＋実効の権限で判定する
// （AdminPermissionAuthorizationHandler）。**全ポリシーが Admin.Auto を見る**ので、Bearer がある要求は
// どのポリシーでも cookie を評価しない。群のポリシーへ Bearer を足す形にはしない（#1026）
builder.Services.AddSingleton<IAuthorizationHandler, AdminPermissionAuthorizationHandler>();
builder.Services.AddAuthorization(options =>
{
    // **ログイン済み（2 要素まで通った状態）だけを通す。**
    // 途中状態の cookie では何も操作させない。**トークンは通さない**（Permission = null）
    options.AddPolicy(AdminAuthSchemes.SessionPolicy, policy => policy
        .AddAuthenticationSchemes(AdminAuthSchemes.Auto)
        .RequireAuthenticatedUser()
        .AddRequirements(new AdminPermissionRequirement(null)));

    // **他人に触れるのは特権管理者だけ**（_documents/非機能設計.md 1 章）。トークンは通さない
    options.AddPolicy(AdminAuthSchemes.AdministratorPolicy, policy => policy
        .AddAuthenticationSchemes(AdminAuthSchemes.Auto)
        .RequireAuthenticatedUser()
        .AddRequirements(new AdminPermissionRequirement(null))
        .RequireRole(nameof(AdminRole.Administrator)));

    // **操作は権限で要求する**（Issue #160）。
    //
    // **権限は cookie へ焼かない。** 役割の claim から、その都度対応表を引く。
    // 焼くと、役割を変えても再ログインまで効かない。
    foreach (var permission in AdminPermissions.All)
    {
        options.AddPolicy(AdminPermissions.PolicyOf(permission), policy => policy
            .AddAuthenticationSchemes(AdminAuthSchemes.Auto)
            .RequireAuthenticatedUser()
            .AddRequirements(new AdminPermissionRequirement(permission)));
    }
});

// **送信ワーカーは .Web に同居させる**（_documents/アプリケーション設計.md 8 章）。
// Azure App Service では別プロセス常駐の手段が限られるため。**Always On を有効にすること**
var responseSenderOptions = ResponseSenderOptions.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(responseSenderOptions);
builder.Services.AddSingleton<ResponseSender>();
builder.Services.AddHostedService<ResponseSenderHostedService>();
builder.Services.AddSingleton<AssetHistorySender>();
builder.Services.AddHostedService<AssetHistorySenderHostedService>();

// **メールの送信ワーカー**（Issue #189）。メール設定の変更へ再起動なしで追従できるよう常駐する。
// 回答の送信ワーカーとは別に動く。**メールが詰まっても回答は送られ、
// 回答が詰まってもメールは出る。** どちらかの不調がもう一方を止めない
builder.Services.AddSingleton<IMailOutbox, MailOutbox>();
// ⚠️ **宛先も本文も暗号化して置く。** 完全匿名の前提で、個人を指す値が
// DB に載る唯一の場所（Issue #189）
builder.Services.AddSingleton<IMailPayloadProtector, MailPayloadProtector>();

// **自動返信は、メールが無効でも組み立てられる形にしておく。**
// 有効になっていなければ積まずに記録だけ残す（設定だけ済ませて気付かない事故を防ぐ）
// **再編集リンクのトークン**（Issue #202）。
// ⚠️ **回答本体のトークンをメールへ載せないための表。** 漏れても失効させられる
builder.Services.AddSingleton<IResponseEditTokenStore, ResponseEditTokenStore>();
builder.Services.AddSingleton<AutoReplyDispatcher>();
builder.Services.AddSingleton<AutoReplyTestMailer>();
builder.Services.AddSingleton<IMailSettingsProvider, MailSettingsProvider>();
builder.Services.AddSingleton<MailSettingsTestMailer>();
// **招待を本人へ直接送る**（Issue #189）。手渡しの途中で漏れる経路を減らす。
// **送れない構成でも招待は出せる**（画面の URL は今までどおり返る）
builder.Services.AddSingleton<AdminInvitationMailer>();

// **送信直前に設定を読み直す。** Web で保存した値は同じ設定プロバイダーを通じて
// 同居ワーカーへ最大 30 秒で届き、再起動なしで送信方式も切り替わる。
builder.Services.AddSingleton<IMailTransport, DynamicMailTransport>();
builder.Services.AddSingleton(MailSenderOptions.FromConfiguration(builder.Configuration));
builder.Services.AddSingleton<MailSender>();
builder.Services.AddHostedService<MailSenderHostedService>();
builder.Services.AddSingleton(ResponseNotificationMailerOptions.FromConfiguration(builder.Configuration));
builder.Services.AddSingleton<ResponseNotificationMailer>();
builder.Services.AddHostedService<ResponseNotificationMailerHostedService>();

// **設定したときだけ監視の口を生やす。** 既定で外部から DB の状態を読める口を作らない。
var monitoringTokenValue = builder.Configuration[MonitoringToken.Setting];
MonitoringToken? monitoringToken = string.IsNullOrWhiteSpace(monitoringTokenValue)
    ? null
    : new MonitoringToken(monitoringTokenValue);
if (monitoringToken is not null)
{
    builder.Services.AddSingleton(serviceProvider => new MonitoringService(
        provider,
        connectionString,
        serviceProvider.GetRequiredService<IResponseOutbox>(),
        serviceProvider.GetRequiredService<IMonitoringStore>(),
        serviceProvider.GetRequiredService<IMailOutbox>(),
        serviceProvider.GetRequiredService<IMailSettingsProvider>(),
        serviceProvider.GetRequiredService<TimeProvider>()));
}

// **どの設定ファイルを読んだかを記録に残す**（Issue #158）。
// **optional なので、置き場を間違えても黙って既定で動いてしまう。**
// 「読めているつもりで読めていない」を起動時に見せる
builder.Services.AddHostedService(serviceProvider => new ParameterFilesReport(
    serviceProvider.GetRequiredService<IConfiguration>(),
    serviceProvider.GetRequiredService<ILogger<ParameterFilesReport>>()));

// **管理操作の記録は放っておくと増え続ける**（_documents/データモデル設計.md）。
// 期限を過ぎた分を消す係を常駐させる。**既定は 365 日残す**
var auditLogRetentionOptions =
    AuditLogRetentionOptions.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(auditLogRetentionOptions);
builder.Services.AddHostedService<AuditLogRetentionService>();

// ---- レート制限 ------------------------------------------------------------
// **DB へ書く前に効かせる。** 書いてから弾いても消費は起きている
// （_documents/非機能設計.md 1 章）
builder.Services.AddRateLimiter();
builder.Services
    .AddOptions<RateLimiterOptions>()
    .Configure<IServiceProvider, ILoggerFactory>((options, serviceProvider, loggerFactory) =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    var sharedRateLimits = serviceProvider.GetService<ISharedRateLimitStore>();
    var settings = serviceProvider.GetRequiredService<AppSettingsMonitor>();
    var rateLimitLogger = loggerFactory.CreateLogger("SharedRateLimit");

    // **複数の軸で掛ける。** 1 つの軸だけでは抜けられる
    options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
        PartitionedRateLimiter.Create<HttpContext, string>(context =>
        {
            // **本文画像とビルド成果物は 1 画面で複数要求される。**
            // 通常 API の 60 件枠を食わせると、同じ NAT 配下の回答者が
            // 数人開いただけでフォーム本体まで止まる（Issue #316）
            var isAsset = RateLimitPartitions.IsBulkAsset(context.Request.Path);
            var address = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var kind = isAsset ? "asset" : "api";
            return RateLimitPartitions.FixedWindow(
                $"{address}|{kind}",
                "request",
                settings.GetInt32(isAsset
                    ? "QUESTIONNAIRE_ASSET_REQUESTS_PER_MIN"
                    : "QUESTIONNAIRE_REQUESTS_PER_MIN"),
                TimeSpan.FromMinutes(1),
                sharedRateLimits,
                rateLimitLogger);
        }),
        PartitionedRateLimiter.Create<HttpContext, string>(context =>
            // ⚠️ **publicId を持たない要求はこの段で数えない**（Issue #311）。
            // 経路の値は UseRouting が利用者のミドルウェアより前に入るため、ここで取れる
            RateLimitPartitions.Survey(
                context.Request.RouteValues["publicId"]?.ToString(),
                settings.GetInt32("QUESTIONNAIRE_FORM_REQUESTS_PER_MIN"),
                TimeSpan.FromMinutes(1),
                sharedRateLimits,
                rateLimitLogger)));

    // **回答の送信だけ別枠にする。** 書き込みは読み取りより高くつくので、
    // 画面を開くだけの要求と同じ枠で数えない。
    // **NAT の内側から大勢が答えることがある**ので、締めすぎないこと
    options.AddPolicy(FormEndpoints.SubmitRateLimitPolicy, context =>
        RateLimitPartitions.FixedWindow(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            "submit",
            settings.GetInt32("QUESTIONNAIRE_SUBMITS_PER_MIN"),
            TimeSpan.FromMinutes(1),
            sharedRateLimits,
            rateLimitLogger));

    // **ログインの試行だけは別枠で厳しくする。**
    // 全体の枠に紛れさせると、1 分に 60 回の総当たりが通ってしまう。
    //
    // **回数を設定で変えられるようにしてある。** 検証環境では端から端まで通す試験が
    // 既定の枠を使い切ってしまうため。**本番では既定のまま使うこと**
    options.AddPolicy(AdminAuthSchemes.LoginRateLimitPolicy, context =>
        RateLimitPartitions.FixedWindow(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            "login",
            settings.GetInt32("QUESTIONNAIRE_LOGIN_ATTEMPTS_PER_5MIN"),
            TimeSpan.FromMinutes(5),
            sharedRateLimits,
            rateLimitLogger));

    // **Pleasanter のログインの確認は別枠にする**（Issue #464）。
    // 画面は Pleasanter でのログインを待つ間この入口を繰り返し呼ぶため、
    // ログインの試行の枠に混ぜると数十秒で使い切り、合言葉のログインまで止まる
    options.AddPolicy(AdminPleasanterSsoEndpoints.CheckRateLimitPolicy, context =>
        RateLimitPartitions.FixedWindow(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            "pleasanter-sso",
            AdminPleasanterSsoEndpoints.CheckRequestsPer5Minutes,
            TimeSpan.FromMinutes(5),
            sharedRateLimits,
            rateLimitLogger));

    // **救済トークンは合言葉と同じ上限値の専用枠にする。**
    // 通常の管理画面表示で枠を消費せず、救済への攻撃で通常ログインまで妨害されないため。
    options.AddPolicy(AdminAuthSchemes.RescueRateLimitPolicy, context =>
        context.Request.Query.ContainsKey("rescue")
            ? RateLimitPartitions.FixedWindow(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                "admin-rescue",
                settings.GetInt32("QUESTIONNAIRE_LOGIN_ATTEMPTS_PER_5MIN"),
                TimeSpan.FromMinutes(5),
                sharedRateLimits,
                rateLimitLogger)
            : RateLimitPartition.GetNoLimiter("admin-page"));

    // **試し送信は 1 分に 3 通まで。** 任意の宛先へは送れないが、
    // 管理者本人のメールボックスや送信基盤を連打で埋めさせない。
    options.AddPolicy(AdminAutoReplyEndpoints.TestSendRateLimitPolicy, context =>
        RateLimitPartitions.FixedWindow(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            "auto-reply-test-send",
            3,
            TimeSpan.FromMinutes(1),
            sharedRateLimits,
            rateLimitLogger));
});

var app = builder.Build();

var runtimeSettings = app.Services.GetRequiredService<AppSettingsMonitor>();
runtimeSettings.Register(snapshot =>
{
    static int Integer(AppSettingsSnapshot current, string key) =>
        int.Parse(current[key], System.Globalization.CultureInfo.InvariantCulture);

    auditLogRetentionOptions.RetentionDays =
        Integer(snapshot, AuditLogRetentionOptions.RetentionDaysKey);
    auditLogRetentionOptions.DeadLetterRetentionDays =
        Integer(snapshot, AuditLogRetentionOptions.DeadLetterRetentionDaysKey);
    auditLogRetentionOptions.NotificationRetentionDays =
        Integer(snapshot, AuditLogRetentionOptions.NotificationRetentionDaysKey);
    auditLogRetentionOptions.AttachmentRejectionRetentionDays =
        Integer(snapshot, AuditLogRetentionOptions.AttachmentRejectionRetentionDaysKey);

    responseSenderOptions.MaxSendsPerMinute =
        Integer(snapshot, ResponseSenderOptions.MaxSendsPerMinuteKey);
    backlogGuardOptions.PerSurveyLimit =
        Integer(snapshot, BacklogGuardOptions.PerSurveyLimitKey);
    backlogGuardOptions.TotalLimit =
        Integer(snapshot, BacklogGuardOptions.TotalLimitKey);

    attachmentOptions.MaxFileSizeBytes =
        Integer(snapshot, "QUESTIONNAIRE_ATTACHMENT_MAXFILESIZEBYTES");
    attachmentOptions.MaxFileCount =
        Integer(snapshot, "QUESTIONNAIRE_ATTACHMENT_MAXFILECOUNT");
    attachmentOptions.MaxTotalBytes =
        Integer(snapshot, "QUESTIONNAIRE_ATTACHMENT_MAXTOTALBYTES");
    attachmentOptions.AllowedExtensions =
        [.. snapshot["QUESTIONNAIRE_ATTACHMENT_ALLOWEDEXTENSIONS"]
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    assetOptions.MaxFileSizeBytes =
        Integer(snapshot, "QUESTIONNAIRE_ASSET_MAXFILESIZEBYTES");
    assetOptions.MaxFileCount =
        Integer(snapshot, "QUESTIONNAIRE_ASSET_MAXFILECOUNT");
    assetOptions.AllowedExtensions =
        [.. snapshot["QUESTIONNAIRE_ASSET_ALLOWEDEXTENSIONS"]
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    scriptConverterOptions.TimeLimit = TimeSpan.FromMilliseconds(
        Integer(snapshot, ScriptConverterOptions.TimeLimitKey));
    scriptConverterOptions.MemoryLimitBytes =
        Integer(snapshot, ScriptConverterOptions.MemoryLimitKey);
    scriptConverterOptions.RecursionLimit =
        Integer(snapshot, ScriptConverterOptions.RecursionLimitKey);

    attachmentOptions.VirusScan.ClamAvTimeout = TimeSpan.FromSeconds(
        Integer(snapshot, "QUESTIONNAIRE_VIRUSSCAN_TIMEOUTSECONDS"));
    attachmentOptions.VirusScan.DefenderResultTimeout = TimeSpan.FromSeconds(
        Integer(snapshot, "QUESTIONNAIRE_VIRUSSCAN_DEFENDER_RESULTTIMEOUTSECONDS"));

    app.Services.GetRequiredService<PleasanterDateTime>()
        .SetTimeZone(snapshot[AppSettingsProvider.PleasanterTimeZoneKey]);

    var mailSender = app.Services.GetService<MailSenderOptions>();
    if (mailSender is not null)
    {
        mailSender.MaxSendsPerMinute =
            Integer(snapshot, MailSenderOptions.MaxSendsPerMinuteKey);
    }

    var notificationOptions = app.Services.GetService<ResponseNotificationMailerOptions>();
    if (notificationOptions is not null)
    {
        notificationOptions.DigestInterval = TimeSpan.FromMinutes(
            Integer(snapshot, ResponseNotificationMailerOptions.DigestIntervalMinutesKey));
    }
});

if (transportSecurity.AllowInsecure)
{
    // **英語で書く。** Azure の Kudu の Debug console で日本語が化ける（Issue #225）
    app.Logger.LogWarning(
        "Insecure HTTP mode is enabled by QUESTIONNAIRE_ALLOW_INSECURE. "
        + "HTTPS redirection and HSTS are disabled. "
        + "Use this mode only in a closed network because passwords are sent in plaintext "
        + "and SAML may not work.");
}

if (pathBase.IsConfigured)
{
    // **英語で書く。** Azure の Kudu の Debug console で日本語が化ける（Issue #225）
    app.Logger.LogInformation(
        "Path base is set to {PathBase} by QUESTIONNAIRE_PATH_BASE. "
        + "Requests outside this path return 404 except /healthz and /ready.",
        pathBase.Value.Value);
}

if (usesSqlite)
{
    // **英語で書く。** Azure の Kudu の Debug console で日本語が化ける（Issue #225）
    app.Logger.LogWarning(
        "SQLite mode is enabled by QUESTIONNAIRE_DB_PROVIDER=Sqlite. "
        + "Use SQLite only for simple setup and debugging, not for production. "
        + "Pleasanter cannot share this database.");
}

if (maintenanceOptions.EnvironmentEnabled)
{
    // **HTTP 平文運用と SQLite と同じ場所・同じ英語で警告する。**
    // Azure の Kudu の Debug console で日本語が化ける（Issue #225）
    app.Logger.LogWarning(
        "Maintenance mode is enabled by QUESTIONNAIRE_MAINTENANCE_MODE. "
        + "Public forms and Pleasanter delivery workers are stopped. "
        + "This mode cannot be disabled from the administration screen.");
}

// **アンケートごとには出し分けない。** 出し分けるには、回答画面の HTML を返す時点で
// DB を引くことになり、**ヘッダの違いから公開 ID の実在が分かってしまう**
// （`_documents/非機能設計.md` 1 章「識別子の秘匿」）。
//
// **リバースプロキシ配下でも本当の送信元 IP を見る。** レート制限が効かなくなるため。
// 転送ヘッダを無条件には信じず、運用者が指定した Ingress の CIDR だけを追加する。
var forwardedHeadersOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
};
foreach (var network in ForwardedProxyNetworks.Parse(
             builder.Configuration[ForwardedProxyNetworks.Setting]))
{
    forwardedHeadersOptions.KnownIPNetworks.Add(network);
}
app.UseForwardedHeaders(forwardedHeadersOptions);

// **サブパスを剥がしてから経路を照合する**（Issue #465）。
// ⚠️ **`UseRouting` を明示する。** 書かないと WebApplication がパイプラインの先頭に
// 自動で入れ、**サブパスを剥がす前の Path で経路を照合してしまう。**
// これより後ろ（レート制限・認証・認可）は、今までどおり経路の値と口の宣言を読める
app.UseQuestionnairePathBase(pathBase);
app.UseRouting();

// **転送ヘッダから本当の送信元へ直した後で照合する。**
// 先に置くと、リバースプロキシ配下では全要求がプロキシ自身の IP に見える。
app.UseEndpointNetworkRestrictions(endpointNetworkRestrictions);

// **回答者側だけを止める。** 管理画面と `/api/admin` は解除のため常に通す。
// `/healthz` と `/ready` も対象外。メンテナンスはプロセスや DB の異常ではなく、
// readiness を落とすと Kubernetes が Pod を再起動し続けて管理操作まで不安定になる。
app.Use(async (context, next) =>
{
    var isFormApi = context.Request.Path.StartsWithSegments(
        "/api/forms",
        StringComparison.OrdinalIgnoreCase);
    var isFormPage = context.Request.Path.StartsWithSegments(
        "/f",
        StringComparison.OrdinalIgnoreCase);
    if (!isFormApi && !isFormPage)
    {
        await next();
        return;
    }

    // DB マイグレーション前は DB 側の状態を読めない。環境変数で止めている場合だけ、
    // DB に依存せずメンテナンス画面を返し、それ以外は後続の起動時ゲートへ任せる。
    var maintenance = context.RequestServices.GetRequiredService<MaintenanceMode>();
    if (!databaseStartupState.IsReady && !maintenance.EnvironmentEnabled)
    {
        await next();
        return;
    }

    var status = await maintenance.GetPublicStatusAsync(context.RequestAborted);
    if (!status.IsActive)
    {
        await next();
        return;
    }

    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
    context.Response.Headers.RetryAfter = "300";
    var message = MaintenanceMode.MessageOf(status, RequestLanguage.Of(context));
    if (isFormApi)
    {
        await context.Response.WriteAsJsonAsync(
            new { reason = "maintenance", message },
            context.RequestAborted);
        return;
    }

    var encoded = System.Text.Encodings.Web.HtmlEncoder.Default.Encode(message);
    context.Response.ContentType = "text/html; charset=utf-8";
    await context.Response.WriteAsync(
        $$"""
        <!doctype html>
        <html lang="{{RequestLanguage.Of(context)}}">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <title>{{encoded}}</title>
          <style>
            body { margin: 0; font-family: system-ui, sans-serif; background: #f5f7fa; color: #1d2939; }
            main { max-width: 42rem; margin: 12vh auto; padding: 2rem; background: #fff;
              border-radius: .75rem; box-shadow: 0 4px 18px rgb(16 24 40 / 12%); text-align: center; }
          </style>
        </head>
        <body><main><h1>{{encoded}}</h1></main></body>
        </html>
        """,
        context.RequestAborted);
});

// **DB スキーマが揃うまでは生存確認と readiness 以外へ通さない。**
// ロードバランサを経由しない直接アクセスでも、移行途中の表を読み書きさせない。
app.Use(async (context, next) =>
{
    if (!databaseStartupState.IsReady
        && !DatabaseStartupMigration.IsAvailableBeforeMigration(context.Request.Path))
    {
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return;
    }

    await next();
});

if (!app.Environment.IsDevelopment() && !transportSecurity.AllowInsecure)
{
    app.UseHsts();
    // Kubelet の HTTP probe は 3xx も成功と扱う。probe をリダイレクトすると、
    // DB 障害時の /ready=503 を見ずに 307 を成功扱いするため、この2経路だけ除外する。
    app.UseWhen(
        context => !string.Equals(context.Request.Path.Value, "/healthz", StringComparison.Ordinal)
            && !string.Equals(context.Request.Path.Value, "/ready", StringComparison.Ordinal),
        branch => branch.UseHttpsRedirection());
}

// **セキュリティヘッダを一式付ける**（_documents/非機能設計.md 1 章）。
// 埋め込み先だけは 30 秒 TTL の設定スナップショットから要求ごとに差し替える。
app.UseMiddleware<SecurityHeadersMiddleware>();

// **管理 API の状態を変える要求を、同一オリジンの画面からのものに限る**（Issue #907）。
// `SameSite=Strict` は同一サイト（登録可能なドメインが同じ別オリジン）を止められない。
// PathBase を剥がし、経路を照合した後・認証の前に置く（例外の経路は剥がした後の Path で見る）
app.UseMiddleware<AdminCsrfMiddleware>();

app.UseRateLimiter();

// **トークンの枠（Issue #1027）。順序は 全体の IP の枠（上） → 失敗の枠（認証の前に見る） → 認証 → トークンの枠（認証の後）**。
// 失敗の枠を超えた IP の Bearer の要求は、DB を引く前に 429。cookie の要求は対象にしない
app.UseMiddleware<AdminApiTokenFailureGateMiddleware>();

app.UseAuthentication();

// 認証の失敗を数えて監査へ残し、通ったトークンの枠を数える（DB へ書く前に 429）。認可の 403 も残す
app.UseMiddleware<AdminApiTokenLimitMiddleware>();
app.UseAuthorization();

// 回答画面（TypeScript + Vite + Svelte のビルド成果物）。
// **入口の HTML は静的ファイルとして返さない。** 配置先の経路を埋めてから返す（HtmlShell）。
// 下の `MapMethods("/", ...)` などの口が先に当たるので、UseStaticFiles は素の HTML を返さない

// **キャッシュの指示を必ず付ける**（Issue #425）。
//
// ⚠️ **付けないと、ブラウザが独自の判断で使い回す**（`Last-Modified` からの推測）。
// 実際に**作り直した画面が出ず、9/17 のものを 1 週間見続けた**（#421 と同じ根）。
//
// **入口の HTML と、中身を指す資産で扱いを分ける。**
//   - `admin.html` / `index.html` は**名前が変わらない**ので、毎回確かめさせる
//   - `/assets/` は**内容ハッシュ付きの名前**なので、長く持たせて構わない
//     （中身が変われば名前が変わり、取り直される）
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = StaticCachePolicy.Apply,
});

app.MapFormEndpoints();
app.MapLookupEndpoints();
app.MapAdminLookupEndpoints();
app.MapAnalyticsEndpoints();
app.MapAdminAuthEndpoints();
app.MapAdminSessionEndpoints();
// **パスキーの口は Core.Web が持つ**（経路は Core の仕様書 3.10.6）。ログインの 2 つの口と、パスワードを受ける再認証の口は、
// パスワードのログインと**同じ方針名**（admin-login）でレート制限を掛け、同じ IP の同じ枠を共有する（Issue #1082 の設計 2/4）。
// ⚠️ **監査フィルタ（AuditLogFilter）は掛けない。** 5 つのイベントは Core のサービスが IPasskeyAuditSink へ明示して書くので、二重に残さない
app.MapAdminPasskeyEndpoints(AdminCsrfGuard.ProtectedPrefix, AdminAuthSchemes.LoginRateLimitPolicy);
// **経路は常に登録し、無効な間は各入口が 404 にする。**
// ⚠️ **元は「有効なときだけ生やす」だった**（Issue #166。使わない構成で
// 認証の外の口を開けたままにしないため）が、**管理画面から設定を変えられるように
// した**ので、起動時に決めると変更のたびに再起動が要る。
// **無効な間は各入口が 404 を返すことで、外から見た姿は変わらない**
app.MapAdminSamlEndpoints(adminPath);
// **Pleasanter のログインも同じ**（Issue #464）。無効な間は確認の入口が 404 を返す
app.MapAdminPleasanterSsoEndpoints();
app.MapAdminSignInSettingsEndpoints();
app.MapAdminUserEndpoints();
app.MapAdminApiTokenEndpoints();
app.MapAdminSurveyEndpoints();
app.MapAdminNoteEndpoints();
app.MapAdminAutoReplyEndpoints();
app.MapAdminTemplateEndpoints();
app.MapAdminAuditLogEndpoints();
app.MapAdminOutboxEndpoints();
app.MapAdminNotificationEndpoints();
app.MapAdminMaintenanceEndpoints();
app.MapAdminSettingsEndpoints();
app.MapAdminVersionEndpoints(
    transportSecurity.AllowInsecure,
    usesSqlite,
    databaseStartupState);
if (monitoringToken is not null)
{
    app.MapMonitoringEndpoints(monitoringToken);
}

if (openApiExposure.Enabled)
{
    // **文書も画面も、ログイン済みの管理者にだけ返す**（Issue #1021）。
    // 未認証には 401 を返し、API の一覧を出さない（同梱アセットも含めて同じ認可）
    app.MapOpenApi().RequireAuthorization(AdminAuthSchemes.SessionPolicy);
    app.MapScalarApiReference((options, context) =>
    {
        // CDN の既定フォントと利用状況テレメトリーを止め、画面から第三者へ要求を出さない。
        // 「Try it」（Test Request）は出さない（Issue #1030。方針案 3.11 章）。
        // ブラウザ上のスクリプトからトークンを送らせず、定義の閲覧だけにする
        options.DisableDefaultFonts().DisableTelemetry().DisableAgent().HideTestRequestButton().WithNonce(
            context.Items[SecurityHeadersMiddleware.ScalarCspNonceKey] as string
            ?? throw new InvalidOperationException("Scalar の CSP nonce を設定できなかった"));
    }).RequireAuthorization(AdminAuthSchemes.SessionPolicy);
}

// **管理画面は別の入口。** 回答者へ管理画面のコードを配らない。
// 画面が組み立てる経路の基準を meta 要素へ埋めるため、素のファイルではなく差し替えた本文を返す（HtmlShell）。

// ⚠️ **ここは UseStaticFiles の設定を通らない**ので、キャッシュの指示を自分で付ける（Issue #425）
IResult AdminPage(
    HttpContext context,
    AdminPasswordSignInPolicy passwordSignIn,
    HtmlShell shell)
{
    context.Response.Headers.CacheControl = StaticCachePolicy.RevalidateValue;

    if (string.Equals(context.Request.Path.Value, adminPath.Path, StringComparison.Ordinal)
        && context.Request.Query.TryGetValue("rescue", out var rescue))
    {
        // **照合後は秘密を URL から落とす。** 履歴や次の要求の Referer に残し続けない。
        var granted = passwordSignIn.TryGrantRescue(
            context,
            rescue.Count == 1 ? rescue[0] : null);
        // **問い合わせ文字列は監査ログへ渡さない。** 成否だけを明示して残す。
        AuditNotes.RecordRead(context);
        AuditNotes.SetTarget(context, "AdminRescue", targetId: null);
        AuditNotes.Add(context, "result", granted ? "succeeded" : "failed");
        // **戻り先はサブパス込み。** Location はサブパスを自動では足さない
        return Results.Redirect(context.Request.PathBase.Add(adminPath.Path).ToUriComponent());
    }

    // **画面が置かれていないときは、今までどおり見つからないものとして返す。**
    return shell.Admin(context) is { } html
        ? Results.Content(html, "text/html; charset=utf-8")
        : Results.NotFound();
}

app.MapGet(adminPath.Path, AdminPage)
    .RequireRateLimiting(AdminAuthSchemes.RescueRateLimitPolicy)
    .AddEndpointFilter<AuditLogFilter>();
app.MapFallback($"{adminPath.Path}/{{**path}}", AdminPage);

// **Defender for Storage を使うときだけ受け口を生やす。**
// 使わない構成で認証の外の口を開けたままにしない
if (attachmentOptions.VirusScan is
    { Enabled: true, Provider: VirusScanProvider.DefenderForStorage } defenderOptions)
{
    app.MapMalwareScanEndpoints(defenderOptions.EventGridKey
        ?? throw new InvalidOperationException(
            "QUESTIONNAIRE_VIRUSSCAN_DEFENDER_EVENTGRIDKEY が設定されていない"
            + "（判定の受け口を守るパスワード。無いと誰でも『検出なし』を送り込める）"));
}

// **`/f/{publicId}` は画面側で解釈する。** サーバは同じ入口を返すだけ。
// 存在しない公開 ID でも同じ応答にして、総当たりで実在が分からないようにする
// 入口の HTML は配置先の経路を埋めてから返す（HtmlShell。Issue #465）。
// ⚠️ **ここは UseStaticFiles の設定を通らない**ので、キャッシュの指示を自分で付ける（Issue #425）
static IResult IndexPage(HttpContext context, HtmlShell shell)
{
    context.Response.Headers.CacheControl = StaticCachePolicy.RevalidateValue;
    return shell.Index(context) is { } html
        ? Results.Content(html, "text/html; charset=utf-8")
        : Results.NotFound();
}

app.MapFallback("/f/{**path}", IndexPage);

// **`/` だけ、設定があれば 302 で案内する**（Issue #967。`/index.html`・`/f/…` は変えない）。
// 宛先は設定から組み立てる（要求の値は使わない）。サイト内のパスは PathBase を足す。
// 宛先は運用側が変えられるので、キャッシュさせず毎回確かめさせる（入口の HTML と同じ指示）
IResult RootPage(HttpContext context, HtmlShell shell)
{
    if (!rootRedirect.IsConfigured)
    {
        return IndexPage(context, shell);
    }

    context.Response.Headers.CacheControl = StaticCachePolicy.RevalidateValue;
    return Results.Redirect(rootRedirect.Resolve(context.Request.PathBase));
}

app.MapMethods("/", [HttpMethods.Get, HttpMethods.Head], RootPage);
app.MapMethods($"/{HtmlShell.IndexFile}", [HttpMethods.Get, HttpMethods.Head], IndexPage);

// **管理画面の素の HTML は配らない。** 入口は設定した管理画面パスだけにする
app.MapMethods($"/{HtmlShell.AdminFile}", [HttpMethods.Get, HttpMethods.Head], () => Results.NotFound());

// 生存確認。**アンケートの情報を出さない**
app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }))
    .WithTags("生存確認")
    .DisableRateLimiting();

// 受付可能かの確認。Pleasanter が止まっても回答は DB に積んで再送できるため、
// **ここで見る依存先は本アプリの DB だけ。** 例外の中身は接続先や資格情報を
// 含み得るので応答へ出さない。
app.MapGet("/ready", async (CancellationToken cancellationToken) =>
{
    if (!databaseStartupState.IsReady)
    {
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }

    var failure = await QuestionnaireDatabase.Instance.Migrator.WaitForDatabaseAsync(
        provider,
        connectionString,
        TimeSpan.Zero,
        cancellationToken);

    return failure is null
        ? Results.Ok(new { status = "ready" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
})
    .WithTags("生存確認")
    .DisableRateLimiting();

await app.StartAsync();
try
{
    await DatabaseStartupMigration.RunAsync(
        builder.Configuration,
        provider,
        connectionString,
        databaseStartupState,
        app.Logger,
        app.Lifetime.ApplicationStopping);
    await PleasanterConfigurationReport.ReportAsync(
        app.Services.GetRequiredService<IAppSettingsProvider>(),
        app.Logger,
        app.Lifetime.ApplicationStopping);
    await app.WaitForShutdownAsync();
}
catch (OperationCanceledException) when (app.Lifetime.ApplicationStopping.IsCancellationRequested)
{
}
finally
{
    await app.StopAsync();
}

/// <summary>結合テストから参照するための入口。</summary>
public partial class Program;
