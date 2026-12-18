using VehicleVision.PleasanterTools.Questionnaire.Data;
using SessionLink = VehicleVision.PleasanterTools.SessionLink;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Services;

/// <summary>
/// 実効の Pleasanter シングルサインオン設定。**読み取りと検証は SessionLink が行う**（Issue #1171）。
/// </summary>
/// <param name="Admin">管理画面の項目（<see cref="SessionLink.PleasanterSsoAdminSettings.FromValues(Func{string, string?}, string, IReadOnlyList{string}, string)"/>）。</param>
/// <param name="Verification">
/// 本人確認の項目（<see cref="SessionLink.PleasanterSsoOptions.FromValues(Func{string, string?}, string, string?)"/>）。
/// **無効のときは <c>null</c>**（内部 URL が常に必須のため、無効の間は読まない）。
/// </param>
public sealed record PleasanterSsoSettings(
    SessionLink.PleasanterSsoAdminSettings Admin,
    SessionLink.PleasanterSsoOptions? Verification)
{
    /// <summary>Pleasanter のログインを使うか。</summary>
    public bool Enabled => Admin.Enabled;

    /// <summary>無効の設定。</summary>
    public static PleasanterSsoSettings Disabled { get; } = new(new SessionLink.PleasanterSsoAdminSettings(), null);

    /// <summary>未登録の利用者を登録するときの役割。</summary>
    public AdminRole RegisterRole =>
        Enum.TryParse<AdminRole>(Admin.RegisterRole, ignoreCase: true, out var role) ? role : AdminRole.Editor;
}

/// <summary>本アプリの Pleasanter シングルサインオン設定が SessionLink へ渡す定数。</summary>
public static class PleasanterSsoDefaults
{
    /// <summary>設定の鍵の接頭辞。鍵は <c>QUESTIONNAIRE_PLEASANTERSSO_…</c> になる（外部設定・DB とも変えない）。</summary>
    public const string SettingPrefix = "QUESTIONNAIRE_";

    /// <summary>本アプリ自身の Cookie の接頭辞。転送する Cookie の名前と重なる指定を拒否する。</summary>
    public const string OwnCookiePrefix = "q.";

    /// <summary>時間切れの既定の秒（置き換える前の本アプリの既定。SessionLink の既定は 10）。</summary>
    public const int DefaultTimeoutSeconds = 5;

    /// <summary>設定の鍵（SessionLink が持つ。ここへ複製しない）。</summary>
    public static SessionLink.PleasanterSsoOptionKeys Keys { get; } = new(SettingPrefix);

    /// <summary>登録時に選べる役割の名前。</summary>
    public static IReadOnlyList<string> RegisterRoles => AuthenticationOptionsAdapter.RegisterRoles;
}
