using VehicleVision.PleasanterTools.Questionnaire.Web.Services;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Tests;

public class SecretTokensTests
{
    [Fact]
    public void 生成するトークンはURL安全なBase64で四十三文字になる()
    {
        var token = SecretTokens.GenerateToken();

        Assert.Equal(43, token.Length);
        Assert.Matches("^[A-Za-z0-9_-]+$", token);
    }

    [Fact]
    public void 生成するトークンは毎回異なる()
    {
        Assert.NotEqual(SecretTokens.GenerateToken(), SecretTokens.GenerateToken());
    }
}
