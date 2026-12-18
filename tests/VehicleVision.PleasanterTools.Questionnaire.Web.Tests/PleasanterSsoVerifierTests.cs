using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using VehicleVision.PleasanterTools.Questionnaire.Web.Services;
using SessionLink = VehicleVision.PleasanterTools.SessionLink;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Tests;

/// <summary>
/// 本人確認を SessionLink へ置き換えたときの、本アプリ側のつなぎ（Issue #1171）。
/// **応答の読み方・所属の取得は SessionLink の試験が受け持つ。** ここでは、本アプリの分類と理由の印を確かめる。
/// </summary>
public class PleasanterSsoVerifierTests
{
    private const string BrowserCookies =
        ".AspNetCore.Cookies=AUTH; .AspNetCore.CookiesC1=CHUNK; Pleasanter_SessionGuid=6f0c; q.admin=OWN";

    private const string ForwardedCookies = ".AspNetCore.Cookies=AUTH; .AspNetCore.CookiesC1=CHUNK";

    private static string OwnUser(int tenantId = 3, int deptId = 10) =>
        $$$"""{"StatusCode":200,"Response":{"TotalCount":1,"Data":[{"TenantId":{{{tenantId}}},"UserId":42,"LoginId":"sso-user1","Name":"SSO User 1","DeptId":{{{deptId}}}}]}}""";

    private static PleasanterSsoSettings Settings(params int[] allowedDeptIds) =>
        SsoTestSettings.Create(allowedDeptIds: allowedDeptIds);

    private static PleasanterSsoVerifier Create(StubHandlers handlers) =>
        new(handlers, NullLoggerFactory.Instance);

    [Fact]
    public async Task 本人を読み認証cookieだけを転送する()
    {
        using var handlers = new StubHandlers(HttpStatusCode.OK, OwnUser());

        var result = await Create(handlers).VerifyAsync(BrowserCookies, Settings());

        Assert.Equal(PleasanterSsoStatus.Authenticated, result.Status);
        Assert.Equal(new PleasanterSsoIdentity(3, 42, "sso-user1", "SSO User 1"), result.Identity);
        Assert.Equal(ForwardedCookies, handlers.ForwardedCookie);
        Assert.Equal("/api/users/get", handlers.Paths.Single());
        Assert.Equal(PleasanterSsoVerifier.HttpClientName, handlers.HandlerName);
    }

    [Fact]
    public async Task テナント管理者条件が有効なら管理者情報のない本人を拒否する()
    {
        using var handlers = new StubHandlers(HttpStatusCode.OK, OwnUser());
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PleasanterSso:RequireTenantManager"] = "true",
            ["PleasanterSso:LoginPolicy:Tenant"] = "Allow",
        }).Build();
        var verifier = new PleasanterSsoVerifier(handlers, NullLoggerFactory.Instance, configuration);

        var result = await verifier.VerifyAsync(BrowserCookies, Settings());

        Assert.Equal(PleasanterSsoStatus.NotAllowed, result.Status);
        Assert.Equal("tenant-manager-required", result.Reason);
        Assert.Equal(["/api/users/get"], handlers.Paths);
    }

    [Theory]
    [InlineData(3, "sso-user1", true)]
    [InlineData(4, "sso-user1", false)]
    [InlineData(3, "SSO-USER1", false)]
    public async Task 特権ユーザーは設定したテナントとログインIDが一致するときだけ通す(
        int privilegedTenant, string privilegedLogin, bool allowed)
    {
        using var handlers = new StubHandlers(HttpStatusCode.OK, OwnUser());
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PleasanterSso:RequireTenantManager"] = "true",
            ["PleasanterSso:LoginPolicy:Tenant"] = "Deny",
            ["PleasanterSso:PrivilegedTenantId"] = privilegedTenant.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["PleasanterSso:PrivilegedUsers:0"] = privilegedLogin,
        }).Build();
        var verifier = new PleasanterSsoVerifier(handlers, NullLoggerFactory.Instance, configuration);

        var result = await verifier.VerifyAsync(BrowserCookies, Settings());

        Assert.Equal(allowed ? PleasanterSsoStatus.Authenticated : PleasanterSsoStatus.NotAllowed, result.Status);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Pleasanter_SessionGuid=6f0c; q.admin=OWN")]
    public async Task 転送できるcookieが無ければ問い合わせない(string cookies)
    {
        using var handlers = new StubHandlers(HttpStatusCode.OK, OwnUser());

        var result = await Create(handlers).VerifyAsync(cookies, Settings());

        Assert.Equal(PleasanterSsoStatus.Unauthenticated, result.Status);
        Assert.Equal("no-cookie", result.Reason);
        Assert.Empty(handlers.Paths);
    }

    [Fact]
    public async Task 取り消された401は未ログイン()
    {
        using var handlers = new StubHandlers(HttpStatusCode.Unauthorized, "{}");

        var result = await Create(handlers).VerifyAsync(BrowserCookies, Settings());

        Assert.Equal(PleasanterSsoStatus.Unauthenticated, result.Status);
        Assert.Equal("http-401", result.Reason);
    }

    // API キーによる代行は廃止した（Issue #1171）。403 の利用者は、再問い合わせも代わりの経路も無く、ログインできない
    [Fact]
    public async Task API利用が禁止された利用者はログインできず代わりの経路へ回らない()
    {
        using var handlers = new StubHandlers(HttpStatusCode.Forbidden, "{}");

        var result = await Create(handlers).VerifyAsync(BrowserCookies, Settings());

        Assert.Equal(PleasanterSsoStatus.UpstreamError, result.Status);
        Assert.Equal(PleasanterSsoResult.ApiUnavailableReason, result.Reason);
        Assert.Null(result.Identity);
        Assert.Equal(["/api/users/get"], handlers.Paths);
    }

    [Theory]
    [InlineData(HttpStatusCode.Found, "{}", "application/json", "redirect")]
    [InlineData(HttpStatusCode.InternalServerError, "{}", "application/json", "unexpected-status")]
    [InlineData(HttpStatusCode.OK, "<html>login</html>", "text/html", "not-json")]
    [InlineData(HttpStatusCode.OK, """{"StatusCode":200,"Response":{"TotalCount":2,"Data":[]}}""", "application/json", "not-single")]
    public async Task 想定外の応答は成功にしない(HttpStatusCode status, string body, string mediaType, string reason)
    {
        using var handlers = new StubHandlers(status, body, mediaType);

        var result = await Create(handlers).VerifyAsync(BrowserCookies, Settings());

        Assert.Equal(PleasanterSsoStatus.UpstreamError, result.Status);
        Assert.Equal(reason, result.Reason);
        Assert.Null(result.Identity);
    }

    // 置き換える前の検証器と同じく、TenantId・JSON でない応答は常に拒否する（StrictVerification）
    [Fact]
    public async Task テナントの無い応答と本文がJSONでない応答は拒否する()
    {
        const string noTenant =
            """{"StatusCode":200,"Response":{"TotalCount":1,"Data":[{"UserId":42,"LoginId":"x"}]}}""";
        using var handlers = new StubHandlers(HttpStatusCode.OK, noTenant);
        Assert.Equal(
            PleasanterSsoStatus.UpstreamError,
            (await Create(handlers).VerifyAsync(BrowserCookies, Settings())).Status);

        using var plain = new StubHandlers(HttpStatusCode.OK, OwnUser(), "text/plain");
        Assert.Equal(
            PleasanterSsoStatus.UpstreamError,
            (await Create(plain).VerifyAsync(BrowserCookies, Settings())).Status);
    }

    [Fact]
    public async Task 無効のときは問い合わせない()
    {
        using var handlers = new StubHandlers(HttpStatusCode.OK, OwnUser());

        var result = await Create(handlers).VerifyAsync(BrowserCookies, PleasanterSsoSettings.Disabled);

        Assert.Equal(PleasanterSsoStatus.UpstreamError, result.Status);
        Assert.Equal("disabled", result.Reason);
        Assert.Empty(handlers.Paths);
    }

    [Fact]
    public async Task 許可した組織に所属していれば追加の問い合わせなしで通す()
    {
        using var handlers = new StubHandlers(HttpStatusCode.OK, OwnUser(deptId: 10));

        var result = await Create(handlers).VerifyAsync(BrowserCookies, Settings(10, 20));

        Assert.Equal(PleasanterSsoStatus.Authenticated, result.Status);
        Assert.Equal(["/api/users/get"], handlers.Paths);
    }

    [Fact]
    public async Task 許可した所属に当たらなければ通さない()
    {
        using var handlers = new StubHandlers(HttpStatusCode.OK, OwnUser(deptId: 99));

        var result = await Create(handlers).VerifyAsync(BrowserCookies, Settings(10, 20));

        Assert.Equal(PleasanterSsoStatus.NotAllowed, result.Status);
        Assert.Equal("membership-not-allowed", result.Reason);
        Assert.Null(result.Identity);
    }

    private sealed class StubHandlers(HttpStatusCode status, string body, string mediaType = "application/json")
        : HttpMessageHandler, IHttpMessageHandlerFactory
    {
        public List<string> Paths { get; } = [];
        public string? ForwardedCookie { get; private set; }
        public string? HandlerName { get; private set; }

        public HttpMessageHandler CreateHandler(string name)
        {
            HandlerName = name;
            return this;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            ForwardedCookie = request.Headers.GetValues("Cookie").Single();
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, mediaType),
            });
        }
    }
}
