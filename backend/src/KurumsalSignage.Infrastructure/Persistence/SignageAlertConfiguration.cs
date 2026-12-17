using KurumsalSignage.Domain.Signage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class SignageAlertConfiguration : IEntityTypeConfiguration<SignageAlert>
{
    public void Configure(EntityTypeBuilder<SignageAlert> builder)
    {
        builder.ToTable("signage_alerts");

        builder.HasKey(alert => alert.Id).HasName("pk_signage_alerts");
        builder.Property(alert => alert.Id).HasColumnName("id");
        builder.Property(alert => alert.Level).HasColumnName("level")
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(alert => alert.Title).HasColumnName("title")
            .HasMaxLength(SignageAlert.TitleMaxLength)
            .IsRequired();
        builder.Property(alert => alert.Message).HasColumnName("message")
            .HasMaxLength(SignageAlert.MessageMaxLength)
            .IsRequired();
        builder.Property(alert => alert.SentAtUtc).HasColumnName("sent_at_utc").IsRequired();
        builder.Property(alert => alert.ExpiresAtUtc).HasColumnName("expires_at_utc").IsRequired();
    }
}
