using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.UnitTests.Signage;

public sealed class WeatherDisplayDetailsTests
{
    private static WeatherReading FullReading() => new(
        "Parçalı bulutlu",
        13,
        ApparentTemperatureC: 14.6,
        RelativeHumidityPercent: 47.6,
        WindSpeedKmh: 12.4,
        WindDirectionDegrees: 300,
        PrecipitationMm: 0.5);

    [Fact]
    public void BuildDetails_EmptySelection_ReturnsNoDetails()
    {
        var details = WeatherDisplayDetails.BuildDetails(FullReading(), []);

        Assert.Empty(details);
    }

    [Fact]
    public void BuildDetails_OrdersSelectedDetailsAndFormatsValues()
    {
        // Seçim sırası karışık verilse bile çıktı sabit sıradadır: Hissedilen → Nem → Rüzgâr → Rüzgâr yönü → Yağış.
        var selected = new[]
        {
            WeatherDisplayDetails.Precipitation,
            WeatherDisplayDetails.WindDirection,
            WeatherDisplayDetails.FeelsLike,
            WeatherDisplayDetails.WindSpeed,
            WeatherDisplayDetails.Humidity
        };

        var details = WeatherDisplayDetails.BuildDetails(FullReading(), selected);

        Assert.Equal(
            [
                new WeatherDetailDisplay("feels-like", "Hissedilen", "15°C"),
                new WeatherDetailDisplay("humidity", "Nem", "%48"),
                new WeatherDetailDisplay("wind-speed", "Rüzgâr", "12 km/sa"),
                new WeatherDetailDisplay("wind-direction", "Rüzgâr yönü", "KB"),
                new WeatherDetailDisplay("precipitation", "Yağış", "0,5 mm")
            ],
            details);

        var wholePrecipitation = WeatherDisplayDetails.BuildDetails(
            FullReading() with { PrecipitationMm = 2.0 },
            [WeatherDisplayDetails.Precipitation]);
        Assert.Equal("2,0 mm", wholePrecipitation.Single().Value);
    }

    [Fact]
    public void BuildDetails_OmitsMissingOrInvalidDetailOnly()
    {
        var partial = new WeatherReading(
            "Açık",
            20,
            ApparentTemperatureC: null,
            RelativeHumidityPercent: 101,
            WindSpeedKmh: -3,
            WindDirectionDegrees: 90,
            PrecipitationMm: double.NaN);
        var allKeys = WeatherDisplayDetails.AllKeys;

        var details = WeatherDisplayDetails.BuildDetails(partial, allKeys);

        // Yalnız geçerli değeri olan rüzgâr yönü kalır; diğer dört detay sessizce atlanır.
        var only = Assert.Single(details);
        Assert.Equal("wind-direction", only.Key);
        Assert.Equal("D", only.Value);

        var none = WeatherDisplayDetails.BuildDetails(
            new WeatherReading("Açık", 20, ApparentTemperatureC: double.PositiveInfinity),
            [WeatherDisplayDetails.FeelsLike]);
        Assert.Empty(none);
    }

    [Fact]
    public void BuildDetails_HugeDetailValues_AreOmittedWithoutOverflow()
    {
        // B-25: int aralığını aşan sonlu değerler cast taşmasıyla ekran yanıtını 500'e düşürmemeli;
        // yalnız kendi detayları atlanır, geçerli detaylar korunur.
        var extreme = new WeatherReading(
            "Açık",
            20,
            ApparentTemperatureC: 3_000_000_000,
            RelativeHumidityPercent: 50,
            WindSpeedKmh: 4_294_967_296,
            WindDirectionDegrees: 90,
            PrecipitationMm: 0.5);

        var details = WeatherDisplayDetails.BuildDetails(extreme, WeatherDisplayDetails.AllKeys);

        Assert.Equal(
            [
                new WeatherDetailDisplay("humidity", "Nem", "%50"),
                new WeatherDetailDisplay("wind-direction", "Rüzgâr yönü", "D"),
                new WeatherDetailDisplay("precipitation", "Yağış", "0,5 mm")
            ],
            details);

        var negativeExtreme = new WeatherReading(
            "Açık",
            20,
            ApparentTemperatureC: -3_000_000_000,
            WindSpeedKmh: 9_999.6);
        var boundary = WeatherDisplayDetails.BuildDetails(
            negativeExtreme,
            [WeatherDisplayDetails.FeelsLike, WeatherDisplayDetails.WindSpeed]);
        Assert.Equal(
            [new WeatherDetailDisplay("wind-speed", "Rüzgâr", "10000 km/sa")],
            boundary);

        var aboveBoundary = WeatherDisplayDetails.BuildDetails(
            FullReading() with { WindSpeedKmh = 10_000.4 },
            [WeatherDisplayDetails.WindSpeed]);
        Assert.Empty(aboveBoundary);
    }

    [Fact]
    public void TryNormalize_RejectsUnknownDeduplicatesAndAllowsEmpty()
    {
        Assert.True(WeatherDisplayDetails.TryNormalize(null, out var emptyFromNull));
        Assert.Empty(emptyFromNull);
        Assert.True(WeatherDisplayDetails.TryNormalize([], out var empty));
        Assert.Empty(empty);

        Assert.True(WeatherDisplayDetails.TryNormalize(
            ["precipitation", "humidity", "precipitation", "feels-like"],
            out var normalized));
        Assert.Equal(["feels-like", "humidity", "precipitation"], normalized);

        Assert.False(WeatherDisplayDetails.TryNormalize(["humidity", "uv-index"], out var rejected));
        Assert.Empty(rejected);
        Assert.False(WeatherDisplayDetails.TryNormalize([null!], out _));
    }

    [Fact]
    public void CompassDirection_NormalizesBoundariesAndRejectsNonFinite()
    {
        Assert.Equal("K", WeatherFormatting.CompassDirection(0));
        Assert.Equal("K", WeatherFormatting.CompassDirection(22.4));
        Assert.Equal("KD", WeatherFormatting.CompassDirection(22.5));
        Assert.Equal("D", WeatherFormatting.CompassDirection(90));
        Assert.Equal("G", WeatherFormatting.CompassDirection(180));
        Assert.Equal("B", WeatherFormatting.CompassDirection(270));
        Assert.Equal("KB", WeatherFormatting.CompassDirection(315));
        Assert.Equal("K", WeatherFormatting.CompassDirection(337.5));
        Assert.Equal("K", WeatherFormatting.CompassDirection(360));
        // Negatif ve 360+ değerler [0, 360) aralığına normalize edilir; taşma/negatif indeks olmaz.
        Assert.Equal("K", WeatherFormatting.CompassDirection(-360));
        Assert.Equal("KB", WeatherFormatting.CompassDirection(-30));
        Assert.Equal("D", WeatherFormatting.CompassDirection(450));
        Assert.Null(WeatherFormatting.CompassDirection(double.NaN));
        Assert.Null(WeatherFormatting.CompassDirection(double.PositiveInfinity));
    }

    [Fact]
    public void SerializeAndDeserialize_RoundTripCanonicalKeys()
    {
        var normalized = new[]
        {
            WeatherDisplayDetails.FeelsLike,
            WeatherDisplayDetails.WindDirection
        };

        var stored = WeatherDisplayDetails.Serialize(normalized);

        Assert.Equal("feels-like,wind-direction", stored);
        Assert.Equal(normalized, WeatherDisplayDetails.Deserialize(stored));
        Assert.Empty(WeatherDisplayDetails.Deserialize(""));
        Assert.Empty(WeatherDisplayDetails.Deserialize(null));
        Assert.Equal(
            [WeatherDisplayDetails.Humidity],
            WeatherDisplayDetails.Deserialize(" humidity , humidity ,"));
    }
}
