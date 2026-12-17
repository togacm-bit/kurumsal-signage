using KurumsalSignage.Domain.Signage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class SignageContentConfiguration : IEntityTypeConfiguration<SignageContent>
{
    public void Configure(EntityTypeBuilder<SignageContent> builder)
    {
        builder.ToTable("signage_contents");

        builder.HasKey(content => content.Id).HasName("pk_signage_contents");
        builder.Property(content => content.Id).HasColumnName("id");
        builder.Property(content => content.Type).HasColumnName("type")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(content => content.Title).HasColumnName("title")
            .HasMaxLength(SignageContent.TitleMaxLength)
            .IsRequired();
        builder.Property(content => content.Body).HasColumnName("body")
            .HasMaxLength(SignageContent.BodyMaxLength);
        builder.Property(content => content.Url).HasColumnName("url")
            .HasMaxLength(SignageContent.UrlMaxLength);
        builder.Property(content => content.DurationSeconds).HasColumnName("duration_seconds").IsRequired();
        builder.Property(content => content.IsActive).HasColumnName("is_active").IsRequired();
        builder.Property(content => content.SortOrder).HasColumnName("sort_order").IsRequired();
        builder.Property(content => content.MediaFileName).HasColumnName("media_file_name").HasMaxLength(128);
        builder.Property(content => content.MediaContentType).HasColumnName("media_content_type").HasMaxLength(100);
        builder.Property(content => content.MediaSizeBytes).HasColumnName("media_size_bytes");
        builder.Property(content => content.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
        builder.Property(content => content.UpdatedAtUtc).HasColumnName("updated_at_utc").IsRequired();

        builder.HasIndex(content => content.SortOrder)
            .IsUnique()
            .HasDatabaseName("ux_signage_contents_sort_order");
    }
}
