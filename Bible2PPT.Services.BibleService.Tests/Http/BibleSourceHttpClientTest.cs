using System.Net;
using System.Net.Http.Json;
using System.Text;
using Bible2PPT.Services.BibleService.Http;

namespace Bible2PPT.Services.BibleService.Tests.Http;

public class BibleSourceHttpClientTest
{
    [Fact]
    public void Handler_RetriesOutsideRateLimit_AndRequestsCompressedResponses()
    {
        var retry = BibleSourceHttpClient.CreateHandler().ShouldBeOfType<RetryHandler>();
        var rateLimit = retry.InnerHandler.ShouldBeOfType<RateLimitHandler>();
        var connection = rateLimit.InnerHandler.ShouldBeOfType<SocketsHttpHandler>();

        connection.AutomaticDecompression.ShouldBe(DecompressionMethods.All);
    }

    [Fact]
    public void Client_KeepsUserAgent()
    {
        using var client = BibleSourceHttpClient.Create("https://example.com");

        // GOODTV는 User-Agent가 없으면 403으로 응답함
        client.DefaultRequestHeaders.UserAgent.ToString().ShouldBe("Bible2PPT");
        client.BaseAddress.ShouldBe(new Uri("https://example.com"));
    }

    public static TheoryData<string, bool> Requests => new()
    {
        // 성경 소스가 사용하는 요청 방식마다 길이를 알려주는 응답과 알려주지 않는 응답
        { "string", true },
        { "string", false },
        { "json", true },
        { "json", false },
        { "post", true },
        { "post", false },
    };

    [Theory]
    [MemberData(nameof(Requests))]
    public async Task Client_RejectsTooLargeResponse(string request, bool knownLength)
    {
        using var client = BibleSourceHttpClient.Create("https://example.com", new BodyHandler(BibleSourceHttpClient.MaxResponseContentSize + 1, knownLength));

        await Should.ThrowAsync<HttpRequestException>(() => SendAsync(client, request));
    }

    [Theory]
    [MemberData(nameof(Requests))]
    public async Task Client_AcceptsLargeButAllowedResponse(string request, bool knownLength)
    {
        // 실제 가장 큰 응답(약 1MB)보다 충분히 큰 응답도 받을 수 있어야 함
        using var client = BibleSourceHttpClient.Create("https://example.com", new BodyHandler(8 * 1024 * 1024, knownLength));

        (await SendAsync(client, request)).ShouldBeGreaterThan(8 * 1024 * 1024 - 100);
    }

    private static async Task<int> SendAsync(HttpClient client, string request)
    {
        switch (request)
        {
            case "string":
                return (await client.GetStringAsync("/")).Length;
            case "json":
                return (await client.GetFromJsonAsync<Body>("/"))!.Data.Length;
            case "post":
                using (var response = await client.PostAsync("/", new FormUrlEncodedContent(new Dictionary<string, string>())))
                {
                    return (await response.Content.ReadAsStringAsync()).Length;
                }
            default:
                throw new ArgumentOutOfRangeException(nameof(request));
        }
    }

    private record Body(string Data);

    /// <summary>
    /// <c>{"Data":"aaa..."}</c> 형식으로 정한 크기만큼 응답한다.
    /// </summary>
    private class BodyHandler : HttpMessageHandler
    {
        private readonly int _size;
        private readonly bool _knownLength;

        public BodyHandler(int size, bool knownLength)
        {
            _size = size;
            _knownLength = knownLength;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var prefix = Encoding.UTF8.GetBytes(@"{""Data"":""");
            var suffix = Encoding.UTF8.GetBytes(@"""}");
            var body = new byte[_size];
            body.AsSpan().Fill((byte)'a');
            prefix.CopyTo(body, 0);
            suffix.CopyTo(body, _size - suffix.Length);

            HttpContent content = _knownLength
                ? new ByteArrayContent(body)
                : new StreamContent(new UnknownLengthStream(body));
            content.Headers.ContentType = new("application/json") { CharSet = "utf-8" };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    /// <summary>
    /// 서버가 Content-Length 없이 보내는 응답처럼 길이를 알 수 없는 스트림
    /// </summary>
    private class UnknownLengthStream : MemoryStream
    {
        public UnknownLengthStream(byte[] buffer) : base(buffer, writable: false)
        {
        }

        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    }
}
