using System.Net;
using System.Text.Json;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR.Client;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class SignageAlertTests : IdentityTestBase
{
    private const string AlertUrl = "/api/signage/alerts";
    private const string ActiveAlertUrl = "/api/signage/alerts/active";
    private const string HubUrl = "https://localhost/hubs/signage";

    // Sabit saat: 2026-12-17 10:00 UTC.
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);

    public SignageAlertTests(PostgresFixture postgres) : base(postgres)
    {
    }

    private async Task<HttpClient> CreateAdminAtNowAsync()
    {
        Clock.Set(Now);
        return await CreateAdminClientAsync();
    }

    private static async Task<string> ReadTitleAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(body);
        return json.RootElement.GetProperty("title").GetString() ?? string.Empty;
    }

    private async Task<HttpResponseMessage> SendAlertAsync(
        HttpClient client,
        string level = "Info",
        string title = "Duyuru",
        string message = "Kısa bilgilendirme.",
        int? durationSeconds = 30,
        bool includeAntiforgeryToken = true)
    {
        var token = includeAntiforgeryToken ? await SignageApiFactory.GetAntiforgeryTokenAsync(client) : null;
        object body = durationSeconds is null
            ? new { level, title, message }
            : new { level, title, message, durationSeconds };
        return await SignageApiFactory.SendJsonAsync(client, HttpMethod.Post, AlertUrl, body, token);
    }

    private async Task<HttpResponseMessage> CancelAlertAsync(HttpClient client, bool includeAntiforgeryToken = true)
    {
        var token = includeAntiforgeryToken ? await SignageApiFactory.GetAntiforgeryTokenAsync(client) : null;
        return await SignageApiFactory.SendJsonAsync(
            client,
            HttpMethod.Delete,
            ActiveAlertUrl,
            body: null,
            token);
    }

    private (HttpClient Client, CookieContainerHandler Handler) CreateCookieClient()
    {
        var handler = new CookieContainerHandler();
        var client = Factory.CreateDefaultClient(new Uri("https://localhost"), handler);
        return (client, handler);
    }

    private static HubConnection CreateHubConnection(CookieContainerHandler handler)
    {
        return new HubConnectionBuilder()
            .WithUrl(HubUrl, options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => handler;
            })
            .Build();
    }

    private async Task CreateViewerAsync(HttpClient admin, string username)
    {
        _ = await CreateActiveUserAsync(admin, username, UserRole.Viewer);
    }

    [Fact]
    public async Task AlertSend_ValidatesFieldsAndDuration()
    {
        var admin = await CreateAdminAtNowAsync();

        using var invalidLevel = await SendAlertAsync(admin, level: "Bogus");
        Assert.Equal(HttpStatusCode.BadRequest, invalidLevel.StatusCode);
        Assert.Equal("Geçersiz uyarı seviyesi.", await ReadTitleAsync(invalidLevel));

        using var emptyTitle = await SendAlertAsync(admin, title: "   ");
        Assert.Equal(HttpStatusCode.BadRequest, emptyTitle.StatusCode);
        Assert.Equal("Uyarı başlığı zorunludur.", await ReadTitleAsync(emptyTitle));

        using var longTitle = await SendAlertAsync(admin, title: new string('B', 121));
        Assert.Equal(HttpStatusCode.BadRequest, longTitle.StatusCode);
        Assert.Contains("120", await ReadTitleAsync(longTitle));

        using var emptyMessage = await SendAlertAsync(admin, message: "  ");
        Assert.Equal(HttpStatusCode.BadRequest, emptyMessage.StatusCode);
        Assert.Equal("Uyarı mesajı zorunludur.", await ReadTitleAsync(emptyMessage));

        using var longMessage = await SendAlertAsync(admin, message: new string('M', 501));
        Assert.Equal(HttpStatusCode.BadRequest, longMessage.StatusCode);
        Assert.Contains("500", await ReadTitleAsync(longMessage));

        using var shortDuration = await SendAlertAsync(admin, durationSeconds: 9);
        Assert.Equal(HttpStatusCode.BadRequest, shortDuration.StatusCode);
        Assert.Contains("10", await ReadTitleAsync(shortDuration));

        using var longDuration = await SendAlertAsync(admin, durationSeconds: 301);
        Assert.Equal(HttpStatusCode.BadRequest, longDuration.StatusCode);
        Assert.Contains("300", await ReadTitleAsync(longDuration));

        // Ondalık ve taşkın süre değerleri İngilizce bağlama hatası değil Türkçe mesajla reddedilir.
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);
        using var decimalDuration = await SignageApiFactory.SendJsonAsync(
            admin,
            HttpMethod.Post,
            AlertUrl,
            new { level = "Info", title = "Başlık", message = "Mesaj", durationSeconds = 12.5 },
            token);
        Assert.Equal(HttpStatusCode.BadRequest, decimalDuration.StatusCode);
        Assert.Equal("Süre 10 ile 300 saniye arasında olmalıdır.", await ReadTitleAsync(decimalDuration));

        using var overflowDuration = await SignageApiFactory.SendJsonAsync(
            admin,
            HttpMethod.Post,
            AlertUrl,
            new { level = "Info", title = "Başlık", message = "Mesaj", durationSeconds = 99999999999L },
            token);
        Assert.Equal(HttpStatusCode.BadRequest, overflowDuration.StatusCode);
        Assert.Equal("Süre 10 ile 300 saniye arasında olmalıdır.", await ReadTitleAsync(overflowDuration));

        // Hiçbir geçersiz istek aktif uyarı oluşturmaz.
        using var activeEmpty = await admin.GetAsync(ActiveAlertUrl);
        using var activeEmptyJson = await ReadJsonAsync(activeEmpty);
        Assert.Equal(JsonValueKind.Null, activeEmptyJson.RootElement.GetProperty("alert").ValueKind);

        // Süre verilmezse varsayılan 30 saniyedir; seviye büyük/küçük harf duyarsızdır.
        using var defaults = await SendAlertAsync(admin, level: "warning", title: "  Başlık  ", message: "  Mesaj  ", durationSeconds: null);
        Assert.Equal(HttpStatusCode.OK, defaults.StatusCode);
        using var defaultsJson = await ReadJsonAsync(defaults);
        Assert.Equal("Warning", defaultsJson.RootElement.GetProperty("level").GetString());
        Assert.Equal("Başlık", defaultsJson.RootElement.GetProperty("title").GetString());
        Assert.Equal("Mesaj", defaultsJson.RootElement.GetProperty("message").GetString());
        Assert.Equal(30, defaultsJson.RootElement.GetProperty("remainingSeconds").GetInt32());
        Assert.Equal(Now.AddSeconds(30), defaultsJson.RootElement.GetProperty("expiresAtUtc").GetDateTimeOffset());

        // Sınır değerleri kabul edilir.
        using var boundaries = await SendAlertAsync(
            admin,
            level: "Critical",
            title: new string('B', 120),
            message: new string('M', 500),
            durationSeconds: 300);
        Assert.Equal(HttpStatusCode.OK, boundaries.StatusCode);
        using var boundariesJson = await ReadJsonAsync(boundaries);
        Assert.Equal(300, boundariesJson.RootElement.GetProperty("remainingSeconds").GetInt32());

        using var min = await SendAlertAsync(admin, durationSeconds: 10);
        Assert.Equal(HttpStatusCode.OK, min.StatusCode);
        using var minJson = await ReadJsonAsync(min);
        Assert.Equal(10, minJson.RootElement.GetProperty("remainingSeconds").GetInt32());
    }

    [Fact]
    public async Task AlertSend_PushesChangeToConnectedScreenHub()
    {
        var admin = await CreateAdminAtNowAsync();
        await CreateViewerAsync(admin, "alert-hub-viewer");
        await Factory.WaitForIdentityReadyAsync();

        var (viewerClient, handler) = CreateCookieClient();
        using var login = await SignageApiFactory.LoginAsync(viewerClient, "alert-hub-viewer", "user-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var alertReceived = new TaskCompletionSource<JsonElement?>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var connection = CreateHubConnection(handler);
        connection.On<JsonElement?>("AlertChanged", payload => alertReceived.TrySetResult(payload));
        await connection.StartAsync();

        try
        {
            using var send = await SendAlertAsync(
                admin,
                level: "Critical",
                title: "Yangın tatbikatı",
                message: "Bugün 14:00'te tatbikat yapılacaktır.",
                durationSeconds: 45);
            Assert.Equal(HttpStatusCode.OK, send.StatusCode);

            var payload = await alertReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.NotNull(payload);
            Assert.Equal("Critical", payload!.Value.GetProperty("level").GetString());
            Assert.Equal("Yangın tatbikatı", payload.Value.GetProperty("title").GetString());
            Assert.Equal("Bugün 14:00'te tatbikat yapılacaktır.", payload.Value.GetProperty("message").GetString());
            Assert.Equal(45, payload.Value.GetProperty("remainingSeconds").GetInt32());
            Assert.Equal(Now, payload.Value.GetProperty("sentAtUtc").GetDateTimeOffset());
            Assert.Equal(Now.AddSeconds(45), payload.Value.GetProperty("expiresAtUtc").GetDateTimeOffset());
        }
        finally
        {
            await connection.StopAsync();
        }
    }

    [Fact]
    public async Task ScreenPayload_IncludesActiveAlertOnLoad()
    {
        var admin = await CreateAdminAtNowAsync();
        using var send = await SendAlertAsync(
            admin,
            level: "Warning",
            title: "Bakım uyarısı",
            message: "Hattında bakım yapılacak.",
            durationSeconds: 60);
        Assert.Equal(HttpStatusCode.OK, send.StatusCode);

        Clock.Set(Now.AddSeconds(15));

        var (viewer, _) = await CreateActiveUserAsync(admin, "alert-screen-viewer", UserRole.Viewer);
        using var screen = await viewer.GetAsync("/api/signage/screen");
        Assert.Equal(HttpStatusCode.OK, screen.StatusCode);
        using var json = await ReadJsonAsync(screen);

        var alert = json.RootElement.GetProperty("alert");
        Assert.Equal("Warning", alert.GetProperty("level").GetString());
        Assert.Equal("Bakım uyarısı", alert.GetProperty("title").GetString());
        Assert.Equal("Hattında bakım yapılacak.", alert.GetProperty("message").GetString());
        Assert.Equal(45, alert.GetProperty("remainingSeconds").GetInt32());
        Assert.Equal(Now, alert.GetProperty("sentAtUtc").GetDateTimeOffset());
        Assert.Equal(Now.AddSeconds(60), alert.GetProperty("expiresAtUtc").GetDateTimeOffset());
        // Mevcut ekran alanları korunur.
        Assert.True(json.RootElement.TryGetProperty("contents", out _));
        Assert.True(json.RootElement.TryGetProperty("infoText", out _));
    }

    [Fact]
    public async Task AlertExpiryAndCancel_ClearActiveStateAndNotifyHub()
    {
        var admin = await CreateAdminAtNowAsync();
        await CreateViewerAsync(admin, "alert-cancel-viewer");
        await Factory.WaitForIdentityReadyAsync();

        var (viewerClient, handler) = CreateCookieClient();
        using var login = await SignageApiFactory.LoginAsync(viewerClient, "alert-cancel-viewer", "user-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var cleared = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var connection = CreateHubConnection(handler);
        connection.On<JsonElement?>("AlertChanged", payload =>
        {
            if (payload is null)
            {
                cleared.TrySetResult(true);
            }
        });
        await connection.StartAsync();

        try
        {
            using var send = await SendAlertAsync(admin, title: "Kaldırılacak uyarı", durationSeconds: 120);
            Assert.Equal(HttpStatusCode.OK, send.StatusCode);

            using var active = await admin.GetAsync(ActiveAlertUrl);
            using var activeJson = await ReadJsonAsync(active);
            Assert.Equal("Kaldırılacak uyarı", activeJson.RootElement.GetProperty("alert").GetProperty("title").GetString());

            using var cancel = await CancelAlertAsync(admin);
            Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);

            Assert.True(await cleared.Task.WaitAsync(TimeSpan.FromSeconds(5)));

            using var afterCancel = await admin.GetAsync(ActiveAlertUrl);
            using var afterCancelJson = await ReadJsonAsync(afterCancel);
            Assert.Equal(JsonValueKind.Null, afterCancelJson.RootElement.GetProperty("alert").ValueKind);

            using var screenAfterCancel = await admin.GetAsync("/api/signage/screen");
            using var screenAfterCancelJson = await ReadJsonAsync(screenAfterCancel);
            Assert.Equal(JsonValueKind.Null, screenAfterCancelJson.RootElement.GetProperty("alert").ValueKind);
        }
        finally
        {
            await connection.StopAsync();
        }

        // Süre bitişi: 10 saniye sonra uyarı aktif değildir ve ekran payload'unda görünmez.
        using var again = await SendAlertAsync(admin, title: "Süreli uyarı", durationSeconds: 10);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);

        Clock.Set(Now.AddSeconds(9));
        using var stillActive = await admin.GetAsync(ActiveAlertUrl);
        using var stillActiveJson = await ReadJsonAsync(stillActive);
        Assert.Equal(1, stillActiveJson.RootElement.GetProperty("alert").GetProperty("remainingSeconds").GetInt32());

        Clock.Set(Now.AddSeconds(10));
        using var expired = await admin.GetAsync(ActiveAlertUrl);
        using var expiredJson = await ReadJsonAsync(expired);
        Assert.Equal(JsonValueKind.Null, expiredJson.RootElement.GetProperty("alert").ValueKind);

        using var expiredScreen = await admin.GetAsync("/api/signage/screen");
        using var expiredScreenJson = await ReadJsonAsync(expiredScreen);
        Assert.Equal(JsonValueKind.Null, expiredScreenJson.RootElement.GetProperty("alert").ValueKind);
    }

    [Fact]
    public async Task AlertCancel_WhenNoActiveAlert_ReturnsNotFound_AndTurkishMessage()
    {
        var admin = await CreateAdminAtNowAsync();

        using var cancelNothing = await CancelAlertAsync(admin);
        Assert.Equal(HttpStatusCode.NotFound, cancelNothing.StatusCode);
        Assert.Equal("Aktif uyarı yok.", await ReadTitleAsync(cancelNothing));

        // Süresi dolmuş uyarı da "aktif değil" sayılır.
        using var send = await SendAlertAsync(admin, durationSeconds: 10);
        Assert.Equal(HttpStatusCode.OK, send.StatusCode);
        Clock.Set(Now.AddSeconds(10));

        using var cancelExpired = await CancelAlertAsync(admin);
        Assert.Equal(HttpStatusCode.NotFound, cancelExpired.StatusCode);
        Assert.Equal("Aktif uyarı yok.", await ReadTitleAsync(cancelExpired));
    }

    [Fact]
    public async Task NewAlertReplacesActiveAlert()
    {
        var admin = await CreateAdminAtNowAsync();

        using var first = await SendAlertAsync(admin, level: "Info", title: "Birinci", message: "İlk mesaj", durationSeconds: 300);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        Clock.Set(Now.AddSeconds(5));

        using var second = await SendAlertAsync(admin, level: "Critical", title: "İkinci", message: "Yeni mesaj", durationSeconds: 30);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        using var secondJson = await ReadJsonAsync(second);
        Assert.Equal(30, secondJson.RootElement.GetProperty("remainingSeconds").GetInt32());

        using var active = await admin.GetAsync(ActiveAlertUrl);
        using var activeJson = await ReadJsonAsync(active);
        var alert = activeJson.RootElement.GetProperty("alert");
        Assert.Equal("Critical", alert.GetProperty("level").GetString());
        Assert.Equal("İkinci", alert.GetProperty("title").GetString());
        Assert.Equal("Yeni mesaj", alert.GetProperty("message").GetString());
        Assert.Equal(30, alert.GetProperty("remainingSeconds").GetInt32());
        Assert.Equal(Now.AddSeconds(5), alert.GetProperty("sentAtUtc").GetDateTimeOffset());

        using var screen = await admin.GetAsync("/api/signage/screen");
        using var screenJson = await ReadJsonAsync(screen);
        Assert.Equal("İkinci", screenJson.RootElement.GetProperty("alert").GetProperty("title").GetString());
    }

    [Fact]
    public async Task ActiveAlert_SurvivesServerRestart_AndExpiredNeverShown()
    {
        var admin = await CreateAdminAtNowAsync();
        using var send = await SendAlertAsync(
            admin,
            level: "Warning",
            title: "Kalıcı uyarı",
            message: "Yeniden başlatma sonrası da görünür.",
            durationSeconds: 30);
        Assert.Equal(HttpStatusCode.OK, send.StatusCode);

        // Sunucu yeniden başlatma simülasyonu: aynı veritabanına bağlanan yeni bir uygulama örneği.
        await using var restarted = new SignageApiFactory(ConnectionString);
        restarted.Clock.Set(Now.AddSeconds(12));
        var restartedClient = restarted.CreateApiClient();
        await restarted.WaitForIdentityReadyAsync();
        using var login = await SignageApiFactory.LoginAsync(
            restartedClient, SignageApiFactory.AdminUsername, "admin-new-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var screen = await restartedClient.GetAsync("/api/signage/screen");
        Assert.Equal(HttpStatusCode.OK, screen.StatusCode);
        using var screenJson = await ReadJsonAsync(screen);
        var alert = screenJson.RootElement.GetProperty("alert");
        Assert.Equal("Kalıcı uyarı", alert.GetProperty("title").GetString());
        Assert.Equal(18, alert.GetProperty("remainingSeconds").GetInt32());

        // Süresi dolmuş uyarı, yeni bir yeniden başlatma sonrası bile asla gösterilmez.
        await using var restartedExpired = new SignageApiFactory(ConnectionString);
        restartedExpired.Clock.Set(Now.AddSeconds(30));
        var expiredClient = restartedExpired.CreateApiClient();
        await restartedExpired.WaitForIdentityReadyAsync();
        using var expiredLogin = await SignageApiFactory.LoginAsync(
            expiredClient, SignageApiFactory.AdminUsername, "admin-new-pass-123");
        Assert.Equal(HttpStatusCode.OK, expiredLogin.StatusCode);

        using var expiredScreen = await expiredClient.GetAsync("/api/signage/screen");
        using var expiredScreenJson = await ReadJsonAsync(expiredScreen);
        Assert.Equal(JsonValueKind.Null, expiredScreenJson.RootElement.GetProperty("alert").ValueKind);

        using var expiredActive = await expiredClient.GetAsync(ActiveAlertUrl);
        using var expiredActiveJson = await ReadJsonAsync(expiredActive);
        Assert.Equal(JsonValueKind.Null, expiredActiveJson.RootElement.GetProperty("alert").ValueKind);
    }

    [Fact]
    public async Task AlertManagement_NonManagerRoles_AreDeniedAndAnonymousRejected()
    {
        var admin = await CreateAdminAtNowAsync();
        using var send = await SendAlertAsync(admin, title: "Aktif uyarı", durationSeconds: 60);
        Assert.Equal(HttpStatusCode.OK, send.StatusCode);

        foreach (var role in new[] { UserRole.Viewer, UserRole.Participant })
        {
            var (client, _) = await CreateActiveUserAsync(admin, $"alert-denied-{role}", role);

            using var list = await client.GetAsync(ActiveAlertUrl);
            Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(list));

            using var create = await SendAlertAsync(client, title: "Yasak", includeAntiforgeryToken: true);
            Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(create));

            using var cancel = await CancelAlertAsync(client);
            Assert.Equal(HttpStatusCode.Forbidden, cancel.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(cancel));

            // Ekran payload'u tüm kimlikli rollerde uyarıyı okur.
            using var screen = await client.GetAsync("/api/signage/screen");
            Assert.Equal(HttpStatusCode.OK, screen.StatusCode);
            using var screenJson = await ReadJsonAsync(screen);
            Assert.Equal("Aktif uyarı", screenJson.RootElement.GetProperty("alert").GetProperty("title").GetString());
        }

        // SafetySpecialist yönetim yapabilir.
        var (specialist, _) = await CreateActiveUserAsync(admin, "alert-specialist", UserRole.SafetySpecialist);
        using var specialistSend = await SendAlertAsync(specialist, title: "İSG uyarısı", includeAntiforgeryToken: true);
        Assert.Equal(HttpStatusCode.OK, specialistSend.StatusCode);
        using var specialistActive = await specialist.GetAsync(ActiveAlertUrl);
        Assert.Equal(HttpStatusCode.OK, specialistActive.StatusCode);

        var anonymous = await CreateClientAndWaitAsync();
        using var anonGet = await anonymous.GetAsync(ActiveAlertUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, anonGet.StatusCode);

        using var anonSend = await SignageApiFactory.SendJsonAsync(
            anonymous,
            HttpMethod.Post,
            AlertUrl,
            new { level = "Info", title = "Anonim", message = "Mesaj", durationSeconds = 30 },
            antiforgeryToken: null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonSend.StatusCode);

        using var anonCancel = await SignageApiFactory.SendJsonAsync(
            anonymous,
            HttpMethod.Delete,
            ActiveAlertUrl,
            body: null,
            antiforgeryToken: null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonCancel.StatusCode);
    }

    [Fact]
    public async Task AlertMutations_WithoutAntiforgeryToken_Return400()
    {
        var admin = await CreateAdminAtNowAsync();

        using var sendWithoutToken = await SendAlertAsync(admin, title: "Tokensız", includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, sendWithoutToken.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(sendWithoutToken));

        using var sendWithToken = await SendAlertAsync(admin, title: "Tokenlı", includeAntiforgeryToken: true);
        Assert.Equal(HttpStatusCode.OK, sendWithToken.StatusCode);

        using var cancelWithoutToken = await CancelAlertAsync(admin, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, cancelWithoutToken.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(cancelWithoutToken));

        // Token'sız istekler durumu değiştirmedi.
        using var active = await admin.GetAsync(ActiveAlertUrl);
        using var activeJson = await ReadJsonAsync(active);
        Assert.Equal("Tokenlı", activeJson.RootElement.GetProperty("alert").GetProperty("title").GetString());

        using var cancelWithToken = await CancelAlertAsync(admin, includeAntiforgeryToken: true);
        Assert.Equal(HttpStatusCode.NoContent, cancelWithToken.StatusCode);
    }

    [Fact]
    public async Task AlertSend_ConcurrentSends_KeepSingleActiveAlert()
    {
        var admin = await CreateAdminAtNowAsync();
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);

        var titles = new[] { "Eşzamanlı birinci", "Eşzamanlı ikinci", "Eşzamanlı üçüncü" };
        var responses = await Task.WhenAll(titles.Select(title =>
            SignageApiFactory.SendJsonAsync(
                admin,
                HttpMethod.Post,
                AlertUrl,
                new { level = "Warning", title, message = "Eşzamanlı mesaj", durationSeconds = 30 },
                token)));

        foreach (var response in responses)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using var active = await admin.GetAsync(ActiveAlertUrl);
        using var activeJson = await ReadJsonAsync(active);
        var alert = activeJson.RootElement.GetProperty("alert");
        var activeTitle = alert.GetProperty("title").GetString();
        Assert.Contains(activeTitle, titles);
        Assert.Equal(30, alert.GetProperty("remainingSeconds").GetInt32());

        using var screen = await admin.GetAsync("/api/signage/screen");
        using var screenJson = await ReadJsonAsync(screen);
        Assert.Equal(activeTitle, screenJson.RootElement.GetProperty("alert").GetProperty("title").GetString());
    }

    [Fact]
    public async Task AlertHub_AnonymousConnection_IsRejected()
    {
        await CreateClientAndWaitAsync();
        var handler = new CookieContainerHandler();
        await using var connection = CreateHubConnection(handler);

        await Assert.ThrowsAnyAsync<Exception>(() => connection.StartAsync());
        Assert.Equal(HubConnectionState.Disconnected, connection.State);
    }
}
