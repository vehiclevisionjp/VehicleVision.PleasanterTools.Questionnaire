using System.Collections.Immutable;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using VehicleVision.PleasanterTools.Core.Web;
using VehicleVision.PleasanterTools.Questionnaire.Web.Services;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Tests;

public sealed class SessionLinkVerifierTests
{
    private const string LoginCookie = ".AspNetCore.Cookies=synthetic";

    [Theory]
    [InlineData(7, PleasanterSessionStatus.Authenticated)]
    [InlineData(8, PleasanterSessionStatus.UpstreamError)]
    [InlineData(null, PleasanterSessionStatus.UpstreamError)]
    public async Task VerifiesOnlyConfiguredTenant(int? tenant, PleasanterSessionStatus expected)
    {
        var body = JsonSerializer.Serialize(new
        {
            StatusCode = 200,
            Response = new { TotalCount = 1, Data = new[] { new { UserId = 42, LoginId = "test", TenantId = tenant } } },
        }, new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull });
        using var upstream = new StubHandler(HttpStatusCode.OK, body);
        var verifier = new SessionLinkVerifier(upstream, 7);

        var result = await verifier.VerifyAsync(LoginCookie + "; q.admin=ignore", Options());

        Assert.Equal(expected, result.Status);
        Assert.Equal(LoginCookie, upstream.ForwardedCookie);
        Assert.Equal("/api/users/get", upstream.Path);
        if (expected == PleasanterSessionStatus.Authenticated)
        {
            Assert.Equal(new PleasanterIdentity(7, 42, "test", null), result.Identity);
        }
        else
        {
            Assert.Null(result.Identity);
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, PleasanterSessionStatus.Unauthenticated)]
    [InlineData(HttpStatusCode.Forbidden, PleasanterSessionStatus.UpstreamError)]
    public async Task DoesNotFallBackAfterRejection(HttpStatusCode status, PleasanterSessionStatus expected)
    {
        using var upstream = new StubHandler(status, "{}");
        var result = await new SessionLinkVerifier(upstream, 7).VerifyAsync(LoginCookie, Options());

        Assert.Equal(expected, result.Status);
        Assert.Equal(1, upstream.Requests);
    }

    // SessionLink 0.4.0 で理由コード（FailureReason）が増えたが、状態は Failed のまま。本アプリの分類は変わらない（Issue #1161）
    [Theory]
    [InlineData(HttpStatusCode.Found, "{}", "application/json")]
    [InlineData(HttpStatusCode.InternalServerError, "{}", "application/json")]
    [InlineData(HttpStatusCode.OK, "<html>login</html>", "text/html")]
    [InlineData(HttpStatusCode.OK, """{"StatusCode":200,"Response":{"TotalCount":2,"Data":[]}}""", "application/json")]
    public async Task KeepsFailureClassificationAfterUpgrade(HttpStatusCode status, string body, string mediaType)
    {
        using var upstream = new StubHandler(status, body, mediaType);
        var result = await new SessionLinkVerifier(upstream, 7).VerifyAsync(LoginCookie, Options());

        Assert.Equal(PleasanterSessionStatus.UpstreamError, result.Status);
        Assert.Equal("sessionlink-unverified", result.Reason);
        Assert.Null(result.Identity);
        Assert.Equal(1, upstream.Requests);
    }

    // StrictVerification は既定で無効。TenantId のある JSON なら、Content-Type が JSON でなくても従来どおり通る
    [Fact]
    public async Task DoesNotRequireJsonContentTypeByDefault()
    {
        const string body = """{"StatusCode":200,"Response":{"TotalCount":1,"Data":[{"UserId":42,"LoginId":"test","TenantId":7,"Name":"表示名","DeptId":3}]}}""";
        using var upstream = new StubHandler(HttpStatusCode.OK, body, "text/plain");
        var result = await new SessionLinkVerifier(upstream, 7).VerifyAsync(LoginCookie, Options());

        Assert.Equal(PleasanterSessionStatus.Authenticated, result.Status);
        // 0.4.0 で増えた表示名・部署は、本人照合にも識別にも使わない
        Assert.Equal(new PleasanterIdentity(7, 42, "test", null), result.Identity);
    }

    [Fact]
    public async Task ForwardsSplitAuthenticationCookiesOnly()
    {
        using var upstream = new StubHandler(HttpStatusCode.Unauthorized, "{}");
        await new SessionLinkVerifier(upstream, 7).VerifyAsync(
            ".AspNetCore.Cookies=chunks-2; .AspNetCore.CookiesC1=a; .AspNetCore.CookiesC2=b; Pleasanter_SessionGuid=x; q.admin=y",
            Options());

        Assert.Equal(".AspNetCore.Cookies=chunks-2; .AspNetCore.CookiesC1=a; .AspNetCore.CookiesC2=b", upstream.ForwardedCookie);
    }

    // SessionLink 0.4.0 から、Cookie の値 1 つあたり 4096 文字を超えると転送しない（未ログインの扱い）。
    // ASP.NET Core の Cookie は 4050 文字ごとに分割されるので、Pleasanter の認証 Cookie はこの上限に届かない。
    // 0.6.0 から、このときの FailureReason は NoCookie になったが、本アプリは Status だけで分類する（Issue #1163）
    [Fact]
    public async Task TreatsOverlongCookieValueAsNotLoggedIn()
    {
        using var upstream = new StubHandler(HttpStatusCode.OK, "{}");
        var result = await new SessionLinkVerifier(upstream, 7).VerifyAsync(
            ".AspNetCore.Cookies=" + new string('a', 4097), Options());

        Assert.Equal(PleasanterSessionStatus.Unauthenticated, result.Status);
        Assert.Equal("sessionlink-not-logged-in", result.Reason);
        Assert.Equal(0, upstream.Requests);
    }

    // SessionLink 0.6.0 で、未ログインの FailureReason が None から NoCookie（転送できる Cookie なし）・
    // Unauthorized（HTTP 401）に分かれた。本アプリの理由の印は、どちらも従来どおり sessionlink-not-logged-in（Issue #1163）
    [Theory]
    [InlineData("", HttpStatusCode.OK, 0)]
    [InlineData("Pleasanter_SessionGuid=x; q.admin=y", HttpStatusCode.OK, 0)]
    [InlineData(LoginCookie, HttpStatusCode.Unauthorized, 1)]
    public async Task KeepsNotLoggedInReasonForNoCookieAndUnauthorized(
        string cookie, HttpStatusCode status, int expectedRequests)
    {
        using var upstream = new StubHandler(status, "{}");
        var result = await new SessionLinkVerifier(upstream, 7).VerifyAsync(cookie, Options());

        Assert.Equal(PleasanterSessionStatus.Unauthenticated, result.Status);
        Assert.Equal("sessionlink-not-logged-in", result.Reason);
        Assert.Null(result.Identity);
        Assert.Equal(expectedRequests, upstream.Requests);
    }

    [Fact]
    public async Task RejectsUnverifiableMembershipBeforeRequest()
    {
        using var upstream = new StubHandler(HttpStatusCode.OK, "{}");
        var options = new VerificationOptions { AllowedGroupIds = ImmutableArray.Create(1) };
        var result = await new SessionLinkVerifier(upstream, 7).VerifyAsync(LoginCookie, options);

        Assert.Equal("sessionlink-membership-unsupported", result.Reason);
        Assert.Equal(0, upstream.Requests);
    }

    private static VerificationOptions Options() => new();

    private sealed class VerificationOptions : IPleasanterSsoVerificationOptions
    {
        public bool Enabled => true;
        public Uri InternalBaseUrl { get; } = new("https://pleasanter.example.com/");
        public TimeSpan Timeout => TimeSpan.FromSeconds(5);
        public ImmutableArray<int> AllowedDeptIds => [];
        public ImmutableArray<int> AllowedGroupIds { get; init; } = [];
        public bool ShouldForwardCookie(string name) => name == ".AspNetCore.Cookies";
    }

    private sealed class StubHandler(HttpStatusCode status, string body, string mediaType = "application/json")
        : HttpMessageHandler, IHttpMessageHandlerFactory
    {
        public int Requests { get; private set; }
        public string? ForwardedCookie { get; private set; }
        public string? Path { get; private set; }

        public HttpMessageHandler CreateHandler(string name) => this;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            ForwardedCookie = request.Headers.GetValues("Cookie").Single();
            Path = request.RequestUri?.AbsolutePath;
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, mediaType),
            });
        }
    }
}
