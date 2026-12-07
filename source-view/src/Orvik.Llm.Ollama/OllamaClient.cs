using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Orvik.Core.Abstractions;
using Orvik.Core.Models;

namespace Orvik.Llm.Ollama;

public sealed class OllamaException : Exception
{
    public OllamaException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>
/// Клиент локальной Ollama (HTTP API). Намеренно принимает только loopback-адреса,
/// чтобы данные пользователя не уходили за пределы компьютера.
/// </summary>
public sealed class OllamaClient : ILanguageModel, IDisposable
{
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private string _endpoint = "http://localhost:11434";

    public string Name => "Ollama";

    public void Configure(string endpoint)
    {
        if (!Uri.TryCreate(endpoint?.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("Адрес Ollama должен быть вида http://localhost:11434");

        var host = uri.Host;
        bool local = host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                     (System.Net.IPAddress.TryParse(host, out var ip) && System.Net.IPAddress.IsLoopback(ip));
        if (!local)
            throw new ArgumentException(
                "Orvik подключается только к Ollama на этом же компьютере (localhost / 127.0.0.1). " +
                "Так данные гарантированно остаются локально.");

        _endpoint = uri.GetLeftPart(UriPartial.Authority);
    }

    private Uri Url(string path) => new(_endpoint + path);

    public async Task<LlmStatus> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3));
            using var resp = await _http.GetAsync(Url("/api/version"), cts.Token).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var version = doc.RootElement.TryGetProperty("version", out var v) ? v.GetString() : null;
            return new LlmStatus(true, version, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new LlmStatus(false, null, Describe(ex));
        }
    }

    public async Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken ct = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            using var resp = await _http.GetAsync(Url("/api/tags"), cts.Token).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var list = new List<ModelInfo>();
            if (doc.RootElement.TryGetProperty("models", out var models))
            {
                foreach (var m in models.EnumerateArray())
                {
                    var name = m.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    if (name.Length == 0) continue;
                    long size = m.TryGetProperty("size", out var s) && s.TryGetInt64(out var sz) ? sz : 0;
                    string? param = null, quant = null;
                    if (m.TryGetProperty("details", out var d))
                    {
                        if (d.TryGetProperty("parameter_size", out var p)) param = p.GetString();
                        if (d.TryGetProperty("quantization_level", out var q)) quant = q.GetString();
                    }
                    list.Add(new ModelInfo(name, size, param, quant));
                }
            }
            return list.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new OllamaException(Describe(ex), ex);
        }
    }

    public async IAsyncEnumerable<string> StreamChatAsync(
        LlmRequest request, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var body = JsonSerializer.Serialize(new
        {
            model = request.Model,
            messages = request.Messages.Select(m => new { role = m.Role, content = m.Content }).ToArray(),
            stream = true,
            // Qwen 3.5 may spend the entire output budget on reasoning and return empty content.
            // Ollama expects think as a top-level /api/chat field, not inside options.
            think = false,
            think = false, // Не тратим лимит короткого ответа на отдельный thinking-поток (важно для Qwen 3.5).
            keep_alive = request.KeepAliveMinutes <= 0 ? (object)0 : $"{request.KeepAliveMinutes}m",
            options = new { temperature = request.Temperature, num_ctx = request.ContextSize, num_predict = request.MaxOutputTokens },
        });

        using var req = new HttpRequestMessage(HttpMethod.Post, Url("/api/chat"))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };

        HttpResponseMessage resp;
        try
        {
            resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new OllamaException(Describe(ex), ex);
        }

        using (resp)
        {
            if (!resp.IsSuccessStatusCode)
            {
                var errBody = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                throw new OllamaException(ExplainHttpError(resp.StatusCode, errBody, request.Model));
            }

            using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string? line;
            while ((line = await reader.ReadLineAsync(ct).ConfigureAwait(false)) != null)
            {
                if (line.Length == 0) continue;
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;

                if (root.TryGetProperty("error", out var err))
                    throw new OllamaException(ExplainHttpError(System.Net.HttpStatusCode.InternalServerError, line, request.Model));

                if (root.TryGetProperty("message", out var msg) &&
                    msg.TryGetProperty("content", out var content))
                {
                    var piece = content.GetString();
                    if (!string.IsNullOrEmpty(piece)) yield return piece;
                }

                if (root.TryGetProperty("done", out var done) && done.ValueKind == JsonValueKind.True)
                    yield break;
            }
        }
    }

    private static string ExplainHttpError(System.Net.HttpStatusCode code, string body, string model)
    {
        string? message = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var e)) message = e.GetString();
        }
        catch (JsonException) { /* не JSON */ }

        if (code == System.Net.HttpStatusCode.NotFound ||
            (message?.Contains("not found", StringComparison.OrdinalIgnoreCase) ?? false))
            return $"Модель «{model}» не найдена в Ollama. Установите её командой: ollama pull {model}";

        return string.IsNullOrWhiteSpace(message)
            ? $"Ollama вернула ошибку {(int)code}."
            : $"Ollama: {message}";
    }

    private static string Describe(Exception ex) => ex switch
    {
        HttpRequestException => "Не удалось подключиться к Ollama. Убедитесь, что она запущена (значок в трее или команда «ollama serve»).",
        OperationCanceledException => "Ollama не ответила вовремя.",
        _ => ex.Message,
    };

    public void Dispose() => _http.Dispose();
}
