using System.Net;
using System.Text.Json;
using System.Threading.Channels;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Training;
using KurumsalSignage.Infrastructure.Persistence;
using KurumsalSignage.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TrainingTests : IdentityTestBase
{
    private const string EquipmentUrl = "/api/training/equipment";
    private const string CurrentTrainerUrl = "/api/training/sessions/current";
    private const string StartUrl = "/api/training/sessions";
    private const string EndUrl = "/api/training/sessions/active/end";
    private const string ParticipationCurrentUrl = "/api/training/participation/current";
    private const string JoinUrl = "/api/training/participation/join";
    private const string LeaveUrl = "/api/training/participation/leave";
    private const string HubUrl = "https://localhost/hubs/training";

    // Sabit saat: 2026-12-18 10:00 UTC.
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    public TrainingTests(PostgresFixture postgres) : base(postgres)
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

    private async Task<HttpResponseMessage> StartSessionAsync(
        HttpClient client,
        string? title = "Günün toolbox konusu",
        string? description = "Kısa bilgilendirme",
        IReadOnlyList<string>? equipmentIds = null,
        bool includeAntiforgeryToken = true)
    {
        var token = includeAntiforgeryToken ? await SignageApiFactory.GetAntiforgeryTokenAsync(client) : null;
        return await SignageApiFactory.SendJsonAsync(
            client,
            HttpMethod.Post,
            StartUrl,
            new
            {
                title,
                description,
                equipmentIds = equipmentIds ?? ["fire-extinguisher"]
            },
            token);
    }

    private Task<HttpResponseMessage> EndSessionAsync(HttpClient client, bool includeAntiforgeryToken = true) =>
        PostNoBodyAsync(client, EndUrl, includeAntiforgeryToken);

    private Task<HttpResponseMessage> JoinAsync(HttpClient client, bool includeAntiforgeryToken = true) =>
        PostNoBodyAsync(client, JoinUrl, includeAntiforgeryToken);

    private Task<HttpResponseMessage> LeaveAsync(HttpClient client, bool includeAntiforgeryToken = true) =>
        PostNoBodyAsync(client, LeaveUrl, includeAntiforgeryToken);

    private static async Task<HttpResponseMessage> PostNoBodyAsync(
        HttpClient client,
        string url,
        bool includeAntiforgeryToken)
    {
        var token = includeAntiforgeryToken ? await SignageApiFactory.GetAntiforgeryTokenAsync(client) : null;
        return await SignageApiFactory.SendJsonAsync(client, HttpMethod.Post, url, body: null, token);
    }

    private async Task<(HttpClient Client, string DisplayName)> CreateParticipantAsync(
        HttpClient admin,
        string username,
        string displayName)
    {
        using var created = await CreateUserAsync(
            admin,
            username,
            UserRole.Participant,
            displayName: displayName);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var client = await CreateClientAndWaitAsync();
        using var login = await SignageApiFactory.LoginAsync(client, username, "temporary-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var change = await PostAsync(client, "/api/auth/change-password", new
        {
            currentPassword = "temporary-pass-123",
            newPassword = "user-pass-123"
        });
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        return (client, displayName);
    }

    private async Task<(HttpClient Client, CookieContainerHandler Handler)> CreateCookieClientAsync()
    {
        var handler = new CookieContainerHandler();
        var client = Factory.CreateDefaultClient(new Uri("https://localhost"), handler);
        return (client, handler);
    }

    private async Task<(HttpClient Client, CookieContainerHandler Handler)> CreateAdminCookieClientAsync()
    {
        var (client, handler) = await CreateCookieClientAsync();
        await Factory.WaitForIdentityReadyAsync();
        using var login = await SignageApiFactory.LoginAsync(
            client,
            SignageApiFactory.AdminUsername,
            SignageApiFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var change = await PostAsync(client, "/api/auth/change-password", new
        {
            currentPassword = SignageApiFactory.AdminPassword,
            newPassword = "admin-new-pass-123"
        });
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        return (client, handler);
    }

    private async Task<(HttpClient Client, CookieContainerHandler Handler)> CreateParticipantWithHandlerAsync(
        HttpClient admin,
        string username,
        string displayName)
    {
        using var created = await CreateUserAsync(
            admin,
            username,
            UserRole.Participant,
            displayName: displayName);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var (client, handler) = await CreateCookieClientAsync();
        using var login = await SignageApiFactory.LoginAsync(client, username, "temporary-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var change = await PostAsync(client, "/api/auth/change-password", new
        {
            currentPassword = "temporary-pass-123",
            newPassword = "user-pass-123"
        });
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        return (client, handler);
    }

    private async Task<CookieContainerHandler> CreateParticipantHubHandlerAsync(string username)
    {
        var (client, handler) = await CreateCookieClientAsync();
        using var login = await SignageApiFactory.LoginAsync(client, username, "user-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return handler;
    }

    private static HubConnection CreateHubConnection(CookieContainerHandler handler) =>
        new HubConnectionBuilder()
            .WithUrl(HubUrl, options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => handler;
            })
            .Build();

    [Fact]
    public async Task StartSession_ValidatesFieldsAndRequiresKnownEquipment()
    {
        var admin = await CreateAdminAtNowAsync();

        using var catalog = await admin.GetAsync(EquipmentUrl);
        Assert.Equal(HttpStatusCode.OK, catalog.StatusCode);
        using var catalogJson = await ReadJsonAsync(catalog);
        var equipment = catalogJson.RootElement.EnumerateArray().ToList();
        Assert.Equal(10, equipment.Count);
        Assert.Contains(equipment, item =>
            item.GetProperty("id").GetString() == "ppe"
            && item.GetProperty("name").GetString() == "Kişisel koruyucu donanım (KKD)");

        using var emptyTitle = await StartSessionAsync(admin, title: "   ");
        Assert.Equal(HttpStatusCode.BadRequest, emptyTitle.StatusCode);
        Assert.Equal("Eğitim konusu zorunludur.", await ReadTitleAsync(emptyTitle));

        using var longTitle = await StartSessionAsync(admin, title: new string('K', 121));
        Assert.Equal(HttpStatusCode.BadRequest, longTitle.StatusCode);
        Assert.Contains("120", await ReadTitleAsync(longTitle));

        using var longDescription = await StartSessionAsync(admin, description: new string('A', 501));
        Assert.Equal(HttpStatusCode.BadRequest, longDescription.StatusCode);
        Assert.Contains("500", await ReadTitleAsync(longDescription));

        using var noEquipment = await StartSessionAsync(admin, equipmentIds: []);
        Assert.Equal(HttpStatusCode.BadRequest, noEquipment.StatusCode);
        Assert.Equal("En az bir ekipman seçmelisiniz.", await ReadTitleAsync(noEquipment));

        using var unknownEquipment = await StartSessionAsync(admin, equipmentIds: ["unknown-tool"]);
        Assert.Equal(HttpStatusCode.BadRequest, unknownEquipment.StatusCode);
        Assert.Equal("Geçersiz ekipman seçimi.", await ReadTitleAsync(unknownEquipment));

        using var blankEquipment = await StartSessionAsync(admin, equipmentIds: ["  "]);
        Assert.Equal(HttpStatusCode.BadRequest, blankEquipment.StatusCode);
        Assert.Equal("Geçersiz ekipman seçimi.", await ReadTitleAsync(blankEquipment));

        // Hiçbir geçersiz istek oturum oluşturmaz.
        using var emptyCurrent = await admin.GetAsync(CurrentTrainerUrl);
        using var emptyCurrentJson = await ReadJsonAsync(emptyCurrent);
        Assert.Equal(JsonValueKind.Null, emptyCurrentJson.RootElement.GetProperty("active").ValueKind);
        Assert.Equal(JsonValueKind.Null, emptyCurrentJson.RootElement.GetProperty("lastEnded").ValueKind);

        // Sınır değerler kabul edilir; başlık/açıklama kırpılır ve ekipmanlar tekilleştirilir.
        using var boundaries = await StartSessionAsync(
            admin,
            title: "  " + new string('K', 120) + "  ",
            description: new string('A', 500),
            equipmentIds: ["fire-extinguisher", "ppe", "fire-extinguisher"]);
        Assert.Equal(HttpStatusCode.OK, boundaries.StatusCode);
        using var boundariesJson = await ReadJsonAsync(boundaries);
        Assert.Equal(new string('K', 120), boundariesJson.RootElement.GetProperty("title").GetString());
        Assert.Equal(new string('A', 500), boundariesJson.RootElement.GetProperty("description").GetString());
        Assert.Equal(Now, boundariesJson.RootElement.GetProperty("startedAtUtc").GetDateTimeOffset());
        Assert.Equal(2, boundariesJson.RootElement.GetProperty("equipment").GetArrayLength());
        Assert.Equal(0, boundariesJson.RootElement.GetProperty("participants").GetArrayLength());
    }

    [Fact]
    public async Task StartSession_RejectsWhenAnotherSessionIsActive()
    {
        var admin = await CreateAdminAtNowAsync();

        using var first = await StartSessionAsync(admin, title: "İlk oturum");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var second = await StartSessionAsync(admin, title: "İkinci oturum");
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("Zaten aktif bir eğitim oturumu var.", await ReadTitleAsync(second));

        using var current = await admin.GetAsync(CurrentTrainerUrl);
        using var currentJson = await ReadJsonAsync(current);
        Assert.Equal("İlk oturum", currentJson.RootElement.GetProperty("active").GetProperty("title").GetString());
    }

    [Fact]
    public async Task SessionStarted_PushesToConnectedParticipantHub()
    {
        var admin = await CreateAdminAtNowAsync();
        _ = await CreateParticipantAsync(admin, "train-hub-participant", "Hub Katılımcı");
        await Factory.WaitForIdentityReadyAsync();

        var handler = await CreateParticipantHubHandlerAsync("train-hub-participant");
        var changed = Channel.CreateUnbounded<JsonElement?>();
        await using var connection = CreateHubConnection(handler);
        connection.On<JsonElement?>("SessionChanged", payload => changed.Writer.TryWrite(payload));
        await connection.StartAsync();

        try
        {
            using var started = await StartSessionAsync(
                admin,
                title: "Yangın güvenliği",
                description: "Tahliye yolları ve söndürücü kullanımı",
                equipmentIds: ["fire-extinguisher", "emergency-exit"]);
            Assert.Equal(HttpStatusCode.OK, started.StatusCode);
            using var startedJson = await ReadJsonAsync(started);
            var sessionId = startedJson.RootElement.GetProperty("id").GetGuid();

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var payload = await changed.Reader.ReadAsync(timeout.Token);
            Assert.NotNull(payload);
            Assert.Equal(sessionId, payload!.Value.GetProperty("id").GetGuid());
            Assert.Equal("Yangın güvenliği", payload.Value.GetProperty("title").GetString());
            Assert.Equal("Tahliye yolları ve söndürücü kullanımı", payload.Value.GetProperty("description").GetString());
            Assert.Equal(Now, payload.Value.GetProperty("startedAtUtc").GetDateTimeOffset());
            var equipmentIds = payload.Value.GetProperty("equipmentIds").EnumerateArray().Select(item => item.GetString()).ToList();
            Assert.Equal(["fire-extinguisher", "emergency-exit"], equipmentIds);
        }
        finally
        {
            await connection.StopAsync();
        }
    }

    [Fact]
    public async Task ParticipantCurrent_ExposesActiveSessionWhileOpen()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateParticipantAsync(admin, "train-current-participant", "Selin Arslan");

        using var started = await StartSessionAsync(
            admin,
            title: "Kimyasal depolama",
            description: "Etiket ve depolama kuralları",
            equipmentIds: ["chemical-storage", "ppe"]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);

        using var active = await participant.GetAsync(ParticipationCurrentUrl);
        Assert.Equal(HttpStatusCode.OK, active.StatusCode);
        using var activeJson = await ReadJsonAsync(active);
        var activeSession = activeJson.RootElement.GetProperty("activeSession");
        Assert.Equal("Kimyasal depolama", activeSession.GetProperty("title").GetString());
        Assert.Equal("Etiket ve depolama kuralları", activeSession.GetProperty("description").GetString());
        var equipment = activeSession.GetProperty("equipment").EnumerateArray().ToList();
        Assert.Equal(
            ["Kimyasal depolama", "Kişisel koruyucu donanım (KKD)"],
            equipment.Select(item => item.GetProperty("name").GetString()).ToList());
        Assert.Equal(JsonValueKind.Null, activeJson.RootElement.GetProperty("myParticipation").ValueKind);
        Assert.Equal(JsonValueKind.Null, activeJson.RootElement.GetProperty("lastFinished").ValueKind);

        using var ended = await EndSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);

        using var afterEnd = await participant.GetAsync(ParticipationCurrentUrl);
        using var afterEndJson = await ReadJsonAsync(afterEnd);
        Assert.Equal(JsonValueKind.Null, afterEndJson.RootElement.GetProperty("activeSession").ValueKind);
        Assert.Equal(JsonValueKind.Null, afterEndJson.RootElement.GetProperty("lastFinished").ValueKind);
    }

    [Fact]
    public async Task JoinAndLeave_RecordUtcTimesAndRejectRepeatJoin()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateParticipantAsync(admin, "train-join-participant", "Ali Veli");
        var (other, _) = await CreateParticipantAsync(admin, "train-join-other", "Ayşe Yılmaz");

        using var started = await StartSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        using var startedJson = await ReadJsonAsync(started);
        var sessionId = startedJson.RootElement.GetProperty("id").GetGuid();

        // Katılmamış kullanıcı ayrılmaya çalışırsa reddedilir.
        using var leaveWithoutJoin = await LeaveAsync(other);
        Assert.Equal(HttpStatusCode.Conflict, leaveWithoutJoin.StatusCode);
        Assert.Equal("Bu oturuma katılmıyorsunuz.", await ReadTitleAsync(leaveWithoutJoin));

        Clock.Set(Now.AddSeconds(10));
        using var joined = await JoinAsync(participant);
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        using var joinedJson = await ReadJsonAsync(joined);
        Assert.Equal(sessionId, joinedJson.RootElement.GetProperty("sessionId").GetGuid());
        Assert.Equal(Now.AddSeconds(10), joinedJson.RootElement.GetProperty("joinedAtUtc").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, joinedJson.RootElement.GetProperty("leftAtUtc").ValueKind);
        Assert.True(joinedJson.RootElement.GetProperty("isOpen").GetBoolean());

        using var repeat = await JoinAsync(participant);
        Assert.Equal(HttpStatusCode.Conflict, repeat.StatusCode);
        Assert.Equal("Bu oturuma zaten katıldınız.", await ReadTitleAsync(repeat));

        using var currentJoined = await participant.GetAsync(ParticipationCurrentUrl);
        using var currentJoinedJson = await ReadJsonAsync(currentJoined);
        var mine = currentJoinedJson.RootElement.GetProperty("myParticipation");
        Assert.Equal(Now.AddSeconds(10), mine.GetProperty("joinedAtUtc").GetDateTimeOffset());
        Assert.True(mine.GetProperty("isOpen").GetBoolean());

        Clock.Set(Now.AddSeconds(25).AddMilliseconds(700));
        using var left = await LeaveAsync(participant);
        Assert.Equal(HttpStatusCode.OK, left.StatusCode);
        using var leftJson = await ReadJsonAsync(left);
        Assert.Equal(Now.AddSeconds(25).AddMilliseconds(700), leftJson.RootElement.GetProperty("leftAtUtc").GetDateTimeOffset());
        Assert.False(leftJson.RootElement.GetProperty("isOpen").GetBoolean());

        using var leaveAgain = await LeaveAsync(participant);
        Assert.Equal(HttpStatusCode.Conflict, leaveAgain.StatusCode);
        Assert.Equal("Bu oturuma katılmıyorsunuz.", await ReadTitleAsync(leaveAgain));

        using var rejoin = await JoinAsync(participant);
        Assert.Equal(HttpStatusCode.Conflict, rejoin.StatusCode);
        Assert.Equal("Bu oturuma zaten katıldınız.", await ReadTitleAsync(rejoin));

        using var currentLeft = await participant.GetAsync(ParticipationCurrentUrl);
        using var currentLeftJson = await ReadJsonAsync(currentLeft);
        var mineLeft = currentLeftJson.RootElement.GetProperty("myParticipation");
        Assert.False(mineLeft.GetProperty("isOpen").GetBoolean());
        Assert.Equal(Now.AddSeconds(25).AddMilliseconds(700), mineLeft.GetProperty("leftAtUtc").GetDateTimeOffset());
    }

    [Fact]
    public async Task JoinLeave_WhenNoActiveSession_ReturnTurkishError()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateParticipantAsync(admin, "train-no-active", "Mehmet Kaya");

        using var joinNone = await JoinAsync(participant);
        Assert.Equal(HttpStatusCode.NotFound, joinNone.StatusCode);
        Assert.Equal("Aktif eğitim yok.", await ReadTitleAsync(joinNone));

        using var leaveNone = await LeaveAsync(participant);
        Assert.Equal(HttpStatusCode.NotFound, leaveNone.StatusCode);
        Assert.Equal("Aktif eğitim yok.", await ReadTitleAsync(leaveNone));

        using var currentNone = await participant.GetAsync(ParticipationCurrentUrl);
        using var currentNoneJson = await ReadJsonAsync(currentNone);
        Assert.Equal(JsonValueKind.Null, currentNoneJson.RootElement.GetProperty("activeSession").ValueKind);
        Assert.Equal(JsonValueKind.Null, currentNoneJson.RootElement.GetProperty("myParticipation").ValueKind);
        Assert.Equal(JsonValueKind.Null, currentNoneJson.RootElement.GetProperty("lastFinished").ValueKind);

        using var started = await StartSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        using var joined = await JoinAsync(participant);
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);

        using var ended = await EndSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);

        using var joinAfterEnd = await JoinAsync(participant);
        Assert.Equal(HttpStatusCode.NotFound, joinAfterEnd.StatusCode);
        Assert.Equal("Aktif eğitim yok.", await ReadTitleAsync(joinAfterEnd));

        using var leaveAfterEnd = await LeaveAsync(participant);
        Assert.Equal(HttpStatusCode.NotFound, leaveAfterEnd.StatusCode);
        Assert.Equal("Aktif eğitim yok.", await ReadTitleAsync(leaveAfterEnd));
    }

    [Fact]
    public async Task JoinAndLeave_PushLiveParticipantListToTrainerHub()
    {
        Clock.Set(Now);
        var (admin, trainerHandler) = await CreateAdminCookieClientAsync();
        var (first, participantHandler) = await CreateParticipantWithHandlerAsync(admin, "train-hub-first", "Ayşe Yılmaz");
        var (second, _) = await CreateParticipantAsync(admin, "train-hub-second", "Mehmet Kaya");
        await Factory.WaitForIdentityReadyAsync();

        var trainerUpdates = Channel.CreateUnbounded<JsonElement>();
        var participantUpdates = Channel.CreateUnbounded<JsonElement>();
        await using var trainerConnection = CreateHubConnection(trainerHandler);
        trainerConnection.On<JsonElement>("ParticipantsChanged", payload => trainerUpdates.Writer.TryWrite(payload));
        await using var participantConnection = CreateHubConnection(participantHandler);
        participantConnection.On<JsonElement>("ParticipantsChanged", payload => participantUpdates.Writer.TryWrite(payload));
        await trainerConnection.StartAsync();
        await participantConnection.StartAsync();

        try
        {
            using var started = await StartSessionAsync(admin);
            Assert.Equal(HttpStatusCode.OK, started.StatusCode);

            Clock.Set(Now.AddSeconds(1));
            using var firstJoin = await JoinAsync(first);
            Assert.Equal(HttpStatusCode.OK, firstJoin.StatusCode);

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var afterFirstJoin = await trainerUpdates.Reader.ReadAsync(timeout.Token);
            var firstList = afterFirstJoin.EnumerateArray().ToList();
            Assert.Single(firstList);
            Assert.Equal("Ayşe Yılmaz", firstList[0].GetProperty("displayName").GetString());
            Assert.Equal(Now.AddSeconds(1), firstList[0].GetProperty("joinedAtUtc").GetDateTimeOffset());
            Assert.Equal(JsonValueKind.Null, firstList[0].GetProperty("leftAtUtc").ValueKind);
            Assert.Equal(JsonValueKind.Null, firstList[0].GetProperty("durationSeconds").ValueKind);

            Clock.Set(Now.AddSeconds(5));
            using var secondJoin = await JoinAsync(second);
            Assert.Equal(HttpStatusCode.OK, secondJoin.StatusCode);
            var afterSecondJoin = await trainerUpdates.Reader.ReadAsync(timeout.Token);
            var secondList = afterSecondJoin.EnumerateArray().ToList();
            Assert.Equal(
                ["Ayşe Yılmaz", "Mehmet Kaya"],
                secondList.Select(item => item.GetProperty("displayName").GetString()).ToList());

            Clock.Set(Now.AddSeconds(8));
            using var firstLeave = await LeaveAsync(first);
            Assert.Equal(HttpStatusCode.OK, firstLeave.StatusCode);
            var afterLeave = await trainerUpdates.Reader.ReadAsync(timeout.Token);
            var leaveList = afterLeave.EnumerateArray().ToList();
            Assert.Single(leaveList);
            Assert.Equal("Mehmet Kaya", leaveList[0].GetProperty("displayName").GetString());

            // Katılımcı bağlantısı eğitmen grubunda değildir; canlı listeyi almaz.
            Assert.False(participantUpdates.Reader.TryRead(out _));

            using var trainerCurrent = await admin.GetAsync(CurrentTrainerUrl);
            using var trainerCurrentJson = await ReadJsonAsync(trainerCurrent);
            var liveParticipants = trainerCurrentJson.RootElement
                .GetProperty("active")
                .GetProperty("participants")
                .EnumerateArray()
                .ToList();
            Assert.Single(liveParticipants);
            Assert.Equal("Mehmet Kaya", liveParticipants[0].GetProperty("displayName").GetString());

            using var ended = await EndSessionAsync(admin);
            Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
            var afterEnd = await trainerUpdates.Reader.ReadAsync(timeout.Token);
            Assert.Equal(0, afterEnd.GetArrayLength());
        }
        finally
        {
            await participantConnection.StopAsync();
            await trainerConnection.StopAsync();
        }
    }

    [Fact]
    public async Task EndSession_ClosesParticipations_ComputesDurationsAndRejectsFurtherJoins()
    {
        Clock.Set(Now);
        var (admin, trainerHandler) = await CreateAdminCookieClientAsync();
        var (first, _) = await CreateParticipantAsync(admin, "train-end-first", "Ali Veli");
        var (second, _) = await CreateParticipantAsync(admin, "train-end-second", "Ayşe Yılmaz");
        await Factory.WaitForIdentityReadyAsync();

        var sessionEvents = Channel.CreateUnbounded<JsonElement?>();
        await using var trainerConnection = CreateHubConnection(trainerHandler);
        trainerConnection.On<JsonElement?>("SessionChanged", payload => sessionEvents.Writer.TryWrite(payload));
        await trainerConnection.StartAsync();

        try
        {
            using var started = await StartSessionAsync(admin, title: "Yüksekte çalışma");
            Assert.Equal(HttpStatusCode.OK, started.StatusCode);

            Clock.Set(Now.AddSeconds(0));
            using var firstJoin = await JoinAsync(first);
            Assert.Equal(HttpStatusCode.OK, firstJoin.StatusCode);

            Clock.Set(Now.AddSeconds(2));
            using var secondJoin = await JoinAsync(second);
            Assert.Equal(HttpStatusCode.OK, secondJoin.StatusCode);

            Clock.Set(Now.AddSeconds(4).AddMilliseconds(900));
            using var firstLeave = await LeaveAsync(first);
            Assert.Equal(HttpStatusCode.OK, firstLeave.StatusCode);

            Clock.Set(Now.AddSeconds(10).AddMilliseconds(500));
            using var ended = await EndSessionAsync(admin);
            Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
            using var endedJson = await ReadJsonAsync(ended);
            Assert.Equal(Now.AddSeconds(10).AddMilliseconds(500), endedJson.RootElement.GetProperty("endedAtUtc").GetDateTimeOffset());

            var summary = endedJson.RootElement.GetProperty("participants").EnumerateArray().ToList();
            Assert.Equal(2, summary.Count);

            // Ali 0 -> 4.9 sn: aşağı yuvarlanmış 4 sn; Ayşe 2 -> 10.5 sn: 8 sn.
            Assert.Equal("Ali Veli", summary[0].GetProperty("displayName").GetString());
            Assert.Equal(Now, summary[0].GetProperty("joinedAtUtc").GetDateTimeOffset());
            Assert.Equal(Now.AddSeconds(4).AddMilliseconds(900), summary[0].GetProperty("leftAtUtc").GetDateTimeOffset());
            Assert.Equal(4, summary[0].GetProperty("durationSeconds").GetInt32());

            Assert.Equal("Ayşe Yılmaz", summary[1].GetProperty("displayName").GetString());
            Assert.Equal(Now.AddSeconds(2), summary[1].GetProperty("joinedAtUtc").GetDateTimeOffset());
            Assert.Equal(Now.AddSeconds(10).AddMilliseconds(500), summary[1].GetProperty("leftAtUtc").GetDateTimeOffset());
            Assert.Equal(8, summary[1].GetProperty("durationSeconds").GetInt32());

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            JsonElement? endedEvent = null;
            while (endedEvent is null)
            {
                endedEvent = await sessionEvents.Reader.ReadAsync(timeout.Token);
            }

            using var secondEnd = await EndSessionAsync(admin);
            Assert.Equal(HttpStatusCode.NotFound, secondEnd.StatusCode);
            Assert.Equal("Aktif eğitim yok.", await ReadTitleAsync(secondEnd));

            using var joinAfterEnd = await JoinAsync(first);
            Assert.Equal(HttpStatusCode.NotFound, joinAfterEnd.StatusCode);
            Assert.Equal("Aktif eğitim yok.", await ReadTitleAsync(joinAfterEnd));

            using var trainerCurrent = await admin.GetAsync(CurrentTrainerUrl);
            using var trainerCurrentJson = await ReadJsonAsync(trainerCurrent);
            Assert.Equal(JsonValueKind.Null, trainerCurrentJson.RootElement.GetProperty("active").ValueKind);
            var lastEnded = trainerCurrentJson.RootElement.GetProperty("lastEnded");
            Assert.Equal("Yüksekte çalışma", lastEnded.GetProperty("title").GetString());
            var lastParticipants = lastEnded.GetProperty("participants").EnumerateArray().ToList();
            Assert.Equal(2, lastParticipants.Count);
            Assert.Equal(4, lastParticipants[0].GetProperty("durationSeconds").GetInt32());
            Assert.Equal(8, lastParticipants[1].GetProperty("durationSeconds").GetInt32());

            using var firstCurrent = await first.GetAsync(ParticipationCurrentUrl);
            using var firstCurrentJson = await ReadJsonAsync(firstCurrent);
            Assert.Equal(JsonValueKind.Null, firstCurrentJson.RootElement.GetProperty("activeSession").ValueKind);
            var firstFinished = firstCurrentJson.RootElement.GetProperty("lastFinished");
            Assert.Equal("Yüksekte çalışma", firstFinished.GetProperty("title").GetString());
            Assert.Equal(4, firstFinished.GetProperty("durationSeconds").GetInt32());
            Assert.Equal(Now, firstFinished.GetProperty("joinedAtUtc").GetDateTimeOffset());
            Assert.Equal(Now.AddSeconds(4).AddMilliseconds(900), firstFinished.GetProperty("leftAtUtc").GetDateTimeOffset());
        }
        finally
        {
            await trainerConnection.StopAsync();
        }
    }

    [Fact]
    public async Task ParticipantCurrent_ContainsOnlyOwnParticipation()
    {
        var admin = await CreateAdminAtNowAsync();
        var (first, _) = await CreateParticipantAsync(admin, "train-own-first", "Ali Veli");
        var (second, _) = await CreateParticipantAsync(admin, "train-own-second", "Ayşe Yılmaz");

        using var started = await StartSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);

        using var firstJoin = await JoinAsync(first);
        Assert.Equal(HttpStatusCode.OK, firstJoin.StatusCode);
        Clock.Set(Now.AddSeconds(5));
        using var secondJoin = await JoinAsync(second);
        Assert.Equal(HttpStatusCode.OK, secondJoin.StatusCode);

        // Aktif oturumda yanıt yalnız kendi katılımını içerir; diğer katılımcının adı geçmez.
        using var activeResponse = await first.GetAsync(ParticipationCurrentUrl);
        var activeBody = await activeResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, activeResponse.StatusCode);
        Assert.DoesNotContain("Ayşe Yılmaz", activeBody);
        using var activeJson = JsonDocument.Parse(activeBody);
        Assert.Equal(
            Now,
            activeJson.RootElement.GetProperty("myParticipation").GetProperty("joinedAtUtc").GetDateTimeOffset());

        Clock.Set(Now.AddSeconds(20));
        using var ended = await EndSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);

        using var firstAfter = await first.GetAsync(ParticipationCurrentUrl);
        var firstBody = await firstAfter.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, firstAfter.StatusCode);
        Assert.DoesNotContain("Ayşe Yılmaz", firstBody);
        using var firstJson = JsonDocument.Parse(firstBody);
        var firstFinished = firstJson.RootElement.GetProperty("lastFinished");
        Assert.Equal(20, firstFinished.GetProperty("durationSeconds").GetInt32());
        Assert.Equal(JsonValueKind.Null, firstJson.RootElement.GetProperty("activeSession").ValueKind);
        Assert.Equal(JsonValueKind.Null, firstJson.RootElement.GetProperty("myParticipation").ValueKind);

        using var secondAfter = await second.GetAsync(ParticipationCurrentUrl);
        var secondBody = await secondAfter.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Ali Veli", secondBody);
        using var secondJson = JsonDocument.Parse(secondBody);
        Assert.Equal(15, secondJson.RootElement.GetProperty("lastFinished").GetProperty("durationSeconds").GetInt32());
    }

    [Fact]
    public async Task TrainingManagement_RoleMatrixAndAnonymousRejections()
    {
        var admin = await CreateAdminAtNowAsync();
        var (specialist, _) = await CreateActiveUserAsync(admin, "train-specialist", UserRole.SafetySpecialist);
        var (viewer, _) = await CreateActiveUserAsync(admin, "train-viewer", UserRole.Viewer);
        var (participant, _) = await CreateParticipantAsync(admin, "train-role-participant", "Selin Arslan");

        foreach (var (client, role) in new[] { (viewer, "Viewer"), (participant, "Participant") })
        {
            using var equipment = await client.GetAsync(EquipmentUrl);
            Assert.Equal(HttpStatusCode.Forbidden, equipment.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(equipment));

            using var current = await client.GetAsync(CurrentTrainerUrl);
            Assert.Equal(HttpStatusCode.Forbidden, current.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(current));

            using var start = await StartSessionAsync(client);
            Assert.Equal(HttpStatusCode.Forbidden, start.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(start));

            using var end = await EndSessionAsync(client);
            Assert.Equal(HttpStatusCode.Forbidden, end.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(end));
        }

        // İSG Sorumlusu oturum başlatır, görür ve bitirir.
        using var specialistEquipment = await specialist.GetAsync(EquipmentUrl);
        Assert.Equal(HttpStatusCode.OK, specialistEquipment.StatusCode);
        using var specialistStart = await StartSessionAsync(specialist, title: "İSG oturumu");
        Assert.Equal(HttpStatusCode.OK, specialistStart.StatusCode);
        using var specialistCurrent = await specialist.GetAsync(CurrentTrainerUrl);
        Assert.Equal(HttpStatusCode.OK, specialistCurrent.StatusCode);

        // Katılım uçları yalnız Katılımcı rolündedir; diğer roller 403 alır.
        foreach (var forbidden in new[] { admin, specialist, viewer })
        {
            using var current = await forbidden.GetAsync(ParticipationCurrentUrl);
            Assert.Equal(HttpStatusCode.Forbidden, current.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(current));

            using var join = await JoinAsync(forbidden);
            Assert.Equal(HttpStatusCode.Forbidden, join.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(join));

            using var leave = await LeaveAsync(forbidden);
            Assert.Equal(HttpStatusCode.Forbidden, leave.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(leave));
        }

        using var participantCurrent = await participant.GetAsync(ParticipationCurrentUrl);
        Assert.Equal(HttpStatusCode.OK, participantCurrent.StatusCode);
        using var participantJoin = await JoinAsync(participant);
        Assert.Equal(HttpStatusCode.OK, participantJoin.StatusCode);

        using var specialistEnd = await EndSessionAsync(specialist);
        Assert.Equal(HttpStatusCode.OK, specialistEnd.StatusCode);

        // Anonim istekler 401 ile reddedilir.
        var anonymous = await CreateClientAndWaitAsync();
        using var anonEquipment = await anonymous.GetAsync(EquipmentUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, anonEquipment.StatusCode);
        using var anonCurrent = await anonymous.GetAsync(CurrentTrainerUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, anonCurrent.StatusCode);
        using var anonStart = await SignageApiFactory.SendJsonAsync(
            anonymous, HttpMethod.Post, StartUrl, new { title = "Anonim", equipmentIds = new[] { "ppe" } }, null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonStart.StatusCode);
        using var anonEnd = await SignageApiFactory.SendJsonAsync(anonymous, HttpMethod.Post, EndUrl, null, null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonEnd.StatusCode);
        using var anonParticipation = await anonymous.GetAsync(ParticipationCurrentUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, anonParticipation.StatusCode);
        using var anonJoin = await SignageApiFactory.SendJsonAsync(anonymous, HttpMethod.Post, JoinUrl, null, null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonJoin.StatusCode);
        using var anonLeave = await SignageApiFactory.SendJsonAsync(anonymous, HttpMethod.Post, LeaveUrl, null, null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonLeave.StatusCode);
    }

    [Fact]
    public async Task TrainingMutations_WithoutAntiforgeryToken_Return400()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateParticipantAsync(admin, "train-csrf-participant", "Selin Arslan");

        using var startWithoutToken = await StartSessionAsync(admin, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, startWithoutToken.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(startWithoutToken));

        using var startWithToken = await StartSessionAsync(admin, title: "Tokenlı oturum", includeAntiforgeryToken: true);
        Assert.Equal(HttpStatusCode.OK, startWithToken.StatusCode);

        using var joinWithoutToken = await JoinAsync(participant, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, joinWithoutToken.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(joinWithoutToken));

        using var joinWithToken = await JoinAsync(participant);
        Assert.Equal(HttpStatusCode.OK, joinWithToken.StatusCode);

        using var leaveWithoutToken = await LeaveAsync(participant, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, leaveWithoutToken.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(leaveWithoutToken));

        using var endWithoutToken = await EndSessionAsync(admin, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, endWithoutToken.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(endWithoutToken));

        // Token'sız istekler durumu değiştirmedi.
        using var current = await admin.GetAsync(CurrentTrainerUrl);
        using var currentJson = await ReadJsonAsync(current);
        var active = currentJson.RootElement.GetProperty("active");
        Assert.Equal("Tokenlı oturum", active.GetProperty("title").GetString());
        Assert.Single(active.GetProperty("participants").EnumerateArray());

        using var endWithToken = await EndSessionAsync(admin, includeAntiforgeryToken: true);
        Assert.Equal(HttpStatusCode.OK, endWithToken.StatusCode);
    }

    [Fact]
    public async Task TrainingHub_AnonymousConnection_IsRejected()
    {
        await CreateClientAndWaitAsync();

        // Handler TestServer'a zincirlenir; aksi halde bağlantı sunucuya hiç ulaşmadan
        // fırlar ve test hub yetkilendirmesi bozulduğunda kırmızıya dönmez (VERIFY M-1).
        var handler = new CookieContainerHandler();
        using var anonymousClient = Factory.CreateDefaultClient(new Uri("https://localhost"), handler);
        await using var anonymousConnection = CreateHubConnection(handler);

        var exception = await Assert.ThrowsAnyAsync<Exception>(() => anonymousConnection.StartAsync());
        Assert.Contains("401", exception.ToString());
        Assert.Equal(HubConnectionState.Disconnected, anonymousConnection.State);

        // Kimlikli katılımcı bağlantısı hub'a bağlanabilir.
        var admin = await CreateAdminAtNowAsync();
        _ = await CreateParticipantAsync(admin, "train-hub-auth", "Selin Arslan");
        var authenticatedHandler = await CreateParticipantHubHandlerAsync("train-hub-auth");
        await using var authenticatedConnection = CreateHubConnection(authenticatedHandler);
        await authenticatedConnection.StartAsync();
        Assert.Equal(HubConnectionState.Connected, authenticatedConnection.State);
        await authenticatedConnection.StopAsync();
    }

    [Fact]
    public async Task ActiveSessionAndParticipations_SurviveServerRestart()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateParticipantAsync(admin, "train-restart-participant", "Selin Arslan");

        using var started = await StartSessionAsync(
            admin,
            title: "Kalıcı oturum",
            description: "Yeniden başlatma sonrası korunur",
            equipmentIds: ["forklift", "ppe"]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        using var startedJson = await ReadJsonAsync(started);
        var sessionId = startedJson.RootElement.GetProperty("id").GetGuid();

        Clock.Set(Now.AddSeconds(3));
        using var joined = await JoinAsync(participant);
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);

        // Sunucu yeniden başlatma simülasyonu: aynı veritabanına bağlanan yeni bir uygulama örneği.
        await using var restarted = new SignageApiFactory(ConnectionString);
        restarted.Clock.Set(Now.AddSeconds(30));
        var restartedAdmin = restarted.CreateApiClient();
        await restarted.WaitForIdentityReadyAsync();
        using var adminLogin = await SignageApiFactory.LoginAsync(
            restartedAdmin, SignageApiFactory.AdminUsername, "admin-new-pass-123");
        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);

        using var trainerCurrent = await restartedAdmin.GetAsync(CurrentTrainerUrl);
        Assert.Equal(HttpStatusCode.OK, trainerCurrent.StatusCode);
        using var trainerCurrentJson = await ReadJsonAsync(trainerCurrent);
        var active = trainerCurrentJson.RootElement.GetProperty("active");
        Assert.Equal(sessionId, active.GetProperty("id").GetGuid());
        Assert.Equal("Kalıcı oturum", active.GetProperty("title").GetString());
        Assert.Equal(2, active.GetProperty("equipment").GetArrayLength());
        var participants = active.GetProperty("participants").EnumerateArray().ToList();
        Assert.Single(participants);
        Assert.Equal("Selin Arslan", participants[0].GetProperty("displayName").GetString());
        Assert.Equal(Now.AddSeconds(3), participants[0].GetProperty("joinedAtUtc").GetDateTimeOffset());

        var restartedParticipant = restarted.CreateApiClient();
        using var participantLogin = await SignageApiFactory.LoginAsync(
            restartedParticipant, "train-restart-participant", "user-pass-123");
        Assert.Equal(HttpStatusCode.OK, participantLogin.StatusCode);
        using var participantCurrent = await restartedParticipant.GetAsync(ParticipationCurrentUrl);
        using var participantCurrentJson = await ReadJsonAsync(participantCurrent);
        Assert.Equal(sessionId, participantCurrentJson.RootElement.GetProperty("activeSession").GetProperty("id").GetGuid());
        var mine = participantCurrentJson.RootElement.GetProperty("myParticipation");
        Assert.True(mine.GetProperty("isOpen").GetBoolean());
        Assert.Equal(Now.AddSeconds(3), mine.GetProperty("joinedAtUtc").GetDateTimeOffset());

        // Yeniden başlatma sonrası bitirme: katılım süresi 30 - 3 = 27 sn.
        var endToken = await SignageApiFactory.GetAntiforgeryTokenAsync(restartedAdmin);
        using var ended = await SignageApiFactory.SendJsonAsync(
            restartedAdmin, HttpMethod.Post, EndUrl, null, endToken);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        using var endedJson = await ReadJsonAsync(ended);
        var summary = endedJson.RootElement.GetProperty("participants").EnumerateArray().ToList();
        Assert.Single(summary);
        Assert.Equal(27, summary[0].GetProperty("durationSeconds").GetInt32());
    }

    [Fact]
    public async Task ConcurrentStarts_AllowOnlyOneActiveSession()
    {
        var admin = await CreateAdminAtNowAsync();
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);

        var titles = new[] { "Eşzamanlı birinci", "Eşzamanlı ikinci", "Eşzamanlı üçüncü" };
        var responses = await Task.WhenAll(titles.Select(title =>
            SignageApiFactory.SendJsonAsync(
                admin,
                HttpMethod.Post,
                StartUrl,
                new { title, description = "Eşzamanlı", equipmentIds = new[] { "fire-extinguisher" } },
                token)));

        var successful = responses.Where(response => response.StatusCode == HttpStatusCode.OK).ToList();
        var conflicts = responses.Where(response => response.StatusCode == HttpStatusCode.Conflict).ToList();
        Assert.Single(successful);
        Assert.Equal(titles.Length - 1, conflicts.Count);
        foreach (var conflict in conflicts)
        {
            Assert.Equal("Zaten aktif bir eğitim oturumu var.", await ReadTitleAsync(conflict));
        }

        using var current = await admin.GetAsync(CurrentTrainerUrl);
        using var currentJson = await ReadJsonAsync(current);
        Assert.Contains(
            currentJson.RootElement.GetProperty("active").GetProperty("title").GetString(),
            titles);
    }

    [Fact]
    public async Task TrainingSessions_AllowOnlyOneActiveSessionAtDatabaseLevel()
    {
        // B-16 kalıcı regression guard: spec 0009 R-1 değişmezi veritabanı seviyesinde zorlanmalı —
        // ended_at_utc IS NULL olan ikinci satır benzersiz indeks tarafından reddedilmeli.
        // ux_training_sessions_single_active nullable ended_at_utc üzerinde NULLS DISTINCT
        // (varsayılan) kurulduğunda PostgreSQL birden çok NULL (aktif) satıra izin verir ve bu
        // test kırmızıya döner; NULLS NOT DISTINCT düzeltmesiyle yeşil kalır.
        await CreateClientAndWaitAsync();

        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SignageDbContext>();

        db.TrainingSessions.AddRange(
            TrainingSession.Start("Veritabanı birinci aktif", null, ["ppe"], Now),
            TrainingSession.Start("Veritabanı ikinci aktif", null, ["ppe"], Now));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var postgres = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal("23505", postgres.SqlState); // unique_violation
    }

    [Fact]
    public async Task ConcurrentJoins_AllowSingleParticipation()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateParticipantAsync(admin, "train-concurrent-join", "Selin Arslan");

        using var started = await StartSessionAsync(admin);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);

        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(participant);
        var responses = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ =>
            SignageApiFactory.SendJsonAsync(participant, HttpMethod.Post, JoinUrl, null, token)));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        var conflicts = responses.Where(response => response.StatusCode == HttpStatusCode.Conflict).ToList();
        Assert.Equal(2, conflicts.Count);
        foreach (var conflict in conflicts)
        {
            Assert.Equal("Bu oturuma zaten katıldınız.", await ReadTitleAsync(conflict));
        }

        using var trainerCurrent = await admin.GetAsync(CurrentTrainerUrl);
        using var trainerCurrentJson = await ReadJsonAsync(trainerCurrent);
        Assert.Single(trainerCurrentJson.RootElement.GetProperty("active").GetProperty("participants").EnumerateArray());
    }
}
