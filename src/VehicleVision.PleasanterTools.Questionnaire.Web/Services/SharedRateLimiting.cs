using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using VehicleVision.PleasanterTools.Core.Web;
using VehicleVision.PleasanterTools.Core.Web.RateLimiting;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Services;

/// <summary>Core の共有レート制限（<see cref="SharedRateLimiter"/>）を、本アプリの方針で組み立てる。</summary>
public static class SharedRateLimiting
{
    /// <summary>
    /// 保管先が使えないときは**プロセス内の数えへ倒す**枠を作る。
    /// </summary>
    /// <remarks>
    /// 保管先が正常でもプロセス内の数えを進めておく（落ちた瞬間に枠が空へ戻らないように）。
    /// 障害の警告は 1 分に 1 回へ間引く。
    /// </remarks>
    /// <param name="counter">数えの保管先。</param>
    /// <param name="logger">警告の出力先。分類名はこのロガーのものになる。</param>
    /// <param name="timeProvider">時刻。</param>
    public static SharedRateLimiter CreateWithLocalFallback(
        IRateLimitCounter counter,
        ILogger logger,
        TimeProvider? timeProvider = null) =>
        new(
            counter,
            timeProvider ?? TimeProvider.System,
            new CategoryLogger(logger),
            new SharedRateLimiterOptions
            {
                FailureMode = RateLimitFailureMode.LocalFallback,
                AlwaysAdvanceLocal = true,
                WarningInterval = TimeSpan.FromMinutes(1),
            });

    /// <summary>ログの分類名を呼び出し側のものに保つ。</summary>
    private sealed class CategoryLogger(ILogger inner) : ILogger<SharedRateLimiter>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => inner.BeginScope(state);

        public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            inner.Log(logLevel, eventId, state, exception, formatter);
    }
}

/// <summary>Redis（Valkey）で固定窓を数える。Core は Redis の実装を持たないため、本アプリが持つ。</summary>
/// <remarks>鍵は <c>{接頭辞}rate:{Core が渡す鍵}</c>。窓は最初の加算から数える（<c>PEXPIRE</c>）。</remarks>
public sealed class RedisRateLimitCounter(
    IConnectionMultiplexer connection,
    SharedStateOptions options) : IRateLimitCounterAdvanced
{
    private const string AddScript =
        "local count = redis.call('INCRBY', KEYS[1], ARGV[1]); "
        + "if count == tonumber(ARGV[1]) then redis.call('PEXPIRE', KEYS[1], ARGV[2]); end; "
        + "local ttl = redis.call('PTTL', KEYS[1]); "
        + "return {count, ttl};";

    public async ValueTask<RateLimitCount> AddAsync(
        string key,
        long? windowStart,
        TimeSpan windowLength,
        int permits,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // 時刻揃えの窓は、窓ごとに別の鍵にする（本アプリは最初の加算からの窓だけを使う）
        var redisKey = options.KeyPrefix + "rate:" + key
            + (windowStart is { } start ? "@" + start.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty);
        var result = (RedisResult[]?)await connection.GetDatabase()
            .ScriptEvaluateAsync(
                AddScript,
                [redisKey],
                [permits, Math.Max(1L, (long)windowLength.TotalMilliseconds)])
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("Redis からレート制限の結果が返らなかった。");
        cancellationToken.ThrowIfCancellationRequested();

        return new RateLimitCount(
            (long)result[0],
            TimeSpan.FromMilliseconds(Math.Max(0L, (long)result[1])));
    }

    public async Task<int> HitAsync(string key, long window, CancellationToken cancellationToken = default) =>
        (int)(await AddAsync(key, window, TimeSpan.FromHours(25), 1, cancellationToken).ConfigureAwait(false)).Count;
}
