using VehicleVision.PleasanterTools.Core.Web;
using VehicleVision.PleasanterTools.Core.Web.RateLimiting;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Tests;

/// <summary>共有ストア（Redis）の代わりの数え。呼び出しの記録・障害・残り時間の指定ができる。</summary>
internal sealed class FakeRateLimitCounter : IRateLimitCounterAdvanced
{
    private readonly Dictionary<string, long> _counts = [];

    public bool Throws { get; set; }

    public TimeSpan Remaining { get; init; } = TimeSpan.FromSeconds(42);

    public List<(string Key, long? WindowStart, TimeSpan Window, int Permits)> Calls { get; } = [];

    public ValueTask<RateLimitCount> AddAsync(
        string key,
        long? windowStart,
        TimeSpan windowLength,
        int permits,
        CancellationToken cancellationToken = default)
    {
        if (Throws)
        {
            throw new InvalidOperationException("Redis が応えない");
        }

        Calls.Add((key, windowStart, windowLength, permits));
        var count = _counts.GetValueOrDefault(key) + permits;
        _counts[key] = count;
        return ValueTask.FromResult(new RateLimitCount(count, Remaining));
    }

    public Task<int> HitAsync(string key, long window, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("本アプリは最初の加算からの窓だけを使う");
}
