using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace ShikaneAI.Api.Services;

/// <summary>Groq exposes an OpenAI-compatible chat completions API with SSE streaming.</summary>
public class GroqProvider(HttpClient http, IOptions<LlmOptions> options) : ILlmProvider
{
    private readonly LlmOptions _o = options.Value;
    public string ProviderName => _o.Provider;
    public string Model => _o.Model;

    public async IAsyncEnumerable<string> StreamAsync(
        IReadOnlyList<ChatTurn> turns, [EnumeratorCancellation] CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_o.ApiKey))
            throw new LlmException("The language model is not configured. Set Llm__ApiKey (your Groq API key).");

        var body = new
        {
            model = _o.Model,
            stream = true,
            temperature = _o.Temperature,
            messages = turns.Select(t => new { role = t.Role, content = t.Content })
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, "chat/completions") { Content = JsonContent.Create(body) };
        using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

        if (!res.IsSuccessStatusCode)
        {
            var detail = await res.Content.ReadAsStringAsync(ct);
            throw new LlmException($"The model provider returned {(int)res.StatusCode}. {Truncate(detail, 300)}");
        }

        await using var stream = await res.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);

        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (!line.StartsWith("data:")) continue;
            var data = line[5..].Trim();
            if (data == "[DONE]") yield break;

            using var doc = JsonDocument.Parse(data);
            var choices = doc.RootElement.GetProperty("choices");
            if (choices.GetArrayLength() == 0) continue;
            if (choices[0].TryGetProperty("delta", out var delta)
                && delta.TryGetProperty("content", out var c)
                && c.ValueKind == JsonValueKind.String)
                yield return c.GetString()!;
        }
    }

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n];
}
