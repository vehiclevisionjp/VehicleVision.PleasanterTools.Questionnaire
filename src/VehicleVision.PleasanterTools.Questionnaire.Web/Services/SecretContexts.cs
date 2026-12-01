namespace VehicleVision.PleasanterTools.Questionnaire.Web.Services;

/// <summary>
/// DB へ置く秘密を暗号化するときの文脈（AES-GCM の追加認証データ）。用途ごとに固定する。
/// </summary>
/// <remarks>
/// <para>
/// ⚠️ **ここの値は変えない。** 文脈は暗号文へ束縛されるので、変えると、それまでに
/// <c>v2$</c> で書いた値が復号できなくなる（設定の秘密・送信待ちメールの本文）。
/// 旧の <c>v1$</c>（文脈なし）の値は、Core.Security が文脈を問わずに読む。
/// </para>
/// <para>
/// 管理者の TOTP の共有鍵（<c>{appId}:totp:{管理者 ID}</c>）と、ルックアップの資格情報は、
/// Core.Data と <c>LookupCredentialStore</c> が文脈を組む。ここには置かない。
/// </para>
/// </remarks>
public static class SecretContexts
{
    /// <summary>管理画面で保存する設定の秘密（SMTP パスワード・Pleasanter の API キーなど）の接頭辞。キーを足して使う。</summary>
    public const string AppSettingPrefix = "questionnaire:app-setting:";

    /// <summary>送信待ちのメール（<c>OutgoingMail</c> の JSON）。</summary>
    public const string MailPayload = "questionnaire:mail-payload";

    /// <summary>設定のキーごとの文脈。</summary>
    public static string AppSetting(string key) => AppSettingPrefix + key;
}
