using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using VehicleVision.PleasanterTools.Core.Web.Testing;
using VehicleVision.PleasanterTools.Questionnaire.Data;
using VehicleVision.PleasanterTools.Questionnaire.Web.Services;

namespace VehicleVision.PleasanterTools.Questionnaire.Integration.Tests;

/// <summary>
/// 「パスワード設定済み」の印（Issue #1086）を切り替える口
/// （<c>POST /api/admin/users/{id}/sso-only</c>）の権限・自分への扱い・監査・一覧を、本アプリの組み立てで確かめる。
/// </summary>
/// <remarks>
/// 印はログインの成否を変えない。表示と切り替えだけの機能で、パスキー（Issue #1148 で削除）とは独立している。
/// </remarks>
public class AdminSsoOnlyEndToEndTests
{
    [Fact]
    public async Task 切り替えは一覧のpasswordSetへ出て_監査に誰がどちらへかが残る()
    {
        await using var host = await AdminContractHost.StartAsync();
        var target = await host.SeedAdminAsync(withTotp: false);
        var targetId = await UserIdAsync(host, target);
        var (operatorClient, operatorAdmin) = await LoggedInOperatorAsync(host);

        Assert.True((await UsersAsync(operatorClient))[targetId].GetProperty("passwordSet").GetBoolean());

        using (var set = await operatorClient.PostAsJsonAsync(
            $"/api/admin/users/{targetId}/sso-only", new { ssoOnly = true }))
        {
            Assert.Equal(HttpStatusCode.OK, set.StatusCode);
            using var body = JsonDocument.Parse(await set.Content.ReadAsStringAsync());
            Assert.True(body.RootElement.GetProperty("ssoOnly").GetBoolean());
        }

        Assert.False((await UsersAsync(operatorClient))[targetId].GetProperty("passwordSet").GetBoolean());

        // 相手のパスワードでのログインは、そのまま通る（印はログインの成否を変えない）
        using (var targetClient = host.CreateClient())
        using (var login = await host.LoginAsync(targetClient, target))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        var audit = Assert.Single(await AdminAuditAsync(host, "POST /api/admin/users/{adminUserId}/sso-only"));
        Assert.True(audit.Succeeded);
        Assert.Equal("AdminUser", audit.TargetType);
        Assert.Equal(targetId.ToString(), audit.TargetId, ignoreCase: true);
        Assert.Equal(operatorAdmin.LoginId, audit.ActorLoginId);
        Assert.Contains("\"ssoOnly\":\"true\"", audit.DetailJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ユーザー管理の権限が無ければ切り替えられない()
    {
        await using var host = await AdminContractHost.StartAsync();
        var target = await host.SeedAdminAsync(withTotp: false);
        var targetId = await UserIdAsync(host, target);
        var loginId = $"editor-{Guid.NewGuid():N}@example.test";
        var password = $"Pw-{Guid.NewGuid():N}";
        Assert.NotNull(await host.Services.GetRequiredService<IAdminUserStore>().CreateAsync(
            loginId, host.Services.GetRequiredService<PasswordHasher>().Hash(password), "Editor", "en"));
        using var editorClient = host.CreateClient();
        using (var login = await host.LoginAsync(editorClient, new SeededAdmin(loginId, password)))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        using var denied = await editorClient.PostAsJsonAsync(
            $"/api/admin/users/{targetId}/sso-only", new { ssoOnly = true });

        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task 自分をパスワードありへ戻す操作は拒み_パスワードなしにする向きは通し_居ない管理者は404()
    {
        await using var host = await AdminContractHost.StartAsync();
        var (operatorClient, operatorAdmin) = await LoggedInOperatorAsync(host);
        var ownId = await UserIdAsync(host, operatorAdmin);

        using (var toSet = await operatorClient.PostAsJsonAsync(
            $"/api/admin/users/{ownId}/sso-only", new { ssoOnly = false }))
        {
            Assert.Equal(HttpStatusCode.Conflict, toSet.StatusCode);
        }

        using (var toPasswordless = await operatorClient.PostAsJsonAsync(
            $"/api/admin/users/{ownId}/sso-only", new { ssoOnly = true }))
        {
            Assert.Equal(HttpStatusCode.OK, toPasswordless.StatusCode);
        }

        Assert.False((await UsersAsync(operatorClient))[ownId].GetProperty("passwordSet").GetBoolean());

        using var missing = await operatorClient.PostAsJsonAsync(
            $"/api/admin/users/{Guid.NewGuid()}/sso-only", new { ssoOnly = true });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    /// <summary>ユーザ管理者（<c>users.write</c> を持つ Administrator）でログインした client。</summary>
    private static async Task<(HttpClient Client, SeededAdmin Admin)> LoggedInOperatorAsync(AdminContractHost host)
    {
        var admin = await host.SeedAdminAsync(withTotp: false);
        var client = host.CreateClient();
        using var login = await host.LoginAsync(client, admin);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return (client, admin);
    }

    private static async Task<Guid> UserIdAsync(AdminContractHost host, SeededAdmin admin) =>
        (await host.Services.GetRequiredService<IAdminUserStore>().FindForLoginAsync(admin.LoginId))!.Value.User.Id;

    private static async Task<IReadOnlyList<AuditEntry>> AdminAuditAsync(AdminContractHost host, string actionPrefix) =>
        [.. (await host.Services.GetRequiredService<IAuditLogStore>()
                .ListAsync(new AuditLogQuery { Limit = AuditLogQuery.MaxLimit }))
            .Where(entry => entry.Action.StartsWith(actionPrefix, StringComparison.Ordinal))];

    private static async Task<Dictionary<Guid, JsonElement>> UsersAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/admin/users");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("users").EnumerateArray()
            .ToDictionary(user => user.GetProperty("adminUserId").GetGuid(), user => user.Clone());
    }
}
