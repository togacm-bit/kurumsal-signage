using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.UnitTests.Signage;

public sealed class SafetyCounterCalculatorTests
{
    // 2026-12-15 21:00 UTC = 2026-12-16 00:00 Europe/Istanbul (UTC+3) — takvim günü sınırı.
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 21, 0, 0, TimeSpan.Zero);

    [Fact]
    public void LocalDate_ConvertsUtcToFactoryCalendar()
    {
        // 2026-12-15 20:59:59 UTC hâlâ 15 Aralık; 21:00:00 UTC yeni takvim günü (16'sı).
        Assert.Equal(new DateOnly(2026, 12, 15), SafetyCounterCalculator.LocalDate(new DateTimeOffset(2026, 12, 15, 20, 59, 59, TimeSpan.Zero)));
        Assert.Equal(new DateOnly(2026, 12, 16), SafetyCounterCalculator.LocalDate(Now));
    }

    [Fact]
    public void DaysSinceLastAccident_CountsWholeCalendarDaysFromLastAccident()
    {
        var lastAccident = new DateOnly(2026, 12, 1);

        var days = SafetyCounterCalculator.DaysSinceLastAccident(lastAccident, new DateOnly(2026, 1, 1), Now);

        // 16 Aralık - 1 Aralık = 15 tam takvim günü.
        Assert.Equal(15, days);
    }

    [Fact]
    public void DaysSinceLastAccident_FallsBackToStartDateWhenNoAccident()
    {
        var startDate = new DateOnly(2026, 11, 1);

        var days = SafetyCounterCalculator.DaysSinceLastAccident(null, startDate, Now);

        Assert.Equal(45, days);
    }

    [Fact]
    public void DaysSinceLastAccident_TodayStartDateCountsZero()
    {
        var today = SafetyCounterCalculator.LocalDate(Now);

        var days = SafetyCounterCalculator.DaysSinceLastAccident(null, today, Now);

        Assert.Equal(0, days);
    }

    [Fact]
    public void DaysSinceLastAccident_NullWhenUnconfigured()
    {
        Assert.Null(SafetyCounterCalculator.DaysSinceLastAccident(null, null, Now));
    }

    [Fact]
    public void DaysSinceLastAccident_IndependentOfServerTimeZone()
    {
        // Hesap UTC anından fabrika takvimine yapılır; sunucu TZ'si değişse de sonuç aynıdır.
        var lastAccident = new DateOnly(2026, 10, 31);

        var days = SafetyCounterCalculator.DaysSinceLastAccident(lastAccident, null, Now);

        Assert.Equal(46, days);
    }

    [Fact]
    public void LocalDate_HandlesCalendarBoundaryAroundSpringDate()
    {
        // Türkiye kalıcı UTC+3; takvim günü sınırı daima 21:00 UTC. 28 Mart 2026 21:00 UTC =
        // 29 Mart 2026 00:00 fabrika saati.
        var boundary = new DateTimeOffset(2026, 3, 28, 21, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateOnly(2026, 3, 29), SafetyCounterCalculator.LocalDate(boundary));
    }
}
