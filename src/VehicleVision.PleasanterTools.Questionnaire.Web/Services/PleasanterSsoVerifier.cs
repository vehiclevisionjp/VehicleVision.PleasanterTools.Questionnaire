using Microsoft.Extensions.Primitives;
using SessionLink = VehicleVision.PleasanterTools.SessionLink;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Services;

/// <summary>Pleasanter へ問い合わせた結果の種類。</summary>
public enum PleasanterSsoStatus
{
    /// <summary>Pleasanter にログインしている。</summary>
    Authenticated,

    /// <summary>Pleasanter にログインしていない。</summary>
    Unauthenticated,

    /// <summary>本人だが、許可した組織・グループに所属していない。</summary>
    NotAllowed,

    /// <summary>問い合わせが成り立たなかった（接続できない・時間切れ・想定外の応答・API 利用の禁止）。**成功とは決して扱わない。**</summary>
    UpstreamError,
}

/// <summary>Pleasanter が返した本人。</summary>
public sealed record PleasanterSsoIdentity(int TenantId, int UserId, string LoginId, string? Name);

/// <summary>Pleasanter へ問い合わせた結果。</summary>
/// <param name="Reason">ログと操作の記録に残す短い理由（英小文字とハイフン）。**画面へは出さない。**</param>
public sealed record PleasanterSsoResult(
    PleasanterSsoStatus Status,
    PleasanterSsoIdentity? Identity = null,
    string Reason = "")
{
    /// <summary>API の利用が許されていない利用者への理由（SessionLink の <c>ApiUnavailable</c> に対応）。</summary>
    public const string ApiUnavailableReason = "api-unavailable";

    public static PleasanterSsoResult Unauthenticated(string reason) =>
        new(PleasanterSsoStatus.Unauthenticated, Reason: reason);

    public static PleasanterSsoResult Error(string reason) =>
        new(PleasanterSsoStatus.UpstreamError, Reason: reason);
}

/// <summary>ブラウザが持つ Pleasanter の cookie で、Pleasanter に誰がログインしているかを聞く。</summary>
public interface IPleasanterSsoVerifier
{
    /// <param name="cookieHeaders">ブラウザから届いた <c>Cookie</c> ヘッダの生値。</param>
    Task<PleasanterSsoResult> VerifyAsync(
        StringValues cookieHeaders,
        PleasanterSsoSettings settings,
        CancellationToken cancellationToken = default);
}

/// <summary>SessionLink（<see cref="SessionLink.PleasanterSsoClient"/>）で本人と所属を確かめる（Issue #1171）。</summary>
/// <remarks>
/// <para>
/// **cookie を転送して <c>POST /api/users/get</c> を <c>Own</c> で 1 回呼ぶ**（SessionLink）。
/// 本人確認は厳格にする（<see cref="SessionLink.PleasanterSsoOptions.StrictVerification"/>）。
/// 許可する組織・グループの指定があれば、本人の cookie で所属を取って判定する。
/// </para>
/// <para>
/// ⚠️ **利用者の API 利用が禁止されている（Pleasanter が 403 を返す）場合は、ログインできない。**
/// API キーによる代行は廃止した（Issue #1171）。理由は <see cref="PleasanterSsoResult.ApiUnavailableReason"/>。
/// </para>
/// <para>
/// HttpClient は cookie を覚えない・転送を追わない設定で作る（<see cref="AddQuestionnairePleasanterSsoVerifier"/>）。
/// 時間切れは要求ごとに設定の値で掛ける。
/// </para>
/// </remarks>
public sealed class PleasanterSsoVerifier(IHttpMessageHandlerFactory handlers, ILoggerFactory loggerFactory,
    IConfiguration? appConfiguration = null)
    : IPleasanterSsoVerifier
{
    /// <summary>問い合わせに使う HttpClient（のハンドラー）の名前。</summary>
    public const string HttpClientName = "PleasanterSso";

    /// <summary>ログのカテゴリ。置き換える前の検証器の型の完全名（カテゴリでログを絞っている設定を保つ）。</summary>
    public const string LoggerCategory = "VehicleVision.PleasanterTools.Questionnaire.Web.Services.PleasanterSessionVerifier";

    private readonly ILogger logger = loggerFactory.CreateLogger(LoggerCategory);

    public async Task<PleasanterSsoResult> VerifyAsync(
        StringValues cookieHeaders,
        PleasanterSsoSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (!settings.Enabled || settings.Verification is not { } configured)
        {
            return PleasanterSsoResult.Error("disabled");
        }

        // 置き換える前の検証器と同じく、本人行の TenantId・LoginId と JSON の応答を常に必須にする
        var options = configured with { StrictVerification = true };
        var headers = cookieHeaders.OfType<string>().ToArray();

        PleasanterSsoResult result;
        try
        {
            using var client = new SessionLink.PleasanterSsoClient(
                options, handlers.CreateHandler(HttpClientName), disposeHandler: false);
            result = await VerifyCoreAsync(client, headers, settings, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Pleasanter へ本人確認を問い合わせられませんでした。");
            return PleasanterSsoResult.Error("unreachable");
        }

        Log(result);
        return result;
    }

    private async Task<PleasanterSsoResult> VerifyCoreAsync(
        SessionLink.PleasanterSsoClient client,
        string[] headers,
        PleasanterSsoSettings settings,
        CancellationToken cancellationToken)
    {
        var session = await client.VerifyAsync(headers, cancellationToken: cancellationToken).ConfigureAwait(false);
        switch (session.Status)
        {
            case SessionLink.SessionCheck.NotLoggedIn:
                return PleasanterSsoResult.Unauthenticated(
                    session.FailureReason == SessionLink.SessionFailureReason.NoCookie ? "no-cookie" : "http-401");
            case SessionLink.SessionCheck.ApiUnavailable:
                return PleasanterSsoResult.Error(PleasanterSsoResult.ApiUnavailableReason);
            case SessionLink.SessionCheck.Verified:
                break;
            default:
                return PleasanterSsoResult.Error(Reason(session.FailureReason));
        }

        if (session.TenantId is not { } tenantId || tenantId <= 0 || session.UserId <= 0
            || string.IsNullOrWhiteSpace(session.LoginId))
        {
            return PleasanterSsoResult.Error("invalid-row");
        }

        var privileged = appConfiguration is not null && appConfiguration.GetValue<int?>("PleasanterSso:PrivilegedTenantId") == tenantId
            && appConfiguration.GetSection("PleasanterSso:PrivilegedUsers").Get<string[]>() is { } privilegedUsers
            && privilegedUsers.Contains(session.LoginId, StringComparer.Ordinal);
        var requireTenantManager = appConfiguration?.GetValue<bool>("PleasanterSso:RequireTenantManager") == true;
        var tenantManagerOrPolicy = appConfiguration?.GetValue<bool>("PleasanterSso:TenantManagerOrLoginPolicy") == true;
        if (!privileged && requireTenantManager && (session.TenantManager != true || tenantManagerOrPolicy))
        {
            return new(PleasanterSsoStatus.NotAllowed, Reason: "tenant-manager-required");
        }

        if (!privileged && !(tenantManagerOrPolicy && session.TenantManager == true))
        {
            var policy = appConfiguration?.GetSection("PleasanterSso:LoginPolicy")
                .Get<SessionLink.LoginPolicyRules>(o => o.ErrorOnUnknownConfiguration = true);
            if (policy is null && tenantManagerOrPolicy)
            {
                return new PleasanterSsoResult(PleasanterSsoStatus.NotAllowed, Reason: "login-policy-denied");
            }

            if (policy is not null)
            {
                var outcome = await client.EvaluateLoginPolicyAsync(
                    headers, tenantId, session, policy, cancellationToken: cancellationToken).ConfigureAwait(false);
                if (!outcome.Allowed)
                {
                    return outcome.Membership switch
                    {
                        SessionLink.MembershipCheck.Found => new(PleasanterSsoStatus.NotAllowed, Reason: "login-policy-denied"),
                        SessionLink.MembershipCheck.ApiUnavailable => PleasanterSsoResult.Error(PleasanterSsoResult.ApiUnavailableReason),
                        SessionLink.MembershipCheck.NotLoggedIn => PleasanterSsoResult.Unauthenticated("membership-not-logged-in"),
                        _ => PleasanterSsoResult.Error("membership-unavailable"),
                    };
                }
            }
        }

        var identity = new PleasanterSsoIdentity(tenantId, session.UserId, session.LoginId.Trim(), session.DisplayName);
        if (!settings.Admin.HasMembershipRestriction)
        {
            return new PleasanterSsoResult(PleasanterSsoStatus.Authenticated, identity);
        }

        var access = await client.EvaluateLoginAccessAsync(
                headers, tenantId, session, settings.Admin.ToLoginAccessRules(), cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        if (access.Allowed)
        {
            return new PleasanterSsoResult(PleasanterSsoStatus.Authenticated, identity);
        }

        return access.Membership switch
        {
            SessionLink.MembershipCheck.Found => new PleasanterSsoResult(
                PleasanterSsoStatus.NotAllowed, Reason: "membership-not-allowed"),
            SessionLink.MembershipCheck.ApiUnavailable => PleasanterSsoResult.Error(
                PleasanterSsoResult.ApiUnavailableReason),
            SessionLink.MembershipCheck.NotLoggedIn => PleasanterSsoResult.Unauthenticated("membership-not-logged-in"),
            _ => PleasanterSsoResult.Error("membership-unavailable"),
        };
    }

    /// <summary>失敗の理由を、記録に残す短い印にする。</summary>
    private static string Reason(SessionLink.SessionFailureReason reason) => reason switch
    {
        SessionLink.SessionFailureReason.Redirect => "redirect",
        SessionLink.SessionFailureReason.NotJson => "not-json",
        SessionLink.SessionFailureReason.UnexpectedStatus => "unexpected-status",
        SessionLink.SessionFailureReason.ResponseTooLarge => "too-large",
        SessionLink.SessionFailureReason.Timeout => "timeout",
        SessionLink.SessionFailureReason.Unreachable => "unreachable",
        SessionLink.SessionFailureReason.UnexpectedShape => "unexpected-shape",
        SessionLink.SessionFailureReason.NotSingle => "not-single",
        _ => "unverified",
    };

    private void Log(PleasanterSsoResult result)
    {
        switch (result.Status)
        {
            case PleasanterSsoStatus.Authenticated:
                logger.LogInformation(
                    "Pleasanter が本人を返しました（TenantId {TenantId}、UserId {UserId}）。",
                    result.Identity!.TenantId,
                    result.Identity.UserId);
                break;
            case PleasanterSsoStatus.NotAllowed:
                logger.LogInformation("Pleasanter SSO の許可した所属に該当しないため拒否しました（{Reason}）。", result.Reason);
                break;
            case PleasanterSsoStatus.Unauthenticated:
                logger.LogInformation("Pleasanter は未ログインと答えました（{Reason}）。", result.Reason);
                break;
            default:
                logger.LogWarning(
                    "Pleasanter の本人確認が成り立ちませんでした（{Reason}）。{Hint}",
                    result.Reason,
                    result.Reason == PleasanterSsoResult.ApiUnavailableReason
                        ? "利用者の API 利用が許されていません。Pleasanter で API の利用を許可するよう管理者へ依頼してください。"
                        : string.Empty);
                break;
        }
    }
}

/// <summary>Pleasanter の本人確認を DI へ登録する。</summary>
public static class PleasanterSsoVerifierServiceCollectionExtensions
{
    /// <summary>
    /// <see cref="IPleasanterSsoVerifier"/> と、問い合わせに使う HttpClient の名前（<see cref="PleasanterSsoVerifier.HttpClientName"/>）を登録する。
    /// </summary>
    /// <remarks>
    /// ⚠️ **cookie を覚えない・転送を追わない。** 覚えると、ある管理者の cookie が別の管理者の問い合わせへ混ざる。
    /// 転送を追うと、ログイン画面への転送などを成功と取り違える。
    /// </remarks>
    public static IServiceCollection AddQuestionnairePleasanterSsoVerifier(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services
            .AddHttpClient(PleasanterSsoVerifier.HttpClientName, client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                UseCookies = false,
                AllowAutoRedirect = false,
            });
        return services.AddSingleton<IPleasanterSsoVerifier, PleasanterSsoVerifier>();
    }
}
