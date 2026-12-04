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
        if (turns.Any(t => t.ImageDataUrl is not null) && string.IsNullOrWhiteSpace(_o.VisionModel))
            throw new LlmException("Image analysis is not configured. Set Llm__VisionModel to a Groq vision-capable model.");

        var requestedModel = turns.Any(t => t.ImageDataUrl is not null) ? _o.VisionModel : _o.Model;
        var body = new
        {
            model = requestedModel,
            stream = true,
            temperature = _o.Temperature,
            messages = turns.Select(t => t.ImageDataUrl is null
                ? (object)new { role = t.Role, content = t.Content }
                : new
                {
                    role = t.Role,
                    content = new object[]
                    {
                        new { type = "text", text = t.Content },
                        new { type = "image_url", image_url = new { url = t.ImageDataUrl } }
                    }
                })
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, "chat/completions") { Content = JsonContent.Create(body) };
        using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

        if (!res.IsSuccessStatusCode)
        {
            var detail = await res.Content.ReadAsStringAsync(ct);
            throw new LlmException(DescribeProviderError(res.StatusCode, detail, requestedModel, _o.ApiKey));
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

    private static string DescribeProviderError(
        System.Net.HttpStatusCode statusCode,
        string responseBody,
        string model,
        string apiKey)
    {
        string? code = null;
        string? message = null;
        try
        {
            using var document = JsonDocument.Parse(responseBody);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("error", out var error) &&
                error.ValueKind == JsonValueKind.Object)
            {
                if (error.TryGetProperty("code", out var errorCode))
                    code = errorCode.ToString();
                if (error.TryGetProperty("message", out var errorMessage) &&
                    errorMessage.ValueKind == JsonValueKind.String)
                    message = errorMessage.GetString();
            }
        }
        catch (JsonException)
        {
            // Return a status-specific diagnostic if the provider did not send JSON.
        }

        if (string.Equals(code, "model_not_found", StringComparison.OrdinalIgnoreCase) ||
            statusCode == System.Net.HttpStatusCode.NotFound)
        {
            return $"Groq cannot access the configured model '{model}' for this API key. " +
                   "Set Llm:Model (or GROQ_MODEL) to a currently supported model available to this account.";
        }

        var diagnostic = statusCode switch
        {
            System.Net.HttpStatusCode.Unauthorized =>
                "Groq rejected the configured API key. Verify Llm:ApiKey without exposing it in client settings.",
            System.Net.HttpStatusCode.Forbidden =>
                $"Groq denied access to model '{model}' for this API key.",
            (System.Net.HttpStatusCode)429 =>
                "Groq rate limit or usage quota was reached. Retry after the provider's reset window.",
            _ => $"Groq returned HTTP {(int)statusCode} for model '{model}'."
        };

        if (!string.IsNullOrWhiteSpace(message))
        {
            var safeMessage = message;
            if (!string.IsNullOrEmpty(apiKey))
                safeMessage = safeMessage.Replace(apiKey, "[redacted]", StringComparison.Ordinal);
            safeMessage = System.Text.RegularExpressions.Regex.Replace(
                safeMessage,
                @"(?i)bearer\s+[a-z0-9._~-]+",
                "Bearer [redacted]");
            diagnostic += $" Provider detail: {safeMessage}";
        }

        return diagnostic;
    }
}
