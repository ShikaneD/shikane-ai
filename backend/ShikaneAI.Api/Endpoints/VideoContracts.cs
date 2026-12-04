using System.ComponentModel.DataAnnotations;

namespace ShikaneAI.Api.Endpoints;

/// <summary>Options supplied when requesting a locally generated animated video.</summary>
public sealed record GenerateVideoRequest
{
    [Required, MaxLength(2000)]
    public required string Prompt { get; init; }

    public string GenerationMode { get; init; } = "programmatic";

    [Range(1, 290)]
    public int DurationSeconds { get; init; } = 30;

    [Required]
    public string Style { get; init; } = "Cinematic";

    [Required]
    public string Resolution { get; init; } = "480p";

    [Required]
    public string AspectRatio { get; init; } = "16:9";

    public bool NarrationEnabled { get; init; }
    public bool SubtitlesEnabled { get; init; }
    public int Seed { get; init; } = -1;
    public string? ImageDataUrl { get; init; }
}

public sealed record VideoGenerationCapabilities(
    bool ProgrammaticAnimationAvailable,
    bool GenuineAiVideoAvailable,
    string? ProviderName,
    string? Model,
    string GenuineAiVideoUnavailableReason);

/// <summary>Reports the authenticated user's current UTC-day video allowance.</summary>
public sealed record VideoQuotaResponse(
    int DailyLimit,
    int VideosGenerated,
    int RemainingVideos,
    DateTimeOffset ResetAt);

/// <summary>Describes a generation job and its current renderer progress.</summary>
public sealed record VideoJobResponse(
    Guid JobId,
    string Prompt,
    string Style,
    string AspectRatio,
    string Resolution,
    int DurationSeconds,
    int Width,
    int Height,
    int Seed,
    bool NarrationEnabled,
    bool SubtitlesEnabled,
    string Status,
    int Progress,
    string CurrentStage,
    string? Error,
    Guid? VideoId,
    string? PlaybackUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    VideoQuotaResponse Quota);

/// <summary>Contains the signed-in user's recent video-generation jobs and quota.</summary>
public sealed record VideoHistoryResponse(
    IReadOnlyList<VideoJobResponse> Jobs,
    VideoQuotaResponse Quota);

/// <summary>Describes an MP4 owned by the authenticated user.</summary>
public sealed record VideoMetadataResponse(
    Guid VideoId,
    Guid JobId,
    string Prompt,
    string Style,
    string AspectRatio,
    string Resolution,
    int Width,
    int Height,
    double DurationSeconds,
    string PlaybackUrl,
    string DownloadUrl,
    DateTimeOffset CreatedAt);
