using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShikaneAI.Api.Data;
using ShikaneAI.Api.Domain;

namespace ShikaneAI.Api.Services;

public sealed class VideoGenerationWorker(
    VideoGenerationQueue queue,
    IServiceScopeFactory scopeFactory,
    IVideoScriptGenerator scriptGenerator,
    IVideoRenderService renderer,
    VideoStorageService storage,
    VideoCancellationRegistry cancellationRegistry,
    IOptions<VideoGenerationOptions> options,
    ILogger<VideoGenerationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            var cleanedDirectories = storage.CleanupAbandonedWorkingDirectories();
            if (cleanedDirectories > 0)
                logger.LogInformation("Removed {WorkDirectoryCount} abandoned render directories during startup.", cleanedDirectories);
        }
        catch (IOException exception)
        {
            logger.LogError(exception, "Could not clean abandoned render directories during startup.");
        }
        catch (UnauthorizedAccessException exception)
        {
            logger.LogError(exception, "Could not clean abandoned render directories during startup.");
        }

        await RecoverInterruptedJobsAsync(stoppingToken);
        var workerCount = options.Value.MaxConcurrentJobs;
        await Task.WhenAll(Enumerable.Range(0, workerCount).Select(_ => RunWorkerAsync(stoppingToken)));
    }

    private async Task RecoverInterruptedJobsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ShikaneDbContext>();
        var interrupted = await db.VideoJobs.AsNoTracking()
            .Where(job => job.Status == "Processing")
            .Select(job => new { job.Id, job.OwnerUserId })
            .ToListAsync(cancellationToken);
        await db.VideoJobs
            .Where(job => job.Status == "Processing")
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(job => job.Status, "Queued")
                .SetProperty(job => job.Progress, 0)
                .SetProperty(job => job.CurrentStage, "Recovered after server restart")
                .SetProperty(job => job.UpdatedAt, DateTime.UtcNow), cancellationToken);
        foreach (var job in interrupted)
            logger.LogWarning("Requeued interrupted video job {JobId} owned by {UserId}.", job.Id, job.OwnerUserId);

        var cancellingJobs = await db.VideoJobs.AsNoTracking()
            .Where(job => job.Status == "Cancelling")
            .Select(job => new { job.Id, job.OwnerUserId })
            .ToListAsync(cancellationToken);
        foreach (var job in cancellingJobs)
        {
            await db.VideoJobs.Where(item => item.Id == job.Id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(job => job.Status, "Cancelled")
                    .SetProperty(job => job.Progress, 0)
                    .SetProperty(job => job.CurrentStage, "Cancelled")
                    .SetProperty(job => job.Error, "Generation was cancelled before the server restarted.")
                    .SetProperty(job => job.InputImageDataUrl, (string?)null)
                    .SetProperty(job => job.UpdatedAt, DateTime.UtcNow), cancellationToken);
            await VideoQuotaService.ReleaseAsync(db, job.Id, cancellationToken);
            logger.LogInformation("Finalized cancelled video job {JobId} owned by {UserId} after restart.", job.Id, job.OwnerUserId);
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task RunWorkerAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var jobId = await TryClaimNextJobAsync(stoppingToken);
            if (jobId is { } id)
            {
                await ProcessJobAsync(id, stoppingToken);
                continue;
            }

            try { await queue.WaitAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    private async Task<Guid?> TryClaimNextJobAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ShikaneDbContext>();
        var queuedId = await db.VideoJobs.AsNoTracking()
            .Where(job => job.Status == "Queued")
            .OrderBy(job => job.CreatedAt)
            .Select(job => (Guid?)job.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (queuedId is null) return null;

        var claimed = await db.VideoJobs
            .Where(job => job.Id == queuedId && job.Status == "Queued")
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(job => job.Status, "Processing")
                .SetProperty(job => job.Progress, 2)
                .SetProperty(job => job.CurrentStage, "Preparing video plan")
                .SetProperty(job => job.Error, (string?)null)
                .SetProperty(job => job.UpdatedAt, DateTime.UtcNow), cancellationToken);
        return claimed == 1 ? queuedId : null;
    }

    private async Task ProcessJobAsync(Guid jobId, CancellationToken stoppingToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ShikaneDbContext>();
        var job = await db.VideoJobs.FirstOrDefaultAsync(
            item => item.Id == jobId,
            stoppingToken);
        if (job is null) return;
        if (job.Status == "Cancelling")
        {
            job.Status = "Cancelled";
            job.Progress = 0;
            job.CurrentStage = "Cancelled";
            job.Error = "Generation was cancelled by the user.";
            job.InputImageDataUrl = null;
            job.UpdatedAt = DateTime.UtcNow;
            await VideoQuotaService.ReleaseAsync(db, jobId, CancellationToken.None);
            await db.SaveChangesAsync(CancellationToken.None);
            logger.LogInformation("Finalized cancellation for video job {JobId} owned by {UserId}.", jobId, job.OwnerUserId);
            return;
        }
        if (job.Status != "Processing") return;

        using var timeout = new CancellationTokenSource(
            TimeSpan.FromMinutes(Math.Clamp(options.Value.JobTimeoutMinutes, 1, 24 * 60)));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, timeout.Token);
        cancellationRegistry.Register(jobId, linked);
        try
        {
            var token = linked.Token;
            await db.Entry(job).ReloadAsync(token);
            if (job.Status == "Cancelling")
            {
                linked.Cancel();
                token.ThrowIfCancellationRequested();
            }
            if (job.Status != "Processing") return;
            logger.LogInformation("Started video job {JobId} for user {UserId}.", job.Id, job.OwnerUserId);
            job.Progress = 7;
            job.CurrentStage = "Writing a scene-by-scene script";
            job.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(token);
            var scenes = scriptGenerator.Generate(job.Prompt, job.DurationSeconds, job.Seed);
            job.Progress = 12;
            job.CurrentStage = $"Prepared {scenes.Count} animated scenes";
            job.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(token);

            VideoRenderResult result;
            var attempts = options.Value.MaxRenderAttempts;
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    result = await renderer.RenderAsync(
                        job,
                        job.Id,
                        scenes,
                        async (progress, stage, progressToken) =>
                        {
                            job.Progress = progress;
                            job.CurrentStage = stage;
                            job.UpdatedAt = DateTime.UtcNow;
                            await db.SaveChangesAsync(progressToken);
                        },
                        token);
                    break;
                }
                catch (Exception ex) when (ex is not OperationCanceledException && attempt < attempts)
                {
                    logger.LogWarning(
                        ex,
                        "Retrying video render for job {JobId} owned by {UserId}, attempt {Attempt}.",
                        jobId,
                        job.OwnerUserId,
                        attempt + 1);
                    job.Progress = 12;
                    job.CurrentStage = $"Retrying render ({attempt + 1} of {attempts})";
                    job.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync(token);
                    storage.DeleteVideo(job.Id);
                }
            }

            db.GeneratedVideos.Add(new GeneratedVideo
            {
                Id = job.Id,
                JobId = job.Id,
                OwnerUserId = job.OwnerUserId,
                OutputFileName = $"{job.Id:N}.mp4",
                DurationSeconds = result.DurationSeconds,
                CreatedAt = DateTime.UtcNow
            });
            await VideoQuotaService.ConsumeAsync(db, job.Id, token);
            job.OutputFileName = $"{job.Id:N}.mp4";
            job.InputImageDataUrl = null;
            job.Status = "Completed";
            job.Progress = 100;
            job.CurrentStage = "Completed";
            job.Error = null;
            job.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(token);
            logger.LogInformation(
                "Video job {JobId} owned by {UserId} completed with {SizeBytes} bytes.",
                jobId,
                job.OwnerUserId,
                result.SizeBytes);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            storage.DeleteVideo(jobId);
            job.Status = "Queued";
            job.CurrentStage = "Queued after server shutdown";
            job.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
            logger.LogInformation("Requeued video job {JobId} owned by {UserId} during server shutdown.", jobId, job.OwnerUserId);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            await FailJobAsync(db, job, "Video generation timed out. Try a shorter duration or lower resolution.");
            logger.LogWarning("Video job {JobId} owned by {UserId} timed out.", job.Id, job.OwnerUserId);
        }
        catch (OperationCanceledException)
        {
            storage.DeleteVideo(jobId);
            job.Status = "Cancelled";
            job.Progress = 0;
            job.CurrentStage = "Cancelled";
            job.Error = "Generation was cancelled by the user.";
            job.InputImageDataUrl = null;
            job.UpdatedAt = DateTime.UtcNow;
            await VideoQuotaService.ReleaseAsync(db, jobId, CancellationToken.None);
            await db.SaveChangesAsync(CancellationToken.None);
            logger.LogInformation("Video job {JobId} owned by {UserId} was cancelled by its owner.", jobId, job.OwnerUserId);
        }
        catch (Exception ex)
        {
            storage.DeleteVideo(jobId);
            await FailJobAsync(db, job, LimitError(ex.Message));
            logger.LogError(ex, "Video job {JobId} owned by {UserId} failed.", jobId, job.OwnerUserId);
        }
        finally
        {
            cancellationRegistry.Remove(jobId);
        }
    }

    private static async Task FailJobAsync(ShikaneDbContext db, VideoJob job, string message)
    {
        job.Status = "Failed";
        job.Progress = 0;
        job.CurrentStage = "Failed";
        job.Error = message;
        job.InputImageDataUrl = null;
        job.UpdatedAt = DateTime.UtcNow;
        await VideoQuotaService.ReleaseAsync(db, job.Id, CancellationToken.None);
        await db.SaveChangesAsync(CancellationToken.None);
    }

    private static string LimitError(string value)
    {
        const int maxLength = 2000;
        var text = string.IsNullOrWhiteSpace(value) ? "Video rendering failed unexpectedly." : value.Trim();
        return text.Length <= maxLength ? text : text[..maxLength];
    }
}
