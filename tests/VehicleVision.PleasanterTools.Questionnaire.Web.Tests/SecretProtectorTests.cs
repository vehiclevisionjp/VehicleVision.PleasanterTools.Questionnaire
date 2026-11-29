using VehicleVision.PleasanterTools.Questionnaire.Web.Services;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Tests;

/// <summary>
/// 秘密の暗号化（Core.Security の <c>SecretProtector</c>）が、本番の既存データを読めること。
/// 暗号の実装そのものの試験は Core 側にある。ここで確かめるのは、<b>移行前の実装が書いた暗号文</b>（固定ベクトル）を読めることと、
/// 本アプリが渡す文脈。
/// </summary>
public class SecretProtectorTests
{
    private const string Context = "試験の文脈";

    private static SecretProtector Create() => new(SecretProtector.GenerateKey());

    private static SecretProtector Fixed() => new(SecretVectors.Key);

    [Fact]
    public void 暗号化して復号すると元に戻る()
    {
        var protector = Create();

        var protectedValue = protector.Protect("JBSWY3DPEHPK3PXP", Context);

        Assert.Equal("JBSWY3DPEHPK3PXP", protector.Unprotect(protectedValue, Context));
    }

    [Fact]
    public void 新しく書く値はv2になり元の値が残らない()
    {
        var protectedValue = Create().Protect("JBSWY3DPEHPK3PXP", Context);

        Assert.StartsWith("v2$", protectedValue, StringComparison.Ordinal);
        Assert.DoesNotContain("JBSWY3DPEHPK3PXP", protectedValue, StringComparison.Ordinal);
    }

    [Fact]
    public void 同じ値でも毎回違う暗号文になる()
    {
        var protector = Create();

        Assert.NotEqual(protector.Protect("same", Context), protector.Protect("same", Context));
    }

    [Fact]
    public void 別の鍵では復号できない()
    {
        Assert.Null(Create().Unprotect(Create().Protect("JBSWY3DPEHPK3PXP", Context), Context));
        Assert.Null(Create().Unprotect(SecretVectors.TotpV1, Context));
    }

    [Fact]
    public void 改竄されていれば復号できない()
    {
        var protector = Create();
        var parts = protector.Protect("JBSWY3DPEHPK3PXP", Context).Split('$');

        var cipher = parts[3].ToCharArray();
        cipher[0] = cipher[0] == 'A' ? 'B' : 'A';
        var tampered = string.Join('$', parts[0], parts[1], parts[2], new string(cipher));

        Assert.Null(protector.Unprotect(tampered, Context));
    }

    [Theory]
    [InlineData("")]
    [InlineData("v1$壊れている")]
    [InlineData("v0$AAAA$AAAA$AAAA")]
    public void 壊れた値でも例外にならない(string value)
    {
        Assert.Null(Create().Unprotect(value, Context));
    }

    [Fact]
    public void 長さの足りない鍵は受け付けない()
    {
        Assert.Throws<ArgumentException>(() => new SecretProtector(Convert.ToBase64String(new byte[16])));
    }

    [Fact]
    public void Base64でない鍵は受け付けない()
    {
        Assert.Throws<ArgumentException>(() => new SecretProtector("これは Base64 ではない"));
    }

    // ---- 固定ベクトル: 移行前の自前の SecretProtector が書いた暗号文 --------------------------------

    [Fact]
    public void 移行前に書いた文脈なしv1を文脈を問わず読める()
    {
        var protector = Fixed();

        Assert.Equal(SecretVectors.TotpPlain, protector.Unprotect(SecretVectors.TotpV1, SecretVectors.TotpContext));
        Assert.Equal(SecretVectors.TotpPlain, protector.Unprotect(SecretVectors.TotpV1, "別の文脈"));
        Assert.Equal(SecretVectors.TotpPlain, protector.Unprotect(SecretVectors.TotpV1, null));
        Assert.Equal(
            SecretVectors.SettingPlain,
            protector.Unprotect(SecretVectors.SettingV1, SecretContexts.AppSetting("X")));
        Assert.Equal(
            SecretVectors.MailPlainJson,
            protector.Unprotect(SecretVectors.MailV1, SecretContexts.MailPayload));
    }

    [Fact]
    public void 移行前に書いた文脈つきv2を同じ文脈でだけ読める()
    {
        var protector = Fixed();

        Assert.Equal(SecretVectors.TotpPlain, protector.Unprotect(SecretVectors.TotpV2, SecretVectors.TotpContext));
        Assert.Equal(
            SecretVectors.LookupPlain,
            protector.Unprotect(SecretVectors.LookupV2, SecretVectors.LookupContext));

        Assert.Null(protector.Unprotect(SecretVectors.TotpV2, "別の文脈"));
        Assert.Null(protector.Unprotect(SecretVectors.TotpV2, null));
        Assert.Null(protector.Unprotect(SecretVectors.LookupV2, SecretVectors.TotpContext));
    }

    // ---- 本アプリが渡す文脈 -------------------------------------------------------------------

    [Fact]
    public void 文脈の値は変えない()
    {
        // 変えると、書いた v2$ の値が読めなくなる（SecretContexts のコメント）
        Assert.Equal("questionnaire:app-setting:", SecretContexts.AppSettingPrefix);
        Assert.Equal("questionnaire:mail-payload", SecretContexts.MailPayload);
        Assert.Equal(
            "questionnaire:app-setting:QUESTIONNAIRE_MAIL_SMTP_PASSWORD",
            SecretContexts.AppSetting("QUESTIONNAIRE_MAIL_SMTP_PASSWORD"));
    }

    [Fact]
    public void 設定の秘密は別のキーの文脈では読めない()
    {
        var protector = Create();
        var written = protector.Protect("secret", SecretContexts.AppSetting("A"));

        Assert.Equal("secret", protector.Unprotect(written, SecretContexts.AppSetting("A")));
        Assert.Null(protector.Unprotect(written, SecretContexts.AppSetting("B")));
        Assert.Null(protector.Unprotect(written, SecretContexts.MailPayload));
    }
}
