using VehicleVision.PleasanterTools.Questionnaire.Data;
using SessionLink = VehicleVision.PleasanterTools.SessionLink;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Services;

/// <summary>外部設定を優先し、残りを DB と既定値から組み立てた Pleasanter シングルサインオン設定。</summary>
public sealed record PleasanterSsoOptionsSnapshot(
    PleasanterSsoSettings Settings,
    PleasanterSsoSettingValues Values,
    IReadOnlySet<string> FixedKeys);

/// <summary>Pleasanter シングルサインオン設定を解決する（Issue #464）。</summary>
public interface IPleasanterSsoOptionsProvider
{
    Task<PleasanterSsoOptionsSnapshot> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>保存せずに、画面から来た値で組み立てる（接続の試験用）。</summary>
    /// <param name="forceEnabled">有効・無効の指定に関わらず、有効として組み立てる。</param>
    Task<PleasanterSsoOptionsSnapshot> PreviewAsync(
        PleasanterSsoSettingValues values,
        bool forceEnabled,
        CancellationToken cancellationToken = default);

    Task<PleasanterSsoOptionsSnapshot> SaveAsync(
        PleasanterSsoSettingValues values,
        CancellationToken cancellationToken = default);
}

/// <summary>外部設定 → DB → 既定値の順で設定を読む。**SAML と同じ順序。**</summary>
/// <remarks>
/// <para>
/// **外部設定に値がある項目は画面から変えられない**（固定項目）。DB の値は消さずに残すので、
/// 外部設定を外すと再び使われる。
/// </para>
/// <para>
/// **30 秒だけ覚える。** ログイン画面の状態取得と再検証が要求ごとに読むため、
/// 毎回 DB を引かない。保存した直後は覚えた値を捨てる（このインスタンスでは即時反映、
/// ほかのインスタンスでも 30 秒以内に反映）。
/// </para>
/// </remarks>
public sealed class PleasanterSsoOptionsProvider(
    IConfiguration configuration,
    IPleasanterSsoSettingStore store,
    TimeProvider timeProvider,
    ILogger<PleasanterSsoOptionsProvider> logger) : IPleasanterSsoOptionsProvider
{
    /// <summary>覚えておく長さ。<see cref="AppSettingsProvider.CacheLifetime"/> とそろえる。</summary>
    public static readonly TimeSpan CacheLifetime = AppSettingsProvider.CacheLifetime;

    private static readonly SessionLink.PleasanterSsoOptionKeys Keys = PleasanterSsoDefaults.Keys;

    private static readonly (string Key, Func<PleasanterSsoSettingValues, string?> Read)[] Fields =
    [
        (Keys.AllowedDeptIdsKey, values => values.AllowedDeptIds),
        (Keys.AllowedGroupIdsKey, values => values.AllowedGroupIds),
        (Keys.EnabledKey, values => values.Enabled),
        (Keys.InternalBaseUrlKey, values => values.InternalBaseUrl),
        (Keys.LoginUrlKey, values => values.LoginUrl),
        (Keys.LogoutUrlKey, values => values.LogoutUrl),
        (Keys.CookieNamesKey, values => values.CookieNames),
        (Keys.UnknownUserKey, values => values.UnknownUser),
        (Keys.RegisterRoleKey, values => values.RegisterRole),
        (Keys.RevalidateMinutesKey, values => values.RevalidateMinutes),
        (Keys.TimeoutSecondsKey, values => values.TimeoutSeconds),
    ];

    private CacheEntry? cache;

    public async Task<PleasanterSsoOptionsSnapshot> GetAsync(
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        if (Volatile.Read(ref cache) is { } cached && cached.ExpiresAt > now)
        {
            return cached.Snapshot;
        }

        var database = await store.GetAsync(cancellationToken).ConfigureAwait(false);
        PleasanterSsoOptionsSnapshot snapshot;
        try
        {
            snapshot = Resolve(database);
        }
        catch (InvalidOperationException exception)
        {
            // **読めない設定では通さない（無効として扱う）。** 保存時に検証しているので、
            // ここへ来るのは DB を直接書き換えたときなど。**管理画面ごと 500 にはしない**
            logger.LogError(
                exception,
                "Pleasanter のシングルサインオン設定を読めないため、無効として扱います。");
            snapshot = new PleasanterSsoOptionsSnapshot(
                PleasanterSsoSettings.Disabled,
                database,
                Fields.Where(field => configuration[field.Key] is not null)
                    .Select(field => field.Key)
                    .ToHashSet(StringComparer.Ordinal));
        }

        Volatile.Write(ref cache, new CacheEntry(snapshot, now + CacheLifetime));
        return snapshot;
    }

    public async Task<PleasanterSsoOptionsSnapshot> PreviewAsync(
        PleasanterSsoSettingValues values,
        bool forceEnabled,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);

        var current = await store.GetAsync(cancellationToken).ConfigureAwait(false);
        return Resolve(Merge(values, current), forceEnabled);
    }

    public async Task<PleasanterSsoOptionsSnapshot> SaveAsync(
        PleasanterSsoSettingValues values,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);

        var current = await store.GetAsync(cancellationToken).ConfigureAwait(false);
        var saved = Merge(values, current);

        // **保存前に有効な設定か確かめる。** 壊れた値を DB へ残して認証を止めない。
        var snapshot = Resolve(saved);
        await store.SaveAsync(saved, cancellationToken).ConfigureAwait(false);
        Volatile.Write(ref cache, new CacheEntry(snapshot, timeProvider.GetUtcNow() + CacheLifetime));
        return snapshot;
    }

    /// <summary>固定項目は DB の現在値を残し、それ以外を画面の値で置き換える。</summary>
    private PleasanterSsoSettingValues Merge(
        PleasanterSsoSettingValues requested,
        PleasanterSsoSettingValues current) => new()
        {
            AllowedDeptIds = Mutable(Keys.AllowedDeptIdsKey, requested.AllowedDeptIds, current.AllowedDeptIds),
            AllowedGroupIds = Mutable(Keys.AllowedGroupIdsKey, requested.AllowedGroupIds, current.AllowedGroupIds),
            Enabled = Mutable(Keys.EnabledKey, requested.Enabled, current.Enabled),
            InternalBaseUrl = Mutable(
                Keys.InternalBaseUrlKey, requested.InternalBaseUrl, current.InternalBaseUrl),
            LoginUrl = Mutable(Keys.LoginUrlKey, requested.LoginUrl, current.LoginUrl),
            LogoutUrl = Mutable(Keys.LogoutUrlKey, requested.LogoutUrl, current.LogoutUrl),
            CookieNames = Mutable(
                Keys.CookieNamesKey, requested.CookieNames, current.CookieNames),
            UnknownUser = Mutable(
                Keys.UnknownUserKey, requested.UnknownUser, current.UnknownUser),
            RegisterRole = Mutable(
                Keys.RegisterRoleKey, requested.RegisterRole, current.RegisterRole),
            RevalidateMinutes = Mutable(
                Keys.RevalidateMinutesKey, requested.RevalidateMinutes, current.RevalidateMinutes),
            TimeoutSeconds = Mutable(
                Keys.TimeoutSecondsKey, requested.TimeoutSeconds, current.TimeoutSeconds),
        };

    private PleasanterSsoOptionsSnapshot Resolve(
        PleasanterSsoSettingValues database,
        bool forceEnabled = false)
    {
        var fixedKeys = Fields
            .Where(field => configuration[field.Key] is not null)
            .Select(field => field.Key)
            .ToHashSet(StringComparer.Ordinal);

        string? ValueOf(string key) =>
            configuration[key] ?? Fields.First(field => field.Key == key).Read(database);

        static string OrDefault(string? value, string defaultValue) =>
            string.IsNullOrWhiteSpace(value) ? defaultValue : value;

        var effective = new PleasanterSsoSettingValues
        {
            AllowedDeptIds = ValueOf(Keys.AllowedDeptIdsKey) ?? string.Empty,
            AllowedGroupIds = ValueOf(Keys.AllowedGroupIdsKey) ?? string.Empty,
            Enabled = forceEnabled ? "true" : OrDefault(ValueOf(Keys.EnabledKey), "false"),
            InternalBaseUrl = ValueOf(Keys.InternalBaseUrlKey) ?? string.Empty,
            LoginUrl = ValueOf(Keys.LoginUrlKey) ?? string.Empty,
            LogoutUrl = ValueOf(Keys.LogoutUrlKey) ?? string.Empty,
            CookieNames = OrDefault(
                ValueOf(Keys.CookieNamesKey), SessionLink.PleasanterSsoOptions.DefaultCookieName),
            UnknownUser = OrDefault(
                ValueOf(Keys.UnknownUserKey), nameof(SessionLink.PleasanterSsoUnknownUserPolicy.Reject)),
            RegisterRole = OrDefault(ValueOf(Keys.RegisterRoleKey), nameof(AdminRole.Editor)),
            RevalidateMinutes = OrDefault(
                ValueOf(Keys.RevalidateMinutesKey),
                SessionLink.PleasanterSsoAdminSettings.DefaultRevalidateMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            TimeoutSeconds = OrDefault(
                ValueOf(Keys.TimeoutSecondsKey),
                PleasanterSsoDefaults.DefaultTimeoutSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        };

        return new PleasanterSsoOptionsSnapshot(Read(effective), effective, fixedKeys);
    }

    /// <summary>
    /// SessionLink が値を読んで検証する（読み取りは本アプリに持たない）。
    /// **本人確認の項目は有効のときだけ読む**（内部 URL が常に必須のため）。
    /// </summary>
    /// <exception cref="InvalidOperationException">設定の誤り。</exception>
    internal PleasanterSsoSettings Read(PleasanterSsoSettingValues effective) => ReadValues(
        key => key == Keys.AllowInternalHttpKey ? configuration[key] : ReadEffective(effective)(key));

    /// <summary>外部設定と値から、SessionLink で設定を読む。</summary>
    internal static PleasanterSsoSettings ReadValues(Func<string, string?> valueOf) =>
        AuthenticationOptionsAdapter.ReadSso(() =>
        {
            var admin = SessionLink.PleasanterSsoAdminSettings.FromValues(
                valueOf,
                PleasanterSsoDefaults.SettingPrefix,
                PleasanterSsoDefaults.RegisterRoles,
                AuthenticationOptionsAdapter.DefaultRegisterRole);
            var verification = admin.Enabled
                ? SessionLink.PleasanterSsoOptions.FromValues(
                    valueOf, PleasanterSsoDefaults.SettingPrefix, PleasanterSsoDefaults.OwnCookiePrefix)
                : null;
            return new PleasanterSsoSettings(admin, verification);
        });

    /// <summary>SessionLink へ値を渡す。**Fields に無い名前は未指定として返す。**</summary>
    /// <remarks>
    /// ログインボタンの表示名（<c>BUTTONLABEL</c>）は、固定の文言にしたため（Issue #1079）渡さない。
    /// </remarks>
    private static Func<string, string?> ReadEffective(PleasanterSsoSettingValues effective) =>
        key => Fields.FirstOrDefault(field => field.Key == key).Read?.Invoke(effective);

    private string? Mutable(string key, string? requested, string? current) =>
        configuration[key] is null ? requested?.Trim() : current;

    private sealed record CacheEntry(PleasanterSsoOptionsSnapshot Snapshot, DateTimeOffset ExpiresAt);
}
