using System.Data;
using Microsoft.EntityFrameworkCore;
using ShikaneAI.Api.Data;
using ShikaneAI.Api.Domain;
using ShikaneAI.Api.Endpoints;

namespace ShikaneAI.Api.Services;

public sealed class VideoQuotaService(ShikaneDbContext db, ILogger<VideoQuotaService> logger)
{
    public const int DailyLimit = 10;

    public static bool IsQuotaExhausted(int used) => used >= DailyLimit;

    public async Task<VideoQuotaResponse> GetUsageAsync(string userId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var date = DateOnly.FromDateTime(now.UtcDateTime);
        var used = await db.VideoQuotaReservations.CountAsync(
            reservation => reservation.UserId == userId &&
                reservation.QuotaDate == date &&
                (reservation.Status == "Reserved" || reservation.Status == "Consumed"),
            cancellationToken);
        var resetAt = new DateTimeOffset(date.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        return new VideoQuotaResponse(DailyLimit, used, Math.Max(0, DailyLimit - used), resetAt);
    }

    public async Task<VideoReservationResult> ReserveAsync(
        VideoJob job,
        int queueCapacity,
        CancellationToken cancellationToken)
    {
        if (queueCapacity is < 1 or > 1000)
            throw new ArgumentOutOfRangeException(nameof(queueCapacity), "Queue capacity must be between 1 and 1000.");

        var now = DateTime.UtcNow;
        var quotaDate = DateOnly.FromDateTime(now);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        var userKey = $"shikane-video-quota:{job.OwnerUserId}:{quotaDate:yyyyMMdd}";
        await AcquireLockAsync("shikane-video-queue", cancellationToken);
        await AcquireLockAsync(userKey, cancellationToken);

        var duplicate = await db.VideoJobs.AsNoTracking().FirstOrDefaultAsync(
            existing => existing.OwnerUserId == job.OwnerUserId &&
                existing.RequestFingerprint == job.RequestFingerprint &&
                (existing.Status == "Queued" || existing.Status == "Processing" || existing.Status == "Cancelling"),
            cancellationToken);
        if (duplicate is not null)
        {
            await transaction.CommitAsync(cancellationToken);
            return new VideoReservationResult(VideoReservationStatus.Duplicate, duplicate);
        }

        var activeJobs = await db.VideoJobs.CountAsync(
            existing => existing.Status == "Queued" || existing.Status == "Processing" || existing.Status == "Cancelling",
            cancellationToken);
        if (activeJobs >= queueCapacity)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogInformation(
                "Video queue is full for job {JobId} owned by {UserId}; active count {ActiveJobCount}, capacity {QueueCapacity}.",
                job.Id,
                job.OwnerUserId,
                activeJobs,
                queueCapacity);
            return new VideoReservationResult(VideoReservationStatus.QueueFull, null);
        }

        var used = await db.VideoQuotaReservations.CountAsync(
            reservation => reservation.UserId == job.OwnerUserId &&
                reservation.QuotaDate == quotaDate &&
                (reservation.Status == "Reserved" || reservation.Status == "Consumed"),
            cancellationToken);
        if (IsQuotaExhausted(used))
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogInformation(
                "Daily video quota exhausted for job {JobId} owned by {UserId}; quota date {QuotaDate}.",
                job.Id,
                job.OwnerUserId,
                quotaDate);
            return new VideoReservationResult(VideoReservationStatus.QuotaExceeded, null);
        }

        db.VideoJobs.Add(job);
        db.VideoQuotaReservations.Add(new VideoQuotaReservation
        {
            UserId = job.OwnerUserId,
            QuotaDate = quotaDate,
            JobId = job.Id,
            Status = "Reserved",
            CreatedAt = now
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Reserved daily video quota for job {JobId} owned by {UserId}.", job.Id, job.OwnerUserId);
        return new VideoReservationResult(VideoReservationStatus.Reserved, job);
    }

    public static async Task ReleaseAsync(ShikaneDbContext db, Guid jobId, CancellationToken cancellationToken)
    {
        var reservation = await db.VideoQuotaReservations.FirstOrDefaultAsync(
            item => item.JobId == jobId && item.Status == "Reserved",
            cancellationToken);
        if (reservation is not null)
            reservation.Status = "Released";
    }

    public static async Task ConsumeAsync(ShikaneDbContext db, Guid jobId, CancellationToken cancellationToken)
    {
        var reservation = await db.VideoQuotaReservations.FirstOrDefaultAsync(
            item => item.JobId == jobId && item.Status == "Reserved",
            cancellationToken);
        if (reservation is not null)
            reservation.Status = "Consumed";
    }

    private async Task AcquireLockAsync(string resource, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @lockResult int; EXEC @lockResult = sys.sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000; IF @lockResult < 0 THROW 51000, 'Could not reserve video queue capacity.', 1;",
            cancellationToken);
    }
}

public enum VideoReservationStatus
{
    Reserved,
    Duplicate,
    QuotaExceeded,
    QueueFull
}

public sealed record VideoReservationResult(VideoReservationStatus Status, VideoJob? Job);
