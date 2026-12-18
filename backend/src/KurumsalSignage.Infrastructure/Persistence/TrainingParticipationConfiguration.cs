using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Training;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class TrainingParticipationConfiguration : IEntityTypeConfiguration<TrainingParticipation>
{
    public void Configure(EntityTypeBuilder<TrainingParticipation> builder)
    {
        builder.ToTable("training_participations");

        builder.HasKey(participation => participation.Id).HasName("pk_training_participations");
        builder.Property(participation => participation.Id).HasColumnName("id");
        builder.Property(participation => participation.SessionId).HasColumnName("session_id").IsRequired();
        builder.Property(participation => participation.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(participation => participation.DisplayName).HasColumnName("display_name")
            .HasMaxLength(TrainingParticipation.DisplayNameMaxLength)
            .IsRequired();
        builder.Property(participation => participation.JoinedAtUtc).HasColumnName("joined_at_utc").IsRequired();
        builder.Property(participation => participation.LeftAtUtc).HasColumnName("left_at_utc");

        // Bir kullanıcı bir oturuma yalnız bir kez katılır (R-3).
        builder.HasIndex(participation => new { participation.SessionId, participation.UserId })
            .IsUnique()
            .HasDatabaseName("ux_training_participations_session_user");

        builder.HasOne(participation => participation.Session)
            .WithMany()
            .HasForeignKey(participation => participation.SessionId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_training_participations_sessions");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(participation => participation.UserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_training_participations_users");
    }
}
