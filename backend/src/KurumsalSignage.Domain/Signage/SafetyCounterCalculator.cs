namespace KurumsalSignage.Domain.Signage;

/// <summary>
/// Kazasız gün sayacının saf hesabı (spec 0003 R-2): en son kaza kaydından (kaza yoksa başlangıç
/// gününden) bu yana geçen tam takvim günü sayısı, fabrika yerel takvimine (<c>Europe/Istanbul</c>)
/// göre. Hesap sunucunun yerel saat diliminden bağımsızdır; "şimdi" anı çağıran verir.
/// </summary>
public static class SafetyCounterCalculator
{
    public static readonly string FactoryTimeZoneId = "Europe/Istanbul";

    private static readonly TimeZoneInfo FactoryTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById(FactoryTimeZoneId);

    /// <summary>Verilen UTC anının fabrika takvimindeki günü.</summary>
    public static DateOnly LocalDate(DateTimeOffset nowUtc)
    {
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(nowUtc.UtcDateTime, FactoryTimeZone));
    }

    /// <summary>
    /// Kazasız gün sayısı. Son kaza varsa ondan, yoksa başlangıç gününden sayar; ikisi de yoksa
    /// null — sayaç "yapılandırılmadı" durumundadır (AC-7). Başlangıç günü olarak bugün
    /// verildiğinde 0 döner (AC-2).
    /// </summary>
    public static int? DaysSinceLastAccident(DateOnly? lastAccidentDate, DateOnly? startDate, DateTimeOffset nowUtc)
    {
        var from = lastAccidentDate ?? startDate;
        if (from is null)
        {
            return null;
        }

        var today = LocalDate(nowUtc);
        var days = today.DayNumber - from.Value.DayNumber;
        return days < 0 ? 0 : days;
    }
}
