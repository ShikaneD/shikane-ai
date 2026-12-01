namespace ShikaneAI.Api.Domain;

public class Conversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "New conversation";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public bool IsPinned { get; set; }
    public Guid? ProjectId { get; set; }
    public Project? Project { get; set; }
    public List<Message> Messages { get; set; } = new();
}

public class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool IsPinned { get; set; }
    public List<Conversation> Conversations { get; set; } = new();
}

public class Message
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public string Role { get; set; } = "user"; // user | assistant
    public string Content { get; set; } = "";
    public string? ImageDataUrl { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Conversation? Conversation { get; set; }
}
