using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using ShikaneAI.Api.Domain;

namespace ShikaneAI.Api.Data;

public class ShikaneDbContext(DbContextOptions<ShikaneDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<VideoJob> VideoJobs => Set<VideoJob>();
    public DbSet<GeneratedVideo> GeneratedVideos => Set<GeneratedVideo>();
    public DbSet<VideoQuotaReservation> VideoQuotaReservations => Set<VideoQuotaReservation>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.Entity<Conversation>().Property(c => c.Title).HasMaxLength(200);
        b.Entity<Conversation>().Property(c => c.OwnerUserId).HasMaxLength(450);
        b.Entity<Conversation>().HasIndex(c => c.OwnerUserId);
        b.Entity<Project>().Property(p => p.Name).HasMaxLength(100);
        b.Entity<Project>().Property(p => p.OwnerUserId).HasMaxLength(450);
        b.Entity<Project>().HasIndex(p => p.OwnerUserId);
        b.Entity<Message>().Property(m => m.Role).HasMaxLength(20);
        b.Entity<Message>().Property(m => m.OwnerUserId).HasMaxLength(450);
        b.Entity<Message>().HasIndex(m => new { m.ConversationId, m.CreatedAt });
        b.Entity<Message>().HasIndex(m => m.OwnerUserId);
        b.Entity<VideoJob>().Property(v => v.Style).HasMaxLength(40);
        b.Entity<VideoJob>().Property(v => v.AspectRatio).HasMaxLength(20);
        b.Entity<VideoJob>().Property(v => v.Resolution).HasMaxLength(20);
        b.Entity<VideoJob>().Property(v => v.Status).HasMaxLength(20);
        b.Entity<VideoJob>().Property(v => v.OwnerUserId).HasMaxLength(450);
        b.Entity<VideoJob>().Property(v => v.CurrentStage).HasMaxLength(100);
        b.Entity<VideoJob>().Property(v => v.RequestFingerprint).HasMaxLength(64);
        b.Entity<VideoJob>().Property(v => v.OutputFileName).HasMaxLength(100);
        b.Entity<VideoJob>().Property(v => v.Error).HasMaxLength(2000);
        b.Entity<VideoJob>().HasIndex(v => v.CreatedAt);
        b.Entity<VideoJob>().HasIndex(v => new { v.OwnerUserId, v.RequestFingerprint })
            .IsUnique().HasFilter("[Status] IN (N'Queued', N'Processing', N'Cancelling')");
        b.Entity<VideoJob>().HasIndex(v => new { v.OwnerUserId, v.CreatedAt });
        b.Entity<GeneratedVideo>().Property(v => v.OwnerUserId).HasMaxLength(450);
        b.Entity<GeneratedVideo>().Property(v => v.OutputFileName).HasMaxLength(100);
        b.Entity<GeneratedVideo>().HasIndex(v => v.JobId).IsUnique();
        b.Entity<GeneratedVideo>().HasIndex(v => new { v.OwnerUserId, v.CreatedAt });
        b.Entity<VideoQuotaReservation>().Property(v => v.UserId).HasMaxLength(450);
        b.Entity<VideoQuotaReservation>().Property(v => v.Status).HasMaxLength(20);
        b.Entity<VideoQuotaReservation>().HasIndex(v => new { v.UserId, v.QuotaDate, v.Status });
        b.Entity<GeneratedVideo>()
            .HasOne(v => v.Job).WithOne(v => v.Video)
            .HasForeignKey<GeneratedVideo>(v => v.JobId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Conversation>().HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(c => c.OwnerUserId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Project>().HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(p => p.OwnerUserId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Message>().HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(m => m.OwnerUserId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Conversation>()
            .HasOne(c => c.Project).WithMany(p => p.Conversations)
            .HasForeignKey(c => c.ProjectId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Message>()
            .HasOne(m => m.Conversation).WithMany(c => c.Messages)
            .HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
    }
}
