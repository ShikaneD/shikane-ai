using System.Text.Json;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShikaneAI.Api.Data;
using ShikaneAI.Api.Domain;
using ShikaneAI.Api.Endpoints;
using ShikaneAI.Api.Services;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Default");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException(
        "ConnectionStrings:Default is required. Set it with user-secrets or the ConnectionStrings__Default environment variable.");

var configuredUrls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
if (!string.IsNullOrWhiteSpace(configuredUrls))
    builder.WebHost.UseUrls(configuredUrls);

builder.Services.Configure<LlmOptions>(builder.Configuration.GetSection("Llm"));
builder.Services.Configure<TavilyOptions>(builder.Configuration.GetSection("Tavily"));
builder.Services.AddOptions<CloudflareImageGenerationOptions>()
    .Bind(builder.Configuration.GetSection("CloudflareImageGeneration"))
    .Validate(options => !options.Enabled ||
        (options.FreePlanConfirmed &&
         System.Text.RegularExpressions.Regex.IsMatch(options.AccountId, "^[a-fA-F0-9]{32}$") &&
         !string.IsNullOrWhiteSpace(options.ApiToken) &&
         options.Steps is >= 1 and <= 8),
        "Enabled Cloudflare image generation requires confirmation of a Workers Free account, a 32-character account ID, API token, and 1-8 steps.")
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<VideoGenerationOptions>, VideoGenerationOptionsValidator>();
builder.Services.AddOptions<VideoGenerationOptions>()
    .Bind(builder.Configuration.GetSection("VideoGeneration"))
    .ValidateOnStart();
builder.Services.AddDbContext<ShikaneDbContext>(o => o.UseSqlServer(connectionString));
builder.Services.AddShikaneAuthentication(builder.Configuration);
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
builder.Services.AddHttpClient<IImageGenerationProvider, CloudflareWorkersAiImageGenerationProvider>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(90);
    client.MaxResponseContentBufferSize = 14 * 1024 * 1024;
});
builder.Services.AddSingleton<VideoGenerationQueue>();
builder.Services.AddSingleton<VideoCancellationRegistry>();
builder.Services.AddSingleton<VideoGenerationProviderCatalog>();
builder.Services.AddScoped<ImageGenerationProviderCatalog>();
builder.Services.AddSingleton<IVideoScriptGenerator, VideoScriptGenerator>();
builder.Services.AddSingleton<VideoStorageService>();
builder.Services.AddSingleton<IVideoRenderService, VideoRenderService>();
builder.Services.AddScoped<VideoQuotaService>();
builder.Services.AddScoped<IVideoGenerationService, VideoGenerationService>();
builder.Services.AddHostedService<VideoGenerationWorker>();
builder.Services.AddHostedService<VideoStorageRetentionWorker>();
builder.Services.AddScoped<ChatService>();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [])
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// Initialize SQL Server with bounded retries because the database container may still be starting.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ShikaneDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DatabaseStartup");
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            await db.Database.EnsureCreatedAsync();
            break;
        }
        catch (Exception ex) when (attempt < 15)
        {
            logger.LogWarning(ex, "Database initialization attempt {Attempt}/15 failed; retrying.", attempt);
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "Unable to initialize the configured SQL Server database after {Attempts} attempts.", attempt);
            throw new InvalidOperationException(
                "Could not initialize SQL Server. Verify that the server is running and ConnectionStrings:Default is correct.",
                ex);
        }
    }
    try
    {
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

        IF COL_LENGTH(N'dbo.VideoJobs', N'Resolution') IS NULL
            ALTER TABLE dbo.VideoJobs ADD Resolution nvarchar(20) NOT NULL
                CONSTRAINT DF_VideoJobs_Resolution DEFAULT N'720p';

        IF COL_LENGTH(N'dbo.VideoJobs', N'OwnerUserId') IS NULL
            ALTER TABLE dbo.VideoJobs ADD OwnerUserId nvarchar(450) NOT NULL
                CONSTRAINT DF_VideoJobs_OwnerUserId DEFAULT N'';
        IF COL_LENGTH(N'dbo.VideoJobs', N'Progress') IS NULL
            ALTER TABLE dbo.VideoJobs ADD Progress int NOT NULL
                CONSTRAINT DF_VideoJobs_Progress DEFAULT 0;
        IF COL_LENGTH(N'dbo.VideoJobs', N'CurrentStage') IS NULL
            ALTER TABLE dbo.VideoJobs ADD CurrentStage nvarchar(100) NOT NULL
                CONSTRAINT DF_VideoJobs_CurrentStage DEFAULT N'Queued';
        IF COL_LENGTH(N'dbo.VideoJobs', N'RequestFingerprint') IS NULL
            ALTER TABLE dbo.VideoJobs ADD RequestFingerprint nvarchar(64) NOT NULL
                CONSTRAINT DF_VideoJobs_RequestFingerprint DEFAULT N'';
        IF COL_LENGTH(N'dbo.VideoJobs', N'NarrationEnabled') IS NULL
            ALTER TABLE dbo.VideoJobs ADD NarrationEnabled bit NOT NULL
                CONSTRAINT DF_VideoJobs_NarrationEnabled DEFAULT 0;
        IF COL_LENGTH(N'dbo.VideoJobs', N'SubtitlesEnabled') IS NULL
            ALTER TABLE dbo.VideoJobs ADD SubtitlesEnabled bit NOT NULL
                CONSTRAINT DF_VideoJobs_SubtitlesEnabled DEFAULT 0;

        IF OBJECT_ID(N'dbo.AspNetUsers', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.AspNetUsers (
                Id nvarchar(450) NOT NULL CONSTRAINT PK_AspNetUsers PRIMARY KEY,
                UserName nvarchar(256) NULL,
                NormalizedUserName nvarchar(256) NULL,
                Email nvarchar(256) NULL,
                NormalizedEmail nvarchar(256) NULL,
                EmailConfirmed bit NOT NULL,
                PasswordHash nvarchar(max) NULL,
                SecurityStamp nvarchar(max) NULL,
                ConcurrencyStamp nvarchar(max) NULL,
                PhoneNumber nvarchar(max) NULL,
                PhoneNumberConfirmed bit NOT NULL,
                TwoFactorEnabled bit NOT NULL,
                LockoutEnd datetimeoffset NULL,
                LockoutEnabled bit NOT NULL,
                AccessFailedCount int NOT NULL
            );
            CREATE UNIQUE INDEX IX_AspNetUsers_NormalizedUserName
                ON dbo.AspNetUsers(NormalizedUserName) WHERE NormalizedUserName IS NOT NULL;
            CREATE INDEX IX_AspNetUsers_NormalizedEmail ON dbo.AspNetUsers(NormalizedEmail);
        END;

        IF OBJECT_ID(N'dbo.AspNetRoles', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.AspNetRoles (
                Id nvarchar(450) NOT NULL CONSTRAINT PK_AspNetRoles PRIMARY KEY,
                Name nvarchar(256) NULL,
                NormalizedName nvarchar(256) NULL,
                ConcurrencyStamp nvarchar(max) NULL
            );
            CREATE UNIQUE INDEX IX_AspNetRoles_NormalizedName
                ON dbo.AspNetRoles(NormalizedName) WHERE NormalizedName IS NOT NULL;
        END;

        IF OBJECT_ID(N'dbo.AspNetRoleClaims', N'U') IS NULL
            CREATE TABLE dbo.AspNetRoleClaims (
                Id int IDENTITY NOT NULL CONSTRAINT PK_AspNetRoleClaims PRIMARY KEY,
                RoleId nvarchar(450) NOT NULL,
                ClaimType nvarchar(max) NULL,
                ClaimValue nvarchar(max) NULL,
                CONSTRAINT FK_AspNetRoleClaims_AspNetRoles_RoleId FOREIGN KEY (RoleId)
                    REFERENCES dbo.AspNetRoles(Id) ON DELETE CASCADE
            );
        IF OBJECT_ID(N'dbo.AspNetUserClaims', N'U') IS NULL
            CREATE TABLE dbo.AspNetUserClaims (
                Id int IDENTITY NOT NULL CONSTRAINT PK_AspNetUserClaims PRIMARY KEY,
                UserId nvarchar(450) NOT NULL,
                ClaimType nvarchar(max) NULL,
                ClaimValue nvarchar(max) NULL,
                CONSTRAINT FK_AspNetUserClaims_AspNetUsers_UserId FOREIGN KEY (UserId)
                    REFERENCES dbo.AspNetUsers(Id) ON DELETE CASCADE
            );
        IF OBJECT_ID(N'dbo.AspNetUserLogins', N'U') IS NULL
            CREATE TABLE dbo.AspNetUserLogins (
                LoginProvider nvarchar(450) NOT NULL,
                ProviderKey nvarchar(450) NOT NULL,
                ProviderDisplayName nvarchar(max) NULL,
                UserId nvarchar(450) NOT NULL,
                CONSTRAINT PK_AspNetUserLogins PRIMARY KEY (LoginProvider, ProviderKey),
                CONSTRAINT FK_AspNetUserLogins_AspNetUsers_UserId FOREIGN KEY (UserId)
                    REFERENCES dbo.AspNetUsers(Id) ON DELETE CASCADE
            );
        IF OBJECT_ID(N'dbo.AspNetUserRoles', N'U') IS NULL
            CREATE TABLE dbo.AspNetUserRoles (
                UserId nvarchar(450) NOT NULL,
                RoleId nvarchar(450) NOT NULL,
                CONSTRAINT PK_AspNetUserRoles PRIMARY KEY (UserId, RoleId),
                CONSTRAINT FK_AspNetUserRoles_AspNetUsers_UserId FOREIGN KEY (UserId)
                    REFERENCES dbo.AspNetUsers(Id) ON DELETE CASCADE,
                CONSTRAINT FK_AspNetUserRoles_AspNetRoles_RoleId FOREIGN KEY (RoleId)
                    REFERENCES dbo.AspNetRoles(Id) ON DELETE CASCADE
            );
        IF OBJECT_ID(N'dbo.AspNetUserTokens', N'U') IS NULL
            CREATE TABLE dbo.AspNetUserTokens (
                UserId nvarchar(450) NOT NULL,
                LoginProvider nvarchar(450) NOT NULL,
                Name nvarchar(450) NOT NULL,
                Value nvarchar(max) NULL,
                CONSTRAINT PK_AspNetUserTokens PRIMARY KEY (UserId, LoginProvider, Name),
                CONSTRAINT FK_AspNetUserTokens_AspNetUsers_UserId FOREIGN KEY (UserId)
                    REFERENCES dbo.AspNetUsers(Id) ON DELETE CASCADE
            );

        IF OBJECT_ID(N'dbo.GeneratedVideos', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.GeneratedVideos (
                Id uniqueidentifier NOT NULL CONSTRAINT PK_GeneratedVideos PRIMARY KEY,
                JobId uniqueidentifier NOT NULL,
                OwnerUserId nvarchar(450) NOT NULL,
                OutputFileName nvarchar(100) NOT NULL,
                DurationSeconds float NOT NULL,
                CreatedAt datetime2 NOT NULL,
                CONSTRAINT FK_GeneratedVideos_VideoJobs_JobId FOREIGN KEY (JobId)
                    REFERENCES dbo.VideoJobs(Id) ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IX_GeneratedVideos_JobId ON dbo.GeneratedVideos(JobId);
            CREATE INDEX IX_GeneratedVideos_OwnerUserId_CreatedAt
                ON dbo.GeneratedVideos(OwnerUserId, CreatedAt);
        END;

        IF OBJECT_ID(N'dbo.VideoQuotaReservations', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.VideoQuotaReservations (
                Id uniqueidentifier NOT NULL CONSTRAINT PK_VideoQuotaReservations PRIMARY KEY,
                UserId nvarchar(450) NOT NULL,
                QuotaDate date NOT NULL,
                JobId uniqueidentifier NOT NULL,
                Status nvarchar(20) NOT NULL,
                CreatedAt datetime2 NOT NULL
            );
            CREATE INDEX IX_VideoQuotaReservations_UserId_QuotaDate_Status
                ON dbo.VideoQuotaReservations(UserId, QuotaDate, Status);
        END;

        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_VideoJobs_OwnerUserId_CreatedAt' AND object_id = OBJECT_ID(N'dbo.VideoJobs'))
            CREATE INDEX IX_VideoJobs_OwnerUserId_CreatedAt ON dbo.VideoJobs(OwnerUserId, CreatedAt);

        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_VideoJobs_OwnerUserId_RequestFingerprint' AND object_id = OBJECT_ID(N'dbo.VideoJobs'))
            CREATE UNIQUE INDEX IX_VideoJobs_OwnerUserId_RequestFingerprint
                ON dbo.VideoJobs(OwnerUserId, RequestFingerprint)
                WHERE Status IN (N'Queued', N'Processing', N'Cancelling');
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AspNetRoleClaims_RoleId' AND object_id = OBJECT_ID(N'dbo.AspNetRoleClaims'))
            CREATE INDEX IX_AspNetRoleClaims_RoleId ON dbo.AspNetRoleClaims(RoleId);
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AspNetUserClaims_UserId' AND object_id = OBJECT_ID(N'dbo.AspNetUserClaims'))
            CREATE INDEX IX_AspNetUserClaims_UserId ON dbo.AspNetUserClaims(UserId);
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AspNetUserLogins_UserId' AND object_id = OBJECT_ID(N'dbo.AspNetUserLogins'))
            CREATE INDEX IX_AspNetUserLogins_UserId ON dbo.AspNetUserLogins(UserId);
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AspNetUserRoles_RoleId' AND object_id = OBJECT_ID(N'dbo.AspNetUserRoles'))
            CREATE INDEX IX_AspNetUserRoles_RoleId ON dbo.AspNetUserRoles(RoleId);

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
        await db.Database.ExecuteSqlRawAsync("""
            UPDATE dbo.VideoJobs
            SET Status = N'Failed', CurrentStage = N'Unavailable',
                Error = N'This job belongs to the previous external-provider implementation and cannot be resumed.'
            WHERE OwnerUserId = N'' AND Status IN (N'Queued', N'Processing');
            """);
        await db.Database.MigrateAsync();
    }
    catch (Exception ex)
    {
        logger.LogCritical(ex, "Database schema initialization or migration failed.");
        throw new InvalidOperationException(
            "Could not initialize or migrate the SHIKANE AI database. Check SQL Server availability and schema permissions.",
            ex);
    }
}

app.UseRouting();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment()) { app.UseSwagger(); app.UseSwaggerUI(); }

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

static string UserId(ClaimsPrincipal principal) =>
    principal.FindFirstValue(ClaimTypes.NameIdentifier)
    ?? throw new InvalidOperationException("The authenticated principal has no user identifier.");

app.MapGet("/api/health", () => Results.Ok(new { name = "SHIKANE AI", status = "ok" }))
    .AllowAnonymous();

var api = app.MapGroup("/api").RequireAuthorization();

api.MapGet("/settings", (ILlmProvider llm, IOptions<LlmOptions> o, TavilySearchProvider webSearch) => Results.Ok(new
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

api.MapGet("/conversations", async (string? q, ShikaneDbContext db, ClaimsPrincipal principal) =>
{
    var userId = UserId(principal);
    var conversations = db.Conversations.Where(c => c.OwnerUserId == userId);
    if (!string.IsNullOrWhiteSpace(q))
    {
        var term = q.Trim();
        conversations = conversations.Where(c =>
            c.Title.Contains(term) || c.Messages.Any(m => m.OwnerUserId == userId && m.Content.Contains(term)));
    }

    return await conversations.OrderByDescending(c => c.UpdatedAt)
        .Select(c => new { c.Id, c.Title, c.UpdatedAt, c.IsPinned, c.ProjectId }).ToListAsync();
});

api.MapGet("/projects", async (ShikaneDbContext db, ClaimsPrincipal principal) =>
{
    var userId = UserId(principal);
    return await db.Projects.Where(p => p.OwnerUserId == userId)
        .OrderByDescending(p => p.IsPinned).ThenBy(p => p.Name)
        .Select(p => new { p.Id, p.Name, p.CreatedAt, p.IsPinned }).ToListAsync();
});

api.MapPost("/projects", async (CreateProjectRequest request, ShikaneDbContext db, ClaimsPrincipal principal) =>
{
    var name = request.Name?.Trim();
    if (string.IsNullOrWhiteSpace(name)) return Results.BadRequest(new { error = "Project name is required." });
    if (name.Length > 100) return Results.BadRequest(new { error = "Project name must be 100 characters or fewer." });

    var project = new ShikaneAI.Api.Domain.Project { Name = name, OwnerUserId = UserId(principal) };
    db.Projects.Add(project);
    await db.SaveChangesAsync();
    return Results.Created($"/api/projects/{project.Id}", new { project.Id, project.Name, project.CreatedAt, project.IsPinned });
});

api.MapPut("/projects/{id:guid}/pin", async (
    Guid id,
    PinRequest request,
    ShikaneDbContext db,
    ClaimsPrincipal principal) =>
{
    var userId = UserId(principal);
    var project = await db.Projects.SingleOrDefaultAsync(
        item => item.Id == id && item.OwnerUserId == userId);
    if (project is null) return Results.NotFound();
    project.IsPinned = request.IsPinned;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

api.MapGet("/conversations/{id:guid}", async (
    Guid id,
    ShikaneDbContext db,
    ClaimsPrincipal principal) =>
{
    var userId = UserId(principal);
    var c = await db.Conversations.Where(x => x.Id == id && x.OwnerUserId == userId)
        .Select(x => new
        {
            x.Id, x.Title, x.ProjectId,
            Messages = x.Messages.Where(m => m.OwnerUserId == userId).OrderBy(m => m.CreatedAt)
                .Select(m => new { m.Id, m.Role, m.Content, m.ImageDataUrl, m.CreatedAt })
        }).FirstOrDefaultAsync();
    return c is null ? Results.NotFound() : Results.Ok(c);
});

api.MapDelete("/conversations/{id:guid}", async (
    Guid id,
    ShikaneDbContext db,
    ClaimsPrincipal principal) =>
{
    var userId = UserId(principal);
    var c = await db.Conversations.SingleOrDefaultAsync(
        item => item.Id == id && item.OwnerUserId == userId);
    if (c is null) return Results.NotFound();
    db.Conversations.Remove(c);
    await db.SaveChangesAsync();
    return Results.NoContent();
});

api.MapPut("/conversations/{id:guid}/pin", async (
    Guid id,
    PinRequest request,
    ShikaneDbContext db,
    ClaimsPrincipal principal) =>
{
    var userId = UserId(principal);
    var conversation = await db.Conversations.SingleOrDefaultAsync(
        item => item.Id == id && item.OwnerUserId == userId);
    if (conversation is null) return Results.NotFound();
    conversation.IsPinned = request.IsPinned;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

api.MapPut("/conversations/{id:guid}/project", async (
    Guid id,
    ConversationProjectRequest request,
    ShikaneDbContext db,
    ClaimsPrincipal principal) =>
{
    var userId = UserId(principal);
    var conversation = await db.Conversations.SingleOrDefaultAsync(
        item => item.Id == id && item.OwnerUserId == userId);
    if (conversation is null) return Results.NotFound();
    if (request.ProjectId is { } projectId &&
        !await db.Projects.AnyAsync(p => p.Id == projectId && p.OwnerUserId == userId))
        return Results.NotFound();
    conversation.ProjectId = request.ProjectId;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

// Streams SHIKANE AI's reply as Server-Sent Events: meta -> token* -> done (or error).
api.MapPost("/chat", async (
    ChatRequest req,
    ChatService chat,
    HttpContext ctx,
    CancellationToken ct) =>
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

    try { await foreach (var e in chat.SendAsync(req, UserId(ctx.User), ct)) await Write(e.Type, e.Data); }
    catch (OperationCanceledException) { }
    catch (LlmException ex) { await Write("error", new { message = ex.Message }); }
    catch (WebSearchException ex) { await Write("error", new { message = ex.Message }); }
    catch (KeyNotFoundException ex) { await Write("error", new { message = ex.Message }); }
    catch (ImageInputException ex) { await Write("error", new { message = ex.Message }); }
    catch (ImageGenerationException ex) { await Write("error", new { message = ex.Message }); }
    catch (Exception) { await Write("error", new { message = "SHIKANE AI hit an unexpected problem. Please try again." }); }
    return Results.Empty;
});

app.MapAuthEndpoints();
app.MapVideoEndpoints();

app.Run();

record CreateProjectRequest(string? Name);
record PinRequest(bool IsPinned);
record ConversationProjectRequest(Guid? ProjectId);
