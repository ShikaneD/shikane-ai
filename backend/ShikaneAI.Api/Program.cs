using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShikaneAI.Api.Data;
using ShikaneAI.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<LlmOptions>(builder.Configuration.GetSection("Llm"));
builder.Services.Configure<TavilyOptions>(builder.Configuration.GetSection("Tavily"));
builder.Services.Configure<VideoGenerationOptions>(builder.Configuration.GetSection("VideoGeneration"));
builder.Services.AddDbContext<ShikaneDbContext>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddHttpClient<ILlmProvider, GroqProvider>((sp, c) =>
{
    var o = sp.GetRequiredService<IOptions<LlmOptions>>().Value;
    c.BaseAddress = new Uri(o.BaseUrl);
    c.Timeout = TimeSpan.FromMinutes(5);
    if (!string.IsNullOrWhiteSpace(o.ApiKey))
        c.DefaultRequestHeaders.Authorization = new("Bearer", o.ApiKey);
});
builder.Services.AddHttpClient<TavilySearchProvider>(c =>
{
    c.BaseAddress = new Uri("https://api.tavily.com/");
    c.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddHttpClient("HuggingFaceVideo", c => c.Timeout = Timeout.InfiniteTimeSpan)
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<VideoGenerationQueue>();
builder.Services.AddHostedService<VideoGenerationWorker>();
builder.Services.AddScoped<ArtifactService>();
builder.Services.AddScoped<ChatService>();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [])
    .AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// Create the database on first run (SQL Server may still be starting in Docker, so retry).
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ShikaneDbContext>();
    for (var attempt = 1; ; attempt++)
    {
        try { await db.Database.EnsureCreatedAsync(); break; }
        catch when (attempt < 15) { await Task.Delay(TimeSpan.FromSeconds(3)); }
    }
    await db.Database.ExecuteSqlRawAsync("""
        IF OBJECT_ID(N'dbo.Projects', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.Projects (
                Id uniqueidentifier NOT NULL CONSTRAINT PK_Projects PRIMARY KEY,
                Name nvarchar(100) NOT NULL,
                CreatedAt datetime2 NOT NULL,
                IsPinned bit NOT NULL
            );
        END;

        IF OBJECT_ID(N'dbo.VideoJobs', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.VideoJobs (
                Id uniqueidentifier NOT NULL CONSTRAINT PK_VideoJobs PRIMARY KEY,
                Prompt nvarchar(max) NOT NULL,
                Style nvarchar(40) NOT NULL,
                AspectRatio nvarchar(20) NOT NULL,
                Resolution nvarchar(20) NOT NULL,
                DurationSeconds int NOT NULL,
                Width int NOT NULL,
                Height int NOT NULL,
                Seed int NOT NULL,
                Status nvarchar(20) NOT NULL,
                InputImageDataUrl nvarchar(max) NULL,
                OutputFileName nvarchar(100) NULL,
                Error nvarchar(2000) NULL,
                CreatedAt datetime2 NOT NULL,
                UpdatedAt datetime2 NOT NULL
            );
            CREATE INDEX IX_VideoJobs_CreatedAt ON dbo.VideoJobs(CreatedAt);
        END;

        IF OBJECT_ID(N'dbo.Artifacts', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.Artifacts (
                Id uniqueidentifier NOT NULL CONSTRAINT PK_Artifacts PRIMARY KEY,
                Title nvarchar(200) NOT NULL,
                Content nvarchar(max) NOT NULL,
                ContentType nvarchar(40) NOT NULL,
                Category nvarchar(80) NOT NULL,
                Language nvarchar(40) NULL,
                ProjectId uniqueidentifier NULL,
                ConversationId uniqueidentifier NULL,
                SourceMessageId uniqueidentifier NULL,
                IsPinned bit NOT NULL,
                IsFavourite bit NOT NULL,
                CreatedAt datetime2 NOT NULL,
                UpdatedAt datetime2 NOT NULL,
                CONSTRAINT FK_Artifacts_Projects_ProjectId FOREIGN KEY (ProjectId)
                    REFERENCES dbo.Projects(Id) ON DELETE SET NULL,
                CONSTRAINT FK_Artifacts_Conversations_ConversationId FOREIGN KEY (ConversationId)
                    REFERENCES dbo.Conversations(Id) ON DELETE SET NULL
            );
            CREATE INDEX IX_Artifacts_Category_UpdatedAt ON dbo.Artifacts(Category, UpdatedAt);
            CREATE INDEX IX_Artifacts_ProjectId ON dbo.Artifacts(ProjectId);
            CREATE INDEX IX_Artifacts_ConversationId ON dbo.Artifacts(ConversationId);
            CREATE INDEX IX_Artifacts_SourceMessageId ON dbo.Artifacts(SourceMessageId);
        END;

        IF OBJECT_ID(N'dbo.ArtifactVersions', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.ArtifactVersions (
                Id uniqueidentifier NOT NULL CONSTRAINT PK_ArtifactVersions PRIMARY KEY,
                ArtifactId uniqueidentifier NOT NULL,
                VersionNumber int NOT NULL,
                Title nvarchar(200) NOT NULL,
                Content nvarchar(max) NOT NULL,
                ContentType nvarchar(40) NOT NULL,
                Category nvarchar(80) NOT NULL,
                Language nvarchar(40) NULL,
                ProjectId uniqueidentifier NULL,
                CreatedAt datetime2 NOT NULL,
                CONSTRAINT FK_ArtifactVersions_Artifacts_ArtifactId FOREIGN KEY (ArtifactId)
                    REFERENCES dbo.Artifacts(Id) ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IX_ArtifactVersions_ArtifactId_VersionNumber
                ON dbo.ArtifactVersions(ArtifactId, VersionNumber);
        END;

        IF OBJECT_ID(N'dbo.ConversationArtifacts', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.ConversationArtifacts (
                ConversationId uniqueidentifier NOT NULL,
                ArtifactId uniqueidentifier NOT NULL,
                AttachedAt datetime2 NOT NULL,
                CONSTRAINT PK_ConversationArtifacts PRIMARY KEY (ConversationId, ArtifactId),
                CONSTRAINT FK_ConversationArtifacts_Conversations_ConversationId FOREIGN KEY (ConversationId)
                    REFERENCES dbo.Conversations(Id) ON DELETE CASCADE,
                CONSTRAINT FK_ConversationArtifacts_Artifacts_ArtifactId FOREIGN KEY (ArtifactId)
                    REFERENCES dbo.Artifacts(Id) ON DELETE CASCADE
            );
            CREATE INDEX IX_ConversationArtifacts_ArtifactId ON dbo.ConversationArtifacts(ArtifactId);
        END;

        IF COL_LENGTH(N'dbo.VideoJobs', N'Resolution') IS NULL
            ALTER TABLE dbo.VideoJobs ADD Resolution nvarchar(20) NOT NULL
                CONSTRAINT DF_VideoJobs_Resolution DEFAULT N'720p';

        IF COL_LENGTH(N'dbo.Conversations', N'IsPinned') IS NULL
            ALTER TABLE dbo.Conversations ADD IsPinned bit NOT NULL
                CONSTRAINT DF_Conversations_IsPinned DEFAULT 0;

        IF COL_LENGTH(N'dbo.Conversations', N'ProjectId') IS NULL
            ALTER TABLE dbo.Conversations ADD ProjectId uniqueidentifier NULL;

        IF COL_LENGTH(N'dbo.Messages', N'ImageDataUrl') IS NULL
            ALTER TABLE dbo.Messages ADD ImageDataUrl nvarchar(max) NULL;

        IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Conversations_Projects_ProjectId')
            ALTER TABLE dbo.Conversations ADD CONSTRAINT FK_Conversations_Projects_ProjectId
                FOREIGN KEY (ProjectId) REFERENCES dbo.Projects(Id) ON DELETE SET NULL;

        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Conversations_ProjectId' AND object_id = OBJECT_ID(N'dbo.Conversations'))
            CREATE INDEX IX_Conversations_ProjectId ON dbo.Conversations(ProjectId);
        """);
}

app.UseCors();
if (app.Environment.IsDevelopment()) { app.UseSwagger(); app.UseSwaggerUI(); }

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var videoStoragePath = Path.GetFullPath(
    builder.Configuration["VideoGeneration:StoragePath"] ?? "App_Data/Videos",
    app.Environment.ContentRootPath);
Directory.CreateDirectory(videoStoragePath);

VideoJobResponse ToVideoResponse(ShikaneAI.Api.Domain.VideoJob job) => new(
    job.Id, job.Prompt, job.Style, job.AspectRatio, job.Resolution, job.DurationSeconds, job.Width, job.Height,
    job.Seed, job.Status, job.Error, job.CreatedAt, job.UpdatedAt,
    job.Status == "Completed" ? $"/api/videos/{job.Id}/file" : null);

string CodeExtension(string? language) => language?.Trim().ToLowerInvariant() switch
{
    "c#" or "csharp" or "cs" => ".cs",
    "typescript" or "ts" => ".ts",
    "tsx" => ".tsx",
    "javascript" or "js" => ".js",
    "jsx" => ".jsx",
    "python" or "py" => ".py",
    "sql" => ".sql",
    "bash" or "shell" or "sh" => ".sh",
    "json" => ".json",
    "html" => ".html",
    "css" => ".css",
    "yaml" or "yml" => ".yml",
    "go" => ".go",
    "rust" or "rs" => ".rs",
    "java" => ".java",
    "c" => ".c",
    "cpp" or "c++" => ".cpp",
    "php" => ".php",
    "ruby" or "rb" => ".rb",
    "powershell" or "ps1" => ".ps1",
    "xml" => ".xml",
    _ => ".txt"
};

app.MapGet("/api/health", () => Results.Ok(new { name = "SHIKANE AI", status = "ok" }));

app.MapGet("/api/settings", (ILlmProvider llm, IOptions<LlmOptions> o, TavilySearchProvider webSearch) => Results.Ok(new
{
    assistant = "SHIKANE AI",
    tagline = "Intelligence. Creativity. Possibility.",
    greeting = SystemPrompt.Greeting,
    provider = llm.ProviderName,
    model = llm.Model,
    temperature = o.Value.Temperature,
    historyMessages = o.Value.MaxHistoryMessages,
    visionModel = o.Value.VisionModel,
    configured = !string.IsNullOrWhiteSpace(o.Value.ApiKey),
    webSearchConfigured = webSearch.IsConfigured
}));

app.MapGet("/api/conversations", async (string? q, ShikaneDbContext db) =>
{
    var conversations = db.Conversations.AsQueryable();
    if (!string.IsNullOrWhiteSpace(q))
    {
        var term = q.Trim();
        conversations = conversations.Where(c => c.Title.Contains(term) || c.Messages.Any(m => m.Content.Contains(term)));
    }

    return await conversations.OrderByDescending(c => c.UpdatedAt)
        .Select(c => new { c.Id, c.Title, c.UpdatedAt, c.IsPinned, c.ProjectId }).ToListAsync();
});

app.MapGet("/api/projects", async (ShikaneDbContext db) =>
    await db.Projects.OrderByDescending(p => p.IsPinned).ThenBy(p => p.Name)
        .Select(p => new { p.Id, p.Name, p.CreatedAt, p.IsPinned }).ToListAsync());

app.MapPost("/api/projects", async (CreateProjectRequest request, ShikaneDbContext db) =>
{
    var name = request.Name?.Trim();
    if (string.IsNullOrWhiteSpace(name)) return Results.BadRequest(new { error = "Project name is required." });
    if (name.Length > 100) return Results.BadRequest(new { error = "Project name must be 100 characters or fewer." });

    var project = new ShikaneAI.Api.Domain.Project { Name = name };
    db.Projects.Add(project);
    await db.SaveChangesAsync();
    return Results.Created($"/api/projects/{project.Id}", new { project.Id, project.Name, project.CreatedAt, project.IsPinned });
});

app.MapPut("/api/projects/{id:guid}/pin", async (Guid id, PinRequest request, ShikaneDbContext db) =>
{
    var project = await db.Projects.FindAsync(id);
    if (project is null) return Results.NotFound();
    project.IsPinned = request.IsPinned;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

app.MapGet("/api/artifacts", async (
    string? q,
    string? category,
    Guid? projectId,
    string? sortBy,
    bool? pinned,
    bool? favourites,
    ArtifactService artifacts,
    CancellationToken cancellationToken) =>
{
    try
    {
        return Results.Ok(await artifacts.ListAsync(q, category, projectId, sortBy,
            pinned ?? false, favourites ?? false, cancellationToken));
    }
    catch (ArtifactValidationException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapGet("/api/artifacts/responses", async (
    string? q,
    Guid? projectId,
    ArtifactService artifacts,
    CancellationToken cancellationToken) =>
    Results.Ok(await artifacts.ResponseCandidatesAsync(q, projectId, cancellationToken)));

app.MapPost("/api/artifacts/from-message/{messageId:guid}", async (
    Guid messageId,
    CreateArtifactFromMessageRequest request,
    ArtifactService artifacts,
    CancellationToken cancellationToken) =>
{
    try
    {
        var artifact = await artifacts.CreateFromMessageAsync(messageId, request, cancellationToken);
        return artifact is null
            ? Results.NotFound(new { error = "Assistant response not found." })
            : Results.Created($"/api/artifacts/{artifact.Id}", artifact);
    }
    catch (ArtifactValidationException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPost("/api/artifacts", async (
    CreateArtifactRequest request,
    ArtifactService artifacts,
    CancellationToken cancellationToken) =>
{
    try
    {
        var artifact = await artifacts.CreateAsync(request, cancellationToken);
        return Results.Created($"/api/artifacts/{artifact.Id}", artifact);
    }
    catch (ArtifactValidationException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapGet("/api/artifacts/{id:guid}", async (
    Guid id,
    ArtifactService artifacts,
    CancellationToken cancellationToken) =>
{
    var artifact = await artifacts.GetAsync(id, cancellationToken);
    return artifact is null ? Results.NotFound() : Results.Ok(artifact);
});

app.MapPut("/api/artifacts/{id:guid}", async (
    Guid id,
    ArtifactDraft request,
    ArtifactService artifacts,
    CancellationToken cancellationToken) =>
{
    try
    {
        var artifact = await artifacts.UpdateAsync(id, request, cancellationToken);
        return artifact is null ? Results.NotFound() : Results.Ok(artifact);
    }
    catch (ArtifactValidationException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPut("/api/artifacts/{id:guid}/flags", async (
    Guid id,
    ArtifactFlagsRequest request,
    ArtifactService artifacts,
    CancellationToken cancellationToken) =>
{
    var artifact = await artifacts.SetFlagsAsync(id, request.IsPinned, request.IsFavourite, cancellationToken);
    return artifact is null ? Results.NotFound() : Results.Ok(artifact);
});

app.MapPost("/api/artifacts/{id:guid}/duplicate", async (
    Guid id,
    ArtifactService artifacts,
    CancellationToken cancellationToken) =>
{
    var artifact = await artifacts.DuplicateAsync(id, cancellationToken);
    return artifact is null
        ? Results.NotFound()
        : Results.Created($"/api/artifacts/{artifact.Id}", artifact);
});

app.MapDelete("/api/artifacts/{id:guid}", async (
    Guid id,
    ArtifactService artifacts,
    CancellationToken cancellationToken) =>
    await artifacts.DeleteAsync(id, cancellationToken) ? Results.NoContent() : Results.NotFound());

app.MapGet("/api/artifacts/{id:guid}/versions", async (
    Guid id,
    ArtifactService artifacts,
    CancellationToken cancellationToken) =>
{
    var versions = await artifacts.VersionsAsync(id, cancellationToken);
    return versions is null ? Results.NotFound() : Results.Ok(versions);
});

app.MapPost("/api/artifacts/{id:guid}/versions/{versionNumber:int}/restore", async (
    Guid id,
    int versionNumber,
    ArtifactService artifacts,
    CancellationToken cancellationToken) =>
{
    var artifact = await artifacts.RestoreVersionAsync(id, versionNumber, cancellationToken);
    return artifact is null ? Results.NotFound() : Results.Ok(artifact);
});

app.MapGet("/api/artifacts/{id:guid}/export", async (
    Guid id,
    string? format,
    ArtifactService artifacts,
    CancellationToken cancellationToken) =>
{
    var artifact = await artifacts.GetAsync(id, cancellationToken);
    if (artifact is null) return Results.NotFound();

    var (extension, contentType) = (format?.ToLowerInvariant(), artifact.ContentType) switch
    {
        ("md", _) => (".md", "text/markdown; charset=utf-8"),
        ("txt", _) => (".txt", "text/plain; charset=utf-8"),
        ("code", "code") => (CodeExtension(artifact.Language), "text/plain; charset=utf-8"),
        ("code", _) => (null, null),
        _ => (null, null)
    };
    if (extension is null || contentType is null)
        return Results.BadRequest(new { error = "Choose Markdown or text export; source export is only available for code artifacts." });

    var stem = new string(artifact.Title.ToLowerInvariant()
        .Select(character => char.IsLetterOrDigit(character) ? character : '-').ToArray());
    while (stem.Contains("--", StringComparison.Ordinal)) stem = stem.Replace("--", "-", StringComparison.Ordinal);
    stem = stem.Trim('-');
    if (string.IsNullOrEmpty(stem)) stem = "artifact";
    if (stem.Length > 80) stem = stem[..80];
    return Results.File(System.Text.Encoding.UTF8.GetBytes(artifact.Content), contentType, $"{stem}{extension}");
});

app.MapGet("/api/videos", async (ShikaneDbContext db) =>
{
    var jobs = await db.VideoJobs.OrderByDescending(job => job.CreatedAt).ToListAsync();
    return jobs.Select(ToVideoResponse);
});

app.MapGet("/api/videos/{id:guid}", async (Guid id, ShikaneDbContext db) =>
{
    var job = await db.VideoJobs.FindAsync(id);
    return job is null ? Results.NotFound() : Results.Ok(ToVideoResponse(job));
});

app.MapPost("/api/videos", async (
    CreateVideoRequest request,
    ShikaneDbContext db,
    VideoGenerationQueue queue,
    CancellationToken cancellationToken) =>
{
    var prompt = request.Prompt?.Trim();
    if (string.IsNullOrWhiteSpace(prompt))
        return Results.BadRequest(new { error = "Describe the video you want to generate." });
    if (prompt.Length > 2000)
        return Results.BadRequest(new { error = "Video prompts must be 2,000 characters or fewer." });
    if (!request.AllowPublicSpace)
        return Results.BadRequest(new { error = "Confirm before sending your prompt or image to the public Hugging Face Space." });

    var styles = new[] { "2D", "3D", "Cartoon", "Anime", "Cinematic", "Realistic" };
    if (request.Style is null || !styles.Contains(request.Style, StringComparer.Ordinal))
        return Results.BadRequest(new { error = "Choose a supported visual style." });
    if (request.DurationSeconds is < 1 or > 6)
        return Results.BadRequest(new { error = "Video duration must be between 1 and 6 seconds." });

    var formats = new Dictionary<string, Dictionary<string, (int Width, int Height)>>
    {
        ["16:9"] = new() { ["720p"] = (1280, 720), ["480p"] = (848, 480) },
        ["9:16"] = new() { ["720p"] = (720, 1280), ["480p"] = (480, 848) },
        ["1:1"] = new() { ["720p"] = (720, 720), ["480p"] = (512, 512) },
        ["4:3"] = new() { ["720p"] = (960, 720), ["480p"] = (640, 480) }
    };
    if (request.AspectRatio is null || request.Resolution is null ||
        !formats.TryGetValue(request.AspectRatio, out var resolutions) ||
        !resolutions.TryGetValue(request.Resolution, out var dimensions))
        return Results.BadRequest(new { error = "Choose a supported aspect ratio and resolution." });
    if (request.Seed is < -1)
        return Results.BadRequest(new { error = "Seed must be -1 for random or a non-negative integer." });

    string? imageDataUrl;
    try { imageDataUrl = ImageDataUrlValidator.Validate(request.ImageDataUrl); }
    catch (ImageInputException ex) { return Results.BadRequest(new { error = ex.Message }); }

    var activeCount = await db.VideoJobs.CountAsync(
        job => job.Status == "Queued" || job.Status == "Processing", cancellationToken);
    if (activeCount >= 20)
        return Results.Json(new { error = "The video queue is full. Wait for a job to finish before adding another." }, statusCode: 429);

    var job = new ShikaneAI.Api.Domain.VideoJob
    {
        Prompt = prompt,
        Style = request.Style,
        AspectRatio = request.AspectRatio,
        Resolution = request.Resolution,
        DurationSeconds = request.DurationSeconds,
        Width = dimensions.Width,
        Height = dimensions.Height,
        Seed = request.Seed,
        InputImageDataUrl = imageDataUrl,
        Status = "Queued"
    };
    db.VideoJobs.Add(job);
    await db.SaveChangesAsync(cancellationToken);

    if (!queue.TryEnqueue(job.Id))
    {
        db.VideoJobs.Remove(job);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Json(new { error = "The video queue is full. Wait for a job to finish before adding another." }, statusCode: 429);
    }

    return Results.Accepted($"/api/videos/{job.Id}", ToVideoResponse(job));
});

app.MapDelete("/api/videos/{id:guid}", async (Guid id, ShikaneDbContext db) =>
{
    var job = await db.VideoJobs.FindAsync(id);
    if (job is null) return Results.NotFound();
    if (job.Status == "Processing")
        return Results.Conflict(new { error = "A video cannot be deleted while it is processing." });

    if (job.Status == "Completed")
    {
        var path = Path.Combine(videoStoragePath, $"{id:N}.mp4");
        if (File.Exists(path)) File.Delete(path);
    }

    db.VideoJobs.Remove(job);
    await db.SaveChangesAsync();
    return Results.NoContent();
});

app.MapGet("/api/videos/{id:guid}/file", async (Guid id, ShikaneDbContext db) =>
{
    var job = await db.VideoJobs.FindAsync(id);
    if (job is null) return Results.NotFound();
    if (job.Status != "Completed") return Results.Conflict(new { error = "This video is not ready to download." });
    var path = Path.Combine(videoStoragePath, $"{id:N}.mp4");
    if (!File.Exists(path))
        return Results.Json(new { error = "The video file is missing from local storage." }, statusCode: 500);
    return Results.File(path, "video/mp4", $"shikane-video-{id:N}.mp4", enableRangeProcessing: true);
});

app.MapGet("/api/conversations/{id:guid}", async (Guid id, ShikaneDbContext db) =>
{
    var c = await db.Conversations.Where(x => x.Id == id)
        .Select(x => new
        {
            x.Id, x.Title, x.ProjectId,
            ArtifactIds = x.ArtifactLinks.Select(link => link.ArtifactId),
            Messages = x.Messages.OrderBy(m => m.CreatedAt)
                .Select(m => new { m.Id, m.Role, m.Content, m.ImageDataUrl, m.CreatedAt })
        }).FirstOrDefaultAsync();
    return c is null ? Results.NotFound() : Results.Ok(c);
});

app.MapPut("/api/conversations/{id:guid}/artifacts/{artifactId:guid}", async (
    Guid id,
    Guid artifactId,
    ArtifactService artifacts,
    CancellationToken cancellationToken) =>
{
    try
    {
        return await artifacts.AttachToConversationAsync(id, artifactId, cancellationToken)
            ? Results.NoContent()
            : Results.NotFound(new { error = "Conversation or artifact not found." });
    }
    catch (ArtifactValidationException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapDelete("/api/conversations/{id:guid}/artifacts/{artifactId:guid}", async (
    Guid id,
    Guid artifactId,
    ArtifactService artifacts,
    CancellationToken cancellationToken) =>
    await artifacts.DetachFromConversationAsync(id, artifactId, cancellationToken)
        ? Results.NoContent()
        : Results.NotFound(new { error = "Attached artifact not found." }));

app.MapDelete("/api/conversations/{id:guid}", async (Guid id, ShikaneDbContext db) =>
{
    var c = await db.Conversations.FindAsync(id);
    if (c is null) return Results.NotFound();
    db.Conversations.Remove(c);
    await db.SaveChangesAsync();
    return Results.NoContent();
});

app.MapPut("/api/conversations/{id:guid}/pin", async (Guid id, PinRequest request, ShikaneDbContext db) =>
{
    var conversation = await db.Conversations.FindAsync(id);
    if (conversation is null) return Results.NotFound();
    conversation.IsPinned = request.IsPinned;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

app.MapPut("/api/conversations/{id:guid}/project", async (Guid id, ConversationProjectRequest request, ShikaneDbContext db) =>
{
    var conversation = await db.Conversations.FindAsync(id);
    if (conversation is null) return Results.NotFound();
    if (request.ProjectId is { } projectId && !await db.Projects.AnyAsync(p => p.Id == projectId))
        return Results.BadRequest(new { error = "Project not found." });
    conversation.ProjectId = request.ProjectId;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

// Streams SHIKANE AI's reply as Server-Sent Events: meta -> token* -> done (or error).
app.MapPost("/api/chat", async (ChatRequest req, ChatService chat, HttpContext ctx, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(req.Message) && string.IsNullOrWhiteSpace(req.ImageDataUrl))
        return Results.BadRequest(new { error = "Message or image is required." });

    ctx.Response.ContentType = "text/event-stream";
    ctx.Response.Headers.CacheControl = "no-cache";
    ctx.Response.Headers["X-Accel-Buffering"] = "no";

    async Task Write(string type, object data)
    {
        await ctx.Response.WriteAsync($"event: {type}\ndata: {JsonSerializer.Serialize(data, json)}\n\n", ct);
        await ctx.Response.Body.FlushAsync(ct);
    }

    try { await foreach (var e in chat.SendAsync(req, ct)) await Write(e.Type, e.Data); }
    catch (OperationCanceledException) { }
    catch (LlmException ex) { await Write("error", new { message = ex.Message }); }
    catch (WebSearchException ex) { await Write("error", new { message = ex.Message }); }
    catch (KeyNotFoundException ex) { await Write("error", new { message = ex.Message }); }
    catch (ImageInputException ex) { await Write("error", new { message = ex.Message }); }
    catch (ArtifactInputException ex) { await Write("error", new { message = ex.Message }); }
    catch (Exception) { await Write("error", new { message = "SHIKANE AI hit an unexpected problem. Please try again." }); }
    return Results.Empty;
});

app.Run();

record CreateProjectRequest(string? Name);
record ArtifactFlagsRequest(bool IsPinned, bool IsFavourite);
record CreateVideoRequest(
    string? Prompt,
    string? Style,
    string? AspectRatio,
    string? Resolution,
    int DurationSeconds,
    int Seed,
    string? ImageDataUrl,
    bool AllowPublicSpace);
record VideoJobResponse(
    Guid Id,
    string Prompt,
    string Style,
    string AspectRatio,
    string Resolution,
    int DurationSeconds,
    int Width,
    int Height,
    int Seed,
    string Status,
    string? Error,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? FileUrl);
record PinRequest(bool IsPinned);
record ConversationProjectRequest(Guid? ProjectId);
