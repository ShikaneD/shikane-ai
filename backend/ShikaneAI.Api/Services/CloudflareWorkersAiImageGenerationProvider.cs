using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace ShikaneAI.Api.Services;

public sealed class CloudflareImageGenerationOptions
{
    public bool Enabled { get; set; }
    public bool FreePlanConfirmed { get; set; }
    public string AccountId { get; set; } = "";
    public string ApiToken { get; set; } = "";
    public int Steps { get; set; } = 4;
}

public sealed class ImageGenerationException(string message, Exception? innerException = null)
    : Exception(message, innerException);

public sealed class CloudflareWorkersAiImageGenerationProvider(
    HttpClient httpClient,
    IOptions<CloudflareImageGenerationOptions> options) : IImageGenerationProvider
{
    private const string ModelId = "@cf/black-forest-labs/flux-1-schnell";
    private const int MaxImageBytes = 10 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly CloudflareImageGenerationOptions _options = options.Value;

    public ImageGenerationProviderCapabilities Capabilities { get; } = new(
        "Cloudflare Workers AI",
        ModelId,
        SupportsTextToImage: true,
        SupportsImageEditing: false,
        SupportsVariations: false,
        SupportedAspectRatios: [],
        SupportedResolutions: []);

    public bool IsAvailable =>
        _options.Enabled &&
        _options.FreePlanConfirmed &&
        !string.IsNullOrWhiteSpace(_options.AccountId) &&
        !string.IsNullOrWhiteSpace(_options.ApiToken);

    public async Task<IReadOnlyList<GeneratedImage>> GenerateAsync(
        ImageGenerationProviderRequest request,
        IProgress<int> progress,
        CancellationToken cancellationToken)
    {
        if (!IsAvailable)
            throw new ImageGenerationException("Cloudflare image generation is not configured.");
        if (request.Operation != ImageGenerationOperation.Generate)
            throw new ImageGenerationException("This provider supports new image generation only.");
        if (string.IsNullOrWhiteSpace(request.Prompt) || request.Prompt.Length > 2048)
            throw new ImageGenerationException("Image prompts must contain between 1 and 2048 characters.");
        if (request.VariationCount != 1)
            throw new ImageGenerationException("This provider supports one generated image per request.");

        using var message = new HttpRequestMessage(
            HttpMethod.Post,
            $"https://api.cloudflare.com/client/v4/accounts/{Uri.EscapeDataString(_options.AccountId)}/ai/run/{ModelId}");
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiToken);
        message.Content = JsonContent.Create(new { prompt = request.Prompt, steps = _options.Steps });

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(message, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ImageGenerationException("Cloudflare image generation timed out. Please try again.");
        }
        catch (HttpRequestException exception)
        {
            throw new ImageGenerationException("Could not reach the Cloudflare image-generation service.", exception);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw CreateProviderException(response.StatusCode);

            CloudflareResponse? result;
            try
            {
                result = await response.Content.ReadFromJsonAsync<CloudflareResponse>(
                    JsonOptions, cancellationToken);
            }
            catch (JsonException exception)
            {
                throw new ImageGenerationException("Cloudflare returned an invalid image response.", exception);
            }
            if (string.IsNullOrWhiteSpace(result?.Result?.Image))
                throw new ImageGenerationException("Cloudflare did not return an image. No image was created.");

            byte[] imageBytes;
            try
            {
                imageBytes = Convert.FromBase64String(result.Result.Image);
            }
            catch (FormatException exception)
            {
                throw new ImageGenerationException("Cloudflare returned invalid image data.", exception);
            }

            if (imageBytes.Length is < 3 or > MaxImageBytes ||
                imageBytes[0] != 0xff || imageBytes[1] != 0xd8 || imageBytes[2] != 0xff)
                throw new ImageGenerationException("Cloudflare returned an invalid or oversized image.");

            progress.Report(100);
            return [new GeneratedImage(imageBytes, "image/jpeg", 0, 0, ModelId)];
        }
    }

    private static ImageGenerationException CreateProviderException(HttpStatusCode statusCode) =>
        statusCode switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                new ImageGenerationException("Cloudflare rejected the image-generation credentials. Check the API token permissions."),
            HttpStatusCode.TooManyRequests =>
                new ImageGenerationException("Image generation is rate-limited or the free daily allowance is exhausted. Please try again later."),
            _ when (int)statusCode >= 500 =>
                new ImageGenerationException("Cloudflare image generation is temporarily unavailable. Please try again later."),
            _ => new ImageGenerationException("Cloudflare could not generate an image for this request.")
        };

    private sealed class CloudflareResponse
    {
        [JsonPropertyName("result")]
        public CloudflareResult? Result { get; init; }
    }

    private sealed class CloudflareResult
    {
        [JsonPropertyName("image")]
        public string? Image { get; init; }
    }
}
