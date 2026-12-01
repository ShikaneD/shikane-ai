namespace ShikaneAI.Api.Services;

public record ChatTurn(string Role, string Content, string? ImageDataUrl = null);

public class LlmException(string message) : Exception(message);

/// <summary>The engine behind SHIKANE AI. Swap implementations without changing the assistant.</summary>
public interface ILlmProvider
{
    string ProviderName { get; }
    string Model { get; }
    IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatTurn> turns, CancellationToken ct);
}
