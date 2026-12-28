using KurumsalSignage.Domain.Training;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class TrainingMediaCleanupJobConfiguration : IEntityTypeConfiguration<TrainingMediaCleanupJob>
{
    public void Configure(EntityTypeBuilder<TrainingMediaCleanupJob> builder)
    {
        builder.ToTable("training_media_cleanup_jobs");

        builder.HasKey(job => job.Id).HasName("pk_training_media_cleanup_jobs");
        builder.Property(job => job.Id).HasColumnName("id");
        builder.Property(job => job.SessionId).HasColumnName("session_id").IsRequired();
        builder.Property(job => job.UserId).HasColumnName("user_id");
        builder.Property(job => job.GrantId).HasColumnName("grant_id");
        builder.Property(job => job.RoomName).HasColumnName("room_name")
            .HasMaxLength(TrainingMediaCleanupJob.RoomNameMaxLength)
            .IsRequired();
        builder.Property(job => job.Identity).HasColumnName("identity")
            .HasMaxLength(TrainingMediaCleanupJob.IdentityMaxLength);
        builder.Property(job => job.Kind).HasColumnName("kind")
            .HasMaxLength(TrainingMediaCleanupJob.KindMaxLength)
            .IsRequired();
        builder.Property(job => job.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
        builder.Property(job => job.Attempts).HasColumnName("attempts").IsRequired();

        builder.HasIndex(job => job.CreatedAtUtc).HasDatabaseName("ix_training_media_cleanup_jobs_created_at_utc");
    }
}
