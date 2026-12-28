using KurumsalSignage.Domain.Signage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class SignageSettingsConfiguration : IEntityTypeConfiguration<SignageSettings>
{
    public void Configure(EntityTypeBuilder<SignageSettings> builder)
    {
        builder.ToTable("signage_settings");

        builder.HasKey(settings => settings.Id).HasName("pk_signage_settings");
        builder.Property(settings => settings.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(settings => settings.CounterStartDate).HasColumnName("counter_start_date");
        builder.Property(settings => settings.InfoText).HasColumnName("info_text")
            .HasMaxLength(SignageSettings.InfoTextMaxLength)
            .IsRequired();
        builder.Property(settings => settings.WeatherDetails).HasColumnName("weather_details")
            .HasMaxLength(SignageSettings.WeatherDetailsMaxLength)
            .IsRequired()
            .HasDefaultValue(string.Empty);
        builder.Property(settings => settings.WeatherLocationName).HasColumnName("weather_location_name")
            .HasMaxLength(SignageSettings.WeatherLocationMaxLength);
        builder.Property(settings => settings.WeatherLatitude).HasColumnName("weather_latitude");
        builder.Property(settings => settings.WeatherLongitude).HasColumnName("weather_longitude");

        builder.HasData(new
        {
            Id = SignageSettings.SingletonId,
            CounterStartDate = (DateOnly?)null,
            InfoText = string.Empty,
            WeatherDetails = string.Empty
        });
    }
}
