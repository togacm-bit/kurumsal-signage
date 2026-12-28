using KurumsalSignage.Domain.Signage;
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
        builder.Property(session => session.CurrentPresentationPosition)
            .HasColumnName("current_presentation_position");
        builder.Property(session => session.MediaChannelOpen)
            .HasColumnName("media_channel_open")
            .HasDefaultValue(false)
            .IsRequired();

        // İyimser eşzamanlılık (spec 0018 R-3): PostgreSQL sistem kolonu xmin satır sürümüdür.
        builder.Property<uint>("xmin").IsRowVersion();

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

        builder.OwnsMany(session => session.PresentationItems, items =>
        {
            items.ToTable("training_session_presentation_items");
            items.WithOwner().HasForeignKey(item => item.SessionId)
                .HasConstraintName("fk_training_presentation_items_sessions");
            items.HasKey(item => new { item.SessionId, item.Position })
                .HasName("pk_training_session_presentation_items");
            items.Property(item => item.SessionId).HasColumnName("session_id");
            items.Property(item => item.Position).HasColumnName("position").ValueGeneratedNever();
            items.Property(item => item.SourceContentId).HasColumnName("source_content_id").IsRequired();
            items.Property(item => item.Type).HasColumnName("type")
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();
            items.Property(item => item.Title).HasColumnName("title")
                .HasMaxLength(SignageContent.TitleMaxLength)
                .IsRequired();
            items.Property(item => item.Body).HasColumnName("body")
                .HasMaxLength(SignageContent.BodyMaxLength);
            items.Property(item => item.Url).HasColumnName("url")
                .HasMaxLength(SignageContent.UrlMaxLength);
            items.Property(item => item.MediaFileName).HasColumnName("media_file_name").HasMaxLength(128);
            items.Property(item => item.MediaContentType).HasColumnName("media_content_type").HasMaxLength(128);
            items.Property(item => item.MediaSizeBytes).HasColumnName("media_size_bytes");
        });
    }
}
