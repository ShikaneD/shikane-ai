using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using ShikaneAI.Api.Domain;

namespace ShikaneAI.Api.Services;

public interface IVideoRenderService
{
    Task<VideoRenderResult> RenderAsync(
        VideoJob job,
        Guid videoId,
        IReadOnlyList<VideoScene> scenes,
        Func<int, string, CancellationToken, Task> reportProgress,
        CancellationToken cancellationToken);
}

public sealed class VideoRenderService(
    VideoStorageService storage,
    IOptions<VideoGenerationOptions> options,
    ILogger<VideoRenderService> logger) : IVideoRenderService
{
    private static readonly (string Background, string Primary, string Secondary)[] Palettes =
    [
        ("122A36", "39B7A1", "E6AD60"),
        ("25233B", "A48CE0", "F0A77A"),
        ("17342F", "7CCB88", "F0D36D"),
        ("34272C", "F28F72", "75C3D0"),
        ("202D43", "7AA8F5", "DF91C7"),
        ("34311F", "E2C55A", "79B6A1")
    ];

    private readonly VideoGenerationOptions _options = options.Value;

    public async Task<VideoRenderResult> RenderAsync(
        VideoJob job,
        Guid videoId,
        IReadOnlyList<VideoScene> scenes,
        Func<int, string, CancellationToken, Task> reportProgress,
        CancellationToken cancellationToken)
    {
        var workPath = storage.CreateWorkingDirectory(job.Id);
        try
        {
            var referencePath = await SaveReferenceImageAsync(job.InputImageDataUrl, workPath, cancellationToken);
            var clips = new List<string>(scenes.Count);
            var subtitlesPath = Path.Combine(workPath, "captions.srt");

            var completedSeconds = 0;
            for (var index = 0; index < scenes.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var scene = scenes[index];
                var palette = Palettes[PaletteIndex(job.Style, scene.Seed)];
                var titlePath = Path.Combine(workPath, $"title-{index:D2}.txt");
                var captionPath = Path.Combine(workPath, $"caption-{index:D2}.txt");
                var clipPath = Path.Combine(workPath, $"scene-{index:D2}.mp4");
                await File.WriteAllTextAsync(titlePath, VideoRenderText.NormalizeOverlayText(scene.Title), new UTF8Encoding(false), cancellationToken);
                await File.WriteAllTextAsync(captionPath, VideoRenderText.NormalizeOverlayText(Wrap(scene.Caption, job.Width)), new UTF8Encoding(false), cancellationToken);
                await RenderSceneAsync(job, scene, palette, titlePath, captionPath, referencePath, clipPath, cancellationToken);
                clips.Add(clipPath);
                completedSeconds += scene.DurationSeconds;
                var percent = 15 + (int)(completedSeconds / (double)job.DurationSeconds * 58);
                await reportProgress(Math.Min(percent, 73), $"Rendering scene {index + 1} of {scenes.Count}", cancellationToken);
            }

            string? narrationPath = null;
            IReadOnlyList<double>? speechDurations = null;
            if (job.NarrationEnabled)
            {
                await reportProgress(75, "Synthesizing local narration", cancellationToken);
                var narration = await CreateNarrationAsync(scenes, workPath, cancellationToken);
                narrationPath = narration.Path;
                speechDurations = narration.SceneSpeechDurations;
                await reportProgress(80, "Narration synchronized", cancellationToken);
            }

            await File.WriteAllTextAsync(
                subtitlesPath,
                VideoRenderText.BuildSubtitles(scenes, speechDurations),
                new UTF8Encoding(false),
                cancellationToken);
            var concatListPath = Path.Combine(workPath, "scenes.txt");
            await File.WriteAllLinesAsync(
                concatListPath,
                clips.Select(path => $"file '{EscapeConcatPath(path)}'"),
                new UTF8Encoding(false),
                cancellationToken);
            var finalPath = Path.Combine(workPath, $"{videoId:N}.mp4");
            await reportProgress(84, "Assembling scenes into a continuous MP4", cancellationToken);
            await AssembleAsync(job, concatListPath, subtitlesPath, narrationPath, finalPath, cancellationToken);
            await reportProgress(94, "Validating MP4 duration and integrity", cancellationToken);
            var metadata = await ValidateAsync(finalPath, job.DurationSeconds, job.NarrationEnabled, cancellationToken);
            if (metadata.SizeBytes > _options.MaxVideoBytes)
                throw new InvalidOperationException($"Rendered MP4 exceeds the configured {_options.MaxVideoBytes / (1024 * 1024)} MB size limit.");

            var destinationPath = storage.GetVideoPath(videoId);
            File.Move(finalPath, destinationPath, overwrite: true);
            await reportProgress(97, "MP4 validated and stored", cancellationToken);
            return new VideoRenderResult(destinationPath, metadata.DurationSeconds, metadata.SizeBytes);
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation(
                "Rendering cancelled for video job {JobId} owned by {UserId}.",
                job.Id,
                job.OwnerUserId);
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Rendering failed for video job {JobId} owned by {UserId}.", job.Id, job.OwnerUserId);
            throw;
        }
        finally
        {
            storage.DeleteWorkingDirectory(job.Id);
        }
    }

    private async Task RenderSceneAsync(
        VideoJob job,
        VideoScene scene,
        (string Background, string Primary, string Secondary) palette,
        string titlePath,
        string captionPath,
        string? referencePath,
        string outputPath,
        CancellationToken cancellationToken)
    {
        var fps = Math.Clamp(_options.FramesPerSecond, 12, 30);
        var titleSize = Math.Clamp(job.Height / 17, 26, 64);
        var captionSize = Math.Clamp(job.Height / 32, 18, 38);
        var cameraMotion = VideoRenderText.CameraMotionFilter(job.Width, job.Height, scene.Seed);
        var shapeFilters =
            $"drawbox=x='(w-260)*0.45+sin(t*0.7)*120':y='h*0.22+cos(t*0.4)*24':w=260:h=150:color=0x{palette.Primary}@0.38:t=fill," +
            $"drawbox=x='w*0.68-sin(t*0.5)*90':y='h*0.55+cos(t*0.8)*24':w=170:h=170:color=0x{palette.Secondary}@0.34:t=fill," +
            $"drawbox=x='w*0.12+t*28':y='h*0.38':w=90:h=90:color=white@0.16:t=fill," +
            $"drawtext=fontfile='{EscapeFilterPath(_options.FontPath)}':textfile='{EscapeFilterPath(titlePath)}':expansion=none:fontcolor=white:fontsize={titleSize}:x=(w-text_w)/2:y=h*0.16:shadowcolor=black@0.8:shadowx=2:shadowy=2," +
            $"drawtext=fontfile='{EscapeFilterPath(_options.FontPath)}':textfile='{EscapeFilterPath(captionPath)}':expansion=none:fontcolor=white:fontsize={captionSize}:x=(w-text_w)/2:y=h*0.72:box=1:boxcolor=0x{palette.Background}@0.72:boxborderw=18:shadowcolor=black@0.7:shadowx=1:shadowy=1," +
            $"fade=t=in:st=0:d=0.35,fade=t=out:st={Math.Max(scene.DurationSeconds - 0.35, 0.1).ToString(CultureInfo.InvariantCulture)}:d=0.35";

        var start = CreateProcess(_options.FfmpegPath);
        AddCommonFfmpegArgs(start);
        if (referencePath is null)
        {
            start.ArgumentList.Add("-f");
            start.ArgumentList.Add("lavfi");
            start.ArgumentList.Add("-i");
            start.ArgumentList.Add($"color=c=0x{palette.Background}:s={job.Width}x{job.Height}:r={fps}:d={scene.DurationSeconds}");
            start.ArgumentList.Add("-vf");
            start.ArgumentList.Add($"{shapeFilters},{cameraMotion}");
        }
        else
        {
            start.ArgumentList.Add("-loop");
            start.ArgumentList.Add("1");
            start.ArgumentList.Add("-framerate");
            start.ArgumentList.Add(fps.ToString(CultureInfo.InvariantCulture));
            start.ArgumentList.Add("-i");
            start.ArgumentList.Add(referencePath);
            start.ArgumentList.Add("-f");
            start.ArgumentList.Add("lavfi");
            start.ArgumentList.Add("-i");
            start.ArgumentList.Add($"color=c=0x{palette.Background}:s={job.Width}x{job.Height}:r={fps}:d={scene.DurationSeconds}");
            start.ArgumentList.Add("-filter_complex");
            start.ArgumentList.Add(
                $"[0:v]scale={job.Width}:{job.Height}:force_original_aspect_ratio=increase,crop={job.Width}:{job.Height},format=rgba,colorchannelmixer=aa=0.28[reference];" +
                $"[1:v][reference]overlay=0:0,{shapeFilters},{cameraMotion}[out]");
            start.ArgumentList.Add("-map");
            start.ArgumentList.Add("[out]");
        }

        start.ArgumentList.Add("-an");
        start.ArgumentList.Add("-t");
        start.ArgumentList.Add(scene.DurationSeconds.ToString(CultureInfo.InvariantCulture));
        start.ArgumentList.Add("-r");
        start.ArgumentList.Add(fps.ToString(CultureInfo.InvariantCulture));
        start.ArgumentList.Add("-c:v");
        start.ArgumentList.Add("libx264");
        start.ArgumentList.Add("-preset");
        start.ArgumentList.Add("ultrafast");
        start.ArgumentList.Add("-crf");
        start.ArgumentList.Add("27");
        start.ArgumentList.Add("-pix_fmt");
        start.ArgumentList.Add("yuv420p");
        start.ArgumentList.Add("-movflags");
        start.ArgumentList.Add("+faststart");
        start.ArgumentList.Add(outputPath);
        await RunProcessAsync(start, "FFmpeg scene rendering", cancellationToken);
    }

    private async Task<NarrationRenderResult> CreateNarrationAsync(
        IReadOnlyList<VideoScene> scenes,
        string workPath,
        CancellationToken cancellationToken)
    {
        var paddedClips = new List<string>(scenes.Count);
        var speechDurations = new List<double>(scenes.Count);
        for (var index = 0; index < scenes.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var textPath = Path.Combine(workPath, $"narration-{index:D2}.txt");
            var rawPath = Path.Combine(workPath, $"voice-{index:D2}.wav");
            var paddedPath = Path.Combine(workPath, $"voice-padded-{index:D2}.wav");
            await File.WriteAllTextAsync(
                textPath,
                VideoRenderText.NormalizeNarration(scenes[index].Narration),
                new UTF8Encoding(false),
                cancellationToken);
            var speech = CreateProcess(_options.EspeakPath);
            speech.ArgumentList.Add("-s");
            speech.ArgumentList.Add("155");
            speech.ArgumentList.Add("-g");
            speech.ArgumentList.Add("4");
            speech.ArgumentList.Add("-w");
            speech.ArgumentList.Add(rawPath);
            speech.ArgumentList.Add("-f");
            speech.ArgumentList.Add(textPath);
            await RunProcessAsync(speech, "Local narration synthesis (espeak-ng)", cancellationToken);
            var speechDuration = await GetAudioDurationAsync(rawPath, cancellationToken);
            speechDurations.Add(Math.Min(speechDuration, scenes[index].DurationSeconds));

            var pad = CreateProcess(_options.FfmpegPath);
            AddCommonFfmpegArgs(pad);
            pad.ArgumentList.Add("-i");
            pad.ArgumentList.Add(rawPath);
            pad.ArgumentList.Add("-af");
            pad.ArgumentList.Add("apad");
            pad.ArgumentList.Add("-t");
            pad.ArgumentList.Add(scenes[index].DurationSeconds.ToString(CultureInfo.InvariantCulture));
            pad.ArgumentList.Add("-ar");
            pad.ArgumentList.Add("48000");
            pad.ArgumentList.Add("-ac");
            pad.ArgumentList.Add("2");
            pad.ArgumentList.Add("-c:a");
            pad.ArgumentList.Add("pcm_s16le");
            pad.ArgumentList.Add(paddedPath);
            await RunProcessAsync(pad, "Narration synchronization", cancellationToken);
            paddedClips.Add(paddedPath);
        }

        var audioListPath = Path.Combine(workPath, "narration.txt");
        await File.WriteAllLinesAsync(
            audioListPath,
            paddedClips.Select(path => $"file '{EscapeConcatPath(path)}'"),
            new UTF8Encoding(false),
            cancellationToken);
        var outputPath = Path.Combine(workPath, "narration.wav");
        var concat = CreateProcess(_options.FfmpegPath);
        AddCommonFfmpegArgs(concat);
        concat.ArgumentList.Add("-f");
        concat.ArgumentList.Add("concat");
        concat.ArgumentList.Add("-safe");
        concat.ArgumentList.Add("0");
        concat.ArgumentList.Add("-i");
        concat.ArgumentList.Add(audioListPath);
        concat.ArgumentList.Add("-c:a");
        concat.ArgumentList.Add("pcm_s16le");
        concat.ArgumentList.Add(outputPath);
        await RunProcessAsync(concat, "Narration assembly", cancellationToken);
        return new NarrationRenderResult(outputPath, speechDurations);
    }

    private async Task<double> GetAudioDurationAsync(string path, CancellationToken cancellationToken)
    {
        var process = CreateProcess(_options.FfprobePath);
        process.RedirectStandardOutput = true;
        process.ArgumentList.Add("-v");
        process.ArgumentList.Add("error");
        process.ArgumentList.Add("-show_entries");
        process.ArgumentList.Add("format=duration,size,format_name:stream=codec_type,codec_name,duration");
        process.ArgumentList.Add("-of");
        process.ArgumentList.Add("json");
        process.ArgumentList.Add(path);
        var output = await RunProcessAsync(process, "Narration timing probe", cancellationToken, readOutput: true);
        var probe = VideoRenderProbe.Parse(output);
        if (probe.DurationSeconds <= 0 ||
            !probe.Streams.Any(stream => stream.CodecType == "audio" && stream.CodecName == "pcm_s16le"))
            throw new InvalidOperationException("The generated narration audio could not be validated.");
        return probe.DurationSeconds;
    }

    private async Task AssembleAsync(
        VideoJob job,
        string concatListPath,
        string subtitlesPath,
        string? narrationPath,
        string outputPath,
        CancellationToken cancellationToken)
    {
        var process = CreateProcess(_options.FfmpegPath);
        AddCommonFfmpegArgs(process);
        process.ArgumentList.Add("-f");
        process.ArgumentList.Add("concat");
        process.ArgumentList.Add("-safe");
        process.ArgumentList.Add("0");
        process.ArgumentList.Add("-i");
        process.ArgumentList.Add(concatListPath);
        if (narrationPath is not null)
        {
            process.ArgumentList.Add("-i");
            process.ArgumentList.Add(narrationPath);
        }

        if (job.SubtitlesEnabled)
        {
            process.ArgumentList.Add("-vf");
            process.ArgumentList.Add(
                $"subtitles=filename='{EscapeFilterPath(subtitlesPath)}':force_style='FontName=DejaVu Sans,FontSize={Math.Clamp(job.Height / 32, 18, 38)},Outline=2,Shadow=1,Alignment=2,MarginV=36'");
        }
        process.ArgumentList.Add("-map");
        process.ArgumentList.Add("0:v:0");
        if (narrationPath is not null)
        {
            process.ArgumentList.Add("-map");
            process.ArgumentList.Add("1:a:0");
        }
        process.ArgumentList.Add("-t");
        process.ArgumentList.Add(job.DurationSeconds.ToString(CultureInfo.InvariantCulture));
        process.ArgumentList.Add("-c:v");
        process.ArgumentList.Add("libx264");
        process.ArgumentList.Add("-preset");
        process.ArgumentList.Add("veryfast");
        process.ArgumentList.Add("-crf");
        process.ArgumentList.Add("25");
        process.ArgumentList.Add("-pix_fmt");
        process.ArgumentList.Add("yuv420p");
        if (narrationPath is not null)
        {
            process.ArgumentList.Add("-c:a");
            process.ArgumentList.Add("aac");
            process.ArgumentList.Add("-b:a");
            process.ArgumentList.Add("128k");
        }
        process.ArgumentList.Add("-movflags");
        process.ArgumentList.Add("+faststart");
        process.ArgumentList.Add(outputPath);
        await RunProcessAsync(process, "Final MP4 assembly", cancellationToken);
    }

    private async Task<VideoRenderResult> ValidateAsync(
        string path,
        int expectedDurationSeconds,
        bool narrationEnabled,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(path) || new FileInfo(path).Length < 1024)
            throw new InvalidOperationException("FFmpeg did not produce a non-empty MP4 file.");

        var process = CreateProcess(_options.FfprobePath);
        process.RedirectStandardOutput = true;
        process.ArgumentList.Add("-v");
        process.ArgumentList.Add("error");
        process.ArgumentList.Add("-show_entries");
        process.ArgumentList.Add("format=duration,size,format_name:stream=codec_type,codec_name,duration");
        process.ArgumentList.Add("-of");
        process.ArgumentList.Add("json");
        process.ArgumentList.Add(path);
        var output = await RunProcessAsync(process, "MP4 validation", cancellationToken, readOutput: true);
        var probe = VideoRenderProbe.Parse(output);
        var video = probe.Streams.FirstOrDefault(stream => stream.CodecType == "video");
        var audio = probe.Streams.FirstOrDefault(stream => stream.CodecType == "audio");
        if (!probe.FormatName.Split(',').Contains("mp4", StringComparer.OrdinalIgnoreCase) ||
            probe.DurationSeconds < expectedDurationSeconds - 0.15 ||
            probe.DurationSeconds > expectedDurationSeconds + 1.0 ||
            probe.SizeBytes < 1024 ||
            video is null ||
            video.CodecName != "h264" ||
            !HasExpectedDuration(video.DurationSeconds, expectedDurationSeconds) ||
            (narrationEnabled &&
                (audio is null || audio.CodecName != "aac" || !HasExpectedDuration(audio.DurationSeconds, expectedDurationSeconds))))
            throw new InvalidOperationException("The rendered file failed MP4 format, duration, or integrity validation.");
        return new VideoRenderResult(path, probe.DurationSeconds, probe.SizeBytes);
    }

    private static bool HasExpectedDuration(double? duration, int expectedSeconds) =>
        duration is { } value && value >= expectedSeconds - 0.15 && value <= expectedSeconds + 1.0;

    private async Task<string?> SaveReferenceImageAsync(
        string? dataUrl,
        string workPath,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(dataUrl)) return null;
        var comma = dataUrl.IndexOf(',');
        if (comma < 0) throw new InvalidOperationException("The supplied reference image is malformed.");
        var bytes = Convert.FromBase64String(dataUrl[(comma + 1)..]);
        var header = dataUrl[..comma];
        var extension = header.Contains("image/jpeg", StringComparison.OrdinalIgnoreCase) ? ".jpg"
            : header.Contains("image/webp", StringComparison.OrdinalIgnoreCase) ? ".webp"
            : ".png";
        var path = Path.Combine(workPath, $"reference-image{extension}");
        await File.WriteAllBytesAsync(path, bytes, cancellationToken);
        await ValidateReferenceImageAsync(path, cancellationToken);
        return path;
    }

    private async Task ValidateReferenceImageAsync(string path, CancellationToken cancellationToken)
    {
        var process = CreateProcess(_options.FfmpegPath);
        AddCommonFfmpegArgs(process);
        process.ArgumentList.Add("-i");
        process.ArgumentList.Add(path);
        process.ArgumentList.Add("-frames:v");
        process.ArgumentList.Add("1");
        process.ArgumentList.Add("-f");
        process.ArgumentList.Add("null");
        process.ArgumentList.Add("-");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.ReferenceImageValidationTimeoutSeconds));
        try
        {
            await RunProcessAsync(process, "Reference image validation", timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("The reference image could not be decoded within the validation time limit.");
        }
    }

    private static async Task<string> RunProcessAsync(
        ProcessStartInfo startInfo,
        string operation,
        CancellationToken cancellationToken,
        bool readOutput = false)
    {
        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
                throw new InvalidOperationException($"{operation} could not be started.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new InvalidOperationException($"{operation} requires the configured executable '{startInfo.FileName}' to be installed.", ex);
        }

        var stderrTask = process.StandardError.ReadToEndAsync();
        var stdoutTask = readOutput
            ? process.StandardOutput.ReadToEndAsync()
            : Task.FromResult("");
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            throw;
        }

        var error = await stderrTask;
        var output = await stdoutTask;
        if (process.ExitCode != 0)
        {
            var detail = string.IsNullOrWhiteSpace(error) ? "No diagnostic output was returned." : error.Trim();
            if (detail.Length > 1500) detail = detail[..1500];
            throw new InvalidOperationException($"{operation} failed: {detail}");
        }
        return output;
    }

    private ProcessStartInfo CreateProcess(string executable)
    {
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = false,
            CreateNoWindow = true
        };
        return info;
    }

    private static void AddCommonFfmpegArgs(ProcessStartInfo process)
    {
        process.ArgumentList.Add("-hide_banner");
        process.ArgumentList.Add("-loglevel");
        process.ArgumentList.Add("error");
        process.ArgumentList.Add("-y");
    }

    private static string Wrap(string text, int width)
    {
        var limit = Math.Clamp(width / 18, 24, 64);
        var result = new StringBuilder();
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (result.Length > 0 && result.Length - result.ToString().LastIndexOf('\n') + word.Length + 1 > limit)
                result.Append('\n');
            else if (result.Length > 0)
                result.Append(' ');
            result.Append(word);
        }
        return result.ToString();
    }

    private static string EscapeFilterPath(string path) =>
        VideoRenderText.EscapeFilterPath(path);

    private static string EscapeConcatPath(string path) =>
        path.Replace("\\", "/", StringComparison.Ordinal)
            .Replace("'", "'\\''", StringComparison.Ordinal);

    private static int PaletteIndex(string style, int seed)
    {
        var paletteIndices = style switch
        {
            "2D" => new[] { 0, 2, 5 },
            "3D" => new[] { 4, 1, 0 },
            "Cartoon" => new[] { 2, 3, 5 },
            "Anime" => new[] { 1, 4, 3 },
            "Cinematic" => new[] { 4, 0, 1 },
            "Realistic" => new[] { 0, 4, 2 },
            _ => new[] { 0, 2, 4 }
        };
        return paletteIndices[(int)((uint)seed % (uint)paletteIndices.Length)];
    }

    private sealed record NarrationRenderResult(string Path, IReadOnlyList<double> SceneSpeechDurations);
}

public sealed record VideoRenderResult(string Path, double DurationSeconds, long SizeBytes);
