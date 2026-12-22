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

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TrainingPresentationTests : IdentityTestBase
{
    private const string ContentsUrl = "/api/signage/contents";
    private const string StartUrl = "/api/training/sessions";
    private const string EndUrl = "/api/training/sessions/active/end";
    private const string CurrentTrainerUrl = "/api/training/sessions/current";
    private const string ParticipationCurrentUrl = "/api/training/participation/current";
    private const string JoinUrl = "/api/training/participation/join";
    private const string LeaveUrl = "/api/training/participation/leave";
    private const string NextUrl = "/api/training/sessions/active/presentation/next";
    private const string PreviousUrl = "/api/training/sessions/active/presentation/previous";
    private const string ScreenUrl = "/api/signage/screen";
    private const string HubUrl = "https://localhost/hubs/training";

    private static readonly DateTimeOffset Now = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    public TrainingPresentationTests(PostgresFixture postgres) : base(postgres)
    {
    }

    private static byte[] PngBytes()
    {
        byte[] bytes = new byte[64];
        byte[] header = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        header.CopyTo(bytes, 0);
        return bytes;
    }

    private static async Task<HttpResponseMessage> SendContentFormAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        Dictionary<string, string?> fields,
        (string FieldName, string FileName, string ContentType, byte[] Content)? file = null)
    {
        using var form = new MultipartFormDataContent();
        foreach (var (key, value) in fields)
        {
            if (value is not null)
            {
                form.Add(new StringContent(value, Encoding.UTF8), key);
            }
        }

        if (file is not null)
        {
            var fileContent = new ByteArrayContent(file.Value.Content);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(file.Value.ContentType);
            form.Add(fileContent, file.Value.FieldName, file.Value.FileName);
        }

        using var request = new HttpRequestMessage(method, url) { Content = form };
        request.Headers.Add("X-XSRF-TOKEN", await SignageApiFactory.GetAntiforgeryTokenAsync(client));
        return await client.SendAsync(request);
    }

    private async Task<Guid> CreateContentAsync(
        HttpClient admin,
        string type,
        string title,
        string? body = null,
        bool isActive = true,
        (string FieldName, string FileName, string ContentType, byte[] Content)? file = null)
    {
        using var response = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = type,
                ["title"] = title,
                ["body"] = body,
                ["durationSeconds"] = "10",
                ["isActive"] = isActive ? "true" : "false"
            },
            file);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<HttpClient> CreateAdminAtNowAsync()
    {
        Clock.Set(Now);
        return await CreateAdminClientAsync();
    }

    private async Task<(HttpClient Client, CookieContainerHandler Handler)> CreateParticipantAsync(
        HttpClient admin,
        string username,
        string displayName)
    {
        using var created = await CreateUserAsync(admin, username, UserRole.Participant, displayName: displayName);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var handler = new CookieContainerHandler();
        var client = Factory.CreateDefaultClient(new Uri("https://localhost"), handler);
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

    private async Task<(HttpClient Client, CookieContainerHandler Handler)> CreateRoleAsync(
        HttpClient admin,
        string username,
        UserRole role,
        string displayName)
    {
        using var created = await CreateUserAsync(admin, username, role, displayName: displayName);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var handler = new CookieContainerHandler();
        var client = Factory.CreateDefaultClient(new Uri("https://localhost"), handler);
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

    private async Task<HttpResponseMessage> StartAsync(
        HttpClient client,
        IReadOnlyList<string>? contentIds,
        string? title = "Sunumlu eğitim")
    {
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(client);
        return await SignageApiFactory.SendJsonAsync(
            client,
            HttpMethod.Post,
            StartUrl,
            new
            {
                title,
                description = "Açıklama",
                equipmentIds = new[] { "fire-extinguisher" },
                contentIds
            },
            token);
    }

    private async Task<HttpResponseMessage> PostWithTokenAsync(
        HttpClient client,
        string url,
        bool withToken = true)
    {
        var token = withToken ? await SignageApiFactory.GetAntiforgeryTokenAsync(client) : null;
        return await SignageApiFactory.SendJsonAsync(client, HttpMethod.Post, url, body: null, token);
    }

    private static async Task<string> ReadTitleAsync(HttpResponseMessage response)
    {
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("title").GetString() ?? string.Empty;
    }

    [Fact]
    public async Task StartSession_ContentSelection_KeepsOrderAndRejectsInvalidWithTurkishBadRequest()
    {
        var admin = await CreateAdminAtNowAsync();
        var textId = await CreateContentAsync(admin, "Text", "Birinci içerik", "Gövde");
        var imageId = await CreateContentAsync(
            admin,
            "Image",
            "İkinci içerik",
            file: ("file", "image.png", "image/png", PngBytes()));
        var passiveId = await CreateContentAsync(admin, "Text", "Pasif içerik", "Gövde", isActive: false);

        using var badGuid = await StartAsync(admin, ["bozuk-kimlik"]);
        Assert.Equal(HttpStatusCode.BadRequest, badGuid.StatusCode);
        Assert.Contains("Geçersiz", await ReadTitleAsync(badGuid));

        using var emptyGuid = await StartAsync(admin, [""]);
        Assert.Equal(HttpStatusCode.BadRequest, emptyGuid.StatusCode);
        Assert.Contains("Geçersiz", await ReadTitleAsync(emptyGuid));

        using var duplicate = await StartAsync(admin, [textId.ToString(), textId.ToString()]);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Contains("birden fazla", await ReadTitleAsync(duplicate));

        using var passive = await StartAsync(admin, [passiveId.ToString()]);
        Assert.Equal(HttpStatusCode.BadRequest, passive.StatusCode);
        Assert.Contains("bulunamadı veya aktif değil", await ReadTitleAsync(passive));

        using var missing = await StartAsync(admin, [Guid.CreateVersion7().ToString()]);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);

        using var tooMany = await StartAsync(
            admin,
            Enumerable.Range(1, 51).Select(_ => Guid.CreateVersion7().ToString()).ToList());
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Contains("50", await ReadTitleAsync(tooMany));

        // Hiçbiri oturum açmadı.
        using var noSession = await admin.GetAsync(CurrentTrainerUrl);
        using var noSessionJson = await ReadJsonAsync(noSession);
        Assert.Equal(JsonValueKind.Null, noSessionJson.RootElement.GetProperty("active").ValueKind);

        // Geçerli seçim: sıra korunur, ilk içerik başlar, medya adresi sunumun kendi ucudur.
        using var started = await StartAsync(admin, [imageId.ToString(), textId.ToString()]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        using var startedJson = await ReadJsonAsync(started);
        var presentation = startedJson.RootElement.GetProperty("presentation");
        Assert.Equal(1, presentation.GetProperty("position").GetInt32());
        Assert.Equal(2, presentation.GetProperty("total").GetInt32());
        Assert.Equal("Image", presentation.GetProperty("type").GetString());
        Assert.Equal("İkinci içerik", presentation.GetProperty("title").GetString());
        var sessionId = startedJson.RootElement.GetProperty("id").GetGuid();
        var mediaUrl = presentation.GetProperty("mediaUrl").GetString();
        Assert.Equal($"/api/training/presentation/{sessionId}/items/1/file", mediaUrl);

        using var next = await PostWithTokenAsync(admin, NextUrl);
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
        using var nextJson = await ReadJsonAsync(next);
        Assert.Equal(2, nextJson.RootElement.GetProperty("presentation").GetProperty("position").GetInt32());
        Assert.Equal("Birinci içerik", nextJson.RootElement.GetProperty("presentation").GetProperty("title").GetString());
    }

    [Fact]
    public async Task Snapshot_IsImmutableAcrossLibraryEditDeleteAdvanceAndServerRestart()
    {
        var admin = await CreateAdminAtNowAsync();
        var imageId = await CreateContentAsync(
            admin,
            "Image",
            "Anlık görüntü görseli",
            file: ("file", "original.png", "image/png", PngBytes()));
        var textId = await CreateContentAsync(admin, "Text", "İkinci", "Gövde");

        using var started = await StartAsync(admin, [imageId.ToString(), textId.ToString()]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        using var startedJson = await ReadJsonAsync(started);
        var sessionId = startedJson.RootElement.GetProperty("id").GetGuid();
        var mediaUrl = startedJson.RootElement.GetProperty("presentation").GetProperty("mediaUrl").GetString()!;

        // Kütüphanede düzenleme, pasifleştirme ve silme: sunum etkilenmez, medya okunur kalır.
        using var update = await SendContentFormAsync(
            admin,
            HttpMethod.Put,
            $"{ContentsUrl}/{imageId}",
            new Dictionary<string, string?>
            {
                ["type"] = "Image",
                ["title"] = "Değiştirilmiş başlık",
                ["durationSeconds"] = "10",
                ["isActive"] = "false"
            },
            ("file", "replacement.png", "image/png", PngBytes()));
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var deleteToken = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);
        using var delete = await SignageApiFactory.SendJsonAsync(
            admin, HttpMethod.Delete, $"{ContentsUrl}/{imageId}", body: null, deleteToken);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        using var trainerCurrent = await admin.GetAsync(CurrentTrainerUrl);
        using var trainerJson = await ReadJsonAsync(trainerCurrent);
        var presentation = trainerJson.RootElement.GetProperty("active").GetProperty("presentation");
        Assert.Equal("Anlık görüntü görseli", presentation.GetProperty("title").GetString());
        Assert.Equal(mediaUrl, presentation.GetProperty("mediaUrl").GetString());

        using var media = await admin.GetAsync(mediaUrl);
        Assert.Equal(HttpStatusCode.OK, media.StatusCode);
        Assert.Equal("image/png", media.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", string.Join(",", media.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("inline", media.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(PngBytes(), await media.Content.ReadAsByteArrayAsync());

        // İlerleme sonrası konum ve medya sunucu yeniden başlatmasında korunur (aynı depolama yolu).
        using var advanced = await PostWithTokenAsync(admin, NextUrl);
        Assert.Equal(HttpStatusCode.OK, advanced.StatusCode);
        Assert.Equal(2, (await ReadJsonAsync(advanced)).RootElement.GetProperty("presentation").GetProperty("position").GetInt32());

        await using var restarted = new SignageApiFactory(ConnectionString)
        {
            SignageSettings = new Dictionary<string, string?> { ["Signage:StoragePath"] = Factory.StoragePath }
        };
        restarted.Clock.Set(Now.AddMinutes(1));
        var restartedAdmin = restarted.CreateApiClient();
        await restarted.WaitForIdentityReadyAsync();
        using var login = await SignageApiFactory.LoginAsync(
            restartedAdmin, SignageApiFactory.AdminUsername, "admin-new-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var afterRestart = await restartedAdmin.GetAsync(CurrentTrainerUrl);
        using var afterRestartJson = await ReadJsonAsync(afterRestart);
        var active = afterRestartJson.RootElement.GetProperty("active");
        Assert.Equal(sessionId, active.GetProperty("id").GetGuid());
        var restartedPresentation = active.GetProperty("presentation");
        Assert.Equal(2, restartedPresentation.GetProperty("position").GetInt32());
        Assert.Equal(2, restartedPresentation.GetProperty("total").GetInt32());
        Assert.Equal("İkinci", restartedPresentation.GetProperty("title").GetString());

        // İlk pozisyonun medya dosyası yeniden başlatma sonrası hâlâ okunabilir.
        using var previous = await PostWithTokenAsync(restartedAdmin, PreviousUrl);
        Assert.Equal(HttpStatusCode.OK, previous.StatusCode);
        using var afterRestartMedia = await restartedAdmin.GetAsync(mediaUrl);
        Assert.Equal(HttpStatusCode.OK, afterRestartMedia.StatusCode);
        Assert.Equal(PngBytes(), await afterRestartMedia.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Advance_EnforcesRoleCsrfBoundariesNoOpAndNoPresentationConflict()
    {
        var admin = await CreateAdminAtNowAsync();
        var textId = await CreateContentAsync(admin, "Text", "Birinci", "Gövde");
        var secondId = await CreateContentAsync(admin, "Text", "İkinci", "Gövde");
        var (participant, _) = await CreateParticipantAsync(admin, "train-pres-participant", "Katılımcı");
        var (viewer, _) = await CreateRoleAsync(admin, "train-pres-viewer", UserRole.Viewer, "Ekran");
        var (specialist, _) = await CreateRoleAsync(admin, "train-pres-specialist", UserRole.SafetySpecialist, "İSG");

        // Sunumsuz oturumda next/previous 409 presentation_unavailable.
        using var plain = await StartAsync(admin, null, "Sunumsuz");
        Assert.Equal(HttpStatusCode.OK, plain.StatusCode);
        using var unavailable = await PostWithTokenAsync(admin, NextUrl);
        Assert.Equal(HttpStatusCode.Conflict, unavailable.StatusCode);
        Assert.Contains("sunum içeriği yok", await ReadTitleAsync(unavailable));
        using var endPlain = await PostWithTokenAsync(admin, EndUrl);
        Assert.Equal(HttpStatusCode.OK, endPlain.StatusCode);

        using var started = await StartAsync(admin, [textId.ToString(), secondId.ToString()]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);

        // Yetki: Participant/Viewer 403, anonim 401, CSRF'siz 400.
        using var participantNext = await PostWithTokenAsync(participant, NextUrl);
        Assert.Equal(HttpStatusCode.Forbidden, participantNext.StatusCode);
        using var viewerNext = await PostWithTokenAsync(viewer, NextUrl);
        Assert.Equal(HttpStatusCode.Forbidden, viewerNext.StatusCode);
        using var anonymous = Factory.CreateApiClient();
        using var anonNext = await SignageApiFactory.SendJsonAsync(anonymous, HttpMethod.Post, NextUrl, null, null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonNext.StatusCode);
        using var noCsrf = await PostWithTokenAsync(admin, NextUrl, withToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);

        // İlk içerikte Önceki etkisiz; sonraki ilerletme sırayla ilerler, son içerikte Sonraki etkisiz.
        using var prevAtStart = await PostWithTokenAsync(admin, PreviousUrl);
        Assert.Equal(HttpStatusCode.OK, prevAtStart.StatusCode);
        Assert.Equal(1, (await ReadJsonAsync(prevAtStart)).RootElement.GetProperty("presentation").GetProperty("position").GetInt32());

        using var next1 = await PostWithTokenAsync(specialist, NextUrl);
        Assert.Equal(HttpStatusCode.OK, next1.StatusCode);
        Assert.Equal(2, (await ReadJsonAsync(next1)).RootElement.GetProperty("presentation").GetProperty("position").GetInt32());

        using var nextAtEnd = await PostWithTokenAsync(admin, NextUrl);
        Assert.Equal(HttpStatusCode.OK, nextAtEnd.StatusCode);
        Assert.Equal(2, (await ReadJsonAsync(nextAtEnd)).RootElement.GetProperty("presentation").GetProperty("position").GetInt32());
    }

    [Fact]
    public async Task SessionChanged_PayloadCarriesNoPresentationContent_AndParticipantVisibilityIsScoped()
    {
        var admin = await CreateAdminAtNowAsync();
        var imageId = await CreateContentAsync(
            admin,
            "Image",
            "Gizli sunum başlığı",
            file: ("file", "secret.png", "image/png", PngBytes()));
        var textId = await CreateContentAsync(admin, "Text", "İkinci içerik", "Gizli gövde");
        var (participant, participantHandler) = await CreateParticipantAsync(admin, "train-pres-hub", "Hub Katılımcı");
        var (viewer, _) = await CreateRoleAsync(admin, "train-pres-screen", UserRole.Viewer, "Ekran");
        var (viewer2, _) = await CreateRoleAsync(admin, "train-pres-screen2", UserRole.Viewer, "Ekran 2");

        var changed = Channel.CreateUnbounded<JsonElement?>();
        await using var connection = new HubConnectionBuilder()
            .WithUrl(HubUrl, options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => participantHandler;
            })
            .Build();
        connection.On<JsonElement?>("SessionChanged", payload => changed.Writer.TryWrite(payload));
        await connection.StartAsync();

        try
        {
            using var started = await StartAsync(admin, [imageId.ToString(), textId.ToString()]);
            Assert.Equal(HttpStatusCode.OK, started.StatusCode);
            using var startedJson = await ReadJsonAsync(started);
            var sessionId = startedJson.RootElement.GetProperty("id").GetGuid();

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var startedPayload = await changed.Reader.ReadAsync(timeout.Token);
            Assert.NotNull(startedPayload);
            Assert.Equal(1, startedPayload!.Value.GetProperty("presentationPosition").GetInt32());
            Assert.Equal(2, startedPayload.Value.GetProperty("presentationTotal").GetInt32());
            Assert.False(startedPayload.Value.TryGetProperty("presentation", out _));
            var rawStarted = startedPayload.Value.GetRawText();
            Assert.DoesNotContain("Gizli sunum başlığı", rawStarted);
            Assert.DoesNotContain("Gizli gövde", rawStarted);
            Assert.DoesNotContain("mediaUrl", rawStarted);

            // Katılmamış katılımcı: katılım ekranında sunum yok; /screen ve medya ucu içerik vermez.
            using var beforeJoin = await participant.GetAsync(ParticipationCurrentUrl);
            using var beforeJoinJson = await ReadJsonAsync(beforeJoin);
            Assert.Equal(JsonValueKind.Null, beforeJoinJson.RootElement.GetProperty("activeSession").GetProperty("presentation").ValueKind);

            using var participantScreen = await participant.GetAsync(ScreenUrl);
            Assert.Equal(HttpStatusCode.OK, participantScreen.StatusCode);
            using var participantScreenJson = await ReadJsonAsync(participantScreen);
            var participantTraining = participantScreenJson.RootElement.GetProperty("broadcast").GetProperty("training");
            Assert.Equal(JsonValueKind.Null, participantTraining.GetProperty("presentation").ValueKind);
            Assert.DoesNotContain("Gizli sunum başlığı", participantTraining.GetRawText());

            using var viewerScreen = await viewer.GetAsync(ScreenUrl);
            using var viewerScreenJson = await ReadJsonAsync(viewerScreen);
            var viewerTraining = viewerScreenJson.RootElement.GetProperty("broadcast").GetProperty("training");
            var broadcastPresentation = viewerTraining.GetProperty("presentation");
            Assert.Equal(1, broadcastPresentation.GetProperty("position").GetInt32());
            Assert.Equal(2, broadcastPresentation.GetProperty("total").GetInt32());
            Assert.Equal("Gizli sunum başlığı", broadcastPresentation.GetProperty("title").GetString());
            var broadcastMediaUrl = broadcastPresentation.GetProperty("mediaUrl").GetString()!;
            using var broadcastMedia = await viewer.GetAsync(broadcastMediaUrl);
            Assert.Equal(HttpStatusCode.OK, broadcastMedia.StatusCode);

            using var participantMedia = await participant.GetAsync(broadcastMediaUrl);
            Assert.Equal(HttpStatusCode.Forbidden, participantMedia.StatusCode);

            // Katıldıktan sonra katılımcı o anki sunumu ve medyasını görür; eğitmen ilerleyince 5 sn içinde olay gelir.
            using var joined = await PostWithTokenAsync(participant, JoinUrl);
            Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
            using var joinedCurrent = await participant.GetAsync(ParticipationCurrentUrl);
            using var joinedCurrentJson = await ReadJsonAsync(joinedCurrent);
            var participantPresentation = joinedCurrentJson.RootElement.GetProperty("activeSession").GetProperty("presentation");
            Assert.Equal(1, participantPresentation.GetProperty("position").GetInt32());
            Assert.Equal("Gizli sunum başlığı", participantPresentation.GetProperty("title").GetString());
            var participantMediaUrl = participantPresentation.GetProperty("mediaUrl").GetString()!;
            using var allowedMedia = await participant.GetAsync(participantMediaUrl);
            Assert.Equal(HttpStatusCode.OK, allowedMedia.StatusCode);
            using var otherPositionMedia = await participant.GetAsync(
                $"/api/training/presentation/{sessionId}/items/2/file");
            Assert.Equal(HttpStatusCode.Forbidden, otherPositionMedia.StatusCode);

            using var advanced = await PostWithTokenAsync(admin, NextUrl);
            Assert.Equal(HttpStatusCode.OK, advanced.StatusCode);
            var advancedPayload = await changed.Reader.ReadAsync(timeout.Token);
            Assert.Equal(2, advancedPayload!.Value.GetProperty("presentationPosition").GetInt32());
            Assert.False(advancedPayload.Value.TryGetProperty("presentation", out _));

            using var afterAdvance = await participant.GetAsync(ParticipationCurrentUrl);
            using var afterAdvanceJson = await ReadJsonAsync(afterAdvance);
            Assert.Equal("İkinci içerik", afterAdvanceJson.RootElement.GetProperty("activeSession").GetProperty("presentation").GetProperty("title").GetString());

            // Ayrılan katılımcı sunumu ve medyasını yeniden göremez.
            using var left = await PostWithTokenAsync(participant, LeaveUrl);
            Assert.Equal(HttpStatusCode.OK, left.StatusCode);
            using var leftCurrent = await participant.GetAsync(ParticipationCurrentUrl);
            using var leftCurrentJson = await ReadJsonAsync(leftCurrent);
            Assert.Equal(JsonValueKind.Null, leftCurrentJson.RootElement.GetProperty("activeSession").GetProperty("presentation").ValueKind);
            using var leftMedia = await participant.GetAsync(participantMediaUrl);
            Assert.Equal(HttpStatusCode.Forbidden, leftMedia.StatusCode);

            // Anonim istekler 401; Görüntüleyici medya dışındaki sunum uçlarını çağıramaz.
            using var anonymous = Factory.CreateApiClient();
            using var anonMedia = await anonymous.GetAsync($"/api/training/presentation/{sessionId}/items/1/file");
            Assert.Equal(HttpStatusCode.Unauthorized, anonMedia.StatusCode);
            using var viewerNext = await PostWithTokenAsync(viewer, NextUrl);
            Assert.Equal(HttpStatusCode.Forbidden, viewerNext.StatusCode);
            _ = viewer2;
        }
        finally
        {
            await connection.StopAsync();
        }
    }

    [Fact]
    public async Task EndSession_DeletesSnapshotMediaFilesButKeepsLibrarySource()
    {
        var admin = await CreateAdminAtNowAsync();
        var imageId = await CreateContentAsync(
            admin,
            "Image",
            "Silinecek kopya",
            file: ("file", "keep.png", "image/png", PngBytes()));
        using var started = await StartAsync(admin, [imageId.ToString()]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var before = Directory.GetFiles(Factory.StoragePath).Length;
        Assert.True(before >= 2, "Kütüphane dosyası + oturum kopyası depoda olmalı.");

        using var ended = await PostWithTokenAsync(admin, EndUrl);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        var after = Directory.GetFiles(Factory.StoragePath).Length;
        Assert.Equal(before - 1, after);
    }

    private async Task<string> ReadScreenRawAsync(HttpClient client)
    {
        using var response = await client.GetAsync(ScreenUrl);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }
}
