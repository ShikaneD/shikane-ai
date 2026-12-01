using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShikaneAI.Api.Data;
using ShikaneAI.Api.Domain;

namespace ShikaneAI.Api.Services;

public record ChatRequest(Guid? ConversationId, string? Message);
public record ChatEvent(string Type, object Data);

/// <summary>SHIKANE AI itself: owns conversations, context and the system prompt; uses ILlmProvider for generation.</summary>
public class ChatService(ShikaneDbContext db, ILlmProvider llm, IOptions<LlmOptions> options)
{
    public async IAsyncEnumerable<ChatEvent> SendAsync(ChatRequest req, [EnumeratorCancellation] CancellationToken ct)
    {
        var text = req.Message!.Trim();

        Conversation conv;
        if (req.ConversationId is { } id)
            conv = await db.Conversations.FindAsync([id], ct) ?? throw new KeyNotFoundException("Conversation not found.");
        else
        {
            conv = new Conversation { Title = text.Length <= 48 ? text : text[..48].TrimEnd() + "…" };
            db.Conversations.Add(conv);
        }

        db.Messages.Add(new Message { ConversationId = conv.Id, Role = "user", Content = text });
        conv.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        yield return new ChatEvent("meta", new { conversationId = conv.Id, title = conv.Title });

        var history = await db.Messages.Where(m => m.ConversationId == conv.Id)
            .OrderByDescending(m => m.CreatedAt).Take(options.Value.MaxHistoryMessages).ToListAsync(ct);
        history.Reverse();

        var turns = new List<ChatTurn> { new("system", SystemPrompt.Build(llm.ProviderName)) };
        turns.AddRange(history.Select(m => new ChatTurn(m.Role, m.Content)));

        var reply = new StringBuilder();
        await foreach (var token in llm.StreamAsync(turns, ct))
        {
            reply.Append(token);
            yield return new ChatEvent("token", new { text = token });
        }

        db.Messages.Add(new Message { ConversationId = conv.Id, Role = "assistant", Content = reply.ToString() });
        conv.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(CancellationToken.None);

        yield return new ChatEvent("done", new { });
    }
}
