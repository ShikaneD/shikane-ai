using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace ShikaneAI.Api.Services;

public sealed class TavilyOptions
{
    public string ApiKey { get; set; } = "";
}

public sealed record WebSearchSource(string Title, string Url, string Content);

public sealed class WebSearchException(string message, Exception? innerException = null) : Exception(message, innerException);

public class TavilySearchProvider(HttpClient http, IOptions<TavilyOptions> options)
{
    private const int MaxQueryLength = 400;
    private const int MaxResults = 3;
    private const int MaxContentLength = 1000;
    private readonly TavilyOptions _options = options.Value;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.ApiKey);

    public async Task<IReadOnlyList<WebSearchSource>> SearchAsync(string query, CancellationToken ct)
    {
        if (!IsConfigured)
            throw new WebSearchException("Web search is not configured. Set Tavily__ApiKey on the API server.");
        if (query.Length > MaxQueryLength)
            throw new WebSearchException($"Web search queries must be {MaxQueryLength} characters or fewer.");

        using var response = await SendSearchRequestAsync(query, ct);

        if (!response.IsSuccessStatusCode)
            throw new WebSearchException($"The web search provider returned HTTP {(int)response.StatusCode}.");

        try
        {
            using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            if (!document.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
                throw new WebSearchException("The web search provider returned an invalid response.");

            return results.EnumerateArray()
                .Select(ReadSource)
                .Where(source => source is not null)
                .Select(source => source!)
                .Take(MaxResults)
                .ToArray();
        }
        catch (JsonException)
        {
            throw new WebSearchException("The web search provider returned an invalid response.");
        }
    }

    private async Task<HttpResponseMessage> SendSearchRequestAsync(string query, CancellationToken ct)
    {
        try
        {
            return await http.PostAsJsonAsync("search", new
            {
                api_key = _options.ApiKey,
                query,
                search_depth = "basic",
                max_results = MaxResults,
                include_answer = false,
                include_raw_content = false
            }, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new WebSearchException("Could not reach the web search provider.", ex);
        }
    }

    private static WebSearchSource? ReadSource(JsonElement result)
    {
        if (result.ValueKind != JsonValueKind.Object)
            return null;

        var title = ReadString(result, "title");
        var url = ReadString(result, "url");
        var content = ReadString(result, "raw_content");
        if (string.IsNullOrWhiteSpace(content))
            content = ReadString(result, "content");

        if (string.IsNullOrWhiteSpace(url)
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return null;

        if (content.Length > MaxContentLength)
            content = content[..MaxContentLength];

        return new WebSearchSource(
            string.IsNullOrWhiteSpace(title) ? uri.Host : title,
            uri.AbsoluteUri,
            content);
    }

    private static string ReadString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
}
