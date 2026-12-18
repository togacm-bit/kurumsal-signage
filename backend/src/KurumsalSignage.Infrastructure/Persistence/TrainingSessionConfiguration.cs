using KurumsalSignage.Domain.Training;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class TrainingSessionConfiguration : IEntityTypeConfiguration<TrainingSession>
{
    public void Configure(EntityTypeBuilder<TrainingSession> builder)
    {
        builder.ToTable("training_sessions");

        builder.HasKey(session => session.Id).HasName("pk_training_sessions");
        builder.Property(session => session.Id).HasColumnName("id");
        builder.Property(session => session.Title).HasColumnName("title")
            .HasMaxLength(TrainingSession.TitleMaxLength)
            .IsRequired();
        builder.Property(session => session.Description).HasColumnName("description")
            .HasMaxLength(TrainingSession.DescriptionMaxLength);
        builder.Property(session => session.StartedAtUtc).HasColumnName("started_at_utc").IsRequired();
        builder.Property(session => session.EndedAtUtc).HasColumnName("ended_at_utc");

        // Aynı anda en fazla bir aktif oturum (R-1): ended_at_utc IS NULL satırları için benzersizlik.
        // NULLS NOT DISTINCT (B-16): varsayılan NULLS DISTINCT ile PostgreSQL birden çok NULL satıra izin verir.
        builder.HasIndex(session => session.EndedAtUtc)
            .IsUnique()
            .HasFilter("ended_at_utc IS NULL")
            .AreNullsDistinct(false)
            .HasDatabaseName("ux_training_sessions_single_active");

        builder.OwnsMany(session => session.Equipment, equipment =>
        {
            equipment.ToTable("training_session_equipment");
            equipment.WithOwner().HasForeignKey(entry => entry.SessionId)
                .HasConstraintName("fk_training_session_equipment_sessions");
            equipment.HasKey(entry => new { entry.SessionId, entry.EquipmentId })
                .HasName("pk_training_session_equipment");
            equipment.Property(entry => entry.SessionId).HasColumnName("session_id");
            equipment.Property(entry => entry.EquipmentId).HasColumnName("equipment_id")
                .HasMaxLength(TrainingSession.EquipmentIdMaxLength)
                .IsRequired();
        });
    }
}
