using Microsoft.EntityFrameworkCore;
using ShikaneAI.Api.Domain;

namespace ShikaneAI.Api.Data;

public class ShikaneDbContext(DbContextOptions<ShikaneDbContext> options) : DbContext(options)
{
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Message> Messages => Set<Message>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Conversation>().Property(c => c.Title).HasMaxLength(200);
        b.Entity<Project>().Property(p => p.Name).HasMaxLength(100);
        b.Entity<Message>().Property(m => m.Role).HasMaxLength(20);
        b.Entity<Message>().HasIndex(m => new { m.ConversationId, m.CreatedAt });
        b.Entity<Conversation>()
            .HasOne(c => c.Project).WithMany(p => p.Conversations)
            .HasForeignKey(c => c.ProjectId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Message>()
            .HasOne(m => m.Conversation).WithMany(c => c.Messages)
            .HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
    }
}
