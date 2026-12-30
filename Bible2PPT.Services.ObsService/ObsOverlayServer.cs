using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Channels;

namespace Bible2PPT.Services.ObsService;

/// <summary>
/// OBS의 브라우저 독(조작)과 브라우저 소스(자막)가 접속하는 로컬 웹 서버
/// </summary>
public sealed class ObsOverlayServer : IDisposable
{
    public const int DefaultPort = 4316;

    private const int MaxBodyLength = 256 * 1024;
    private const int MaxBackgroundLength = 20 * 1024 * 1024;
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(15);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly VerseLookupService _lookup;
    private readonly string _stylePath;
    private readonly string _backgroundPath;
    private readonly object _gate = new();
    private readonly HashSet<Channel<string>> _subscribers = new();
    private CancellationTokenSource _stop = new();

    private HttpListener? _listener;
    private OverlayState _state;

    public ObsOverlayServer(VerseLookupService lookup, string stylePath)
    {
        _lookup = lookup;
        _stylePath = stylePath;
        _backgroundPath = Path.ChangeExtension(stylePath, ".background");
        _state = new OverlayState(false, null, LoadStyle().Upgrade(), GetBackgroundVersion());
    }

    public int Port { get; private set; } = DefaultPort;
    public string DockUrl => $"http://localhost:{Port}/dock";
    public string OverlayUrl => $"http://localhost:{Port}/overlay";
    public bool IsRunning => _listener is not null;

    /// <exception cref="HttpListenerException">다른 프로그램이 포트를 사용 중일 때</exception>
    public void Start(int port = DefaultPort)
    {
        if (IsRunning)
        {
            return;
        }

        // localhost만 수신하므로 관리자 권한과 방화벽 허용이 필요 없고, 다른 기기에서는 접속할 수 없음
        var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();
        Port = port;
        _listener = listener;
        _stop = new CancellationTokenSource();
        var token = _stop.Token;
        _ = Task.Run(() => AcceptAsync(listener, token));
    }

    public void Dispose() => Stop();

    public void Stop()
    {
        _stop.Cancel();
        _listener?.Close();
        _listener = null;
    }

    private async Task AcceptAsync(HttpListener listener, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception) when (stop.IsCancellationRequested || !listener.IsListening)
            {
                return;
            }
            catch (HttpListenerException)
            {
                continue;
            }
            _ = Task.Run(() => HandleAsync(context, stop));
        }
    }

    private async Task HandleAsync(HttpListenerContext context, CancellationToken stop)
    {
        try
        {
            try
            {
                await RouteAsync(context, stop).ConfigureAwait(false);
            }
            catch (VerseLookupException ex)
            {
                await WriteErrorAsync(context, 400, ex.Message).ConfigureAwait(false);
            }
            catch (JsonException)
            {
                await WriteErrorAsync(context, 400, "잘못된 요청입니다.").ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !stop.IsCancellationRequested))
            {
                await WriteErrorAsync(context, 502, $"성경 소스가 응답하지 않습니다. 인터넷 연결을 확인하세요. ({ex.Message})").ConfigureAwait(false);
            }
        }
        // 브라우저가 연결을 끊은 경우 등 한 요청의 실패로 서버가 멈추지 않도록 함
        catch (Exception ex)
        {
            try
            {
                await WriteErrorAsync(context, 500, $"오류가 발생했습니다: {ex.Message}").ConfigureAwait(false);
            }
            catch (Exception)
            {
                context.Response.Abort();
            }
        }
    }

    private async Task RouteAsync(HttpListenerContext context, CancellationToken stop)
    {
        var request = context.Request;
        var path = request.Url!.AbsolutePath;

        if (request.HttpMethod == "POST" && !IsTrustedPost(request))
        {
            await WriteErrorAsync(context, 403, "허용하지 않는 요청입니다.").ConfigureAwait(false);
            return;
        }

        switch (request.HttpMethod, path)
        {
            case ("GET", "/"):
            case ("GET", "/dock"):
                await WritePageAsync(context, "dock.html").ConfigureAwait(false);
                break;
            case ("GET", "/overlay"):
                await WritePageAsync(context, "overlay.html").ConfigureAwait(false);
                break;
            case ("GET", "/api/events"):
                await StreamEventsAsync(context, stop).ConfigureAwait(false);
                break;
            case ("GET", "/api/bibles"):
                await WriteJsonAsync(context, 200, await _lookup.GetBiblesAsync().ConfigureAwait(false)).ConfigureAwait(false);
                break;
            case ("GET", "/api/lookup"):
                var (ids, query) = ParseLookup(request.Url);
                await WriteJsonAsync(context, 200, await _lookup.FindAsync(ids, query).ConfigureAwait(false)).ConfigureAwait(false);
                break;
            case ("POST", "/api/show"):
                var content = await ReadJsonAsync<OverlayContent>(request).ConfigureAwait(false);
                // 이전 구절로 돌아갈 때는 마지막 장부터, 목록에서 장을 고르면 그 장부터 보여줌
                var pageQuery = request.Url.Query.Replace("?page=", "");
                var firstPage = pageQuery == "last" ? -1 : int.TryParse(pageQuery, out var number) ? Math.Max(0, number) : 0;
                Update(state => state with { Visible = true, Content = content, ContentId = state.ContentId + 1, Page = firstPage, PageCount = 1, LineCount = 0 });
                await WriteJsonAsync(context, 200, new { }).ConfigureAwait(false);
                break;
            case ("POST", "/api/page"):
                var step = (await ReadJsonAsync<PageStep>(request).ConfigureAwait(false)).Step;
                Update(state => state with { Page = Math.Clamp(state.Page + Math.Sign(step), 0, state.PageCount - 1) });
                await WriteJsonAsync(context, 200, new { }).ConfigureAwait(false);
                break;
            case ("POST", "/api/page-count"):
                var report = await ReadJsonAsync<PageReport>(request).ConfigureAwait(false);
                Update(state =>
                {
                    // 그사이 다른 구절로 바뀌었으면 무시
                    if (report.ContentId != state.ContentId || report.Count < 1 || report.Size is null)
                    {
                        return state;
                    }
                    var page = state.Page < 0 ? report.Count - 1 : Math.Min(state.Page, report.Count - 1);
                    return state with { PageCount = report.Count, Page = page, LineCount = report.Lines, Size = report.Size };
                });
                await WriteJsonAsync(context, 200, new { }).ConfigureAwait(false);
                break;
            case ("POST", "/api/hide"):
                // 사라지는 효과가 나오는 동안 글자가 남아 있도록 내용은 지우지 않음
                Update(state => state with { Visible = false });
                await WriteJsonAsync(context, 200, new { }).ConfigureAwait(false);
                break;
            case ("POST", "/api/style"):
                var style = await ReadJsonAsync<OverlayStyle>(request).ConfigureAwait(false);
                style = style.Upgrade();
                Update(state => state with { Style = style });
                SaveStyle(style);
                await WriteJsonAsync(context, 200, new { }).ConfigureAwait(false);
                break;
            case ("GET", "/api/fonts"):
                await WriteJsonAsync(context, 200, InstalledFonts.GetAll()).ConfigureAwait(false);
                break;
            case ("GET", "/background"):
                await WriteBackgroundAsync(context).ConfigureAwait(false);
                break;
            case ("POST", "/api/background"):
                if (await SaveBackgroundAsync(request, stop).ConfigureAwait(false) is string error)
                {
                    await WriteErrorAsync(context, 400, error).ConfigureAwait(false);
                    break;
                }
                Update(state => state with { BackgroundVersion = GetBackgroundVersion() });
                await WriteJsonAsync(context, 200, new { }).ConfigureAwait(false);
                break;
            case ("POST", "/api/background/clear"):
                File.Delete(_backgroundPath);
                Update(state => state with { BackgroundVersion = 0 });
                await WriteJsonAsync(context, 200, new { }).ConfigureAwait(false);
                break;
            default:
                await WriteErrorAsync(context, 404, "없는 주소입니다.").ConfigureAwait(false);
                break;
        }
    }

    /// <summary>
    /// 웹 브라우저로 연 다른 사이트가 방송 자막을 바꾸지 못하도록 이 서버의 페이지가 보낸 요청만 허용한다.
    /// </summary>
    private bool IsTrustedPost(HttpListenerRequest request) =>
        request.Headers["Origin"] is null or "" || request.Headers["Origin"] == $"http://localhost:{Port}";

    /// <remarks>
    /// HttpListenerRequest.QueryString은 시스템 코드 페이지로 해석할 수 있어 한글이 깨지므로 UTF-8로 직접 해석한다.
    /// </remarks>
    private static (List<int> Ids, string Query) ParseLookup(Uri url)
    {
        var ids = new List<int>();
        var query = "";
        foreach (var pair in url.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            var value = parts.Length == 2 ? Uri.UnescapeDataString(parts[1].Replace('+', ' ')) : "";
            if (parts[0] == "bible" && int.TryParse(value, out var id))
            {
                ids.Add(id);
            }
            else if (parts[0] == "q")
            {
                query = value;
            }
        }
        return (ids, query);
    }

    private void Update(Func<OverlayState, OverlayState> change)
    {
        // 순서가 뒤바뀐 상태가 전달되지 않도록 상태 변경과 알림을 함께 처리
        lock (_gate)
        {
            var next = change(_state);
            if (next == _state)
            {
                return;
            }
            _state = next;
            var json = JsonSerializer.Serialize(_state, JsonOptions);
            foreach (var subscriber in _subscribers)
            {
                subscriber.Writer.TryWrite(json);
            }
        }
    }

    private async Task StreamEventsAsync(HttpListenerContext context, CancellationToken stop)
    {
        // 최신 상태만 의미가 있으므로 밀린 상태는 버림
        var channel = Channel.CreateBounded<string>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest });
        lock (_gate)
        {
            _subscribers.Add(channel);
            // 나중에 켜진 자막 화면도 현재 상태를 바로 표시
            channel.Writer.TryWrite(JsonSerializer.Serialize(_state, JsonOptions));
        }
        var isOverlay = context.Request.Url!.Query == "?client=overlay";
        if (isOverlay)
        {
            Update(state => state with { Overlays = state.Overlays + 1 });
        }

        try
        {
            var response = context.Response;
            response.ContentType = "text/event-stream; charset=utf-8";
            response.Headers["Cache-Control"] = "no-store";
            response.SendChunked = true;

            var next = channel.Reader.ReadAsync(stop).AsTask();
            while (true)
            {
                string message;
                if (await Task.WhenAny(next, Task.Delay(HeartbeatInterval, stop)).ConfigureAwait(false) == next)
                {
                    message = $"data: {await next.ConfigureAwait(false)}\n\n";
                    next = channel.Reader.ReadAsync(stop).AsTask();
                }
                else
                {
                    // 끊긴 연결은 쓸 때 알 수 있으므로 주기적으로 확인
                    stop.ThrowIfCancellationRequested();
                    message = ": ping\n\n";
                }
                await response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(message), stop).ConfigureAwait(false);
                await response.OutputStream.FlushAsync(stop).ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            context.Response.Abort();
        }
        finally
        {
            lock (_gate)
            {
                _subscribers.Remove(channel);
            }
            channel.Writer.TryComplete();
            if (isOverlay)
            {
                Update(state => state with { Overlays = state.Overlays - 1 });
            }
        }
    }

    private static async Task<T> ReadJsonAsync<T>(HttpListenerRequest request)
    {
        if (request.ContentLength64 is < 0 or > MaxBodyLength)
        {
            throw new JsonException();
        }
        return await JsonSerializer.DeserializeAsync<T>(request.InputStream, JsonOptions).ConfigureAwait(false)
            ?? throw new JsonException();
    }

    private static async Task WritePageAsync(HttpListenerContext context, string name)
    {
        using var stream = typeof(ObsOverlayServer).Assembly.GetManifestResourceStream(name)!;
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory).ConfigureAwait(false);
        await WriteAsync(context, 200, "text/html; charset=utf-8", memory.ToArray()).ConfigureAwait(false);
    }

    private static Task WriteErrorAsync(HttpListenerContext context, int status, string message) =>
        WriteJsonAsync(context, status, new { error = message });

    private static Task WriteJsonAsync(HttpListenerContext context, int status, object value) =>
        WriteAsync(context, status, "application/json; charset=utf-8", JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions));

    private static async Task WriteAsync(HttpListenerContext context, int status, string contentType, byte[] body)
    {
        var response = context.Response;
        response.StatusCode = status;
        response.ContentType = contentType;
        // 프로그램을 업데이트한 뒤 OBS가 이전 페이지를 계속 쓰지 않도록 함
        response.Headers["Cache-Control"] = "no-store";
        response.ContentLength64 = body.Length;
        await response.OutputStream.WriteAsync(body).ConfigureAwait(false);
        response.Close();
    }

    private long GetBackgroundVersion() =>
        File.Exists(_backgroundPath) ? new DateTimeOffset(File.GetLastWriteTimeUtc(_backgroundPath)).ToUnixTimeMilliseconds() : 0;

    /// <returns>저장하지 못했으면 사용자에게 보여줄 오류</returns>
    private async Task<string?> SaveBackgroundAsync(HttpListenerRequest request, CancellationToken stop)
    {
        if (request.ContentLength64 is < 1 or > MaxBackgroundLength)
        {
            return $"{MaxBackgroundLength / 1024 / 1024}MB 이하의 이미지를 고르세요.";
        }

        var body = new byte[request.ContentLength64];
        await request.InputStream.ReadExactlyAsync(body, stop).ConfigureAwait(false);
        if (GetImageType(body) is null)
        {
            return "PNG, JPG, WebP, GIF 이미지만 사용할 수 있습니다.";
        }

        // 저장하다가 실패해도 이전 이미지가 손상되지 않도록 다 쓴 뒤에 바꿈
        var temporaryPath = $"{_backgroundPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllBytesAsync(temporaryPath, body, stop).ConfigureAwait(false);
            File.Move(temporaryPath, _backgroundPath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
        return null;
    }

    private async Task WriteBackgroundAsync(HttpListenerContext context)
    {
        if (!File.Exists(_backgroundPath))
        {
            await WriteErrorAsync(context, 404, "배경 이미지가 없습니다.").ConfigureAwait(false);
            return;
        }
        var body = await File.ReadAllBytesAsync(_backgroundPath).ConfigureAwait(false);
        await WriteAsync(context, 200, GetImageType(body) ?? "application/octet-stream", body).ConfigureAwait(false);
    }

    /// <summary>
    /// 확장자와 내용이 다른 파일도 있으므로 파일 내용으로 이미지 형식을 확인한다.
    /// </summary>
    private static string? GetImageType(ReadOnlySpan<byte> body)
    {
        if (body.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47 }))
        {
            return "image/png";
        }
        if (body.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }))
        {
            return "image/jpeg";
        }
        if (body.StartsWith("GIF8"u8))
        {
            return "image/gif";
        }
        if (body.Length > 12 && body.StartsWith("RIFF"u8) && body[8..].StartsWith("WEBP"u8))
        {
            return "image/webp";
        }
        return null;
    }

    private OverlayStyle LoadStyle()
    {
        try
        {
            return JsonSerializer.Deserialize<OverlayStyle>(File.ReadAllText(_stylePath), JsonOptions) ?? new OverlayStyle();
        }
        // 설정 파일이 없거나 손상되면 기본값 사용
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new OverlayStyle();
        }
    }

    private void SaveStyle(OverlayStyle style)
    {
        lock (_gate)
        {
            File.WriteAllText(_stylePath, JsonSerializer.Serialize(style, JsonOptions));
        }
    }
}
