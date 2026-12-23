using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR.Client;

namespace KurumsalSignage.IntegrationTests;

[Trait("Category", "Integration")]
[Collection(IdentityCollection.Name)]
public sealed class SignageLiveRefreshTests : IdentityTestBase
{
    private const string ContentsUrl = "/api/signage/contents";
    private const string HubUrl = "https://localhost/hubs/signage";

    private static readonly DateTimeOffset Now = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);

    public SignageLiveRefreshTests(PostgresFixture postgres) : base(postgres)
    {
    }

    private (HttpClient Client, CookieContainerHandler Handler) CreateCookieClient()
    {
        var handler = new CookieContainerHandler();
        var client = Factory.CreateDefaultClient(new Uri("https://localhost"), handler);
        return (client, handler);
    }

    private static HubConnection CreateHubConnection(CookieContainerHandler handler) =>
        new HubConnectionBuilder()
            .WithUrl(HubUrl, options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => handler;
            })
            .Build();

    private static async Task<HttpResponseMessage> SendContentFormAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        Dictionary<string, string?> fields)
    {
        using var form = new MultipartFormDataContent();
        foreach (var (key, value) in fields)
        {
            if (value is not null)
            {
                form.Add(new StringContent(value, Encoding.UTF8), key);
            }
        }

        using var request = new HttpRequestMessage(method, url) { Content = form };
        request.Headers.Add("X-XSRF-TOKEN", await SignageApiFactory.GetAntiforgeryTokenAsync(client));
        return await client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> CreateTextContentAsync(HttpClient client, string title) =>
        SendContentFormAsync(
            client,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Text",
                ["title"] = title,
                ["body"] = "Bilgilendirme metni",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            });

    private static Task<HttpResponseMessage> UpdateTextContentAsync(
        HttpClient client,
        Guid id,
        string title) =>
        SendContentFormAsync(
            client,
            HttpMethod.Put,
            $"{ContentsUrl}/{id}",
            new Dictionary<string, string?>
            {
                ["type"] = "Text",
                ["title"] = title,
                ["body"] = "Güncel metin",
                ["durationSeconds"] = "15",
                ["isActive"] = "true"
            });

    private static async Task<Guid> ReadIdAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<object?[]> NextSignalAsync(ChannelReader<object?[]> reader) =>
        await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));

    [Fact]
    public async Task ScreenChanged_ContentMutations_EmitContentlessSignalAndScreenReflectsChanges()
    {
        Clock.Set(Now);
        var admin = await CreateAdminClientAsync();
        _ = await CreateActiveUserAsync(admin, "live-refresh-viewer", UserRole.Viewer);

        var (viewerClient, handler) = CreateCookieClient();
        using var login = await SignageApiFactory.LoginAsync(viewerClient, "live-refresh-viewer", "user-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var signals = Channel.CreateUnbounded<object?[]>();
        await using var connection = CreateHubConnection(handler);
        // Parametresiz handler: sunucu olayı yük taşırsa bu handler eşleşmez (spec 0019 R-6).
        connection.On("ScreenChanged", () => signals.Writer.TryWrite([]));
        await connection.StartAsync();

        // Oluşturma
        Guid firstId;
        using (var created = await CreateTextContentAsync(admin, "Canlı içerik"))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            firstId = await ReadIdAsync(created);
        }

        Assert.Empty(await NextSignalAsync(signals.Reader));

        using (var screen = await viewerClient.GetAsync("/api/signage/screen"))
        {
            Assert.Equal(HttpStatusCode.OK, screen.StatusCode);
            Assert.Contains("Canlı içerik", await screen.Content.ReadAsStringAsync());
        }

        // Güncelleme + ikinci içerik (sıralama için)
        using (var updated = await UpdateTextContentAsync(admin, firstId, "Güncel içerik"))
        {
            Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        }

        Assert.Empty(await NextSignalAsync(signals.Reader));

        Guid secondId;
        using (var second = await CreateTextContentAsync(admin, "İkinci içerik"))
        {
            Assert.Equal(HttpStatusCode.Created, second.StatusCode);
            secondId = await ReadIdAsync(second);
        }

        Assert.Empty(await NextSignalAsync(signals.Reader));

        // Sıralama
        using (var reorderToken = await SignageApiFactory.SendJsonAsync(
            admin,
            HttpMethod.Put,
            $"{ContentsUrl}/order",
            new { ids = new[] { secondId, firstId }.Select(id => id.ToString()).ToArray() },
            await SignageApiFactory.GetAntiforgeryTokenAsync(admin)))
        {
            Assert.Equal(HttpStatusCode.OK, reorderToken.StatusCode);
        }

        Assert.Empty(await NextSignalAsync(signals.Reader));

        // Silme
        using (var deleted = await SignageApiFactory.SendJsonAsync(
            admin,
            HttpMethod.Delete,
            $"{ContentsUrl}/{secondId}",
            body: null,
            await SignageApiFactory.GetAntiforgeryTokenAsync(admin)))
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }

        Assert.Empty(await NextSignalAsync(signals.Reader));
    }

    [Fact]
    public async Task ScreenChanged_SettingsCounterAndWeatherSettings_EmitContentlessSignal()
    {
        Clock.Set(Now);
        var admin = await CreateAdminClientAsync();
        _ = await CreateActiveUserAsync(admin, "live-refresh-settings-viewer", UserRole.Viewer);

        var (viewerClient, handler) = CreateCookieClient();
        using var login = await SignageApiFactory.LoginAsync(
            viewerClient, "live-refresh-settings-viewer", "user-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var signals = Channel.CreateUnbounded<object?[]>();
        await using var connection = CreateHubConnection(handler);
        // Parametresiz handler: sunucu olayı yük taşırsa bu handler eşleşmez (spec 0019 R-6).
        connection.On("ScreenChanged", () => signals.Writer.TryWrite([]));
        await connection.StartAsync();

        // Ekran ayarı
        using (var settings = await SignageApiFactory.SendJsonAsync(
            admin,
            HttpMethod.Put,
            "/api/signage/settings",
            new { counterStartDate = "2026-12-01", infoText = "Güncel bilgi" },
            await SignageApiFactory.GetAntiforgeryTokenAsync(admin)))
        {
            Assert.Equal(HttpStatusCode.OK, settings.StatusCode);
        }

        Assert.Empty(await NextSignalAsync(signals.Reader));

        // Hava durumu detay seçimi
        using (var weather = await SignageApiFactory.SendJsonAsync(
            admin,
            HttpMethod.Put,
            "/api/signage/weather/settings",
            new { details = new[] { "humidity" } },
            await SignageApiFactory.GetAntiforgeryTokenAsync(admin)))
        {
            Assert.Equal(HttpStatusCode.OK, weather.StatusCode);
        }

        Assert.Empty(await NextSignalAsync(signals.Reader));

        // Kaza ekleme (kazasız gün sayacı)
        using (var accident = await SignageApiFactory.SendJsonAsync(
            admin,
            HttpMethod.Post,
            "/api/signage/accidents",
            new { date = "2026-12-16", description = "Kayma" },
            await SignageApiFactory.GetAntiforgeryTokenAsync(admin)))
        {
            Assert.Equal(HttpStatusCode.Created, accident.StatusCode);
        }

        Assert.Empty(await NextSignalAsync(signals.Reader));
    }
}
