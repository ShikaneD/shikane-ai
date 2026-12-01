using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShikaneAI.Api.Data;
using ShikaneAI.Api.Domain;

namespace ShikaneAI.Api.Services;

public sealed class VideoGenerationOptions
{
    public string SpaceUrl { get; set; } = "https://openking-wan2-video-generation.hf.space/";
    public string StoragePath { get; set; } = "App_Data/Videos";
}

public sealed class VideoGenerationQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateBounded<Guid>(
        new BoundedChannelOptions(20)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });

    public bool TryEnqueue(Guid id) => _channel.Writer.TryWrite(id);
    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}

public sealed class VideoGenerationWorker(
    VideoGenerationQueue queue,
    IServiceScopeFactory scopeFactory,
    IHttpClientFactory httpClientFactory,
    IOptions<VideoGenerationOptions> options,
    IWebHostEnvironment environment,
    ILogger<VideoGenerationWorker> logger) : BackgroundService
{
    private const long MaxVideoBytes = 250 * 1024 * 1024;
    private static readonly TimeSpan JobTimeout = TimeSpan.FromMinutes(8);
    private readonly string _storagePath = Path.GetFullPath(options.Value.StoragePath, environment.ContentRootPath);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Directory.CreateDirectory(_storagePath);
        await RestoreQueuedJobsAsync(stoppingToken);

        await foreach (var jobId in queue.ReadAllAsync(stoppingToken))
            await ProcessJobAsync(jobId, stoppingToken);
    }

    private async Task RestoreQueuedJobsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ShikaneDbContext>();
        var unfinished = await db.VideoJobs
            .Where(job => job.Status == "Queued" || job.Status == "Processing")
            .ToListAsync(cancellationToken);

        foreach (var job in unfinished)
        {
            var outputPath = Path.Combine(_storagePath, $"{job.Id:N}.mp4");
            if (File.Exists(outputPath))
            {
                job.Status = "Completed";
                job.OutputFileName = Path.GetFileName(outputPath);
                job.InputImageDataUrl = null;
                job.UpdatedAt = DateTime.UtcNow;
                continue;
            }

            job.Status = "Queued";
            job.UpdatedAt = DateTime.UtcNow;
            if (!queue.TryEnqueue(job.Id))
            {
                job.Status = "Failed";
                job.Error = "The saved video queue exceeds its capacity. Delete older pending jobs before retrying.";
                job.InputImageDataUrl = null;
                logger.LogError("Could not restore queued video job {VideoJobId}; the queue is full.", job.Id);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task ProcessJobAsync(Guid jobId, CancellationToken stoppingToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ShikaneDbContext>();
        var job = await db.VideoJobs.FindAsync([jobId], stoppingToken);
        if (job is null || job.Status != "Queued") return;

        job.Status = "Processing";
        job.Error = null;
        job.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(stoppingToken);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(JobTimeout);
        var cancellationToken = timeout.Token;
        var outputPath = Path.Combine(_storagePath, $"{job.Id:N}.mp4");
        var tempPath = Path.Combine(_storagePath, $"{job.Id:N}.tmp");

        try
        {
            var videoUrl = await RequestVideoAsync(job, cancellationToken);
            await DownloadVideoAsync(videoUrl, tempPath, cancellationToken);
            File.Move(tempPath, outputPath, overwrite: true);

            job.OutputFileName = Path.GetFileName(outputPath);
            job.Status = "Completed";
            job.InputImageDataUrl = null;
            job.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            job.Status = "Queued";
            job.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
            if (File.Exists(outputPath)) File.Delete(outputPath);
            job.Status = "Failed";
            job.Error = ex is OperationCanceledException
                ? "Video generation timed out. The public Space may be busy; please try again."
                : LimitError(ex.Message);
            job.InputImageDataUrl = null;
            job.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
            logger.LogError(ex, "Video job {VideoJobId} failed.", jobId);
        }
    }

    private async Task<Uri> RequestVideoAsync(VideoJob job, CancellationToken cancellationToken)
    {
        var spaceUrl = new Uri(options.Value.SpaceUrl, UriKind.Absolute);
        if (spaceUrl.Scheme != Uri.UriSchemeHttps ||
            !spaceUrl.Host.EndsWith(".hf.space", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The configured video provider must be an HTTPS Hugging Face Space.");
        var client = httpClientFactory.CreateClient("HuggingFaceVideo");
        var image = job.InputImageDataUrl is null
            ? null
            : new
            {
                url = job.InputImageDataUrl,
                orig_name = "reference-image",
                mime_type = GetImageMimeType(job.InputImageDataUrl),
                meta = new { _type = "gradio.FileData" }
            };
        var styleDescription = job.Style switch
        {
            "2D" => "2D animation",
            "3D" => "3D animation",
            "Cartoon" => "cartoon animation",
            "Anime" => "anime",
            "Cinematic" => "cinematic animation",
            "Realistic" => "realistic animation",
            _ => throw new InvalidOperationException("The saved video style is unsupported.")
        };
        var stylePrompt = $"{styleDescription}. {job.Prompt}";
        var requestData = new object?[]
        {
            stylePrompt, image, job.Width, job.Height, 25 + 24 * (job.DurationSeconds - 1), 30, 5.0, job.Seed
        };

        using var startResponse = await client.PostAsJsonAsync(
            new Uri(spaceUrl, "gradio_api/call/generate_video"),
            new { data = requestData },
            cancellationToken);
        if (!startResponse.IsSuccessStatusCode)
        {
            var detail = await startResponse.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"The public video Space rejected the request ({(int)startResponse.StatusCode}): {LimitError(detail)}");
        }

        using var startJson = await JsonDocument.ParseAsync(
            await startResponse.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        if (!startJson.RootElement.TryGetProperty("event_id", out var eventIdElement))
            throw new InvalidOperationException("The public video Space returned no queue event ID.");

        var eventId = eventIdElement.GetString();
        if (string.IsNullOrWhiteSpace(eventId))
            throw new InvalidOperationException("The public video Space returned an empty queue event ID.");

        using var eventResponse = await client.GetAsync(
            new Uri(spaceUrl, $"gradio_api/call/generate_video/{Uri.EscapeDataString(eventId)}"),
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (!eventResponse.IsSuccessStatusCode)
            throw new HttpRequestException($"Could not follow the public video Space queue ({(int)eventResponse.StatusCode}).");

        await using var eventStream = await eventResponse.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(eventStream);
        string? eventName = null;
        string? eventData = null;
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (line.StartsWith("event:", StringComparison.Ordinal))
                eventName = line[6..].Trim();
            else if (line.StartsWith("data:", StringComparison.Ordinal))
                eventData = line[5..].Trim();
            else if (line.Length == 0 && eventData is not null)
            {
                if (eventName == "error")
                    throw new InvalidOperationException($"The public video Space failed: {LimitError(eventData)}");
                if (eventName == "complete")
                    return ParseVideoUrl(eventData, spaceUrl);
                eventName = null;
                eventData = null;
            }
        }

        if (eventName == "error" && eventData is not null)
            throw new InvalidOperationException($"The public video Space failed: {LimitError(eventData)}");
        if (eventName == "complete" && eventData is not null)
            return ParseVideoUrl(eventData, spaceUrl);
        throw new InvalidOperationException("The public video Space ended its queue response without a completed video.");
    }

    private async Task DownloadVideoAsync(Uri videoUrl, string destination, CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient("HuggingFaceVideo");
        using var response = await client.GetAsync(videoUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"The video Space could not provide the completed video ({(int)response.StatusCode}).");
        if (response.Content.Headers.ContentLength is > MaxVideoBytes)
            throw new InvalidOperationException("The generated video exceeds the 250 MB storage limit.");

        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var destinationStream = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        var header = new byte[8];
        var headerBytes = 0;
        while (headerBytes < header.Length)
        {
            var read = await source.ReadAsync(header.AsMemory(headerBytes), cancellationToken);
            if (read == 0) break;
            headerBytes += read;
        }
        if (headerBytes < header.Length || !header.AsSpan(4, 4).SequenceEqual("ftyp"u8))
            throw new InvalidOperationException("The public video Space did not return a valid MP4 file.");

        var buffer = new byte[81920];
        long total = headerBytes;
        await destinationStream.WriteAsync(header.AsMemory(0, headerBytes), cancellationToken);
        int bytesRead;
        while ((bytesRead = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            total += bytesRead;
            if (total > MaxVideoBytes)
                throw new InvalidOperationException("The generated video exceeds the 250 MB storage limit.");
            await destinationStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
        }
        if (total == 0)
            throw new InvalidOperationException("The video Space returned an empty video file.");
    }

    private static Uri ParseVideoUrl(string eventData, Uri spaceUrl)
    {
        using var result = JsonDocument.Parse(eventData);
        var outputs = result.RootElement;
        if (outputs.ValueKind == JsonValueKind.Object && outputs.TryGetProperty("data", out var data))
            outputs = data;
        if (outputs.ValueKind != JsonValueKind.Array || outputs.GetArrayLength() == 0)
            throw new InvalidOperationException("The public video Space returned an unexpected result.");

        var output = outputs[0];
        if (!output.TryGetProperty("video", out var video) ||
            video.ValueKind != JsonValueKind.Object ||
            !video.TryGetProperty("url", out var urlElement) ||
            string.IsNullOrWhiteSpace(urlElement.GetString()))
            throw new InvalidOperationException("The public video Space did not provide a downloadable video URL.");

        var url = urlElement.GetString()!;
        var videoUri = Uri.TryCreate(url, UriKind.Absolute, out var absoluteUrl)
            ? absoluteUrl
            : new Uri(spaceUrl, url);
        if (videoUri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(videoUri.Host, spaceUrl.Host, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The public video Space returned a video URL outside its own HTTPS host.");
        return videoUri;
    }

    private static string GetImageMimeType(string dataUrl)
    {
        var comma = dataUrl.IndexOf(',');
        var header = comma > 0 ? dataUrl[..comma] : "";
        return header.Contains("image/webp", StringComparison.OrdinalIgnoreCase) ? "image/webp"
            : header.Contains("image/jpeg", StringComparison.OrdinalIgnoreCase) ? "image/jpeg"
            : "image/png";
    }

    private static string LimitError(string value) =>
        string.IsNullOrWhiteSpace(value) ? "The video provider returned an unspecified error." :
        value.Length <= 2000 ? value : value[..2000];
}
