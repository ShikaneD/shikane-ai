using Microsoft.Extensions.Options;

namespace ShikaneAI.Api.Services;

public sealed class VideoGenerationOptions
{
    public string StoragePath { get; set; } = "App_Data/Videos";
    public string FfmpegPath { get; set; } = "ffmpeg";
    public string FfprobePath { get; set; } = "ffprobe";
    public string EspeakPath { get; set; } = "espeak-ng";
    public string FontPath { get; set; } = "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf";
    public int QueueCapacity { get; set; } = 100;
    public int MaxConcurrentJobs { get; set; } = 1;
    public int FramesPerSecond { get; set; } = 24;
    public int JobTimeoutMinutes { get; set; } = 360;
    public int MaxRenderAttempts { get; set; } = 2;
    public long MaxVideoBytes { get; set; } = 250 * 1024 * 1024;
    public int ReferenceImageValidationTimeoutSeconds { get; set; } = 15;
    public int StorageRetentionDays { get; set; }
    public int StorageCleanupIntervalHours { get; set; } = 24;
}

public sealed class VideoGenerationOptionsValidator : IValidateOptions<VideoGenerationOptions>
{
    public ValidateOptionsResult Validate(string? name, VideoGenerationOptions options)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(options.StoragePath)) errors.Add("StoragePath must not be empty.");
        if (string.IsNullOrWhiteSpace(options.FfmpegPath)) errors.Add("FfmpegPath must not be empty.");
        if (string.IsNullOrWhiteSpace(options.FfprobePath)) errors.Add("FfprobePath must not be empty.");
        if (string.IsNullOrWhiteSpace(options.EspeakPath)) errors.Add("EspeakPath must not be empty.");
        if (string.IsNullOrWhiteSpace(options.FontPath)) errors.Add("FontPath must not be empty.");
        if (options.QueueCapacity is < 1 or > 1000) errors.Add("QueueCapacity must be between 1 and 1000.");
        if (options.MaxConcurrentJobs is < 1 or > 8) errors.Add("MaxConcurrentJobs must be between 1 and 8.");
        if (options.FramesPerSecond is < 12 or > 30) errors.Add("FramesPerSecond must be between 12 and 30.");
        if (options.JobTimeoutMinutes is < 1 or > 1440) errors.Add("JobTimeoutMinutes must be between 1 and 1440.");
        if (options.MaxRenderAttempts is < 1 or > 3) errors.Add("MaxRenderAttempts must be between 1 and 3.");
        if (options.MaxVideoBytes is < 1_048_576 or > 2_147_483_648)
            errors.Add("MaxVideoBytes must be between 1 MB and 2 GB.");
        if (options.ReferenceImageValidationTimeoutSeconds is < 1 or > 120)
            errors.Add("ReferenceImageValidationTimeoutSeconds must be between 1 and 120.");
        if (options.StorageRetentionDays is < 0 or > 3650)
            errors.Add("StorageRetentionDays must be 0 (disabled) or between 1 and 3650.");
        if (options.StorageCleanupIntervalHours is < 1 or > 168)
            errors.Add("StorageCleanupIntervalHours must be between 1 and 168.");

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors);
    }
}

public sealed class VideoGenerationQueue
{
    private readonly SemaphoreSlim _signal = new(0, 1);

    public void Signal()
    {
        if (_signal.CurrentCount == 0)
        {
            try { _signal.Release(); }
            catch (SemaphoreFullException) { }
        }
    }

    public Task<bool> WaitAsync(CancellationToken cancellationToken) =>
        _signal.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken);
}
