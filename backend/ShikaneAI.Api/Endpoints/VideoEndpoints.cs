using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using ShikaneAI.Api.Services;

namespace ShikaneAI.Api.Endpoints;

public static class VideoEndpoints
{
    public static WebApplication MapVideoEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/video")
            .WithTags("Video generation")
            .RequireAuthorization();

        group.MapGet("/capabilities", (VideoGenerationProviderCatalog providers) =>
        {
            var provider = providers.AvailableProvider;
            return Results.Ok(new VideoGenerationCapabilities(
                ProgrammaticAnimationAvailable: true,
                GenuineAiVideoAvailable: false,
                ProviderName: provider?.Name,
                Model: provider?.Model,
                GenuineAiVideoUnavailableReason: provider is null
                    ? "No genuine video-generation provider is configured. The available FFmpeg renderer creates procedural animation, not AI-generated footage."
                    : "A provider is registered, but persistent job orchestration is not enabled."));
        })
        .WithName("GetVideoGenerationCapabilities")
        .WithSummary("Report available video-generation modes")
        .Produces<VideoGenerationCapabilities>();

        group.MapPost("/generate", async (
            GenerateVideoRequest request,
            ClaimsPrincipal principal,
            IVideoGenerationService videos,
            CancellationToken cancellationToken) =>
        {
            var userId = UserId(principal);
            if (userId is null) return Results.Unauthorized();
            try
            {
                var result = await videos.CreateAsync(userId, request, cancellationToken);
                if (result.QuotaExhausted)
                    return Results.Json(new { error = result.Error, quota = result.Quota }, statusCode: StatusCodes.Status429TooManyRequests);
                if (result.QueueFull)
                    return Results.Json(new { error = result.Error, quota = result.Quota }, statusCode: StatusCodes.Status503ServiceUnavailable);
                var job = result.Job ?? throw new InvalidOperationException("The generation service returned no job.");
                return Results.Accepted($"/api/video/jobs/{job.JobId}", job);
            }
            catch (VideoRequestException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (VideoProviderUnavailableException ex)
            {
                return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        })
        .WithName("GenerateVideo")
        .WithSummary("Queue a prompt-based animated video")
        .WithDescription("Creates a persistent background job for a locally rendered MP4, up to 290 seconds.")
        .Produces<VideoJobResponse>(StatusCodes.Status202Accepted)
        .Produces(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status429TooManyRequests)
        .Produces(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/jobs/{jobId:guid}", async (
            Guid jobId,
            ClaimsPrincipal principal,
            IVideoGenerationService videos,
            CancellationToken cancellationToken) =>
        {
            var userId = UserId(principal);
            if (userId is null) return Results.Unauthorized();
            var job = await videos.GetJobAsync(userId, jobId, cancellationToken);
            return job is null ? Results.NotFound() : Results.Ok(job);
        })
        .WithName("GetVideoGenerationJob")
        .WithSummary("Get generation progress")
        .Produces<VideoJobResponse>()
        .Produces(StatusCodes.Status404NotFound);

        group.MapGet("/history", async (
            ClaimsPrincipal principal,
            IVideoGenerationService videos,
            CancellationToken cancellationToken) =>
        {
            var userId = UserId(principal);
            if (userId is null) return Results.Unauthorized();
            return Results.Ok(await videos.GetHistoryAsync(userId, cancellationToken));
        })
        .WithName("GetVideoHistory")
        .WithSummary("List the signed-in user's video jobs")
        .Produces<VideoHistoryResponse>();

        group.MapGet("/quota", async (
            ClaimsPrincipal principal,
            IVideoGenerationService videos,
            CancellationToken cancellationToken) =>
        {
            var userId = UserId(principal);
            if (userId is null) return Results.Unauthorized();
            return Results.Ok(await videos.GetQuotaAsync(userId, cancellationToken));
        })
        .WithName("GetVideoQuota")
        .WithSummary("Get the current UTC-day generation allowance")
        .Produces<VideoQuotaResponse>();

        group.MapGet("/{videoId:guid}", async (
            Guid videoId,
            ClaimsPrincipal principal,
            IVideoGenerationService videos,
            CancellationToken cancellationToken) =>
        {
            var userId = UserId(principal);
            if (userId is null) return Results.Unauthorized();
            var video = await videos.GetVideoAsync(userId, videoId, cancellationToken);
            return video is null ? Results.NotFound() : Results.Ok(video);
        })
        .WithName("GetGeneratedVideo")
        .WithSummary("Get owned video metadata and playback links")
        .Produces<VideoMetadataResponse>()
        .Produces(StatusCodes.Status404NotFound);

        group.MapGet("/{videoId:guid}/file", async (
            Guid videoId,
            ClaimsPrincipal principal,
            IVideoGenerationService videos,
            CancellationToken cancellationToken) =>
        {
            var userId = UserId(principal);
            if (userId is null) return Results.Unauthorized();
            var path = await videos.GetDownloadPathAsync(userId, videoId, cancellationToken);
            return path is null
                ? Results.NotFound()
                : Results.File(path, "video/mp4", enableRangeProcessing: true);
        })
        .WithName("PlayGeneratedVideo")
        .WithSummary("Stream an owned MP4 for playback")
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status404NotFound);

        group.MapGet("/{videoId:guid}/download", async (
            Guid videoId,
            ClaimsPrincipal principal,
            IVideoGenerationService videos,
            CancellationToken cancellationToken) =>
        {
            var userId = UserId(principal);
            if (userId is null) return Results.Unauthorized();
            var path = await videos.GetDownloadPathAsync(userId, videoId, cancellationToken);
            return path is null
                ? Results.NotFound()
                : Results.File(path, "video/mp4", $"shikane-video-{videoId:N}.mp4", enableRangeProcessing: true);
        })
        .WithName("DownloadGeneratedVideo")
        .WithSummary("Download an owned generated MP4")
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status404NotFound);

        group.MapDelete("/{videoId:guid}", async (
            Guid videoId,
            ClaimsPrincipal principal,
            IVideoGenerationService videos,
            CancellationToken cancellationToken) =>
        {
            var userId = UserId(principal);
            if (userId is null) return Results.Unauthorized();
            return await videos.DeleteVideoAsync(userId, videoId, cancellationToken)
                ? Results.NoContent()
                : Results.NotFound();
        })
        .WithName("DeleteGeneratedVideo")
        .WithSummary("Delete an owned generated video")
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status404NotFound);

        group.MapDelete("/jobs/{jobId:guid}", async (
            Guid jobId,
            ClaimsPrincipal principal,
            IVideoGenerationService videos,
            CancellationToken cancellationToken) =>
        {
            var userId = UserId(principal);
            if (userId is null) return Results.Unauthorized();
            var result = await videos.CancelOrRemoveJobAsync(userId, jobId, cancellationToken);
            return result switch
            {
                CancelVideoJobOutcome.NotFound => Results.NotFound(),
                CancelVideoJobOutcome.AlreadyCompleted => Results.Conflict(new { error = "Delete a completed video using its video ID." }),
                CancelVideoJobOutcome.CancellationRequested => Results.Accepted($"/api/video/jobs/{jobId}", new { jobId, status = "Cancelling" }),
                _ => Results.NoContent()
            };
        })
        .WithName("CancelOrDeleteVideoJob")
        .WithSummary("Cancel a queued or running job, or remove a failed job")
        .Produces(StatusCodes.Status202Accepted)
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status409Conflict);

        return app;
    }

    private static string? UserId(ClaimsPrincipal principal) =>
        principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
}
