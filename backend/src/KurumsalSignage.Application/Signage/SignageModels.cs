using KurumsalSignage.Application.Identity;
using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Application.Signage;

/// <summary>Signage ekranının tüm durumunu taşıyan payload (spec 0003 R-1, R-2, R-4, R-7; 0004 R-1).</summary>
public sealed record SignageScreenState(
    bool CounterConfigured,
    int? DaysWithoutAccident,
    string InfoText,
    SignageWeather? Weather);

/// <summary>Ekranda gösterilen hava durumu (kısa Türkçe açıklama + tam sayı °C).</summary>
public sealed record SignageWeather(string Description, int TemperatureC);

public sealed record AccidentSummary(
    Guid Id,
    DateOnly Date,
    string? Description,
    DateTimeOffset RecordedAtUtc);

public sealed record SignageSettingsState(
    DateOnly? CounterStartDate,
    string InfoText);

public static class SignageErrors
{
    public static ServiceError Forbidden() =>
        new("forbidden", "Bu işlem için yetkiniz yok.");

    public static ServiceError FutureAccidentDate() =>
        new("future_accident_date", "Kaza tarihi bugünden sonraki bir gün olamaz.");

    public static ServiceError FutureStartDate() =>
        new("future_start_date", "Başlangıç günü bugünden sonraki bir gün olamaz.");

    public static ServiceError DescriptionTooLong() =>
        new("description_too_long", $"Açıklama en fazla {AccidentRecord.DescriptionMaxLength} karakter olabilir.");

    public static ServiceError InfoTextTooLong() =>
        new("info_text_too_long", $"Bilgi metni en fazla {SignageSettings.InfoTextMaxLength} karakter olabilir.");
}
