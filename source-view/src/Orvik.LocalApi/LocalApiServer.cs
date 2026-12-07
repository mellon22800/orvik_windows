using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Orvik.Core.Models;
using Orvik.Core.Services;

namespace Orvik.LocalApi;

/// <summary>
/// Локальный HTTP API для будущих клиентов (Godot Habitat, Android-компаньон в той же сети — позже).
/// Слушает только 127.0.0.1, требует Bearer-токен, по умолчанию выключен.
/// </summary>
public sealed class LocalApiServer : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private const int MaxBodyBytes = 100_000;

    private readonly OrvikEngine _engine;
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private byte[] _token = Array.Empty<byte>();

    public bool IsRunning => _listener?.IsListening ?? false;

    public LocalApiServer(OrvikEngine engine) => _engine = engine;

    public void Start(int port, string token)
    {
        Stop();
        if (string.IsNullOrEmpty(token)) throw new ArgumentException("Токен API не задан.");

        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        try { listener.Start(); }
        catch (Exception ex)
        {
            listener.Close();
            throw new InvalidOperationException($"Не удалось запустить локальный API на порту {port}: {ex.Message}", ex);
        }

        _token = Encoding.UTF8.GetBytes(token);
        _listener = listener;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _ = Task.Run(() => AcceptLoopAsync(listener, ct));
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Close(); } catch { }
        _listener = null;
        _cts = null;
    }

    private async Task AcceptLoopAsync(HttpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && listener.IsListening)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                if (ct.IsCancellationRequested || !listener.IsListening) break;
                await Task.Delay(100, CancellationToken.None).ConfigureAwait(false);
                continue;
            }
            _ = Task.Run(() => HandleAsync(ctx, ct));
        }
    }

    private bool Authorized(HttpListenerRequest req)
    {
        var h = req.Headers["Authorization"];
        if (h is null || !h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return false;
        var given = Encoding.UTF8.GetBytes(h[7..].Trim());
        return CryptographicOperations.FixedTimeEquals(given, _token);
    }

    private async Task HandleAsync(HttpListenerContext ctx, CancellationToken ct)
    {
        var req = ctx.Request;
        var res = ctx.Response;
        try
        {
            if (!Authorized(req))
            {
                await WriteAsync(res, 401, new { error = "Неверный или отсутствующий токен." }).ConfigureAwait(false);
                return;
            }

            var seg = (req.Url?.AbsolutePath ?? "/").Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (seg.Length < 2 || seg[0] != "v1")
            {
                await WriteAsync(res, 404, new { error = "Не найдено." }).ConfigureAwait(false);
                return;
            }

            var method = req.HttpMethod.ToUpperInvariant();
            switch (seg[1])
            {
                case "status" when method == "GET":
                    await WriteAsync(res, 200, await StatusAsync(ct).ConfigureAwait(false)).ConfigureAwait(false);
                    break;
                case "persona" when method == "GET":
                    await WriteAsync(res, 200, _engine.GetPersona()).ConfigureAwait(false);
                    break;
                case "memory" when method == "GET":
                    await WriteAsync(res, 200, _engine.ListMemory()).ConfigureAwait(false);
                    break;
                case "goals" when method == "GET":
                    await WriteAsync(res, 200, _engine.ListGoals(true)).ConfigureAwait(false);
                    break;
                case "conversations" when method == "GET" && seg.Length == 2:
                    await WriteAsync(res, 200, _engine.ListConversations()).ConfigureAwait(false);
                    break;
                case "conversations" when method == "GET" && seg.Length == 4 && seg[3] == "messages"
                                          && long.TryParse(seg[2], out var convId):
                    if (_engine.GetConversation(convId) is null)
                        await WriteAsync(res, 404, new { error = "Беседа не найдена." }).ConfigureAwait(false);
                    else
                        await WriteAsync(res, 200, _engine.GetMessages(convId)).ConfigureAwait(false);
                    break;
                case "chat" when method == "POST":
                    await ChatAsync(req, res, ct).ConfigureAwait(false);
                    break;
                default:
                    await WriteAsync(res, 404, new { error = "Не найдено." }).ConfigureAwait(false);
                    break;
            }
        }
        catch (Exception ex)
        {
            try { await WriteAsync(res, 500, new { error = ex.Message }).ConfigureAwait(false); } catch { }
        }
    }

    private async Task<object> StatusAsync(CancellationToken ct)
    {
        var s = _engine.GetSettings();
        var st = await _engine.CheckModelAsync(ct).ConfigureAwait(false);
        return new
        {
            app = OrvikInfo.Name,
            version = OrvikInfo.Version,
            persona = _engine.GetPersona().Name,
            provider = _engine.ModelProviderName,
            model = s.ModelName,
            modelAvailable = st.Available,
            providerVersion = st.Version,
            generating = _engine.IsGenerating,
        };
    }

    private sealed class ChatRequestDto
    {
        public long? ConversationId { get; set; }
        public string? Text { get; set; }
    }

    private async Task ChatAsync(HttpListenerRequest req, HttpListenerResponse res, CancellationToken ct)
    {
        if (req.ContentLength64 > MaxBodyBytes)
        {
            await WriteAsync(res, 413, new { error = "Слишком большой запрос." }).ConfigureAwait(false);
            return;
        }

        string body;
        using (var reader = new StreamReader(req.InputStream, Encoding.UTF8))
            body = await reader.ReadToEndAsync(ct).ConfigureAwait(false);

        ChatRequestDto? dto;
        try { dto = JsonSerializer.Deserialize<ChatRequestDto>(body, Json); }
        catch (JsonException)
        {
            await WriteAsync(res, 400, new { error = "Некорректный JSON." }).ConfigureAwait(false);
            return;
        }
        if (dto is null || string.IsNullOrWhiteSpace(dto.Text))
        {
            await WriteAsync(res, 400, new { error = "Поле text обязательно." }).ConfigureAwait(false);
            return;
        }

        long convId;
        if (dto.ConversationId is long given && given > 0)
        {
            if (_engine.GetConversation(given) is null)
            {
                await WriteAsync(res, 404, new { error = "Беседа не найдена." }).ConfigureAwait(false);
                return;
            }
            convId = given;
        }
        else
        {
            convId = _engine.NewConversation().Id;
        }

        var result = await _engine.SendAsync(convId, dto.Text, null, ct).ConfigureAwait(false);
        await WriteAsync(res, result.Error is null ? 200 : 502, new
        {
            conversationId = result.ConversationId,
            reply = result.Reply?.Content,
            stopped = result.Stopped,
            error = result.Error,
        }).ConfigureAwait(false);
    }

    private static async Task WriteAsync(HttpListenerResponse res, int status, object payload)
    {
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, Json);
            res.StatusCode = status;
            res.ContentType = "application/json; charset=utf-8";
            res.ContentLength64 = bytes.Length;
            await res.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        }
        finally
        {
            try { res.Close(); } catch { }
        }
    }

    public void Dispose() => Stop();
}
