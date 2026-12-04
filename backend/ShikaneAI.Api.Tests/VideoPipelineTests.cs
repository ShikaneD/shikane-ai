using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ShikaneAI.Api.Data;
using ShikaneAI.Api.Domain;
using ShikaneAI.Api.Endpoints;
using ShikaneAI.Api.Services;
using Xunit;

namespace ShikaneAI.Api.Tests;

public sealed class VideoPipelineTests : IAsyncLifetime
{
    private static readonly Guid JobId = Guid.Parse("7d02b43a-a807-4600-8312-12c620e2d7a1");
    private static readonly Guid VideoId = Guid.Parse("9348c4eb-537d-4c79-8113-39c0b9a741fd");
    private readonly string _databaseName = $"video-tests-{Guid.NewGuid():N}";
    private readonly string _storageRoot = Path.Combine(Path.GetTempPath(), $"shikane-video-tests-{Guid.NewGuid():N}");
    private WebApplication _app = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Services.AddDbContext<ShikaneDbContext>(options =>
            options.UseInMemoryDatabase(_databaseName));
        builder.Services.Configure<VideoGenerationOptions>(options => options.StoragePath = _storageRoot);
        builder.Services.AddSingleton<VideoGenerationQueue>();
        builder.Services.AddSingleton<VideoCancellationRegistry>();
        builder.Services.AddSingleton<VideoGenerationProviderCatalog>();
        builder.Services.AddSingleton<VideoStorageService>();
        builder.Services.AddScoped<VideoQuotaService>();
        builder.Services.AddScoped<IVideoGenerationService, VideoGenerationService>();
        builder.Services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = "Test";
                options.DefaultChallengeScheme = "Test";
            })
            .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>("Test", _ => { });
        builder.Services.AddAuthorization();

        _app = builder.Build();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.MapVideoEndpoints();
        await _app.StartAsync();

        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ShikaneDbContext>();
        var job = new VideoJob
        {
            Id = JobId,
            OwnerUserId = "owner-a",
            Prompt = "A quiet moonlit canal",
            Status = "Completed",
            Progress = 100,
            CurrentStage = "Completed",
            DurationSeconds = 12,
            Width = 854,
            Height = 480,
            Seed = 17
        };
        db.VideoJobs.Add(job);
        db.GeneratedVideos.Add(new GeneratedVideo
        {
            Id = VideoId,
            JobId = JobId,
            Job = job,
            OwnerUserId = "owner-a",
            OutputFileName = $"{VideoId:N}.mp4",
            DurationSeconds = 12
        });

        var quotaDate = DateOnly.FromDateTime(DateTime.UtcNow);
        for (var index = 0; index < VideoQuotaService.DailyLimit; index++)
        {
            db.VideoQuotaReservations.Add(new VideoQuotaReservation
            {
                UserId = "owner-a",
                QuotaDate = quotaDate,
                JobId = Guid.NewGuid(),
                Status = index == 0 ? "Reserved" : "Consumed"
            });
        }
        db.VideoQuotaReservations.Add(new VideoQuotaReservation
        {
            UserId = "owner-a",
            QuotaDate = quotaDate,
            JobId = Guid.NewGuid(),
            Status = "Released"
        });
        db.VideoQuotaReservations.Add(new VideoQuotaReservation
        {
            UserId = "owner-a",
            QuotaDate = quotaDate.AddDays(-1),
            JobId = Guid.NewGuid(),
            Status = "Consumed"
        });
        await db.SaveChangesAsync();

        var storage = scope.ServiceProvider.GetRequiredService<VideoStorageService>();
        await File.WriteAllBytesAsync(storage.GetVideoPath(VideoId), [0, 1, 2]);
    }

    [Fact]
    public async Task ForeignUserGetsNotFoundForJobsVideosAndDownloads()
    {
        using var client = ClientFor("owner-b");

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/video/jobs/{JobId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/video/{VideoId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/video/{VideoId}/file")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/video/{VideoId}/download")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/video/{VideoId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/video/jobs/{JobId}")).StatusCode);
    }

    [Fact]
    public async Task QuotaCountsOnlyCurrentUtcDayReservationsAndConsumedJobs()
    {
        using var owner = ClientFor("owner-a");
        using var other = ClientFor("owner-b");

        var ownerQuota = await owner.GetFromJsonAsync<VideoQuotaResponse>("/api/video/quota");
        var otherQuota = await other.GetFromJsonAsync<VideoQuotaResponse>("/api/video/quota");

        Assert.NotNull(ownerQuota);
        Assert.Equal(VideoQuotaService.DailyLimit, ownerQuota.VideosGenerated);
        Assert.Equal(0, ownerQuota.RemainingVideos);
        Assert.Equal(TimeSpan.Zero, ownerQuota.ResetAt.Offset);
        Assert.Equal(TimeOnly.MinValue, TimeOnly.FromDateTime(ownerQuota.ResetAt.UtcDateTime));
        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1), DateOnly.FromDateTime(ownerQuota.ResetAt.UtcDateTime));
        Assert.NotNull(otherQuota);
        Assert.Equal(0, otherQuota.VideosGenerated);
        Assert.Equal(VideoQuotaService.DailyLimit, otherQuota.RemainingVideos);
    }

    [Theory]
    [InlineData(291, "480p")]
    [InlineData(30, "1080p")]
    public async Task InvalidGenerationRequestDoesNotReserveQuota(int durationSeconds, string resolution)
    {
        using var owner = ClientFor("owner-a");
        var response = await owner.PostAsJsonAsync("/api/video/generate", new
        {
            prompt = "A prompt that should fail validation before quota reservation.",
            durationSeconds,
            style = "Cinematic",
            resolution,
            aspectRatio = "16:9"
        });
        var quota = await owner.GetFromJsonAsync<VideoQuotaResponse>("/api/video/quota");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull(quota);
        Assert.Equal(VideoQuotaService.DailyLimit, quota.VideosGenerated);
        Assert.Equal(0, quota.RemainingVideos);
    }

    [Fact]
    public async Task GenuineAiVideoRequestIsRejectedWithoutAProviderAndDoesNotCreateAJob()
    {
        using var owner = ClientFor("owner-a");
        var response = await owner.PostAsJsonAsync("/api/video/generate", new
        {
            prompt = "A person walking through a city",
            generationMode = "ai-video",
            durationSeconds = 30,
            style = "Realistic",
            resolution = "480p",
            aspectRatio = "16:9"
        });
        var error = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("no local or hosted video-generation provider is configured", error);
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ShikaneDbContext>();
        Assert.False(await db.VideoJobs.AnyAsync(job => job.OwnerUserId == "owner-a" && job.Prompt == "A person walking through a city"));
    }

    [Fact]
    public async Task VideoCapabilitiesDoNotClaimGenuineAiFootageWithoutAProvider()
    {
        using var owner = ClientFor("owner-a");

        var capabilities = await owner.GetFromJsonAsync<VideoGenerationCapabilities>("/api/video/capabilities");

        Assert.NotNull(capabilities);
        Assert.True(capabilities.ProgrammaticAnimationAvailable);
        Assert.False(capabilities.GenuineAiVideoAvailable);
        Assert.Contains("not AI-generated footage", capabilities.GenuineAiVideoUnavailableReason);
    }

    [Fact]
    public async Task ReleasingReservationRestoresOneDailyGeneration()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ShikaneDbContext>();
        var reservation = await db.VideoQuotaReservations.FirstAsync(item =>
            item.UserId == "owner-a" && item.Status == "Reserved");

        await VideoQuotaService.ReleaseAsync(db, reservation.JobId, CancellationToken.None);
        await db.SaveChangesAsync();

        using var owner = ClientFor("owner-a");
        var quota = await owner.GetFromJsonAsync<VideoQuotaResponse>("/api/video/quota");
        Assert.NotNull(quota);
        Assert.Equal(VideoQuotaService.DailyLimit - 1, quota.VideosGenerated);
        Assert.Equal(1, quota.RemainingVideos);
    }

    [Fact]
    public void QuotaLimitBoundaryIsInclusive()
    {
        Assert.False(VideoQuotaService.IsQuotaExhausted(VideoQuotaService.DailyLimit - 1));
        Assert.True(VideoQuotaService.IsQuotaExhausted(VideoQuotaService.DailyLimit));
        Assert.True(VideoQuotaService.IsQuotaExhausted(VideoQuotaService.DailyLimit + 1));
    }

    [Fact]
    public void ScenePlanIsPacedAndDeterministicForTheSameSeed()
    {
        var generator = new VideoScriptGenerator();
        const string prompt = "A paper boat leaves the harbor. Lanterns appear along the canal. The city lights shimmer.";

        var first = generator.Generate(prompt, 45, 37);
        var repeated = generator.Generate(prompt, 45, 37);
        var differentSeed = generator.Generate(prompt, 45, 38);

        Assert.Equal(3, first.Count);
        Assert.Equal(45, first.Sum(scene => scene.DurationSeconds));
        Assert.Equal(first, repeated);
        Assert.NotEqual(first[0].Seed, differentSeed[0].Seed);
        Assert.NotEqual(VideoRenderText.CameraMotionFilter(854, 480, 37), VideoRenderText.CameraMotionFilter(854, 480, 38));
    }

    [Fact]
    public void RendererOptionsRejectUnsafeQueueAndConcurrencyBounds()
    {
        var options = new VideoGenerationOptions { QueueCapacity = 1001, MaxConcurrentJobs = 9 };

        var validation = new VideoGenerationOptionsValidator().Validate(null, options);

        Assert.True(validation.Failed);
        Assert.Contains("QueueCapacity", string.Join(" ", validation.Failures));
        Assert.Contains("MaxConcurrentJobs", string.Join(" ", validation.Failures));
    }

    [Fact]
    public void SubtitleSegmentsAreTimedAndEscapeAssOverrides()
    {
        var scenes = new[]
        {
            new VideoScene(
                "A title",
                "{\\b1}One two three four five six seven eight nine ten.",
                "A narration line.",
                8,
                4)
        };

        var subtitles = VideoRenderText.BuildSubtitles(scenes);

        Assert.Contains("\\{\\b1\\}", subtitles);
        Assert.Contains("00:00:00,000 --> 00:00:06,400", subtitles);
        var cues = subtitles.Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, cues.Length);
        Assert.Contains("00:00:08,000", cues[1]);
        Assert.Contains("nine ten.", cues[1]);

        var speechAligned = VideoRenderText.BuildSubtitles(scenes, [3.2]);
        Assert.Contains("00:00:00,000 --> 00:00:02,560", speechAligned);
        Assert.Contains("00:00:02,560 --> 00:00:03,200", speechAligned);
    }

    [Fact]
    public void NarrationTextKeepsQuotesAndNormalizesPausesWithoutFilterInterpolation()
    {
        var text = VideoRenderText.NormalizeNarration("  Say \"hello\"... then wait — and continue.  ");
        var overlay = VideoRenderText.NormalizeOverlayText("50%: it's \"fine\";\0next");

        Assert.Equal("Say \"hello\". then wait; and continue.", text);
        Assert.Equal("50%: it's \"fine\"; next", overlay);
    }

    [Theory]
    [InlineData("\"duration\":\"12.000000\",\"size\":\"2048\"")]
    [InlineData("\"duration\":12,\"size\":2048")]
    public void ProbeParserAcceptsFfprobeStringAndNumberValues(string scalarProperties)
    {
        var result = VideoRenderProbe.Parse(
            $$"""{"format":{ {{scalarProperties}} ,"format_name":"mov,mp4,m4a"},"streams":[{"codec_type":"video","codec_name":"h264","duration":"12.000000"},{"codec_type":"audio","codec_name":"aac","duration":12}]}""");

        Assert.Equal(12, result.DurationSeconds);
        Assert.Equal(2048, result.SizeBytes);
        Assert.Contains(result.Streams, stream => stream.CodecType == "video" && stream.CodecName == "h264");
        Assert.Contains(result.Streams, stream => stream.CodecType == "audio" && stream.CodecName == "aac");
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        if (Directory.Exists(_storageRoot))
            Directory.Delete(_storageRoot, recursive: true);
    }

    private HttpClient ClientFor(string userId)
    {
        var client = _app.GetTestClient();
        client.DefaultRequestHeaders.Add("X-Test-User", userId);
        return client;
    }
}

internal sealed class TestAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var userId = Request.Headers["X-Test-User"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(userId))
            return Task.FromResult(AuthenticateResult.NoResult());

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId)],
            Scheme.Name);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
