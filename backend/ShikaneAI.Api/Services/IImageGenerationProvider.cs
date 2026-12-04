namespace ShikaneAI.Api.Services;

public enum ImageGenerationOperation
{
    Generate,
    Edit,
    Variation
}

public sealed record ImageGenerationProviderCapabilities(
    string Name,
    string Model,
    bool SupportsTextToImage,
    bool SupportsImageEditing,
    bool SupportsVariations,
    IReadOnlyList<string> SupportedAspectRatios,
    IReadOnlyList<string> SupportedResolutions);

public sealed record ImageGenerationProviderRequest(
    ImageGenerationOperation Operation,
    string Prompt,
    string AspectRatio,
    string Resolution,
    string? Style,
    int VariationCount,
    ReadOnlyMemory<byte>? SourceImage,
    ReadOnlyMemory<byte>? MaskImage);

public sealed record GeneratedImage(
    byte[] Content,
    string MediaType,
    int Width,
    int Height,
    string Model);

public interface IImageGenerationProvider
{
    ImageGenerationProviderCapabilities Capabilities { get; }
    bool IsAvailable { get; }

    Task<IReadOnlyList<GeneratedImage>> GenerateAsync(
        ImageGenerationProviderRequest request,
        IProgress<int> progress,
        CancellationToken cancellationToken);
}

public sealed class ImageGenerationProviderCatalog(IEnumerable<IImageGenerationProvider> providers)
{
    public IImageGenerationProvider? AvailableProvider =>
        providers.FirstOrDefault(provider => provider.IsAvailable);
}
