using Microsoft.AspNetCore.Http;
using VehicleVision.PleasanterTools.Questionnaire.Web.Services;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Tests;

/// <summary>別オリジンの拒否と、そのログ（Issue #907・#1149）。</summary>
public class AdminCsrfMiddlewareTests
{
    [Fact]
    public async Task 拒否のログへパスの改行を出さない()
    {
        // URL デコード後の Path は改行を含み得る（%0A）。そのまま出すと、ログの行を偽装できる
        var logger = new ListLogger<AdminCsrfMiddleware>();
        var nextCalled = false;
        var middleware = new AdminCsrfMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            logger,
            PublicOriginOptions.Parse(null));

        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("questionnaire.example.com");
        context.Request.Path = "/api/admin/x\r\nWarning: 管理者が承認しました";
        context.Request.Headers["Sec-Fetch-Site"] = "cross-site";
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        var message = Assert.Single(logger.Messages);
        Assert.DoesNotContain('\r', message);
        Assert.DoesNotContain('\n', message);
        Assert.Contains("(制御文字を除去)", message);
        Assert.Contains("sec-fetch-site=cross-site", message);
    }

    [Fact]
    public async Task 許可された要求は次へ渡し_ログを出さない()
    {
        var logger = new ListLogger<AdminCsrfMiddleware>();
        var nextCalled = false;
        var middleware = new AdminCsrfMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            logger,
            PublicOriginOptions.Parse(null));

        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/api/admin/surveys";

        await middleware.InvokeAsync(context);

        Assert.True(nextCalled);
        Assert.Empty(logger.Messages);
    }
}
