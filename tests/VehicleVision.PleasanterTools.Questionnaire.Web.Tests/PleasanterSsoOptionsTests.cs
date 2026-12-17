using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using VehicleVision.PleasanterTools.Questionnaire.Data;
using VehicleVision.PleasanterTools.Questionnaire.Web.Services;
using SessionLink = VehicleVision.PleasanterTools.SessionLink;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Tests;

/// <summary>
/// Pleasanter のログインで入る設定の読み取り（Issue #464・#1171）。
/// **読み取りと検証そのものは SessionLink の試験が受け持つ。** ここでは、本アプリが渡す接頭辞・役割・既定値と、
/// 誤りを <see cref="InvalidOperationException"/> で伝えることを確かめる。
/// </summary>
public class PleasanterSsoOptionsTests
{
    private static readonly SessionLink.PleasanterSsoOptionKeys Keys = PleasanterSsoDefaults.Keys;

    private static PleasanterSsoSettings Read(Dictionary<string, string?> values) =>
        PleasanterSsoOptionsProvider.ReadValues(key => values.GetValueOrDefault(key));

    private static Dictionary<string, string?> Enabled() => new()
    {
        [Keys.EnabledKey] = "true",
        [Keys.InternalBaseUrlKey] = "https://pleasanter:8080",
        [Keys.LoginUrlKey] = "/users/login",
    };

    [Fact]
    public void 鍵の名前は置き換える前と同じ()
    {
        Assert.Equal("QUESTIONNAIRE_PLEASANTERSSO_ENABLED", Keys.EnabledKey);
        Assert.Equal("QUESTIONNAIRE_PLEASANTERSSO_INTERNALBASEURL", Keys.InternalBaseUrlKey);
        Assert.Equal("QUESTIONNAIRE_PLEASANTERSSO_LOGINURL", Keys.LoginUrlKey);
        Assert.Equal("QUESTIONNAIRE_PLEASANTERSSO_LOGOUTURL", Keys.LogoutUrlKey);
        Assert.Equal("QUESTIONNAIRE_PLEASANTERSSO_COOKIENAMES", Keys.CookieNamesKey);
        Assert.Equal("QUESTIONNAIRE_PLEASANTERSSO_UNKNOWNUSER", Keys.UnknownUserKey);
        Assert.Equal("QUESTIONNAIRE_PLEASANTERSSO_REGISTERROLE", Keys.RegisterRoleKey);
        Assert.Equal("QUESTIONNAIRE_PLEASANTERSSO_REVALIDATEMINUTES", Keys.RevalidateMinutesKey);
        Assert.Equal("QUESTIONNAIRE_PLEASANTERSSO_TIMEOUTSECONDS", Keys.TimeoutSecondsKey);
        Assert.Equal("QUESTIONNAIRE_PLEASANTERSSO_ALLOWEDDEPTIDS", Keys.AllowedDeptIdsKey);
        Assert.Equal("QUESTIONNAIRE_PLEASANTERSSO_ALLOWEDGROUPIDS", Keys.AllowedGroupIdsKey);
    }

    [Fact]
    public void 何も書かなければ無効で本人確認の設定は読まない()
    {
        var settings = Read([]);

        Assert.False(settings.Enabled);
        Assert.Null(settings.Verification);
        Assert.Equal(SessionLink.PleasanterSsoUnknownUserPolicy.Reject, settings.Admin.UnknownUser);
        Assert.Equal(AdminRole.Editor, settings.RegisterRole);
        Assert.Equal(TimeSpan.FromMinutes(5), settings.Admin.RevalidateInterval);
    }

    [Fact]
    public void 有効にすると内部URLの末尾をそろえ既定のcookie名だけを転送する()
    {
        var settings = Read(Enabled());

        Assert.True(settings.Enabled);
        var verification = Assert.IsType<SessionLink.PleasanterSsoOptions>(settings.Verification);
        Assert.Equal(new Uri("https://pleasanter:8080/"), verification.BaseUrl);
        Assert.Equal(".AspNetCore.Cookies", verification.CookieName);
        Assert.Empty(verification.AdditionalCookieNames);
    }

    [Fact]
    public void 内部のhttpはALLOWINTERNALHTTPがあるときだけ受け付ける()
    {
        var values = Enabled();
        values[Keys.InternalBaseUrlKey] = "http://pleasanter:8080/";

        Assert.Throws<InvalidOperationException>(() => Read(values));

        values[Keys.AllowInternalHttpKey] = "true";
        Assert.Equal(new Uri("http://pleasanter:8080/"), Read(values).Verification!.BaseUrl);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Keys_InternalBaseUrl)]
    [InlineData(Keys_LoginUrl)]
    public void 有効なのに必須の値が無ければ例外(string? missing)
    {
        var values = Enabled();
        if (missing is not null)
        {
            values.Remove(missing);
        }

        if (missing is null)
        {
            Assert.NotNull(Read(values));
            return;
        }

        Assert.Throws<InvalidOperationException>(() => Read(values));
    }

    private const string Keys_InternalBaseUrl = "QUESTIONNAIRE_PLEASANTERSSO_INTERNALBASEURL";
    private const string Keys_LoginUrl = "QUESTIONNAIRE_PLEASANTERSSO_LOGINURL";

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("1,a")]
    [InlineData(",,,")]
    [InlineData("2147483648")]
    public void 所属の不正なIDを黙って無制限にしない(string value)
    {
        Assert.Throws<InvalidOperationException>(() => Read(new()
        {
            [Keys.AllowedDeptIdsKey] = value,
        }));
        Assert.Throws<InvalidOperationException>(() => Read(new()
        {
            [Keys.AllowedGroupIdsKey] = value,
        }));
    }

    [Fact]
    public void 所属のIDはカンマか改行で読み重複は取り除く()
    {
        var settings = Read(new()
        {
            [Keys.AllowedDeptIdsKey] = "1, 2\n2\r\n3",
            [Keys.AllowedGroupIdsKey] = "10,10",
        });

        Assert.Equal([1, 2, 3], settings.Admin.AllowedDeptIds.ToArray());
        Assert.Equal([10], settings.Admin.AllowedGroupIds.ToArray());
        Assert.True(settings.Admin.HasMembershipRestriction);
    }

    [Theory]
    [InlineData("q")]
    [InlineData("q.admin")]
    [InlineData("a b")]
    [InlineData(",,,")]
    public void 本アプリのcookieと重なる指定や使えない名前は拒否する(string cookieNames)
    {
        var values = Enabled();
        values[Keys.CookieNamesKey] = cookieNames;

        Assert.Throws<InvalidOperationException>(() => Read(values));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("Administrator")]
    [InlineData("Editor, SurveyAdministrator")]
    [InlineData("Root")]
    public void 登録時の役割は名前だけを受け付け管理者は拒否する(string role)
    {
        Assert.Throws<InvalidOperationException>(() => Read(new() { [Keys.RegisterRoleKey] = role }));
    }

    [Theory]
    [InlineData("Reject,Register")]
    [InlineData("1")]
    [InlineData("other")]
    public void 未登録の利用者の扱いは名前だけを受け付ける(string value)
    {
        Assert.Throws<InvalidOperationException>(() => Read(new() { [Keys.UnknownUserKey] = value }));
    }

    [Theory]
    [InlineData("REVALIDATEMINUTES", "0")]
    [InlineData("REVALIDATEMINUTES", "61")]
    [InlineData("TIMEOUTSECONDS", "0")]
    [InlineData("TIMEOUTSECONDS", "31")]
    [InlineData("ENABLED", "yes")]
    [InlineData("LOGINURL", "//other")]
    public void 読めない値は黙って既定へ落とさない(string suffix, string value)
    {
        var values = Enabled();
        values["QUESTIONNAIRE_PLEASANTERSSO_" + suffix] = value;

        Assert.Throws<InvalidOperationException>(() => Read(values));
    }

    [Fact]
    public void 数値と列挙を読む()
    {
        var values = Enabled();
        values[Keys.UnknownUserKey] = "register";
        values[Keys.RegisterRoleKey] = "SurveyAdministrator";
        values[Keys.RevalidateMinutesKey] = "15";
        values[Keys.TimeoutSecondsKey] = "3";
        values[Keys.CookieNamesKey] = ".AspNetCore.Cookies, MyCookie";

        var settings = Read(values);

        Assert.Equal(SessionLink.PleasanterSsoUnknownUserPolicy.Register, settings.Admin.UnknownUser);
        Assert.Equal(AdminRole.SurveyAdministrator, settings.RegisterRole);
        Assert.Equal(TimeSpan.FromMinutes(15), settings.Admin.RevalidateInterval);
        Assert.Equal(TimeSpan.FromSeconds(3), settings.Verification!.Timeout);
        Assert.Equal(".AspNetCore.Cookies", settings.Verification.CookieName);
        Assert.Equal(["MyCookie"], settings.Verification.AdditionalCookieNames.ToArray());
    }

    [Fact]
    public void cookie名は完全一致で転送し本アプリのcookieは転送しない()
    {
        var verification = Read(Enabled()).Verification!;
        using var client = new SessionLink.PleasanterSsoClient(verification);

        var forwarded = client.GetForwardingCookie(
            [".AspNetCore.Cookies=a; .AspNetCore.CookiesC1=b; Pleasanter_SessionGuid=c; q.admin=d; .AspNetCore.CookiesX=e"]);

        Assert.Equal(".AspNetCore.Cookies=a; .AspNetCore.CookiesC1=b", forwarded);
    }
}

/// <summary>Pleasanter のログインで入る設定の優先順位と保存（Issue #464）。</summary>
public class PleasanterSsoOptionsProviderTests
{
    private sealed class FakeStore(PleasanterSsoSettingValues values) : IPleasanterSsoSettingStore
    {
        public PleasanterSsoSettingValues Values { get; private set; } = values;

        public int Reads { get; private set; }

        public Task<PleasanterSsoSettingValues> GetAsync(CancellationToken cancellationToken = default)
        {
            Reads++;
            return Task.FromResult(Values);
        }

        public Task SaveAsync(PleasanterSsoSettingValues values, CancellationToken cancellationToken = default)
        {
            Values = values;
            return Task.CompletedTask;
        }
    }

    private static PleasanterSsoOptionsProvider Create(
        Dictionary<string, string?> external,
        FakeStore store,
        FakeTimeProvider? time = null) =>
        new(
            new ConfigurationBuilder().AddInMemoryCollection(external).Build(),
            store,
            time ?? new FakeTimeProvider(),
            NullLogger<PleasanterSsoOptionsProvider>.Instance);

    [Fact]
    public async Task 外部設定がDBより優先され固定項目になる()
    {
        var store = new FakeStore(new PleasanterSsoSettingValues
        {
            Enabled = "true",
            InternalBaseUrl = "https://db-pleasanter/",
            LoginUrl = "/users/login",
        });
        var provider = Create(
            new() { [PleasanterSsoDefaults.Keys.InternalBaseUrlKey] = "https://env-pleasanter:8080/" },
            store);

        var snapshot = await provider.GetAsync();

        Assert.True(snapshot.Settings.Enabled);
        Assert.Equal(new Uri("https://env-pleasanter:8080/"), snapshot.Settings.Verification!.BaseUrl);
        Assert.Contains(PleasanterSsoDefaults.Keys.InternalBaseUrlKey, snapshot.FixedKeys);
    }

    [Fact]
    public async Task 固定項目は画面から保存してもDBの退避値を変えない()
    {
        var store = new FakeStore(new PleasanterSsoSettingValues { InternalBaseUrl = "https://kept/" });
        var provider = Create(
            new() { [PleasanterSsoDefaults.Keys.InternalBaseUrlKey] = "https://env/" },
            store);

        await provider.SaveAsync(new PleasanterSsoSettingValues
        {
            Enabled = "true",
            InternalBaseUrl = "https://from-screen/",
            LoginUrl = "/users/login",
        });

        Assert.Equal("https://kept/", store.Values.InternalBaseUrl);
        Assert.Equal("true", store.Values.Enabled);
    }

    [Fact]
    public async Task 所属の設定も外部優先で保存とプレビューに反映する()
    {
        var store = new FakeStore(new PleasanterSsoSettingValues { AllowedDeptIds = "10", AllowedGroupIds = "20" });
        var provider = Create(new() { [PleasanterSsoDefaults.Keys.AllowedDeptIdsKey] = "30" }, store);
        var request = new PleasanterSsoSettingValues { AllowedDeptIds = "40", AllowedGroupIds = "50" };
        var preview = await provider.PreviewAsync(request, forceEnabled: false);
        Assert.Equal([30], preview.Settings.Admin.AllowedDeptIds.ToArray());
        Assert.Equal([50], preview.Settings.Admin.AllowedGroupIds.ToArray());
        Assert.Equal("20", store.Values.AllowedGroupIds);
        var saved = await provider.SaveAsync(request);
        Assert.Contains(PleasanterSsoDefaults.Keys.AllowedDeptIdsKey, saved.FixedKeys);
        Assert.Equal("10", store.Values.AllowedDeptIds);
        Assert.Equal("50", store.Values.AllowedGroupIds);
        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.SaveAsync(request with { AllowedGroupIds = "broken" }));
        Assert.Equal("50", store.Values.AllowedGroupIds);
    }

    [Fact]
    public async Task 壊れた設定は保存しない()
    {
        var store = new FakeStore(new PleasanterSsoSettingValues());
        var provider = Create([], store);

        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.SaveAsync(
            new PleasanterSsoSettingValues { Enabled = "true", LoginUrl = "/users/login" }));

        Assert.Null(store.Values.Enabled);
    }

    [Fact]
    public async Task 読めないDBの値は無効として扱い画面ごと落とさない()
    {
        var store = new FakeStore(new PleasanterSsoSettingValues { Enabled = "true", RevalidateMinutes = "x" });
        var provider = Create([], store);

        var snapshot = await provider.GetAsync();

        Assert.False(snapshot.Settings.Enabled);
    }

    [Fact]
    public async Task 読んだ値は30秒だけ覚え保存すると入れ替える()
    {
        var time = new FakeTimeProvider();
        var store = new FakeStore(new PleasanterSsoSettingValues());
        var provider = Create([], store, time);

        await provider.GetAsync();
        await provider.GetAsync();
        Assert.Equal(1, store.Reads);

        await provider.SaveAsync(new PleasanterSsoSettingValues
        {
            Enabled = "true",
            InternalBaseUrl = "https://pleasanter/",
            LoginUrl = "/users/login",
        });
        Assert.True((await provider.GetAsync()).Settings.Enabled);

        time.Advance(TimeSpan.FromSeconds(31));
        await provider.GetAsync();
        Assert.True(store.Reads >= 3);
    }

    [Fact]
    public async Task 試験では無効のままでも有効として組み立てる()
    {
        var store = new FakeStore(new PleasanterSsoSettingValues());
        var provider = Create([], store);

        var snapshot = await provider.PreviewAsync(
            new PleasanterSsoSettingValues
            {
                Enabled = "false",
                InternalBaseUrl = "https://pleasanter/",
                LoginUrl = "/users/login",
            },
            forceEnabled: true);

        Assert.True(snapshot.Settings.Enabled);
        Assert.Null(store.Values.InternalBaseUrl);
    }
}
