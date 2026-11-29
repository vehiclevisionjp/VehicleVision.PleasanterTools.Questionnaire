namespace VehicleVision.PleasanterTools.Questionnaire.Web.Tests;

/// <summary>
/// 暗号文の固定ベクトル。**移行前の自前の <c>SecretProtector</c>（Issue #1102 で削除）で作った文字列**を直書きしてある。
/// Core.Security へ置き換えた後も、本番の既存の行が読めることを確かめるためのもの。
/// 書き換えない（作り直すと、確かめたいことが確かめられなくなる）。
/// </summary>
internal static class SecretVectors
{
    /// <summary>0x00〜0x1F の 32 バイトを Base64 にした鍵。</summary>
    public const string Key = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";

    public const string TotpPlain = "JBSWY3DPEHPK3PXP";

    /// <summary>文脈なし（<c>v1$</c>）の TOTP の共有鍵。移行（M100004）がコピーした旧の暗号文と同じ形。</summary>
    public const string TotpV1 = "v1$++iyb/rqQ65mpplt$KMURXeUq0WLvbB32FbfHlA==$TlFPuyrKzUjcfjavzzu0zw==";

    public const string SettingPlain = "smtp-password-ほげ";

    /// <summary>文脈なし（<c>v1$</c>）の設定の秘密（日本語を含む）。</summary>
    public const string SettingV1 = "v1$m7tS7H3aMvZ1NuSB$01GFwrz5XIyrJN25YUjlpA==$NnRGiDbMZYCu5FnTaDzci3wZhcA=";

    /// <summary>文脈なし（<c>v1$</c>）の送信待ちメールの平文。<c>MailPayload.ToJson</c> の出力。</summary>
    public const string MailPlainJson =
        "{\"ToAddress\":\"respondent@example.test\",\"Subject\":\"\\u3054\\u56DE\\u7B54\\u3042\\u308A\\u304C\\u3068\\u3046\\u3054\\u3056\\u3044\\u307E\\u3057\\u305F\",\"Body\":\"\\u672C\\u6587\"}";

    public const string MailV1 =
        "v1$LPaCOj9bEyjHtktW$pDx8ArOWHyOqrvMoU3jkcQ==$0Ua6mZTYzTPrAcPiSYNYP2nbv0GqWdiOlBSkYf027+EBm8DiOIhL2xe9De7TY3Y6Hnpz0wbEQUwUhW9pJBwdc00txY4gByeJ6apV132tdkaJpcHVbIlRL7F4DloRC4dbG8blyQyQjnM1rKdwMVhpz/cGQfsFu3rrxU8KizI01me3+0N8OFG80CGdWVK8TRpvzXK1Z8NX5lUELU7c6+Y=";

    /// <summary>文脈つき（<c>v2$</c>）の TOTP の共有鍵。</summary>
    public const string TotpContext = "questionnaire:totp:11111111-2222-3333-4444-555555555555";

    public const string TotpV2 = "v2$2RoK9Id94JU4GKTI$UhHUrbjLjrFMsxg0i/KNZw==$KmcN14LPJiCP/eGAGIIyiA==";

    /// <summary>文脈つき（<c>v2$</c>）のルックアップの資格情報。</summary>
    public const string LookupPlain = "lookup-secret";

    public const string LookupContext = "lookup-credential:aaaa:bbbb";

    public const string LookupV2 = "v2$Xq4Y/f6vAGGIwgyb$aq9WwGZHJnXgN32uIxGXiQ==$t6dFAU32q0tCpM6qew==";
}
