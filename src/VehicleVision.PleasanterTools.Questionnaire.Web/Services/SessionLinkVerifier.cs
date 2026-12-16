using Microsoft.Extensions.Primitives;
using SessionLink = VehicleVision.PleasanterTools.SessionLink;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Services;

/// <summary>SessionLink の本人確認を Questionnaire の管理者セッション判定へ接続する。</summary>
public sealed class SessionLinkVerifier(IHttpMessageHandlerFactory handlers, int tenantId) : IPleasanterSessionVerifier
{
    public const string EnabledSetting = "QUESTIONNAIRE_PLEASANTERSSO_USE_SESSIONLINK";
    public const string TenantIdSetting = "QUESTIONNAIRE_PLEASANTERSSO_SESSIONLINK_TENANT_ID";
    private const string CookieName = ".AspNetCore.Cookies";

    public async Task<PleasanterSessionResult> VerifyAsync(
        StringValues cookieHeaders,
        IPleasanterSsoVerificationOptions options,
        CancellationToken cancellationToken = default)
    {
        if (!options.Enabled)
        {
            return PleasanterSessionResult.Error("disabled");
        }

        // 本アプリは SessionLink の所属の取得（0.3.0 から）を使っていない。所属条件のある構成では本人確認だけで通さない。
        if (!options.AllowedDeptIds.IsDefaultOrEmpty || !options.AllowedGroupIds.IsDefaultOrEmpty)
        {
            return PleasanterSessionResult.Error("sessionlink-membership-unsupported");
        }

        if (options.InternalBaseUrl is not { Scheme: "https" } baseUrl
            || !options.ShouldForwardCookie(CookieName))
        {
            return PleasanterSessionResult.Error("sessionlink-configuration");
        }

        var handler = handlers.CreateHandler(PleasanterSessionVerifier.HttpClientName);
        using var client = new SessionLink.PleasanterSsoClient(
            new SessionLink.PleasanterSsoOptions
            {
                BaseUrl = baseUrl,
                CookieName = CookieName,
                Timeout = options.Timeout,
            },
            new PooledHandler(handler));

        var result = await client.VerifyAsync(cookieHeaders.OfType<string>(), cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return result switch
        {
            { Status: SessionLink.SessionCheck.Verified } verified when verified.TenantId == tenantId =>
                new(PleasanterSessionStatus.Authenticated,
                    new PleasanterIdentity(tenantId, verified.UserId, verified.LoginId, null)),
            { Status: SessionLink.SessionCheck.NotLoggedIn } =>
                PleasanterSessionResult.Unauthenticated("sessionlink-not-logged-in"),
            { Status: SessionLink.SessionCheck.ApiUnavailable } =>
                PleasanterSessionResult.Error("sessionlink-api-unavailable"),
            _ => PleasanterSessionResult.Error("sessionlink-unverified"),
        };
    }

    // SessionLink は渡されたハンドラーを破棄する。共有ハンドラーの寿命はファクトリーに任せる。
    private sealed class PooledHandler(HttpMessageHandler handler) : HttpMessageHandler
    {
        private readonly HttpMessageInvoker invoker = new(handler, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => invoker.SendAsync(request, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                invoker.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
