using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using VehicleVision.PleasanterTools.Questionnaire.Data;
using VehicleVision.PleasanterTools.Questionnaire.Web.Services;
using SessionLink = VehicleVision.PleasanterTools.SessionLink;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Tests;

/// <summary>決まった設定を返すだけの <see cref="IPleasanterSsoOptionsProvider"/>。</summary>
internal sealed class StaticPleasanterSsoOptionsProvider(PleasanterSsoSettings settings)
    : IPleasanterSsoOptionsProvider
{
    public PleasanterSsoSettings Settings { get; set; } = settings;

    public Task<PleasanterSsoOptionsSnapshot> GetAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new PleasanterSsoOptionsSnapshot(
            Settings,
            new PleasanterSsoSettingValues(),
            new HashSet<string>()));

    public Task<PleasanterSsoOptionsSnapshot> PreviewAsync(
        PleasanterSsoSettingValues values,
        bool forceEnabled,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PleasanterSsoOptionsSnapshot> SaveAsync(
        PleasanterSsoSettingValues values,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}

/// <summary>決まった答えを返し、渡された cookie を覚える <see cref="IPleasanterSsoVerifier"/>。</summary>
internal sealed class FakePleasanterSsoVerifier(PleasanterSsoResult result) : IPleasanterSsoVerifier
{
    public PleasanterSsoResult Result { get; set; } = result;

    public int Calls { get; private set; }

    public StringValues LastCookies { get; private set; }

    public Task<PleasanterSsoResult> VerifyAsync(
        StringValues cookieHeaders,
        PleasanterSsoSettings settings,
        CancellationToken cancellationToken = default)
    {
        Calls++;
        LastCookies = cookieHeaders;
        return Task.FromResult(Result);
    }
}

/// <summary>試験用の <see cref="PleasanterSsoSettings"/>。</summary>
internal static class SsoTestSettings
{
    public static PleasanterSsoSettings Create(
        bool enabled = true,
        SessionLink.PleasanterSsoUnknownUserPolicy unknownUser = SessionLink.PleasanterSsoUnknownUserPolicy.Reject,
        string registerRole = "Editor",
        int[]? allowedDeptIds = null,
        TimeSpan? revalidateInterval = null) => new(
        new SessionLink.PleasanterSsoAdminSettings
        {
            Enabled = enabled,
            LoginUrl = "/users/login",
            UnknownUser = unknownUser,
            RegisterRole = registerRole,
            AllowedDeptIds = [.. allowedDeptIds ?? []],
            RevalidateInterval = revalidateInterval ?? TimeSpan.FromMinutes(5),
        },
        enabled ? new SessionLink.PleasanterSsoOptions { BaseUrl = new Uri("https://pleasanter/") } : null);
}

/// <summary>書かれたログを文字列で覚えるロガー。**秘密がログへ出ないことを確かめる。**</summary>
internal sealed class ListLogger<T> : ILogger<T>
{
    public List<string> Messages { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        Messages.Add($"{logLevel}: {formatter(state, exception)} {exception}");
    }
}
