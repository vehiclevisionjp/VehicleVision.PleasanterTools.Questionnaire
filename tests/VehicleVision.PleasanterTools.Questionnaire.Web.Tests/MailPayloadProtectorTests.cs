using VehicleVision.PleasanterTools.Questionnaire.Web.Services;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Tests;

/// <summary>送信待ちメールの暗号化。移行前に書いた行（<c>v1$</c>）も、移行後に書く行（<c>v2$</c>）も読める。</summary>
public class MailPayloadProtectorTests
{
    private static readonly OutgoingMail Mail = new("respondent@example.test", "ご回答ありがとうございました", "本文");

    [Fact]
    public void 移行前に書いた文脈なしv1の送信待ちメールを読める()
    {
        var protector = new MailPayloadProtector(new SecretProtector(SecretVectors.Key));

        Assert.Equal(Mail, protector.Unprotect(SecretVectors.MailV1));
    }

    [Fact]
    public void 書き込みはv2で文脈に束縛し読み戻せる()
    {
        var secret = new SecretProtector(SecretProtector.GenerateKey());
        var protector = new MailPayloadProtector(secret);

        var written = protector.Protect(Mail);

        Assert.StartsWith("v2$", written, StringComparison.Ordinal);
        Assert.Equal(Mail, protector.Unprotect(written));
        Assert.Null(secret.Unprotect(written, "別の文脈"));
    }

    [Fact]
    public void 鍵が違えばnullになる()
    {
        var protector = new MailPayloadProtector(new SecretProtector(SecretProtector.GenerateKey()));

        Assert.Null(protector.Unprotect(SecretVectors.MailV1));
    }
}
