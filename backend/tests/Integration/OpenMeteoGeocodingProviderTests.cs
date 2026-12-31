using System.Net;
using System.Text;
using KurumsalSignage.Infrastructure.Weather;

namespace KurumsalSignage.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class OpenMeteoGeocodingProviderTests
{
    private static WeatherGeocodingOptions Options() => new()
    {
        IsEnabled = true,
        BaseAddress = new Uri("https://geocoding.test/v1/search")
    };

    [Fact]
    public async Task FetchResults_UsesConfiguredEndpointWithQueryParameters()
    {
        string? capturedUrl = null;
        const string json = """
            {
              "results": [
                { "name": "İstanbul", "admin1": "İstanbul", "country": "Türkiye", "latitude": 41.0083, "longitude": 28.9784 },
                { "name": "Ankara", "country": "Türkiye", "latitude": 39.9334, "longitude": 32.8597 },
                { "name": "Geçersiz", "country": "Türkiye", "latitude": 95, "longitude": 32 },
                { "name": "", "country": "Türkiye", "latitude": 40, "longitude": 30 },
                { "name": "İzmir", "admin1": "İzmir", "country": "Türkiye", "latitude": 38.4237, "longitude": 27.1428 }
              ]
            }
            """;
        var factory = new FakeHttpClientFactory(request =>
        {
            capturedUrl = request.RequestUri?.AbsoluteUri;
            return JsonResponse(json);
        });
        var provider = new OpenMeteoGeocodingProvider(factory, Options());

        var results = await provider.SearchAsync("İstanbul", CancellationToken.None);

        Assert.NotNull(results);
        Assert.Equal(3, results!.Count);
        Assert.Equal("İstanbul", results[0].Name);
        Assert.Equal("İstanbul", results[0].Region);
        Assert.Equal("Türkiye", results[0].Country);
        Assert.Equal(41.0083, results[0].Latitude, 4);
        Assert.Equal(28.9784, results[0].Longitude, 4);
        Assert.Null(results[1].Region);

        Assert.NotNull(capturedUrl);
        Assert.Contains("name=%C4%B0stanbul", capturedUrl, StringComparison.Ordinal);
        Assert.Contains("count=5", capturedUrl, StringComparison.Ordinal);
        Assert.Contains("language=tr", capturedUrl, StringComparison.Ordinal);
        Assert.Contains("format=json", capturedUrl, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FetchResults_TruncatesToFiveWhenUpstreamReturnsMore()
    {
        var items = string.Join(
            ",",
            Enumerable.Range(1, 7).Select(index =>
                $$"""{ "name": "Şehir {{index}}", "country": "Türkiye", "latitude": 40.{{index}}, "longitude": 30.{{index}} }"""));
        var json = $$"""{ "results": [{{items}}] }""";
        var provider = new OpenMeteoGeocodingProvider(
            new FakeHttpClientFactory(_ => JsonResponse(json)),
            Options());

        var results = await provider.SearchAsync("Şehir", CancellationToken.None);

        Assert.NotNull(results);
        Assert.Equal(OpenMeteoGeocodingProvider.MaxResults, results!.Count);
        Assert.Equal(
            ["Şehir 1", "Şehir 2", "Şehir 3", "Şehir 4", "Şehir 5"],
            results.Select(result => result.Name).ToArray());
    }

    [Fact]
    public async Task FetchResults_ReturnsNullOnUpstreamFailureOrInvalidPayload()
    {
        var serverError = new OpenMeteoGeocodingProvider(
            new FakeHttpClientFactory(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)),
            Options());
        Assert.Null(await serverError.SearchAsync("İstanbul", CancellationToken.None));

        var invalidJson = new OpenMeteoGeocodingProvider(
            new FakeHttpClientFactory(_ => JsonResponse("{not-json")),
            Options());
        Assert.Null(await invalidJson.SearchAsync("İstanbul", CancellationToken.None));

        var throwing = new OpenMeteoGeocodingProvider(
            new FakeHttpClientFactory(_ => throw new HttpRequestException("upstream down")),
            Options());
        Assert.Null(await throwing.SearchAsync("İstanbul", CancellationToken.None));

        var disabled = new OpenMeteoGeocodingProvider(
            new FakeHttpClientFactory(_ => throw new InvalidOperationException("çağrılmamalıydı")),
            new WeatherGeocodingOptions { IsEnabled = false, ValidationError = "yok" });
        Assert.Null(await disabled.SearchAsync("İstanbul", CancellationToken.None));

        var emptyPayload = new OpenMeteoGeocodingProvider(
            new FakeHttpClientFactory(_ => JsonResponse("""{"generationtime_ms":0.1}""")),
            Options());
        Assert.NotNull(await emptyPayload.SearchAsync("İstanbul", CancellationToken.None));
        Assert.Empty((await emptyPayload.SearchAsync("İstanbul", CancellationToken.None))!);

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var cancelledProvider = new OpenMeteoGeocodingProvider(
            new FakeHttpClientFactory(request => throw new OperationCanceledException(cancelled.Token)),
            Options());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => cancelledProvider.SearchAsync("İstanbul", cancelled.Token));
    }

    private static HttpResponseMessage JsonResponse(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private sealed class FakeHttpClientFactory(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new StubHandler(responder));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromCanceled<HttpResponseMessage>(cancellationToken);
            }

            return Task.FromResult(responder(request));
        }
    }
}
