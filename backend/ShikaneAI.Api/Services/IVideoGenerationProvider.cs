namespace ShikaneAI.Api.Services;

public sealed record VideoProviderRequest(
    string Prompt,
    int DurationSeconds,
    string Style,
    int Width,
    int Height,
    int Seed);

public sealed record VideoProviderJobStatus(
    string ProviderJobId,
    string Status,
    int Progress,
    string? FailureReason);

public interface IVideoGenerationProvider
{
    string Name { get; }
    string Model { get; }
    bool IsAvailable { get; }

    Task<VideoProviderJobStatus> SubmitAsync(VideoProviderRequest request, CancellationToken cancellationToken);
    Task<VideoProviderJobStatus> GetStatusAsync(string providerJobId, CancellationToken cancellationToken);
    Task DownloadAsync(string providerJobId, Stream destination, CancellationToken cancellationToken);
    Task CancelAsync(string providerJobId, CancellationToken cancellationToken);
}

public sealed class VideoGenerationProviderCatalog(IEnumerable<IVideoGenerationProvider> providers)
{
    public IVideoGenerationProvider? AvailableProvider =>
        providers.FirstOrDefault(provider => provider.IsAvailable);
}
