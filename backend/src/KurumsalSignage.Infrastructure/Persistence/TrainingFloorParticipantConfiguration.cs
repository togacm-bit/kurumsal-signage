using KurumsalSignage.Domain.Training;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class TrainingFloorParticipantConfiguration : IEntityTypeConfiguration<TrainingFloorParticipant>
{
    public void Configure(EntityTypeBuilder<TrainingFloorParticipant> builder)
    {
        builder.ToTable("training_floor_participants");

        builder.HasKey(entry => new { entry.SessionId, entry.UserId })
            .HasName("pk_training_floor_participants");
        builder.Property(entry => entry.SessionId).HasColumnName("session_id");
        builder.Property(entry => entry.UserId).HasColumnName("user_id");
        builder.Property(entry => entry.DisplayName).HasColumnName("display_name")
            .HasMaxLength(TrainingFloorParticipant.DisplayNameMaxLength)
            .IsRequired();
        builder.Property(entry => entry.State).HasColumnName("state")
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(entry => entry.GrantId).HasColumnName("grant_id");
        builder.Property(entry => entry.RequestedAtUtc).HasColumnName("requested_at_utc").IsRequired();
        builder.Property(entry => entry.GrantedAtUtc).HasColumnName("granted_at_utc");

        builder.HasOne<TrainingSession>()
            .WithMany()
            .HasForeignKey(entry => entry.SessionId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_training_floor_participants_sessions");

        builder.HasOne<KurumsalSignage.Domain.Identity.User>()
            .WithMany()
            .HasForeignKey(entry => entry.UserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_training_floor_participants_users");
    }
}
