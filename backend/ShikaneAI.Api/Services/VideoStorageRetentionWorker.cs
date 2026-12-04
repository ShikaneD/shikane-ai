using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShikaneAI.Api.Data;

namespace ShikaneAI.Api.Services;

public sealed class VideoStorageRetentionWorker(
    IServiceScopeFactory scopeFactory,
    VideoStorageService storage,
    IOptions<VideoGenerationOptions> options,
    ILogger<VideoStorageRetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromHours(options.Value.StorageCleanupIntervalHours);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CleanupExpiredVideosAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            try { await Task.Delay(interval, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    private async Task CleanupExpiredVideosAsync(CancellationToken cancellationToken)
    {
        var retentionDays = options.Value.StorageRetentionDays;
        if (retentionDays == 0) return;

        var cutoff = DateTime.UtcNow.AddDays(-retentionDays);
        var totalRemoved = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ShikaneDbContext>();
            var expired = await db.GeneratedVideos
                .Include(video => video.Job)
                .Where(video => video.CreatedAt < cutoff)
                .OrderBy(video => video.CreatedAt)
                .Take(100)
                .ToListAsync(cancellationToken);
            if (expired.Count == 0) break;

            var batchRemoved = 0;
            foreach (var video in expired)
            {
                try
                {
                    storage.DeleteVideo(video.Id);
                }
                catch (IOException exception)
                {
                    logger.LogWarning(
                        exception,
                        "Could not delete expired video for job {JobId} owned by {UserId}.",
                        video.JobId,
                        video.OwnerUserId);
                    continue;
                }
                catch (UnauthorizedAccessException exception)
                {
                    logger.LogWarning(
                        exception,
                        "Could not delete expired video for job {JobId} owned by {UserId}.",
                        video.JobId,
                        video.OwnerUserId);
                    continue;
                }

                if (video.Job is { } job)
                {
                    job.Status = "Expired";
                    job.Progress = 0;
                    job.CurrentStage = "Removed by storage retention policy";
                    job.OutputFileName = null;
                    job.UpdatedAt = DateTime.UtcNow;
                }
                db.GeneratedVideos.Remove(video);
                totalRemoved++;
                batchRemoved++;
            }

            await db.SaveChangesAsync(cancellationToken);
            if (batchRemoved == 0 || expired.Count < 100) break;
        }

        if (totalRemoved > 0)
            logger.LogInformation("Removed {ExpiredVideoCount} videos under the configured retention policy.", totalRemoved);
    }
}
