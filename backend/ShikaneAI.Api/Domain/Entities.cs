namespace ShikaneAI.Api.Domain;

public class ApplicationUser : Microsoft.AspNetCore.Identity.IdentityUser
{
}

public class Conversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string? OwnerUserId { get; set; }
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
    public string? OwnerUserId { get; set; }
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool IsPinned { get; set; }
    public List<Conversation> Conversations { get; set; } = new();
}

public class Message
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string? OwnerUserId { get; set; }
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
    public string OwnerUserId { get; set; } = "";
    public string Prompt { get; set; } = "";
    public string Style { get; set; } = "Cinematic";
    public string AspectRatio { get; set; } = "16:9";
    public string Resolution { get; set; } = "720p";
    public int DurationSeconds { get; set; } = 3;
    public int Width { get; set; } = 1280;
    public int Height { get; set; } = 704;
    public int Seed { get; set; } = -1;
    public string Status { get; set; } = "Queued";
    public int Progress { get; set; }
    public string CurrentStage { get; set; } = "Queued";
    public string RequestFingerprint { get; set; } = "";
    public bool NarrationEnabled { get; set; }
    public bool SubtitlesEnabled { get; set; }
    public string? InputImageDataUrl { get; set; }
    public string? OutputFileName { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public GeneratedVideo? Video { get; set; }
}

public class GeneratedVideo
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid JobId { get; set; }
    public VideoJob? Job { get; set; }
    public string OwnerUserId { get; set; } = "";
    public string OutputFileName { get; set; } = "";
    public double DurationSeconds { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class VideoQuotaReservation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = "";
    public DateOnly QuotaDate { get; set; }
    public Guid JobId { get; set; }
    public string Status { get; set; } = "Reserved";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
