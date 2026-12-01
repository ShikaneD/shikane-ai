using Microsoft.EntityFrameworkCore;
using ShikaneAI.Api.Domain;

namespace ShikaneAI.Api.Data;

public class ShikaneDbContext(DbContextOptions<ShikaneDbContext> options) : DbContext(options)
{
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<VideoJob> VideoJobs => Set<VideoJob>();
    public DbSet<Artifact> Artifacts => Set<Artifact>();
    public DbSet<ArtifactVersion> ArtifactVersions => Set<ArtifactVersion>();
    public DbSet<ConversationArtifact> ConversationArtifacts => Set<ConversationArtifact>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Conversation>().Property(c => c.Title).HasMaxLength(200);
        b.Entity<Project>().Property(p => p.Name).HasMaxLength(100);
        b.Entity<Message>().Property(m => m.Role).HasMaxLength(20);
        b.Entity<Message>().HasIndex(m => new { m.ConversationId, m.CreatedAt });
        b.Entity<VideoJob>().Property(v => v.Style).HasMaxLength(40);
        b.Entity<VideoJob>().Property(v => v.AspectRatio).HasMaxLength(20);
        b.Entity<VideoJob>().Property(v => v.Resolution).HasMaxLength(20);
        b.Entity<VideoJob>().Property(v => v.Status).HasMaxLength(20);
        b.Entity<VideoJob>().Property(v => v.OutputFileName).HasMaxLength(100);
        b.Entity<VideoJob>().Property(v => v.Error).HasMaxLength(2000);
        b.Entity<VideoJob>().HasIndex(v => v.CreatedAt);
        b.Entity<Artifact>().Property(a => a.Title).HasMaxLength(200);
        b.Entity<Artifact>().Property(a => a.ContentType).HasMaxLength(40);
        b.Entity<Artifact>().Property(a => a.Category).HasMaxLength(80);
        b.Entity<Artifact>().Property(a => a.Language).HasMaxLength(40);
        b.Entity<Artifact>().HasIndex(a => new { a.Category, a.UpdatedAt });
        b.Entity<Artifact>().HasIndex(a => a.ProjectId);
        b.Entity<Artifact>().HasIndex(a => a.ConversationId);
        b.Entity<Artifact>().HasIndex(a => a.SourceMessageId);
        b.Entity<ArtifactVersion>().Property(v => v.Title).HasMaxLength(200);
        b.Entity<ArtifactVersion>().Property(v => v.ContentType).HasMaxLength(40);
        b.Entity<ArtifactVersion>().Property(v => v.Category).HasMaxLength(80);
        b.Entity<ArtifactVersion>().Property(v => v.Language).HasMaxLength(40);
        b.Entity<ArtifactVersion>().HasIndex(v => new { v.ArtifactId, v.VersionNumber }).IsUnique();
        b.Entity<ConversationArtifact>().HasKey(link => new { link.ConversationId, link.ArtifactId });
        b.Entity<ConversationArtifact>().HasIndex(link => link.ArtifactId);
        b.Entity<Conversation>()
            .HasOne(c => c.Project).WithMany(p => p.Conversations)
            .HasForeignKey(c => c.ProjectId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Message>()
            .HasOne(m => m.Conversation).WithMany(c => c.Messages)
            .HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Artifact>()
            .HasOne(a => a.Project).WithMany(p => p.Artifacts)
            .HasForeignKey(a => a.ProjectId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Artifact>()
            .HasOne(a => a.Conversation).WithMany(c => c.Artifacts)
            .HasForeignKey(a => a.ConversationId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<ArtifactVersion>()
            .HasOne(v => v.Artifact).WithMany(a => a.Versions)
            .HasForeignKey(v => v.ArtifactId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<ConversationArtifact>()
            .HasOne(link => link.Conversation).WithMany(c => c.ArtifactLinks)
            .HasForeignKey(link => link.ConversationId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<ConversationArtifact>()
            .HasOne(link => link.Artifact).WithMany(a => a.ConversationLinks)
            .HasForeignKey(link => link.ArtifactId).OnDelete(DeleteBehavior.Cascade);
    }
}
