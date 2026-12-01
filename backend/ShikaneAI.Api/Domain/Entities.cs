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
    public List<Artifact> Artifacts { get; set; } = new();
    public List<ConversationArtifact> ArtifactLinks { get; set; } = new();
}

public class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool IsPinned { get; set; }
    public List<Conversation> Conversations { get; set; } = new();
    public List<Artifact> Artifacts { get; set; } = new();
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

public class VideoJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Prompt { get; set; } = "";
    public string Style { get; set; } = "Cinematic";
    public string AspectRatio { get; set; } = "16:9";
    public string Resolution { get; set; } = "720p";
    public int DurationSeconds { get; set; } = 3;
    public int Width { get; set; } = 1280;
    public int Height { get; set; } = 704;
    public int Seed { get; set; } = -1;
    public string Status { get; set; } = "Queued";
    public string? InputImageDataUrl { get; set; }
    public string? OutputFileName { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class Artifact
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public string Content { get; set; } = "";
    public string ContentType { get; set; } = "markdown";
    public string Category { get; set; } = "Other";
    public string? Language { get; set; }
    public Guid? ProjectId { get; set; }
    public Project? Project { get; set; }
    public Guid? ConversationId { get; set; }
    public Conversation? Conversation { get; set; }
    public Guid? SourceMessageId { get; set; }
    public bool IsPinned { get; set; }
    public bool IsFavourite { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<ArtifactVersion> Versions { get; set; } = new();
    public List<ConversationArtifact> ConversationLinks { get; set; } = new();
}

public class ArtifactVersion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ArtifactId { get; set; }
    public Artifact? Artifact { get; set; }
    public int VersionNumber { get; set; }
    public string Title { get; set; } = "";
    public string Content { get; set; } = "";
    public string ContentType { get; set; } = "markdown";
    public string Category { get; set; } = "Other";
    public string? Language { get; set; }
    public Guid? ProjectId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ConversationArtifact
{
    public Guid ConversationId { get; set; }
    public Conversation? Conversation { get; set; }
    public Guid ArtifactId { get; set; }
    public Artifact? Artifact { get; set; }
    public DateTime AttachedAt { get; set; } = DateTime.UtcNow;
}
