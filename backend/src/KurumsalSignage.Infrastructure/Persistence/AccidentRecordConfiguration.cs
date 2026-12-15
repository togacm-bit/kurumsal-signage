using KurumsalSignage.Domain.Signage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class AccidentRecordConfiguration : IEntityTypeConfiguration<AccidentRecord>
{
    public void Configure(EntityTypeBuilder<AccidentRecord> builder)
    {
        builder.ToTable("accident_records");

        builder.HasKey(record => record.Id).HasName("pk_accident_records");
        builder.Property(record => record.Id).HasColumnName("id");
        builder.Property(record => record.Date).HasColumnName("date").IsRequired();
        builder.Property(record => record.Description).HasColumnName("description")
            .HasMaxLength(AccidentRecord.DescriptionMaxLength);
        builder.Property(record => record.RecordedAtUtc).HasColumnName("recorded_at_utc").IsRequired();

        builder.HasIndex(record => record.Date).HasDatabaseName("ix_accident_records_date");
    }
}
