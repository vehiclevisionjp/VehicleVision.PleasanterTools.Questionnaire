using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Dnc = VehicleVision.PleasanterTools.DotNetClient;

namespace VehicleVision.PleasanterTools.Questionnaire.Pleasanter.Tests;

/// <summary>
/// DotNetClient の上に組んだ <see cref="PleasanterGateway"/> の確認（Issue #844）。
/// 失敗の分類・本文の <c>StatusCode</c>・<c>BaseUrl</c> の検査・リダイレクトを辿らないこと・API キーと URL を出さないこと。
/// </summary>
public class PleasanterGatewayTests
{
    private const string ApiKey = "test-api-key-not-a-real-secret";
    private const string OkBody = """{ "StatusCode": 200, "Id": 42, "Message": "ok", "Response": { "Data": [] } }""";

    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(Uri Uri, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.RequestUri!, body));
            return respond(request);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static PleasanterGateway Create(HttpMessageHandler handler, string baseUrl = "https://pleasanter.example.test", bool allowInsecureHttp = false) =>
        new(
            new HttpClient(handler),
            new PleasanterOptions
            {
                BaseUrl = baseUrl,
                ApiKey = ApiKey,
                ApiVersion = 1.1m,
                ApiKeyUserTimeZoneId = "Asia/Tokyo",
                AllowInsecureHttp = allowInsecureHttp,
            });

    private static Dictionary<string, object?> Record() => new() { ["ClassA"] = "値", ["NumA"] = 3 };

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, true)]
    [InlineData(HttpStatusCode.Forbidden, true)]
    [InlineData(HttpStatusCode.NotFound, false)]
    [InlineData(HttpStatusCode.Unauthorized, false)]
    public async Task 接続試験は認証拒否だけを失敗として扱う(HttpStatusCode statusCode, bool expected)
    {
        var stub = new Stub(_ => Json(statusCode, "{}"));

        Assert.Equal(expected, await Create(stub).CheckConnectionAsync());
        Assert.Equal("https://pleasanter.example.test/api/users/Get", Assert.Single(stub.Requests).Uri.AbsoluteUri);
    }

    [Fact]
    public async Task 接続試験は_使えないURLなら通信せず_設定の誤りとして例外()
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, "{}"));

        await Assert.ThrowsAsync<PleasanterConfigurationException>(
            () => Create(stub, "http://pleasanter:8080").CheckConnectionAsync());
        Assert.Empty(stub.Requests);
    }

    [Fact]
    public async Task 作成は_APIキーとApiVersionを本文にだけ載せ_URLは_api_items_サイトID_Create()
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, OkBody));

        var response = await Create(stub, "https://pleasanter.example.test/").CreateAsync(123, Record());

        Assert.True(response.IsSuccess);
        Assert.Equal(42, response.Id);
        var (uri, body) = Assert.Single(stub.Requests);
        Assert.Equal("https://pleasanter.example.test/api/items/123/Create", uri.ToString());
        Assert.DoesNotContain(ApiKey, uri.ToString());
        var json = JsonNode.Parse(body)!;
        Assert.Equal(ApiKey, json["ApiKey"]!.GetValue<string>());
        Assert.Equal(1.1m, json["ApiVersion"]!.GetValue<decimal>());
        Assert.Equal("値", json["ClassA"]!.GetValue<string>());
        Assert.Equal(3, json["NumA"]!.GetValue<int>());
    }

    [Fact]
    public async Task 削除は_ID_を指した_Delete_へ_API_キー入りの本文で送る()
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, OkBody));

        var response = await Create(stub).DeleteAsync(77);

        Assert.True(response.IsSuccess);
        var request = Assert.Single(stub.Requests);
        Assert.Equal("/api/items/77/Delete", request.Uri.AbsolutePath);
        Assert.Equal(ApiKey, JsonNode.Parse(request.Body)!["ApiKey"]!.GetValue<string>());
    }

    [Fact]
    public async Task 取得と更新とサイト操作と照合は_従来のパスと本文で呼ぶ()
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, OkBody));
        var gateway = Create(stub);

        await gateway.UpdateAsync(7, Record());
        await gateway.GetRecordAsync(7);
        await gateway.GetSiteAsync(8);
        await gateway.CreateSiteAsync(9, new Dictionary<string, object?> { ["Title"] = "t" });
        await gateway.UpdateSiteAsync(8, new Dictionary<string, object?> { ["Title"] = "t" });
        await gateway.FindByResponseTokenAsync(5, "DescriptionA", "tok");

        Assert.Equal(
            [
                "/api/items/7/Update",
                "/api/items/7/Get",
                "/api/items/8/GetSite",
                "/api/items/9/CreateSite",
                "/api/items/8/UpdateSite",
                "/api/items/5/Get",
            ],
            stub.Requests.Select(r => r.Uri.AbsolutePath));
        var find = JsonNode.Parse(stub.Requests[^1].Body)!;
        Assert.Equal("tok", find["View"]!["ColumnFilterHash"]!["DescriptionA"]!.GetValue<string>());
    }

    [Fact]
    public async Task 型付きの呼び出しをしないので_版の問い合わせ_GetLicenseInfo_は送らない()
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, OkBody));
        var gateway = Create(stub);

        await gateway.CreateAsync(1, Record());
        await gateway.CreateAsync(1, Record());

        Assert.Equal(2, stub.Requests.Count);
        Assert.All(stub.Requests, r => Assert.DoesNotContain("GetLicenseInfo", r.Uri.ToString()));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, PleasanterErrorKind.Unauthorized)]
    [InlineData(HttpStatusCode.BadRequest, PleasanterErrorKind.Permanent)]
    [InlineData(HttpStatusCode.Forbidden, PleasanterErrorKind.Permanent)]
    [InlineData(HttpStatusCode.NotFound, PleasanterErrorKind.Permanent)]
    [InlineData(HttpStatusCode.RequestTimeout, PleasanterErrorKind.Transient)]
    [InlineData(HttpStatusCode.TooManyRequests, PleasanterErrorKind.Transient)]
    [InlineData(HttpStatusCode.InternalServerError, PleasanterErrorKind.Transient)]
    [InlineData(HttpStatusCode.ServiceUnavailable, PleasanterErrorKind.Transient)]
    [InlineData(HttpStatusCode.TemporaryRedirect, PleasanterErrorKind.Permanent)]
    public async Task HTTPの状態を失敗の種類へ分類する(HttpStatusCode status, PleasanterErrorKind expected)
    {
        var response = await Create(new Stub(_ => Json(status, "{}"))).CreateAsync(1, Record());

        Assert.Equal(expected, response.ErrorKind);
        Assert.Equal((int)status, response.StatusCode);
    }

    [Theory]
    [InlineData(401, PleasanterErrorKind.Unauthorized)]
    [InlineData(400, PleasanterErrorKind.Permanent)]
    [InlineData(403, PleasanterErrorKind.Permanent)]
    [InlineData(404, PleasanterErrorKind.Permanent)]
    [InlineData(408, PleasanterErrorKind.Transient)]
    [InlineData(429, PleasanterErrorKind.Transient)]
    [InlineData(500, PleasanterErrorKind.Transient)]
    [InlineData(409, PleasanterErrorKind.Permanent)]
    public async Task HTTPが200でも_本文のStatusCodeが200以外なら失敗にする(int bodyStatus, PleasanterErrorKind expected)
    {
        // 分類は DotNetClient 0.3.0（#95）。0.2.0 までの自前の補いと同じ結果になること（従来の分類との差が無いこと）を確かめる
        var stub = new Stub(_ => Json(HttpStatusCode.OK, $$"""{ "StatusCode": {{bodyStatus}}, "Message": "detail" }"""));

        var response = await Create(stub).CreateAsync(1, Record());

        Assert.Equal(expected, response.ErrorKind);
        Assert.Equal(bodyStatus, response.ApplicationStatusCode);
        Assert.Equal(bodyStatus, response.DisplayStatusCode());
        Assert.False(response.IsSuccess);
    }

    [Theory]
    [InlineData("""{ "Message": "no status" }""")]
    [InlineData("""{ "StatusCode": "x" }""")]
    public async Task 本文のStatusCodeが無い_整数でないときは_失敗にしない(string json)
    {
        var response = await Create(new Stub(_ => Json(HttpStatusCode.OK, json))).CreateAsync(1, Record());

        Assert.True(response.IsSuccess);
        Assert.Equal(PleasanterErrorKind.None, response.ErrorKind);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, 200, PleasanterErrorKind.Transient)]
    [InlineData(HttpStatusCode.BadRequest, 200, PleasanterErrorKind.Permanent)]
    public async Task HTTPが200以外なら_本文ではなくHTTPで分類する(HttpStatusCode status, int bodyStatus, PleasanterErrorKind expected)
    {
        var stub = new Stub(_ => Json(status, $$"""{ "StatusCode": {{bodyStatus}} }"""));

        var response = await Create(stub).CreateAsync(1, Record());

        Assert.Equal(expected, response.ErrorKind);
        Assert.Equal((int)status, response.StatusCode);
        Assert.Equal((int)status, response.DisplayStatusCode());
    }

    [Fact]
    public void AllowInsecureHttpの既定は無効で_環境変数のtrueだけが有効()
    {
        Assert.False(PleasanterOptions.ParseAllowInsecureHttp(null));
        Assert.False(PleasanterOptions.ParseAllowInsecureHttp(string.Empty));
        Assert.False(PleasanterOptions.ParseAllowInsecureHttp("1"));
        Assert.False(PleasanterOptions.ParseAllowInsecureHttp("false"));
        Assert.True(PleasanterOptions.ParseAllowInsecureHttp("true"));
        Assert.True(PleasanterOptions.ParseAllowInsecureHttp("TRUE"));
        Assert.Equal("VVPT_PLEASANTER_ALLOW_INSECURE_HTTP", PleasanterOptions.AllowInsecureHttpEnvironmentVariable);
    }

    [Theory]
    [InlineData("http://pleasanter:8080")]
    [InlineData("http://pleasanter.example.com")]
    public async Task AllowInsecureHttpが有効なら_非ループバックのhttpも通信する(string baseUrl)
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, OkBody));

        var response = await Create(stub, baseUrl, allowInsecureHttp: true).CreateAsync(1, Record());

        Assert.True(response.IsSuccess);
        Assert.Single(stub.Requests);
    }

    [Theory]
    [InlineData("ftp://pleasanter.example.com")]
    [InlineData("http://user:pass@pleasanter.example.com")]
    [InlineData("http://pleasanter.example.com?x=1")]
    [InlineData("http://pleasanter.example.com#frag")]
    public async Task AllowInsecureHttpが有効でも_資格情報_クエリ_フラグメント_httpとhttps以外は通信せず拒否する(string baseUrl)
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, OkBody));

        await Assert.ThrowsAsync<PleasanterConfigurationException>(
            () => Create(stub, baseUrl, allowInsecureHttp: true).CreateAsync(1, Record()));

        Assert.Empty(stub.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task APIキーが未設定なら_通信せず_認証の失敗として返す(string apiKey)
    {
        // DotNetClient 0.6.0 からは空のキーが ArgumentException になる。BaseUrl の誤りに化けさせない（Issue #1161）
        var stub = new Stub(_ => Json(HttpStatusCode.OK, OkBody));
        var gateway = CreateWithApiKey(stub, "https://pleasanter.example.test", apiKey);

        var response = await gateway.CreateAsync(1, Record());

        Assert.Equal(PleasanterErrorKind.Unauthorized, response.ErrorKind);
        Assert.Null(response.StatusCode);
        Assert.False(await gateway.CheckConnectionAsync());
        Assert.Empty(stub.Requests);
    }

    [Fact]
    public async Task APIキーが未設定でも_BaseUrlが使えなければ設定の誤りとして例外()
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, OkBody));
        var gateway = CreateWithApiKey(stub, "http://pleasanter:8080", string.Empty);

        await Assert.ThrowsAsync<PleasanterConfigurationException>(() => gateway.CreateAsync(1, Record()));
        await Assert.ThrowsAsync<PleasanterConfigurationException>(() => gateway.CheckConnectionAsync());
        Assert.Empty(stub.Requests);
    }

    private static PleasanterGateway CreateWithApiKey(HttpMessageHandler handler, string baseUrl, string apiKey) =>
        new(
            new HttpClient(handler),
            new PleasanterOptions
            {
                BaseUrl = baseUrl,
                ApiKey = apiKey,
                ApiVersion = 1.1m,
                ApiKeyUserTimeZoneId = "Asia/Tokyo",
            });

    [Fact]
    public async Task 接続できなければ_Unknown_URLもAPIキーも出さない()
    {
        var stub = new Stub(_ => throw new HttpRequestException("connect failed https://pleasanter.example.test/ " + ApiKey));

        var response = await Create(stub).CreateAsync(1, Record());

        Assert.Equal(PleasanterErrorKind.Unknown, response.ErrorKind);
        Assert.Null(response.StatusCode);
        Assert.Null(response.Message);
    }

    [Fact]
    public async Task 呼び出し側の取り消しはそのまま伝わる()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var gateway = Create(new Stub(_ => Json(HttpStatusCode.OK, OkBody)));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => gateway.CreateAsync(1, Record(), cts.Token));
    }

    [Theory]
    [InlineData("http://pleasanter.example.com")]
    [InlineData("http://pleasanter:8080")]
    [InlineData("ftp://pleasanter.example.com")]
    [InlineData("https://user:pass@pleasanter.example.com")]
    [InlineData("https://pleasanter.example.com?x=1")]
    [InlineData("https://pleasanter.example.com#frag")]
    [InlineData("pleasanter.example.com")]
    [InlineData("")]
    public async Task 使えないURLは_通信せず_設定の誤りとして例外_固定の文言でURLもAPIキーも出さない(string baseUrl)
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, OkBody));

        var exception = await Assert.ThrowsAsync<PleasanterConfigurationException>(
            () => Create(stub, baseUrl).CreateAsync(1, Record()));

        Assert.Equal("Pleasanter への接続先（BaseUrl）の設定が使えません。", exception.Message);
        Assert.Null(exception.InnerException);
        Assert.Empty(stub.Requests);
        Assert.DoesNotContain("pass", exception.Message);
        Assert.DoesNotContain("example.com", exception.Message);
        Assert.DoesNotContain(ApiKey, exception.Message);
    }

    [Theory]
    [InlineData("http://localhost:8080")]
    [InlineData("http://127.0.0.1:8080")]
    [InlineData("http://[::1]:8080")]
    [InlineData("https://pleasanter.example.com/pleasanter")]
    public async Task ループバックのhttpと_パス付きのhttpsは使える(string baseUrl)
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, OkBody));

        var response = await Create(stub, baseUrl).CreateAsync(1, Record());

        Assert.True(response.IsSuccess);
        Assert.Single(stub.Requests);
    }

    [Fact]
    public async Task 本番の経路は_リダイレクトを辿らず_APIキーを転送先へ再送しない()
    {
        var targetHits = 0;
        using var target = new LoopbackServer(() =>
        {
            Interlocked.Increment(ref targetHits);
            return "HTTP/1.1 200 OK\r\n";
        });
        using var origin = new LoopbackServer(
            () => $"HTTP/1.1 307 Temporary Redirect\r\nLocation: {target.Url}/api/items/1/Create\r\n");

        using var client = Dnc.PleasanterHttp.CreateClient();
        var gateway = new PleasanterGateway(
            client,
            new PleasanterOptions { BaseUrl = origin.Url, ApiKey = ApiKey, ApiKeyUserTimeZoneId = "Asia/Tokyo" });

        var response = await gateway.CreateAsync(1, Record());

        Assert.Equal(PleasanterErrorKind.Permanent, response.ErrorKind);
        Assert.Equal(307, response.StatusCode);
        Assert.Equal(0, Volatile.Read(ref targetHits));
    }

    /// <summary>
    /// ループバックで受ける小さな HTTP サーバー（別のホストに見立てる）。
    /// ポートは OS に決めさせる（<see cref="System.Net.Sockets.TcpListener"/> をポート 0 で待ち受け、そのまま使う）。
    /// 番号を自前で選ぶと、使用中のポートや OS が予約する範囲に当たって失敗するため（Issue #1157）。
    /// 待ち受けに失敗したら、その例外をそのまま出す。
    /// </summary>
    private sealed class LoopbackServer : IDisposable
    {
        private static readonly byte[] HeaderEnd = "\r\n\r\n"u8.ToArray();
        private readonly System.Net.Sockets.TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stopping = new();
        private readonly Task _loop;

        /// <param name="respond">応答の状態行とヘッダー（各行 CRLF 終わり。本文は空で返す）。</param>
        public LoopbackServer(Func<string> respond)
        {
            _listener.Start();
            Url = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
            _loop = Task.Run(() => ServeAsync(respond, _stopping.Token));
        }

        public string Url { get; }

        public void Dispose()
        {
            _stopping.Cancel();
            _listener.Stop();

            // 受け付けの途中で落ちていれば、ここで例外として出る（隠さない）
            _loop.Wait(TimeSpan.FromSeconds(5));
            _stopping.Dispose();
        }

        private async Task ServeAsync(Func<string> respond, CancellationToken cancellationToken)
        {
            while (true)
            {
                System.Net.Sockets.TcpClient connection;
                try
                {
                    connection = await _listener.AcceptTcpClientAsync(cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                using (connection)
                {
                    var stream = connection.GetStream();
                    await ReadRequestAsync(stream, cancellationToken);
                    var head = respond() + "Content-Length: 0\r\nConnection: close\r\n\r\n";
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(head), cancellationToken);
                }
            }
        }

        /// <summary>要求をヘッダーと本文（Content-Length の分）まで読み切る。読み残すと、閉じたときに相手へ RST が届くため。</summary>
        private static async Task ReadRequestAsync(Stream stream, CancellationToken cancellationToken)
        {
            var received = new List<byte>();
            var buffer = new byte[4096];
            int headerLength;
            while ((headerLength = IndexOf(received, HeaderEnd)) < 0)
            {
                var read = await stream.ReadAsync(buffer, cancellationToken);
                if (read == 0)
                {
                    throw new IOException("要求のヘッダーの途中で接続が閉じられた。");
                }

                received.AddRange(buffer.AsSpan(0, read).ToArray());
            }

            var headers = Encoding.ASCII.GetString([.. received.Take(headerLength)]);
            var contentLength = headers.Split("\r\n")
                .Where(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                .Select(line => int.Parse(line["Content-Length:".Length..].Trim(), System.Globalization.CultureInfo.InvariantCulture))
                .FirstOrDefault();
            var remaining = contentLength - (received.Count - headerLength - HeaderEnd.Length);
            while (remaining > 0)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, remaining)), cancellationToken);
                if (read == 0)
                {
                    throw new IOException("要求の本文の途中で接続が閉じられた。");
                }

                remaining -= read;
            }
        }

        private static int IndexOf(List<byte> source, byte[] value)
        {
            for (var i = 0; i + value.Length <= source.Count; i++)
            {
                var matched = true;
                for (var j = 0; j < value.Length; j++)
                {
                    if (source[i + j] != value[j])
                    {
                        matched = false;
                        break;
                    }
                }

                if (matched)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
