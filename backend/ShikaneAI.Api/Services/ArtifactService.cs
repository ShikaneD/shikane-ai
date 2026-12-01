using Microsoft.EntityFrameworkCore;
using ShikaneAI.Api.Data;
using ShikaneAI.Api.Domain;

namespace ShikaneAI.Api.Services;

public static class ArtifactCategories
{
    public static readonly string[] All =
    [
        "Documents and reports",
        "Source code and programming scripts",
        "Business proposals and plans",
        "Research and analysis",
        "Video scripts and storyboards",
        "Image-generation prompts",
        "Creative writing",
        "Technical documentation",
        "Other"
    ];

    public static bool IsValid(string? category) => category is not null && All.Contains(category, StringComparer.Ordinal);
}

public sealed class ArtifactValidationException(string message) : Exception(message);

public sealed record ArtifactDraft(
    string? Title,
    string? Content,
    string? ContentType,
    string? Category,
    string? Language,
    Guid? ProjectId);

public sealed record CreateArtifactRequest(
    string? Title,
    string? Content,
    string? ContentType,
    string? Category,
    string? Language,
    Guid? ProjectId);

public sealed record CreateArtifactFromMessageRequest(
    string? Title,
    string? Content,
    string? ContentType,
    string? Category,
    string? Language);

public sealed record ArtifactListItem(
    Guid Id,
    string Title,
    string ContentPreview,
    string ContentType,
    string Category,
    string? Language,
    Guid? ProjectId,
    string? ProjectName,
    Guid? ConversationId,
    string? ConversationTitle,
    bool IsPinned,
    bool IsFavourite,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record ArtifactDetails(
    Guid Id,
    string Title,
    string Content,
    string ContentType,
    string Category,
    string? Language,
    Guid? ProjectId,
    string? ProjectName,
    Guid? ConversationId,
    string? ConversationTitle,
    Guid? SourceMessageId,
    bool IsPinned,
    bool IsFavourite,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record ArtifactVersionDetails(
    Guid Id,
    int VersionNumber,
    string Title,
    string Content,
    string ContentType,
    string Category,
    string? Language,
    Guid? ProjectId,
    DateTime CreatedAt);

public sealed record ArtifactResponseCandidate(
    Guid MessageId,
    Guid ConversationId,
    string ConversationTitle,
    string ContentPreview,
    DateTime CreatedAt,
    bool HasSavedArtifact);

public class ArtifactService(ShikaneDbContext db)
{
    private const int MaxTitleLength = 200;
    private const int MaxContentLength = 1_000_000;
    private sealed record ValidatedArtifactDraft(
        string Title,
        string Content,
        string ContentType,
        string Category,
        string? Language,
        Guid? ProjectId);

    public async Task<IReadOnlyList<ArtifactListItem>> ListAsync(
        string? search,
        string? category,
        Guid? projectId,
        string? sortBy,
        bool pinnedOnly,
        bool favouritesOnly,
        CancellationToken cancellationToken)
    {
        var query = db.Artifacts.AsNoTracking()
            .Include(artifact => artifact.Project)
            .Include(artifact => artifact.Conversation)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(artifact => artifact.Title.Contains(term) || artifact.Content.Contains(term));
        }
        if (!string.IsNullOrWhiteSpace(category))
        {
            if (!ArtifactCategories.IsValid(category))
                throw new ArtifactValidationException("Choose a supported artifact category.");
            query = query.Where(artifact => artifact.Category == category);
        }
        if (projectId is not null) query = query.Where(artifact => artifact.ProjectId == projectId);
        if (pinnedOnly) query = query.Where(artifact => artifact.IsPinned);
        if (favouritesOnly) query = query.Where(artifact => artifact.IsFavourite);

        var ordered = sortBy == "createdAt"
            ? query.OrderByDescending(artifact => artifact.CreatedAt)
            : query.OrderByDescending(artifact => artifact.UpdatedAt);

        return await ordered.Take(200)
            .Select(artifact => new ArtifactListItem(
                artifact.Id,
                artifact.Title,
                artifact.Content.Length > 300 ? artifact.Content.Substring(0, 300) : artifact.Content,
                artifact.ContentType,
                artifact.Category,
                artifact.Language,
                artifact.ProjectId,
                artifact.Project == null ? null : artifact.Project.Name,
                artifact.ConversationId,
                artifact.Conversation == null ? null : artifact.Conversation.Title,
                artifact.IsPinned,
                artifact.IsFavourite,
                artifact.CreatedAt,
                artifact.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<ArtifactDetails?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var artifact = await db.Artifacts.AsNoTracking()
            .Include(item => item.Project)
            .Include(item => item.Conversation)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        return artifact is null ? null : ToDetails(artifact);
    }

    public async Task<ArtifactDetails> CreateAsync(CreateArtifactRequest request, CancellationToken cancellationToken)
    {
        var draft = Validate(new ArtifactDraft(
            request.Title, request.Content, request.ContentType, request.Category, request.Language, request.ProjectId));
        await ValidateProjectAsync(draft.ProjectId, cancellationToken);

        var artifact = new Artifact
        {
            Title = draft.Title,
            Content = draft.Content,
            ContentType = draft.ContentType,
            Category = draft.Category,
            Language = draft.Language,
            ProjectId = draft.ProjectId
        };
        db.Artifacts.Add(artifact);
        db.ArtifactVersions.Add(CreateVersion(artifact, 1));
        await db.SaveChangesAsync(cancellationToken);
        return (await GetAsync(artifact.Id, cancellationToken))!;
    }

    public async Task<ArtifactDetails?> CreateFromMessageAsync(
        Guid messageId,
        CreateArtifactFromMessageRequest request,
        CancellationToken cancellationToken)
    {
        var message = await db.Messages.Include(item => item.Conversation)
            .SingleOrDefaultAsync(item => item.Id == messageId && item.Role == "assistant", cancellationToken);
        if (message is null) return null;

        var content = request.Content ?? message.Content;
        var title = string.IsNullOrWhiteSpace(request.Title)
            ? DeriveTitle(content)
            : request.Title;
        var draft = Validate(new ArtifactDraft(
            title,
            content,
            request.ContentType ?? "markdown",
            request.Category ?? "Other",
            request.Language,
            message.Conversation?.ProjectId));

        var artifact = new Artifact
        {
            Title = draft.Title,
            Content = draft.Content,
            ContentType = draft.ContentType,
            Category = draft.Category,
            Language = draft.Language,
            ProjectId = draft.ProjectId,
            ConversationId = message.ConversationId,
            SourceMessageId = message.Id
        };
        db.Artifacts.Add(artifact);
        db.ArtifactVersions.Add(CreateVersion(artifact, 1));
        await db.SaveChangesAsync(cancellationToken);
        return (await GetAsync(artifact.Id, cancellationToken))!;
    }

    public async Task<ArtifactDetails?> UpdateAsync(
        Guid id,
        ArtifactDraft request,
        CancellationToken cancellationToken)
    {
        var artifact = await db.Artifacts.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (artifact is null) return null;
        var draft = Validate(request);
        await ValidateProjectAsync(draft.ProjectId, cancellationToken);

        if (IsSameDraft(artifact, draft))
            return (await GetAsync(id, cancellationToken))!;

        artifact.Title = draft.Title;
        artifact.Content = draft.Content;
        artifact.ContentType = draft.ContentType;
        artifact.Category = draft.Category;
        artifact.Language = draft.Language;
        artifact.ProjectId = draft.ProjectId;
        artifact.UpdatedAt = DateTime.UtcNow;

        var latestVersion = await db.ArtifactVersions
            .Where(version => version.ArtifactId == artifact.Id)
            .Select(version => (int?)version.VersionNumber)
            .MaxAsync(cancellationToken) ?? 0;
        db.ArtifactVersions.Add(CreateVersion(artifact, latestVersion + 1));
        await db.SaveChangesAsync(cancellationToken);
        return (await GetAsync(id, cancellationToken))!;
    }

    public async Task<ArtifactDetails?> DuplicateAsync(Guid id, CancellationToken cancellationToken)
    {
        var source = await db.Artifacts.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (source is null) return null;

        var duplicate = new Artifact
        {
            Title = LimitTitle($"Copy of {source.Title}"),
            Content = source.Content,
            ContentType = source.ContentType,
            Category = source.Category,
            Language = source.Language,
            ProjectId = source.ProjectId,
            ConversationId = source.ConversationId,
            SourceMessageId = source.SourceMessageId
        };
        db.Artifacts.Add(duplicate);
        db.ArtifactVersions.Add(CreateVersion(duplicate, 1));
        await db.SaveChangesAsync(cancellationToken);
        return (await GetAsync(duplicate.Id, cancellationToken))!;
    }

    public async Task<ArtifactDetails?> SetFlagsAsync(
        Guid id,
        bool isPinned,
        bool isFavourite,
        CancellationToken cancellationToken)
    {
        var artifact = await db.Artifacts.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (artifact is null) return null;
        if (artifact.IsPinned != isPinned || artifact.IsFavourite != isFavourite)
        {
            artifact.IsPinned = isPinned;
            artifact.IsFavourite = isFavourite;
            artifact.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
        return (await GetAsync(id, cancellationToken))!;
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var artifact = await db.Artifacts.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (artifact is null) return false;
        db.Artifacts.Remove(artifact);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<ArtifactVersionDetails>?> VersionsAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!await db.Artifacts.AnyAsync(artifact => artifact.Id == id, cancellationToken)) return null;
        return await db.ArtifactVersions.AsNoTracking()
            .Where(version => version.ArtifactId == id)
            .OrderByDescending(version => version.VersionNumber)
            .Select(version => new ArtifactVersionDetails(
                version.Id, version.VersionNumber, version.Title, version.Content, version.ContentType,
                version.Category, version.Language, version.ProjectId, version.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<ArtifactDetails?> RestoreVersionAsync(
        Guid id,
        int versionNumber,
        CancellationToken cancellationToken)
    {
        var version = await db.ArtifactVersions.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ArtifactId == id && item.VersionNumber == versionNumber, cancellationToken);
        if (version is null) return null;

        var projectId = version.ProjectId is { } savedProjectId &&
            await db.Projects.AnyAsync(project => project.Id == savedProjectId, cancellationToken)
                ? version.ProjectId
                : null;
        return await UpdateAsync(id, new ArtifactDraft(
            version.Title,
            version.Content,
            version.ContentType,
            version.Category,
            version.Language,
            projectId), cancellationToken);
    }

    public async Task<IReadOnlyList<ArtifactResponseCandidate>> ResponseCandidatesAsync(
        string? search,
        Guid? projectId,
        CancellationToken cancellationToken)
    {
        var query = db.Messages.AsNoTracking()
            .Where(message => message.Role == "assistant")
            .Where(message => message.Conversation != null);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(message => message.Content.Contains(term) || message.Conversation!.Title.Contains(term));
        }
        if (projectId is not null)
            query = query.Where(message => message.Conversation!.ProjectId == projectId);

        return await query.OrderByDescending(message => message.CreatedAt).Take(30)
            .Select(message => new ArtifactResponseCandidate(
                message.Id,
                message.ConversationId,
                message.Conversation!.Title,
                message.Content.Length > 300 ? message.Content.Substring(0, 300) : message.Content,
                message.CreatedAt,
                db.Artifacts.Any(artifact => artifact.SourceMessageId == message.Id)))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> AttachToConversationAsync(
        Guid conversationId,
        Guid artifactId,
        CancellationToken cancellationToken)
    {
        if (!await db.Conversations.AnyAsync(item => item.Id == conversationId, cancellationToken) ||
            !await db.Artifacts.AnyAsync(item => item.Id == artifactId, cancellationToken))
            return false;

        var existing = await db.ConversationArtifacts.FindAsync([conversationId, artifactId], cancellationToken);
        if (existing is null)
        {
            var count = await db.ConversationArtifacts.CountAsync(
                link => link.ConversationId == conversationId, cancellationToken);
            if (count >= 3)
                throw new ArtifactValidationException("A conversation can use up to 3 attached artifacts at a time.");
            db.ConversationArtifacts.Add(new ConversationArtifact
            {
                ConversationId = conversationId,
                ArtifactId = artifactId
            });
            await db.SaveChangesAsync(cancellationToken);
        }
        return true;
    }

    public async Task<bool> DetachFromConversationAsync(
        Guid conversationId,
        Guid artifactId,
        CancellationToken cancellationToken)
    {
        var link = await db.ConversationArtifacts.FindAsync([conversationId, artifactId], cancellationToken);
        if (link is null) return false;
        db.ConversationArtifacts.Remove(link);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task ValidateProjectAsync(Guid? projectId, CancellationToken cancellationToken)
    {
        if (projectId is { } id && !await db.Projects.AnyAsync(project => project.Id == id, cancellationToken))
            throw new ArtifactValidationException("The selected project does not exist.");
    }

    private static ValidatedArtifactDraft Validate(ArtifactDraft draft)
    {
        var title = draft.Title?.Trim();
        if (string.IsNullOrWhiteSpace(title))
            throw new ArtifactValidationException("Artifact title is required.");
        if (title.Length > MaxTitleLength)
            throw new ArtifactValidationException($"Artifact title must be {MaxTitleLength} characters or fewer.");
        var content = draft.Content;
        if (content is null)
            throw new ArtifactValidationException("Artifact content is required.");
        if (content.Length > MaxContentLength)
            throw new ArtifactValidationException("Artifact content must be 1 MB or smaller.");
        if (!ArtifactCategories.IsValid(draft.Category))
            throw new ArtifactValidationException("Choose a supported artifact category.");

        var contentType = draft.ContentType?.Trim().ToLowerInvariant();
        if (contentType is not ("markdown" or "text" or "code"))
            throw new ArtifactValidationException("Choose Markdown, plain text, or code content.");

        var language = string.IsNullOrWhiteSpace(draft.Language) ? null : draft.Language.Trim();
        if (language is { Length: > 40 } ||
            language?.Any(character => !char.IsLetterOrDigit(character) && !"#+.-_".Contains(character)) == true)
            throw new ArtifactValidationException("Language must be 40 characters or fewer and contain only letters, numbers, or # + . - _.");

        return new ValidatedArtifactDraft(title, content, contentType!, draft.Category!, language, draft.ProjectId);
    }

    private static bool IsSameDraft(Artifact artifact, ValidatedArtifactDraft draft) =>
        artifact.Title == draft.Title &&
        artifact.Content == draft.Content &&
        artifact.ContentType == draft.ContentType &&
        artifact.Category == draft.Category &&
        artifact.Language == draft.Language &&
        artifact.ProjectId == draft.ProjectId;

    private static ArtifactVersion CreateVersion(Artifact artifact, int versionNumber) => new()
    {
        ArtifactId = artifact.Id,
        VersionNumber = versionNumber,
        Title = artifact.Title,
        Content = artifact.Content,
        ContentType = artifact.ContentType,
        Category = artifact.Category,
        Language = artifact.Language,
        ProjectId = artifact.ProjectId,
        CreatedAt = DateTime.UtcNow
    };

    private static string DeriveTitle(string content)
    {
        var title = content.Split('\n', 2)[0].Trim().TrimStart('#', ' ', '\t');
        return LimitTitle(string.IsNullOrWhiteSpace(title) ? "Saved AI response" : title);
    }

    private static string LimitTitle(string title) =>
        title.Length <= MaxTitleLength ? title : title[..MaxTitleLength];

    private static ArtifactDetails ToDetails(Artifact artifact) => new(
        artifact.Id,
        artifact.Title,
        artifact.Content,
        artifact.ContentType,
        artifact.Category,
        artifact.Language,
        artifact.ProjectId,
        artifact.Project == null ? null : artifact.Project.Name,
        artifact.ConversationId,
        artifact.Conversation == null ? null : artifact.Conversation.Title,
        artifact.SourceMessageId,
        artifact.IsPinned,
        artifact.IsFavourite,
        artifact.CreatedAt,
        artifact.UpdatedAt);
}
