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
    configured = !string.IsNullOrWhiteSpace(o.Value.ApiKey),
    webSearchConfigured = webSearch.IsConfigured
}));

app.MapGet("/api/conversations", async (ShikaneDbContext db) =>
    await db.Conversations.OrderByDescending(c => c.UpdatedAt)
        .Select(c => new { c.Id, c.Title, c.UpdatedAt }).ToListAsync());

app.MapGet("/api/conversations/{id:guid}", async (Guid id, ShikaneDbContext db) =>
{
    var c = await db.Conversations.Where(x => x.Id == id)
        .Select(x => new
        {
            x.Id, x.Title,
            Messages = x.Messages.OrderBy(m => m.CreatedAt).Select(m => new { m.Id, m.Role, m.Content, m.CreatedAt })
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

// Streams SHIKANE AI's reply as Server-Sent Events: meta -> token* -> done (or error).
app.MapPost("/api/chat", async (ChatRequest req, ChatService chat, HttpContext ctx, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(req.Message))
        return Results.BadRequest(new { error = "Message is required." });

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
    catch (Exception) { await Write("error", new { message = "SHIKANE AI hit an unexpected problem. Please try again." }); }
    return Results.Empty;
});

app.Run();
