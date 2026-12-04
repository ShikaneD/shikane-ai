using Microsoft.Extensions.Options;

namespace ShikaneAI.Api.Services;

public sealed class VideoStorageService
{
    public VideoStorageService(IOptions<VideoGenerationOptions> options, IWebHostEnvironment environment)
    {
        RootPath = Path.GetFullPath(options.Value.StoragePath, environment.ContentRootPath);
        WorkRootPath = Path.Combine(RootPath, ".work");
        Directory.CreateDirectory(RootPath);
        Directory.CreateDirectory(WorkRootPath);
    }

    public string RootPath { get; }
    public string WorkRootPath { get; }

    public string CreateWorkingDirectory(Guid jobId)
    {
        var path = Path.Combine(WorkRootPath, jobId.ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    public string GetVideoPath(Guid videoId) => Path.Combine(RootPath, $"{videoId:N}.mp4");

    public void DeleteWorkingDirectory(Guid jobId)
    {
        var path = Path.Combine(WorkRootPath, jobId.ToString("N"));
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
    }

    public int CleanupAbandonedWorkingDirectories()
    {
        var directories = Directory.EnumerateDirectories(WorkRootPath).ToArray();
        foreach (var directory in directories)
            Directory.Delete(directory, recursive: true);
        return directories.Length;
    }

    public void DeleteVideo(Guid videoId)
    {
        var path = GetVideoPath(videoId);
        if (File.Exists(path)) File.Delete(path);
    }
}
