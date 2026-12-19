using KurumsalSignage.Domain.Audit;
using KurumsalSignage.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLogEntry>
{
    public void Configure(EntityTypeBuilder<AuditLogEntry> builder)
    {
        builder.ToTable("audit_logs");

        builder.HasKey(entry => entry.Id).HasName("pk_audit_logs");
        builder.Property(entry => entry.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entry => entry.ActorUserId).HasColumnName("actor_user_id").IsRequired();
        builder.Property(entry => entry.Action).HasColumnName("action")
            .HasMaxLength(AuditLogEntry.MaxActionLength)
            .IsRequired();
        builder.Property(entry => entry.EntityType).HasColumnName("entity_type")
            .HasMaxLength(AuditLogEntry.MaxEntityTypeLength)
            .IsRequired();
        builder.Property(entry => entry.EntityId).HasColumnName("entity_id").IsRequired();
        builder.Property(entry => entry.OccurredAtUtc).HasColumnName("occurred_at_utc").IsRequired();

        builder.HasIndex(entry => entry.OccurredAtUtc)
            .HasDatabaseName("ix_audit_logs_occurred_at_utc");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(entry => entry.ActorUserId)
            .HasConstraintName("fk_audit_logs_users")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
