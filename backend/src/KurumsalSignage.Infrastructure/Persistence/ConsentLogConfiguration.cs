using KurumsalSignage.Domain.Audit;
using KurumsalSignage.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class ConsentLogConfiguration : IEntityTypeConfiguration<ConsentLogEntry>
{
    public void Configure(EntityTypeBuilder<ConsentLogEntry> builder)
    {
        builder.ToTable("consent_logs");

        builder.HasKey(entry => entry.Id).HasName("pk_consent_logs");
        builder.Property(entry => entry.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entry => entry.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(entry => entry.ConsentType).HasColumnName("consent_type")
            .HasMaxLength(ConsentLogEntry.MaxTypeLength)
            .IsRequired();
        builder.Property(entry => entry.Event).HasColumnName("event")
            .HasMaxLength(ConsentLogEntry.MaxEventLength)
            .IsRequired();
        builder.Property(entry => entry.TextVersion).HasColumnName("text_version")
            .HasMaxLength(ConsentLogEntry.MaxTextVersionLength)
            .IsRequired();
        builder.Property(entry => entry.OccurredAtUtc).HasColumnName("occurred_at_utc").IsRequired();

        builder.HasIndex(entry => new { entry.UserId, entry.ConsentType, entry.OccurredAtUtc })
            .HasDatabaseName("ix_consent_logs_user_type_time");
        builder.HasIndex(entry => entry.OccurredAtUtc)
            .HasDatabaseName("ix_consent_logs_occurred_at_utc");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entry => entry.UserId)
            .HasConstraintName("fk_consent_logs_users")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
