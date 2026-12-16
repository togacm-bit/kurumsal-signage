using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.UnitTests.Signage;

public sealed class WeatherFormattingTests
{
    [Theory]
    [InlineData(0, "Açık")]
    [InlineData(1, "Parçalı bulutlu")]
    [InlineData(2, "Parçalı bulutlu")]
    [InlineData(3, "Kapalı")]
    [InlineData(45, "Sisli")]
    [InlineData(55, "Çisenti")]
    [InlineData(63, "Yağmurlu")]
    [InlineData(82, "Yağmurlu")]
    [InlineData(75, "Karlı")]
    [InlineData(96, "Fırtınalı")]
    [InlineData(999, "Hava durumu")]
    [InlineData(-1, "Hava durumu")]
    public void Describe_MapsWmoCodeToShortTurkishDescription(int code, string expected)
    {
        Assert.Equal(expected, WeatherFormatting.Describe(code));
    }

    [Theory]
    [InlineData(12.4, 12)]
    [InlineData(12.5, 13)]
    [InlineData(0.5, 1)]
    [InlineData(-1.5, -1)]
    [InlineData(-1.6, -2)]
    public void RoundCelsius_RoundsToNearestIntegerWithHalfUp(double value, int expected)
    {
        Assert.Equal(expected, WeatherFormatting.RoundCelsius(value));
    }

    [Fact]
    public void IsFresh_IsTrueJustUnderTwoHoursAndFalseAtExactlyTwoHours()
    {
        var fetchedAt = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

        Assert.True(WeatherFormatting.IsFresh(fetchedAt, fetchedAt.AddHours(2).AddSeconds(-1)));
        Assert.False(WeatherFormatting.IsFresh(fetchedAt, fetchedAt.AddHours(2)));
        Assert.False(WeatherFormatting.IsFresh(fetchedAt, fetchedAt.AddHours(3)));
    }
}
