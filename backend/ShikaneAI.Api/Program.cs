using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShikaneAI.Api.Data;
using ShikaneAI.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<LlmOptions>(builder.Configuration.GetSection("Llm"));
builder.Services.Configure<TavilyOptions>(builder.Configuration.GetSection("Tavily"));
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

app.MapGet("/api/artifacts", async (ShikaneDbContext db) =>
    await db.Messages.Where(m => m.Role == "assistant")
        .OrderByDescending(m => m.CreatedAt)
        .Select(m => new { m.Id, m.ConversationId, ConversationTitle = m.Conversation!.Title, m.Content, m.CreatedAt })
        .ToListAsync());

app.MapGet("/api/conversations/{id:guid}", async (Guid id, ShikaneDbContext db) =>
{
    var c = await db.Conversations.Where(x => x.Id == id)
        .Select(x => new
        {
            x.Id, x.Title, x.ProjectId,
            Messages = x.Messages.OrderBy(m => m.CreatedAt)
                .Select(m => new { m.Id, m.Role, m.Content, m.ImageDataUrl, m.CreatedAt })
        }).FirstOrDefaultAsync();
    return c is null ? Results.NotFound() : Results.Ok(c);
});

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
    catch (Exception) { await Write("error", new { message = "SHIKANE AI hit an unexpected problem. Please try again." }); }
    return Results.Empty;
});

app.Run();

record CreateProjectRequest(string? Name);
record PinRequest(bool IsPinned);
record ConversationProjectRequest(Guid? ProjectId);
