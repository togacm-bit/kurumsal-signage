using System.Net;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class SignageSafetyCounterTests : IdentityTestBase
{
    public SignageSafetyCounterTests(PostgresFixture postgres) : base(postgres)
    {
    }

    // Sabit saat: 2026-12-15 10:00 UTC = 2026-12-15 13:00 Europe/Istanbul.
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private async Task<HttpClient> CreateAdminClientAtFixedTimeAsync()
    {
        Clock.Set(Now);
        return await CreateAdminClientAsync();
    }

    [Fact]
    public async Task ScreenPayload_CountsWholeDaysFromStartDate()
    {
        var admin = await CreateAdminClientAtFixedTimeAsync();

        using var update = await PutAsync(admin, "/api/signage/settings", new
        {
            counterStartDate = "2026-12-05",
            infoText = "Güvenli çalışma haftası"
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        using var screen = await admin.GetAsync("/api/signage/screen");
        Assert.Equal(HttpStatusCode.OK, screen.StatusCode);
        using var json = await ReadJsonAsync(screen);
        Assert.True(json.RootElement.GetProperty("counterConfigured").GetBoolean());
        Assert.Equal(10, json.RootElement.GetProperty("daysWithoutAccident").GetInt32());
        Assert.Equal("Güvenli çalışma haftası", json.RootElement.GetProperty("infoText").GetString());
    }

    [Fact]
    public async Task ScreenPayload_CountsFromLastAccidentWhenPresent()
    {
        var admin = await CreateAdminClientAtFixedTimeAsync();

        using var update = await PutAsync(admin, "/api/signage/settings", new
        {
            counterStartDate = "2026-12-01",
            infoText = ""
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        using var accident = await PostAsync(admin, "/api/signage/accidents", new
        {
            date = "2026-12-12",
            description = "El yaralanması"
        });
        Assert.Equal(HttpStatusCode.Created, accident.StatusCode);

        using var screen = await admin.GetAsync("/api/signage/screen");
        using var json = await ReadJsonAsync(screen);
        Assert.Equal(3, json.RootElement.GetProperty("daysWithoutAccident").GetInt32());
    }

    [Fact]
    public async Task ScreenPayload_StartDateToday_CountsZero()
    {
        var admin = await CreateAdminClientAtFixedTimeAsync();

        using var update = await PutAsync(admin, "/api/signage/settings", new
        {
            counterStartDate = "2026-12-15",
            infoText = ""
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        using var screen = await admin.GetAsync("/api/signage/screen");
        using var json = await ReadJsonAsync(screen);
        Assert.True(json.RootElement.GetProperty("counterConfigured").GetBoolean());
        Assert.Equal(0, json.RootElement.GetProperty("daysWithoutAccident").GetInt32());
    }

    [Fact]
    public async Task ScreenPayload_StableWithinDay_AdvancesAtMidnight()
    {
        var admin = await CreateAdminClientAtFixedTimeAsync();

        using var update = await PutAsync(admin, "/api/signage/settings", new
        {
            counterStartDate = "2026-12-05",
            infoText = ""
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        using var first = await admin.GetAsync("/api/signage/screen");
        using var firstJson = await ReadJsonAsync(first);
        var firstDays = firstJson.RootElement.GetProperty("daysWithoutAccident").GetInt32();

        // Aynı takvim günü içinde (20:59 UTC = 23:59 İstanbul) değer değişmez. Saat, ilk oturumun
        // 8 saatlik personel süresinin ötesine geçtiği için yeniden giriş yapılır.
        Clock.Set(new DateTimeOffset(2026, 12, 15, 20, 59, 0, TimeSpan.Zero));
        using var relogin = await SignageApiFactory.LoginAsync(
            admin, SignageApiFactory.AdminUsername, "admin-new-pass-123");
        Assert.Equal(HttpStatusCode.OK, relogin.StatusCode);

        using var sameDay = await admin.GetAsync("/api/signage/screen");
        Assert.Equal(HttpStatusCode.OK, sameDay.StatusCode);
        using var sameDayJson = await ReadJsonAsync(sameDay);
        Assert.Equal(firstDays, sameDayJson.RootElement.GetProperty("daysWithoutAccident").GetInt32());

        // Yeni takvim günü başladığında (21:00 UTC = 00:00 İstanbul) sayaç bir artar. Yeniden
        // giriş yapılan oturum 04:59 UTC'ye dek geçerli.
        Clock.Set(new DateTimeOffset(2026, 12, 15, 21, 0, 0, TimeSpan.Zero));
        using var nextDay = await admin.GetAsync("/api/signage/screen");
        Assert.Equal(HttpStatusCode.OK, nextDay.StatusCode);
        using var nextDayJson = await ReadJsonAsync(nextDay);
        Assert.Equal(firstDays + 1, nextDayJson.RootElement.GetProperty("daysWithoutAccident").GetInt32());
    }

    [Fact]
    public async Task ScreenPayload_UnconfiguredWhenNoStartDateAndNoAccident()
    {
        var admin = await CreateAdminClientAtFixedTimeAsync();

        using var screen = await admin.GetAsync("/api/signage/screen");
        Assert.Equal(HttpStatusCode.OK, screen.StatusCode);
        using var json = await ReadJsonAsync(screen);
        Assert.False(json.RootElement.GetProperty("counterConfigured").GetBoolean());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, json.RootElement.GetProperty("daysWithoutAccident").ValueKind);
    }

    [Fact]
    public async Task ScreenPayload_VisibleToViewerRole()
    {
        var admin = await CreateAdminClientAtFixedTimeAsync();
        var (viewer, _) = await CreateActiveUserAsync(admin, "screen-viewer", UserRole.Viewer);

        using var screen = await viewer.GetAsync("/api/signage/screen");
        Assert.Equal(HttpStatusCode.OK, screen.StatusCode);
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.SafetySpecialist)]
    public async Task AccidentManagement_OnlySafetyCounterRoles_CanAddAndList(UserRole managerRole)
    {
        var admin = await CreateAdminClientAtFixedTimeAsync();
        HttpClient manager;
        if (managerRole == UserRole.Admin)
        {
            manager = admin;
        }
        else
        {
            var (client, _) = await CreateActiveUserAsync(admin, $"accident-manager-{managerRole}", managerRole);
            manager = client;
        }

        using var safety = await PostAsync(manager, "/api/signage/accidents", new
        {
            date = "2026-12-10",
            description = "Kayma sonucu düşme"
        });
        Assert.Equal(HttpStatusCode.Created, safety.StatusCode);

        using var list = await manager.GetAsync("/api/signage/accidents");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var listJson = await ReadJsonAsync(list);
        Assert.Equal(1, listJson.RootElement.GetArrayLength());
        Assert.Equal("2026-12-10", listJson.RootElement[0].GetProperty("date").GetString());
    }

    [Theory]
    [InlineData(UserRole.Viewer)]
    [InlineData(UserRole.Participant)]
    public async Task AccidentManagement_NonManagerRoles_AreDeniedWithGenericMessage(UserRole role)
    {
        var admin = await CreateAdminClientAtFixedTimeAsync();
        var (client, _) = await CreateActiveUserAsync(admin, $"accident-{role}", role);

        using var add = await PostAsync(client, "/api/signage/accidents", new
        {
            date = "2026-12-10",
            description = "deneme"
        });
        Assert.Equal(HttpStatusCode.Forbidden, add.StatusCode);
        Assert.Contains("Bu işlem için yetkiniz yok.", await add.Content.ReadAsStringAsync());

        using var list = await client.GetAsync("/api/signage/accidents");
        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
    }

    [Fact]
    public async Task ViewerSession_CannotSendAnySignageMutation()
    {
        var admin = await CreateAdminClientAtFixedTimeAsync();
        var (viewer, _) = await CreateActiveUserAsync(admin, "viewer-mutation", UserRole.Viewer);

        using var addAccident = await PostAsync(viewer, "/api/signage/accidents", new
        {
            date = "2026-12-10",
            description = null as string
        });
        Assert.Equal(HttpStatusCode.Forbidden, addAccident.StatusCode);

        using var updateSettings = await PutAsync(viewer, "/api/signage/settings", new
        {
            counterStartDate = "2026-12-01",
            infoText = "yetkisiz"
        });
        Assert.Equal(HttpStatusCode.Forbidden, updateSettings.StatusCode);
    }

    [Fact]
    public async Task Accidents_AreAppendOnly_DeleteAndEditAreRejected()
    {
        var admin = await CreateAdminClientAtFixedTimeAsync();

        using var add = await PostAsync(admin, "/api/signage/accidents", new
        {
            date = "2026-12-10",
            description = "kayıt"
        });
        Assert.Equal(HttpStatusCode.Created, add.StatusCode);
        using var addJson = await ReadJsonAsync(add);
        var id = addJson.RootElement.GetProperty("id").GetGuid();

        // Silme/düzenleme ucu hiç yok: koleksiyon rotasına DELETE eşlenmemiş (405), /{id} rotası
        // hiç bulunmuyor (404) — iki yol da mutasyona kapalı.
        using var deleted = await admin.DeleteAsync("/api/signage/accidents");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, deleted.StatusCode);

        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);
        using var edited = await SignageApiFactory.SendJsonAsync(
            admin, HttpMethod.Patch, $"/api/signage/accidents/{id}", new { date = "2026-12-01" }, token);
        Assert.Equal(HttpStatusCode.NotFound, edited.StatusCode);
    }

    [Fact]
    public async Task Accidents_FutureDate_IsRejectedWithTurkishMessage()
    {
        var admin = await CreateAdminClientAtFixedTimeAsync();

        using var add = await PostAsync(admin, "/api/signage/accidents", new
        {
            date = "2026-12-16",
            description = null as string
        });
        Assert.Equal(HttpStatusCode.BadRequest, add.StatusCode);
        Assert.Contains("Kaza tarihi bugünden sonraki bir gün olamaz.", await add.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Settings_FutureStartDate_IsRejectedWithTurkishMessage()
    {
        var admin = await CreateAdminClientAtFixedTimeAsync();

        using var update = await PutAsync(admin, "/api/signage/settings", new
        {
            counterStartDate = "2026-12-16",
            infoText = ""
        });
        Assert.Equal(HttpStatusCode.BadRequest, update.StatusCode);
        Assert.Contains("Başlangıç günü bugünden sonraki bir gün olamaz.", await update.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Settings_GetReturnsCurrentValues_ForManagerRolesOnly()
    {
        var admin = await CreateAdminClientAtFixedTimeAsync();

        using var update = await PutAsync(admin, "/api/signage/settings", new
        {
            counterStartDate = "2026-12-01",
            infoText = "Mevcut duyuru"
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        using var get = await admin.GetAsync("/api/signage/settings");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        using var json = await ReadJsonAsync(get);
        Assert.Equal("2026-12-01", json.RootElement.GetProperty("counterStartDate").GetString());
        Assert.Equal("Mevcut duyuru", json.RootElement.GetProperty("infoText").GetString());

        var (viewer, _) = await CreateActiveUserAsync(admin, "settings-viewer", UserRole.Viewer);
        using var viewerGet = await viewer.GetAsync("/api/signage/settings");
        Assert.Equal(HttpStatusCode.Forbidden, viewerGet.StatusCode);
    }

    [Fact]
    public async Task Settings_InfoTextEditableBySafetySpecialist_EmptyTextIsValid()
    {
        var admin = await CreateAdminClientAtFixedTimeAsync();
        var (specialist, _) = await CreateActiveUserAsync(admin, "info-editor", UserRole.SafetySpecialist);

        using var first = await PutAsync(specialist, "/api/signage/settings", new
        {
            counterStartDate = "2026-12-01",
            infoText = "İSG haftası duyurusu"
        });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var screenAfterFirst = await specialist.GetAsync("/api/signage/screen");
        using var firstJson = await ReadJsonAsync(screenAfterFirst);
        Assert.Equal("İSG haftası duyurusu", firstJson.RootElement.GetProperty("infoText").GetString());

        using var emptied = await PutAsync(specialist, "/api/signage/settings", new
        {
            counterStartDate = "2026-12-01",
            infoText = ""
        });
        Assert.Equal(HttpStatusCode.OK, emptied.StatusCode);

        using var screenAfterEmpty = await specialist.GetAsync("/api/signage/screen");
        using var emptyJson = await ReadJsonAsync(screenAfterEmpty);
        Assert.Equal(string.Empty, emptyJson.RootElement.GetProperty("infoText").GetString());
    }

    [Fact]
    public async Task Settings_ViewerCannotEditInfoText()
    {
        var admin = await CreateAdminClientAtFixedTimeAsync();
        var (viewer, _) = await CreateActiveUserAsync(admin, "info-viewer", UserRole.Viewer);

        using var update = await PutAsync(viewer, "/api/signage/settings", new
        {
            counterStartDate = "2026-12-01",
            infoText = "yetkisiz değişiklik"
        });
        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
    }
}
