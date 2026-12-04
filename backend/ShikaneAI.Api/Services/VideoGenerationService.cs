using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShikaneAI.Api.Data;
using ShikaneAI.Api.Domain;
using ShikaneAI.Api.Endpoints;

namespace ShikaneAI.Api.Services;

public interface IVideoGenerationService
{
    Task<VideoCreateOutcome> CreateAsync(string userId, GenerateVideoRequest request, CancellationToken cancellationToken);
    Task<VideoQuotaResponse> GetQuotaAsync(string userId, CancellationToken cancellationToken);
    Task<VideoHistoryResponse> GetHistoryAsync(string userId, CancellationToken cancellationToken);
    Task<VideoJobResponse?> GetJobAsync(string userId, Guid jobId, CancellationToken cancellationToken);
    Task<VideoMetadataResponse?> GetVideoAsync(string userId, Guid videoId, CancellationToken cancellationToken);
    Task<string?> GetDownloadPathAsync(string userId, Guid videoId, CancellationToken cancellationToken);
    Task<bool> DeleteVideoAsync(string userId, Guid videoId, CancellationToken cancellationToken);
    Task<CancelVideoJobOutcome> CancelOrRemoveJobAsync(string userId, Guid jobId, CancellationToken cancellationToken);
}

public sealed class VideoGenerationService(
    ShikaneDbContext db,
    VideoQuotaService quota,
    VideoGenerationQueue queue,
    VideoCancellationRegistry cancellationRegistry,
    VideoStorageService storage,
    VideoGenerationProviderCatalog providerCatalog,
    IOptions<VideoGenerationOptions> options) : IVideoGenerationService
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, (int Width, int Height)>> Formats =
        new Dictionary<string, IReadOnlyDictionary<string, (int Width, int Height)>>(StringComparer.Ordinal)
        {
            ["16:9"] = new Dictionary<string, (int, int)>(StringComparer.Ordinal) { ["720p"] = (1280, 720), ["480p"] = (854, 480) },
            ["9:16"] = new Dictionary<string, (int, int)>(StringComparer.Ordinal) { ["720p"] = (720, 1280), ["480p"] = (480, 854) },
            ["1:1"] = new Dictionary<string, (int, int)>(StringComparer.Ordinal) { ["720p"] = (720, 720), ["480p"] = (512, 512) },
            ["4:3"] = new Dictionary<string, (int, int)>(StringComparer.Ordinal) { ["720p"] = (960, 720), ["480p"] = (640, 480) }
        };
    private static readonly string[] Styles = ["2D", "3D", "Cartoon", "Anime", "Cinematic", "Realistic"];

    public async Task<VideoCreateOutcome> CreateAsync(
        string userId,
        GenerateVideoRequest request,
        CancellationToken cancellationToken)
    {
        var prompt = request.Prompt?.Trim();
        if (request.GenerationMode == "ai-video")
        {
            if (providerCatalog.AvailableProvider is null)
                throw new VideoProviderUnavailableException(
                    "Genuine AI video generation is unavailable: no local or hosted video-generation provider is configured.");
            throw new VideoProviderUnavailableException(
                "A video provider is registered, but its persistent job integration is not enabled.");
        }
        if (request.GenerationMode != "programmatic")
            throw new VideoRequestException("Choose a supported video-generation mode.");
        if (string.IsNullOrWhiteSpace(prompt))
            throw new VideoRequestException("Describe the video you want to generate.");
        if (prompt.Length > 2000)
            throw new VideoRequestException("Video prompts must be 2,000 characters or fewer.");
        if (request.DurationSeconds is < 1 or > 290)
            throw new VideoRequestException("Video duration must be between 1 and 290 seconds.");
        if (!Styles.Contains(request.Style, StringComparer.Ordinal))
            throw new VideoRequestException("Choose a supported animation style.");
        if (!Formats.TryGetValue(request.AspectRatio, out var resolutions) ||
            !resolutions.TryGetValue(request.Resolution, out var dimensions))
            throw new VideoRequestException("Choose a supported aspect ratio and resolution.");
        if (request.Seed < -1)
            throw new VideoRequestException("Seed must be -1 for random or a non-negative integer.");

        string? imageDataUrl;
        try { imageDataUrl = ImageDataUrlValidator.Validate(request.ImageDataUrl); }
        catch (ImageInputException ex) { throw new VideoRequestException(ex.Message); }

        var fingerprintInput = string.Join('\n',
            prompt, request.Style, request.AspectRatio, request.Resolution,
            request.DurationSeconds, request.NarrationEnabled, request.SubtitlesEnabled, request.Seed,
            imageDataUrl is null ? "" : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(imageDataUrl))));
        var job = new VideoJob
        {
            OwnerUserId = userId,
            Prompt = prompt,
            Style = request.Style,
            AspectRatio = request.AspectRatio,
            Resolution = request.Resolution,
            DurationSeconds = request.DurationSeconds,
            Width = dimensions.Width,
            Height = dimensions.Height,
            Seed = request.Seed < 0 ? RandomNumberGenerator.GetInt32(int.MaxValue) : request.Seed,
            NarrationEnabled = request.NarrationEnabled,
            SubtitlesEnabled = request.SubtitlesEnabled,
            InputImageDataUrl = imageDataUrl,
            RequestFingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fingerprintInput))),
            Status = "Queued",
            Progress = 0,
            CurrentStage = "Queued"
        };

        var reservation = await quota.ReserveAsync(
            job,
            options.Value.QueueCapacity,
            cancellationToken);
        var dailyQuota = await quota.GetUsageAsync(userId, cancellationToken);
        if (reservation.Status == VideoReservationStatus.QuotaExceeded)
            return new VideoCreateOutcome(null, dailyQuota, "Your daily limit of 10 videos has been reached.", true, false);
        if (reservation.Status == VideoReservationStatus.QueueFull)
            return new VideoCreateOutcome(null, dailyQuota, "The video rendering queue is full. Try again later.", false, true);

        queue.Signal();
        var reservedJob = reservation.Job
            ?? throw new InvalidOperationException("The video reservation returned no job.");
        return new VideoCreateOutcome(ToJobResponse(reservedJob, dailyQuota), dailyQuota, null, false, false);
    }

    public Task<VideoQuotaResponse> GetQuotaAsync(string userId, CancellationToken cancellationToken) =>
        quota.GetUsageAsync(userId, cancellationToken);

    public async Task<VideoHistoryResponse> GetHistoryAsync(string userId, CancellationToken cancellationToken)
    {
        var dailyQuota = await quota.GetUsageAsync(userId, cancellationToken);
        var jobs = await db.VideoJobs.AsNoTracking()
            .Where(job => job.OwnerUserId == userId)
            .OrderByDescending(job => job.CreatedAt)
            .Take(100)
            .Select(job => new
            {
                Job = job,
                VideoId = db.GeneratedVideos.Where(video => video.JobId == job.Id)
                    .Select(video => (Guid?)video.Id).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);
        return new VideoHistoryResponse(
            jobs.Select(item => ToJobResponse(item.Job, dailyQuota, item.VideoId)).ToArray(),
            dailyQuota);
    }

    public async Task<VideoJobResponse?> GetJobAsync(string userId, Guid jobId, CancellationToken cancellationToken)
    {
        var job = await db.VideoJobs.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == jobId && item.OwnerUserId == userId, cancellationToken);
        if (job is null) return null;
        var videoId = await db.GeneratedVideos.AsNoTracking()
            .Where(video => video.JobId == job.Id && video.OwnerUserId == userId)
            .Select(video => (Guid?)video.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return ToJobResponse(job, await quota.GetUsageAsync(userId, cancellationToken), videoId);
    }

    public async Task<VideoMetadataResponse?> GetVideoAsync(
        string userId,
        Guid videoId,
        CancellationToken cancellationToken)
    {
        var video = await db.GeneratedVideos.AsNoTracking()
            .Where(item => item.Id == videoId && item.OwnerUserId == userId)
            .Select(item => new { Video = item, Job = item.Job })
            .FirstOrDefaultAsync(cancellationToken);
        if (video?.Job is null) return null;
        return ToVideoResponse(video.Video, video.Job);
    }

    public async Task<string?> GetDownloadPathAsync(string userId, Guid videoId, CancellationToken cancellationToken)
    {
        var exists = await db.GeneratedVideos.AsNoTracking()
            .AnyAsync(video => video.Id == videoId && video.OwnerUserId == userId, cancellationToken);
        if (!exists) return null;
        var path = storage.GetVideoPath(videoId);
        return File.Exists(path) ? path : throw new FileNotFoundException("The generated MP4 is missing from video storage.", path);
    }

    public async Task<bool> DeleteVideoAsync(string userId, Guid videoId, CancellationToken cancellationToken)
    {
        var video = await db.GeneratedVideos
            .Include(item => item.Job)
            .FirstOrDefaultAsync(item => item.Id == videoId && item.OwnerUserId == userId, cancellationToken);
        if (video?.Job is null) return false;
        storage.DeleteVideo(videoId);
        db.VideoJobs.Remove(video.Job);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<CancelVideoJobOutcome> CancelOrRemoveJobAsync(
        string userId,
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var job = await db.VideoJobs.AsNoTracking().FirstOrDefaultAsync(
            item => item.Id == jobId && item.OwnerUserId == userId,
            cancellationToken);
        if (job is null) return CancelVideoJobOutcome.NotFound;
        if (job.Status == "Completed") return CancelVideoJobOutcome.AlreadyCompleted;
        if (job.Status is "Processing" or "Cancelling")
        {
            if (job.Status == "Processing")
            {
                var updated = await db.VideoJobs
                    .Where(item => item.Id == jobId && item.OwnerUserId == userId && item.Status == "Processing")
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(item => item.Status, "Cancelling")
                        .SetProperty(item => item.CurrentStage, "Cancelling")
                        .SetProperty(item => item.Error, "Generation cancellation was requested.")
                        .SetProperty(item => item.UpdatedAt, DateTime.UtcNow), cancellationToken);
                if (updated == 0)
                    return await CancelOrRemoveJobAsync(userId, jobId, cancellationToken);
            }
            cancellationRegistry.Cancel(jobId);
            return CancelVideoJobOutcome.CancellationRequested;
        }
        if (job.Status == "Queued")
        {
            var updated = await db.VideoJobs
                .Where(item => item.Id == jobId && item.OwnerUserId == userId && item.Status == "Queued")
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.Status, "Cancelled")
                    .SetProperty(item => item.CurrentStage, "Cancelled")
                    .SetProperty(item => item.Error, "Generation was cancelled by the user.")
                    .SetProperty(item => item.InputImageDataUrl, (string?)null)
                    .SetProperty(item => item.UpdatedAt, DateTime.UtcNow), cancellationToken);
            if (updated == 0)
                return await CancelOrRemoveJobAsync(userId, jobId, cancellationToken);
            await VideoQuotaService.ReleaseAsync(db, job.Id, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            cancellationRegistry.Cancel(jobId);
            return CancelVideoJobOutcome.Cancelled;
        }

        await VideoQuotaService.ReleaseAsync(db, job.Id, cancellationToken);
        db.VideoJobs.Remove(job);
        await db.SaveChangesAsync(cancellationToken);
        return CancelVideoJobOutcome.Removed;
    }

    internal static VideoJobResponse ToJobResponse(
        VideoJob job,
        VideoQuotaResponse dailyQuota,
        Guid? videoId = null) =>
        new(
            job.Id,
            job.Prompt,
            job.Style,
            job.AspectRatio,
            job.Resolution,
            job.DurationSeconds,
            job.Width,
            job.Height,
            job.Seed,
            job.NarrationEnabled,
            job.SubtitlesEnabled,
            job.Status,
            job.Progress,
            job.CurrentStage,
            job.Error,
            videoId,
            videoId is { } id ? $"/api/video/{id}/file" : null,
            new DateTimeOffset(DateTime.SpecifyKind(job.CreatedAt, DateTimeKind.Utc)),
            new DateTimeOffset(DateTime.SpecifyKind(job.UpdatedAt, DateTimeKind.Utc)),
            dailyQuota);

    private static VideoMetadataResponse ToVideoResponse(GeneratedVideo video, VideoJob job) =>
        new(
            video.Id,
            job.Id,
            job.Prompt,
            job.Style,
            job.AspectRatio,
            job.Resolution,
            job.Width,
            job.Height,
            video.DurationSeconds,
            $"/api/video/{video.Id}/file",
            $"/api/video/{video.Id}/download",
            new DateTimeOffset(DateTime.SpecifyKind(video.CreatedAt, DateTimeKind.Utc)));
}

public sealed record VideoCreateOutcome(
    VideoJobResponse? Job,
    VideoQuotaResponse Quota,
    string? Error,
    bool QuotaExhausted,
    bool QueueFull);

public enum CancelVideoJobOutcome
{
    NotFound,
    AlreadyCompleted,
    CancellationRequested,
    Cancelled,
    Removed
}

public sealed class VideoRequestException(string message) : Exception(message);
public sealed class VideoProviderUnavailableException(string message) : Exception(message);

public sealed class VideoCancellationRegistry
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, CancellationTokenSource> _active = new();

    public void Register(Guid jobId, CancellationTokenSource cancellation) => _active[jobId] = cancellation;

    public void Remove(Guid jobId) => _active.TryRemove(jobId, out _);

    public void Cancel(Guid jobId)
    {
        if (_active.TryGetValue(jobId, out var cancellation))
        {
            try { cancellation.Cancel(); }
            catch (ObjectDisposedException) { }
        }
    }
}
