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

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler, IHttpMessageHandlerFactory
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
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });
        }
    }
}
