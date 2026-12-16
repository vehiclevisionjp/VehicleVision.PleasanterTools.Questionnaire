using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using VehicleVision.PleasanterTools.Questionnaire.Data;
using VehicleVision.PleasanterTools.Questionnaire.Web.Services;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Tests;

/// <summary>Pleasanter から来た利用者の扱い（Issue #464）。**SAML と同じ判断であること**を確かめる。</summary>
public class PleasanterSsoAuthenticatorTests
{
    private const string LoginId = "Administrator";

    private sealed record Harness(
        FakeAdminUserStore Store,
        PasswordHasher Hasher,
        FakeTimeProvider Time,
        PleasanterSsoAuthenticator Authenticator);

    private static Harness Create(TwoFactorPolicy twoFactor = TwoFactorPolicy.Optional)
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-09-24T00:00:00Z"));
        var store = new FakeAdminUserStore(time);
        var hasher = new PasswordHasher();
        return new Harness(
            store,
            hasher,
            time,
            new PleasanterSsoAuthenticator(
                store,
                store,
                hasher,
                new AdminAuthOptions { TwoFactor = twoFactor },
                time,
                NullLogger<PleasanterSsoAuthenticator>.Instance));
    }

    private static PleasanterSsoOptions Options(
        PleasanterSsoUnknownUserPolicy unknownUser = PleasanterSsoUnknownUserPolicy.Reject,
        AdminRole registerRole = AdminRole.Editor) => new()
        {
            Enabled = true,
            InternalBaseUrl = new Uri("http://pleasanter/"),
            LoginUrl = "/users/login",
            UnknownUser = unknownUser,
            RegisterRole = registerRole,
            AllowedDeptIds = [10],
        };

    private static async Task<AdminUser> AddAsync(Harness harness, bool isDisabled = false)
    {
        await Task.CompletedTask;
        return harness.Store.Seed(Guid.NewGuid(), LoginId, nameof(AdminRole.Editor), isDisabled);
    }

    [Fact]
    public async Task 既定では居ない利用者を通さず作らない()
    {
        var harness = Create();

        var result = await harness.Authenticator.SignInAsync(LoginId, Options());

        Assert.Equal(PleasanterSsoSignInOutcome.Unknown, result.Outcome);
        Assert.Empty(await harness.Store.ListAsync());
    }

    [Fact]
    public async Task 居る利用者はそのまま通りログインを記録する()
    {
        var harness = Create();
        var user = await AddAsync(harness);

        var result = await harness.Authenticator.SignInAsync($" {LoginId} ", Options());

        Assert.Equal(PleasanterSsoSignInOutcome.SignedIn, result.Outcome);
        Assert.Equal(user.Id, result.User!.Id);
        Assert.NotNull((await harness.Store.FindByIdAsync(user.Id))!.LastLoginAt);
    }

    [Theory]
    [InlineData(AdminRole.Administrator)]
    [InlineData((AdminRole)999)]
    public async Task 設定の解析を迂回しても禁止された役割では自動登録しない(AdminRole role)
    {
        var harness = Create();
        var result = await harness.Authenticator.SignInAsync(LoginId,
            Options(PleasanterSsoUnknownUserPolicy.Register, role));
        Assert.Equal(PleasanterSsoSignInOutcome.NotAllowed, result.Outcome);
        Assert.False(result.Registered);
        Assert.Empty(await harness.Store.ListAsync());
    }

    [Theory]
    [InlineData(TwoFactorPolicy.Optional, false)]
    [InlineData(TwoFactorPolicy.Optional, true)]
    [InlineData(TwoFactorPolicy.Required, false)]
    [InlineData(TwoFactorPolicy.Required, true)]
    [InlineData(TwoFactorPolicy.Disabled, false)]
    [InlineData(TwoFactorPolicy.Disabled, true)]
    public async Task 締め出し中は成功記録も二要素の開始もせず満了時に通す(TwoFactorPolicy policy, bool withTotp)
    {
        var harness = Create(policy);
        var user = await AddAsync(harness);
        if (withTotp)
        {
            await harness.Store.EnableTotpAsync(user.Id, "SECRET", 1, []);
        }
        await harness.Store.RecordFailureAsync(user.Id, 1, TimeSpan.FromMinutes(15));
        await harness.Store.RecordFailureAsync(user.Id, 5, TimeSpan.FromMinutes(15));
        var before = await harness.Store.FindByIdAsync(user.Id);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            Assert.Equal(PleasanterSsoSignInOutcome.LockedOut,
                (await harness.Authenticator.SignInAsync(LoginId, Options())).Outcome);
            Assert.Equal(before, await harness.Store.FindByIdAsync(user.Id));
        }
        harness.Time.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromTicks(1));
        Assert.Equal(PleasanterSsoSignInOutcome.LockedOut,
            (await harness.Authenticator.SignInAsync(LoginId, Options())).Outcome);
        harness.Time.Advance(TimeSpan.FromTicks(1));
        var expected = withTotp ? PleasanterSsoSignInOutcome.NeedsSecondFactor
            : policy == TwoFactorPolicy.Required
                ? PleasanterSsoSignInOutcome.NeedsTotpEnrollment : PleasanterSsoSignInOutcome.SignedIn;
        Assert.Equal(expected, (await harness.Authenticator.SignInAsync(LoginId, Options())).Outcome);
    }

    [Fact]
    public async Task 登録する設定なら設定の役割で作りパスワードでは入れない()
    {
        var harness = Create();

        var result = await harness.Authenticator.SignInAsync(
            LoginId,
            Options(PleasanterSsoUnknownUserPolicy.Register, AdminRole.SurveyAdministrator));

        Assert.Equal(PleasanterSsoSignInOutcome.SignedIn, result.Outcome);
        Assert.True(result.Registered);
        var stored = Assert.Single(await harness.Store.ListAsync());
        Assert.Equal(nameof(AdminRole.SurveyAdministrator), stored.Role);
        var (_, passwordHash) = (await harness.Store.FindForLoginAsync(LoginId))!.Value;
        Assert.False(harness.Hasher.Verify(string.Empty, passwordHash).Verified);
        Assert.False(harness.Hasher.Verify(LoginId, passwordHash).Verified);

        // **パスワード未設定の印が付く**（Issue #1086）。一覧で「パスワードなし（SSO のみ）」と分かるようにするため
        Assert.False(await harness.Store.GetPasswordSetAsync(stored.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task 所属未設定では登録済みだけ通し自動登録は拒否する(bool existing)
    {
        var harness = Create();
        if (existing)
        {
            await AddAsync(harness);
        }

        var result = await harness.Authenticator.SignInAsync(LoginId, new PleasanterSsoOptions
        {
            UnknownUser = PleasanterSsoUnknownUserPolicy.Register,
        });
        Assert.Equal(existing ? PleasanterSsoSignInOutcome.SignedIn : PleasanterSsoSignInOutcome.NotAllowed, result.Outcome);
        Assert.False(result.Registered);
        Assert.Equal(existing ? 1 : 0, (await harness.Store.ListAsync()).Count);
    }

    [Fact]
    public async Task 止めた利用者は通さない()
    {
        var harness = Create();
        await AddAsync(harness, isDisabled: true);

        var result = await harness.Authenticator.SignInAsync(LoginId, Options());

        Assert.Equal(PleasanterSsoSignInOutcome.Disabled, result.Outcome);
    }

    [Fact]
    public async Task 本アプリで二要素を登録している人は二要素も通す()
    {
        // ⚠️ **Pleasanter 側の 2 要素に任せきりにしない**（SAML と同じ）
        var harness = Create(TwoFactorPolicy.Disabled);
        var user = await AddAsync(harness);
        await harness.Store.EnableTotpAsync(user.Id, "SECRET", timeStep: 1, []);

        var result = await harness.Authenticator.SignInAsync(LoginId, Options());

        Assert.Equal(PleasanterSsoSignInOutcome.NeedsSecondFactor, result.Outcome);
        Assert.Null((await harness.Store.FindByIdAsync(user.Id))!.LastLoginAt);
    }

    [Fact]
    public async Task 必須なら二要素の登録を求める()
    {
        var harness = Create(TwoFactorPolicy.Required);
        await AddAsync(harness);

        var result = await harness.Authenticator.SignInAsync(LoginId, Options());

        Assert.Equal(PleasanterSsoSignInOutcome.NeedsTotpEnrollment, result.Outcome);
    }
}

/// <summary>Pleasanter のログインで入ったセッションの再検証（Issue #464）。</summary>
public class PleasanterSsoSessionRevalidatorTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-09-24T12:00:00Z");
    private const string SessionId = "session-handle-1";

    private static PleasanterSsoOptions Options(bool enabled = true) => new()
    {
        Enabled = enabled,
        InternalBaseUrl = new Uri("http://pleasanter/"),
        LoginUrl = "/users/login",
        RevalidateInterval = TimeSpan.FromMinutes(5),
    };

    private static System.Security.Claims.ClaimsPrincipal Principal(DateTimeOffset verifiedAt, int userId = 7) =>
        new(new System.Security.Claims.ClaimsIdentity(
            PleasanterSsoClaims.Create(PleasanterSsoClaims.Keys(new PleasanterIdentity(1, userId, "admin", null), verifiedAt)),
            "test"));

    private static (PleasanterSsoSessionRevalidator Revalidator, FakePleasanterSessionVerifier Verifier, FakeTimeProvider Time)
        Create(PleasanterSessionResult result, bool enabled = true)
    {
        var time = new FakeTimeProvider(Now);
        var verifier = new FakePleasanterSessionVerifier(result);
        return (
            new PleasanterSsoSessionRevalidator(
                new StaticPleasanterSsoOptionsProvider(Options(enabled)),
                verifier,
                time,
                NullLogger<PleasanterSsoSessionRevalidator>.Instance),
            verifier,
            time);
    }

    private static PleasanterSessionResult Same() =>
        new(PleasanterSessionStatus.Authenticated, new PleasanterIdentity(1, 7, "admin", null));

    private static DefaultHttpContext Request()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = ".AspNetCore.Cookies=abc; q.admin=own";
        return context;
    }

    [Fact]
    public async Task 印の無いセッションは対象外()
    {
        var (revalidator, verifier, _) = Create(Same());

        var result = await revalidator.RevalidateAsync(
            Request(),
            new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity()),
            SessionId);

        Assert.Equal(PleasanterSsoRevalidation.NotApplicable, result);
        Assert.Equal(0, verifier.Calls);
    }

    [Fact]
    public async Task 間隔内なら問い合わせずに通す()
    {
        var (revalidator, verifier, _) = Create(PleasanterSessionResult.Error("unused"));

        var result = await revalidator.RevalidateAsync(Request(), Principal(Now.AddMinutes(-4)), SessionId);

        Assert.Equal(PleasanterSsoRevalidation.Valid, result);
        Assert.Equal(0, verifier.Calls);
    }

    [Fact]
    public async Task 間隔を過ぎたら要求のcookieで問い合わせ同じ人なら次の間隔まで覚える()
    {
        var (revalidator, verifier, time) = Create(Same());

        var first = await revalidator.RevalidateAsync(Request(), Principal(Now.AddMinutes(-6)), SessionId);
        Assert.Equal(PleasanterSsoRevalidation.Valid, first);
        Assert.Equal(1, verifier.Calls);
        Assert.Equal(".AspNetCore.Cookies=abc; q.admin=own", verifier.LastCookies.ToString());

        // **覚えた時刻から数える。** セッションに載ったログイン時の時刻のままだと、毎回問い合わせる
        time.Advance(TimeSpan.FromMinutes(4));
        await revalidator.RevalidateAsync(Request(), Principal(Now.AddMinutes(-6)), SessionId);
        Assert.Equal(1, verifier.Calls);

        time.Advance(TimeSpan.FromMinutes(2));
        await revalidator.RevalidateAsync(Request(), Principal(Now.AddMinutes(-6)), SessionId);
        Assert.Equal(2, verifier.Calls);
    }

    [Fact]
    public async Task 別人に替わっていれば落とす()
    {
        var (revalidator, _, _) = Create(
            new PleasanterSessionResult(PleasanterSessionStatus.Authenticated, new PleasanterIdentity(1, 8, "other", null)));

        var result = await revalidator.RevalidateAsync(Request(), Principal(Now.AddHours(-1)), SessionId);

        Assert.Equal(PleasanterSsoRevalidation.Rejected, result);
    }

    [Fact]
    public async Task 別テナントの同じ利用者IDでも落とす()
    {
        var (revalidator, _, _) = Create(
            new PleasanterSessionResult(PleasanterSessionStatus.Authenticated, new PleasanterIdentity(2, 7, "admin", null)));

        var result = await revalidator.RevalidateAsync(Request(), Principal(Now.AddHours(-1)), SessionId);

        Assert.Equal(PleasanterSsoRevalidation.Rejected, result);
    }

    [Fact]
    public async Task 所属を外れた既存ユーザーも再確認で落とす()
    {
        var (revalidator, verifier, time) = Create(Same());
        await revalidator.RevalidateAsync(Request(), Principal(Now.AddHours(-1)), SessionId);
        verifier.Result = new PleasanterSessionResult(PleasanterSessionStatus.NotAllowed, Reason: "membership-not-allowed");
        time.Advance(TimeSpan.FromMinutes(6));
        Assert.Equal(PleasanterSsoRevalidation.Rejected,
            await revalidator.RevalidateAsync(Request(), Principal(Now.AddHours(-1)), SessionId));
    }

    [Fact]
    public async Task ログアウトしていれば落とす()
    {
        var (revalidator, _, _) = Create(PleasanterSessionResult.Unauthenticated("http-401"));

        var result = await revalidator.RevalidateAsync(Request(), Principal(Now.AddHours(-1)), SessionId);

        Assert.Equal(PleasanterSsoRevalidation.Rejected, result);
    }

    [Fact]
    public async Task 問い合わせられなければ延ばさずに落とす()
    {
        var (revalidator, verifier, time) = Create(Same());
        await revalidator.RevalidateAsync(Request(), Principal(Now.AddHours(-1)), SessionId);

        // **一度通った後でも、問い合わせられなければ通さない**
        verifier.Result = PleasanterSessionResult.Error("timeout");
        time.Advance(TimeSpan.FromMinutes(6));
        var result = await revalidator.RevalidateAsync(Request(), Principal(Now.AddHours(-1)), SessionId);

        Assert.Equal(PleasanterSsoRevalidation.UpstreamError, result);
    }

    [Fact]
    public async Task 機能を止めたらそれで入った人も落とす()
    {
        var (revalidator, verifier, _) = Create(Same(), enabled: false);

        var result = await revalidator.RevalidateAsync(Request(), Principal(Now), SessionId);

        Assert.Equal(PleasanterSsoRevalidation.Rejected, result);
        Assert.Equal(0, verifier.Calls);
    }

    [Fact]
    public async Task 確かめた時刻が読めなければ問い合わせる()
    {
        var (revalidator, verifier, _) = Create(Same());
        var principal = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            [
                new System.Security.Claims.Claim(PleasanterSsoClaims.TenantId, "1"),
                new System.Security.Claims.Claim(PleasanterSsoClaims.UserId, "7"),
                new System.Security.Claims.Claim(PleasanterSsoClaims.VerifiedAt, "not-a-number"),
            ],
            "test"));

        var result = await revalidator.RevalidateAsync(Request(), principal, SessionId);

        Assert.Equal(PleasanterSsoRevalidation.Valid, result);
        Assert.Equal(1, verifier.Calls);
    }
}
