using System.Threading.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using VehicleVision.PleasanterTools.Core.Web;
using VehicleVision.PleasanterTools.Questionnaire.Web.Services;

namespace VehicleVision.PleasanterTools.Questionnaire.Web.Tests;

/// <summary>複数プロセス用の固定窓と障害時の倒れ方を確かめる。</summary>
public class SharedRateLimitingTests
{
    [Fact]
    public async Task 別プロセス相当の枠を合計して上限を守る()
    {
        var store = new FakeRateLimitCounter();
        using var first = Build(store, permitLimit: 10);
        using var second = Build(store, permitLimit: 10);

        var leases = new List<bool>();
        for (var i = 0; i < 6; i++)
        {
            leases.Add((await first.AcquireAsync()).IsAcquired);
            leases.Add((await second.AcquireAsync()).IsAcquired);
        }

        Assert.Equal(10, leases.Count(acquired => acquired));
        Assert.Equal(2, leases.Count(acquired => !acquired));
    }

    [Fact]
    public async Task 同期取得では通さず非同期取得で共有枠を使う()
    {
        var store = new FakeRateLimitCounter();
        using var limiter = Build(store, permitLimit: 1);

        Assert.False(limiter.AttemptAcquire().IsAcquired);
        Assert.True((await limiter.AcquireAsync()).IsAcquired);
        Assert.False((await limiter.AcquireAsync()).IsAcquired);
    }

    [Fact]
    public async Task KVSが落ちてもプロセス内の上限を超えた要求は拒否する()
    {
        using var limiter = Build(new FakeRateLimitCounter { Throws = true }, permitLimit: 10);

        var leases = new List<bool>();
        for (var i = 0; i < 12; i++)
        {
            leases.Add((await limiter.AcquireAsync()).IsAcquired);
        }

        Assert.Equal(10, leases.Count(acquired => acquired));
        Assert.Equal(2, leases.Count(acquired => !acquired));
    }

    [Fact]
    public async Task 共有ストアの鍵と窓は_置き換え前と同じ形になる()
    {
        var store = new FakeRateLimitCounter();
        using var limiter = Build(store, permitLimit: 1);

        (await limiter.AcquireAsync()).Dispose();
        using var rejected = await limiter.AcquireAsync();

        // 鍵は「枠の名前:対象」。窓の番号を足さず、最初の加算から数える（Redis の鍵と期限を変えない）
        Assert.All(store.Calls, call =>
        {
            Assert.Equal("login:192.0.2.1", call.Key);
            Assert.Null(call.WindowStart);
            Assert.Equal(TimeSpan.FromMinutes(5), call.Window);
        });
        Assert.True(rejected.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter));
        Assert.Equal(TimeSpan.FromSeconds(42), retryAfter);
    }

    [Fact]
    public void 未設定ならプロセス内を選ぶ()
    {
        var options = SharedStateOptions.FromConfiguration(
            new ConfigurationBuilder().Build());

        Assert.False(options.UseRedis);
    }

    [Fact]
    public void Redis以外の共有先は黙って受け入れない()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [SharedStateOptions.StoreKey] = "Memory",
            })
            .Build();

        Assert.Throws<InvalidOperationException>(
            () => SharedStateOptions.FromConfiguration(configuration));
    }

    /// <summary>アプリが組むのと同じ経路で、1 プロセス分の枠を作る。</summary>
    private static RateLimiter Build(
        IRateLimitCounterAdvanced store,
        int permitLimit)
    {
        var partition = RateLimitPartitions.FixedWindow(
            "192.0.2.1",
            "login",
            permitLimit,
            TimeSpan.FromMinutes(5),
            SharedRateLimiting.CreateWithLocalFallback(store, NullLogger.Instance));
        return partition.Factory(partition.PartitionKey);
    }
}
