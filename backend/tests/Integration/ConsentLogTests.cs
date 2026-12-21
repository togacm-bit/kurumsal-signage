using System.Net;
using System.Text;
using System.Text.Json;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;
using Npgsql;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ConsentLogTests : IdentityTestBase
{
    private const string MeUrl = "/api/consent/me";
    private const string EventsUrl = "/api/consent/events";
    private const string RecordsUrl = "/api/consent/records";

    private static readonly DateTimeOffset Now = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);

    public ConsentLogTests(PostgresFixture postgres) : base(postgres)
    {
    }

    private async Task<HttpClient> CreateAdminAtNowAsync()
    {
        Clock.Set(Now);
        return await CreateAdminClientAsync();
    }

    private static async Task<Guid> GetUserIdAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<HttpResponseMessage> RawPostEventAsync(
        HttpClient client,
        string rawBody,
        bool includeAntiforgeryToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, EventsUrl)
        {
            Content = new StringContent(rawBody, Encoding.UTF8, "application/json")
        };
        if (includeAntiforgeryToken)
        {
            var token = await SignageApiFactory.GetAntiforgeryTokenAsync(client);
            request.Headers.Add("X-XSRF-TOKEN", token);
        }

        return await client.SendAsync(request);
    }

    private static async Task<JsonDocument> GetMyConsentAsync(HttpClient client, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var response = await client.GetAsync(MeUrl);
        Assert.Equal(expected, response.StatusCode);
        return await ReadJsonAsync(response);
    }

    private static async Task<long> CountConsentLogsAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT count(*) FROM consent_logs", connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private static string StatusOf(JsonDocument consent, string type) =>
        consent.RootElement.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("type").GetString() == type)
            .GetProperty("status").GetString()!;

    private static string StatusLabelOf(JsonDocument consent, string type) =>
        consent.RootElement.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("type").GetString() == type)
            .GetProperty("statusLabel").GetString()!;

    [Fact]
    public async Task Consent_AccessMatrix_PersonnelOwnFlow_AdminRecords_OthersDenied()
    {
        var admin = await CreateAdminAtNowAsync();
        var (specialist, _) = await CreateActiveUserAsync(admin, "isg-access", UserRole.SafetySpecialist);
        var (participant, _) = await CreateActiveUserAsync(admin, "katilimci-access", UserRole.Participant);
        var (viewer, _) = await CreateActiveUserAsync(admin, "viewer-access", UserRole.Viewer);
        var anonymous = await CreateClientAndWaitAsync();

        using (var anonMe = await anonymous.GetAsync(MeUrl))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonMe.StatusCode);
        }

        using (var anonRecords = await anonymous.GetAsync(RecordsUrl))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonRecords.StatusCode);
        }

        using (var anonEvent = await SignageApiFactory.SendJsonAsync(
                   anonymous, HttpMethod.Post, EventsUrl, new { type = "audio", @event = "granted" }, null))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonEvent.StatusCode);
        }

        // Görüntüleyici cihaz hesabı kendi akışına da kayıt listesine de erişemez.
        using (var viewerMe = await viewer.GetAsync(MeUrl))
        {
            Assert.Equal(HttpStatusCode.Forbidden, viewerMe.StatusCode);
        }

        using (var viewerEvent = await PostAsync(viewer, EventsUrl, new { type = "audio", @event = "granted" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, viewerEvent.StatusCode);
        }

        using (var viewerRecords = await viewer.GetAsync(RecordsUrl))
        {
            Assert.Equal(HttpStatusCode.Forbidden, viewerRecords.StatusCode);
        }

        foreach (var client in new[] { admin, specialist, participant })
        {
            using var me = await GetMyConsentAsync(client);
            var items = me.RootElement.GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(2, items.Length);
            Assert.Equal("audio", items[0].GetProperty("type").GetString());
            Assert.Equal("video", items[1].GetProperty("type").GetString());

            using var granted = await PostAsync(client, EventsUrl, new { type = "audio", @event = "granted" });
            Assert.Equal(HttpStatusCode.OK, granted.StatusCode);
        }

        using (var adminRecords = await admin.GetAsync(RecordsUrl))
        {
            Assert.Equal(HttpStatusCode.OK, adminRecords.StatusCode);
        }

        foreach (var nonAdmin in new[] { specialist, participant, viewer })
        {
            using var denied = await nonAdmin.GetAsync(RecordsUrl);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }
    }

    [Fact]
    public async Task Consent_GrantAndWithdraw_AppendEventsDeriveLatestStateAndPersistAcrossRestart()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, password) = await CreateActiveUserAsync(admin, "katilimci-consent", UserRole.Participant);
        var participantId = await GetUserIdAsync(participant);

        using (var initial = await GetMyConsentAsync(participant))
        {
            var items = initial.RootElement.GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(2, items.Length);
            foreach (var item in items)
            {
                Assert.Equal("v1", item.GetProperty("textVersion").GetString());
                Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("text").GetString()));
                Assert.Equal("not_given", item.GetProperty("status").GetString());
                Assert.Equal("Verilmedi", item.GetProperty("statusLabel").GetString());
                Assert.Equal(
                    new[] { "status", "statusLabel", "text", "textVersion", "type", "typeLabel" },
                    item.EnumerateObject().Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray());
            }

            Assert.Equal("Ses", items[0].GetProperty("typeLabel").GetString());
            Assert.Equal("Görüntü", items[1].GetProperty("typeLabel").GetString());
        }

        Clock.Set(Now);
        using (var grantAudio = await PostAsync(participant, EventsUrl, new { type = "audio", @event = "granted" }))
        {
            Assert.Equal(HttpStatusCode.OK, grantAudio.StatusCode);
            using var json = await ReadJsonAsync(grantAudio);
            Assert.Equal("granted", StatusOf(json, "audio"));
            Assert.Equal("Verildi", StatusLabelOf(json, "audio"));
            Assert.Equal("not_given", StatusOf(json, "video"));
        }

        Assert.Equal(1, await CountConsentLogsAsync(ConnectionString));

        Clock.Set(Now.AddMinutes(1));
        using (var grantVideo = await PostAsync(participant, EventsUrl, new { type = "video", @event = "granted" }))
        {
            Assert.Equal(HttpStatusCode.OK, grantVideo.StatusCode);
            using var json = await ReadJsonAsync(grantVideo);
            Assert.Equal("granted", StatusOf(json, "video"));
            Assert.Equal("granted", StatusOf(json, "audio"));
        }

        Clock.Set(Now.AddMinutes(2));
        using (var withdrawAudio = await PostAsync(participant, EventsUrl, new { type = "audio", @event = "withdrawn" }))
        {
            Assert.Equal(HttpStatusCode.OK, withdrawAudio.StatusCode);
            using var json = await ReadJsonAsync(withdrawAudio);
            Assert.Equal("withdrawn", StatusOf(json, "audio"));
            Assert.Equal("Geri çekildi", StatusLabelOf(json, "audio"));
            Assert.Equal("granted", StatusOf(json, "video"));
        }

        var rows = new List<(Guid UserId, string Type, string Event, string TextVersion, DateTimeOffset OccurredAt)>();
        await using (var connection = new NpgsqlConnection(ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                """
                SELECT user_id, consent_type, event, text_version, occurred_at_utc
                FROM consent_logs
                ORDER BY occurred_at_utc ASC
                """,
                connection);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                rows.Add((
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetFieldValue<DateTimeOffset>(4)));
            }
        }

        Assert.Equal(
            new[]
            {
                (participantId, "audio", "granted", "v1", Now),
                (participantId, "video", "granted", "v1", Now.AddMinutes(1)),
                (participantId, "audio", "withdrawn", "v1", Now.AddMinutes(2))
            },
            rows);

        // Sunucu yeniden başladıktan sonra durum kalıcıdır.
        await using var restarted = new SignageApiFactory(ConnectionString);
        restarted.Clock.Set(Now.AddMinutes(10));
        var restartedClient = restarted.CreateApiClient();
        await restarted.WaitForIdentityReadyAsync();
        using var login = await SignageApiFactory.LoginAsync(restartedClient, "katilimci-consent", password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var reloaded = await GetMyConsentAsync(restartedClient);
        Assert.Equal("withdrawn", StatusOf(reloaded, "audio"));
        Assert.Equal("granted", StatusOf(reloaded, "video"));
    }

    [Fact]
    public async Task Consent_RepeatedState_IsNoOp_WithoutNewEvents()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "katilimci-noop", UserRole.Participant);

        // Hiç verilmemiş tür için geri çekme no-op.
        using (var withdrawNever = await PostAsync(participant, EventsUrl, new { type = "audio", @event = "withdrawn" }))
        {
            Assert.Equal(HttpStatusCode.OK, withdrawNever.StatusCode);
            using var json = await ReadJsonAsync(withdrawNever);
            Assert.Equal("not_given", StatusOf(json, "audio"));
        }

        Assert.Equal(0, await CountConsentLogsAsync(ConnectionString));

        using (var grant = await PostAsync(participant, EventsUrl, new { type = "audio", @event = "granted" }))
        {
            Assert.Equal(HttpStatusCode.OK, grant.StatusCode);
        }

        Assert.Equal(1, await CountConsentLogsAsync(ConnectionString));

        // Zaten verilmiş rızayı yeniden verme no-op.
        using (var grantAgain = await PostAsync(participant, EventsUrl, new { type = "audio", @event = "granted" }))
        {
            Assert.Equal(HttpStatusCode.OK, grantAgain.StatusCode);
            using var json = await ReadJsonAsync(grantAgain);
            Assert.Equal("granted", StatusOf(json, "audio"));
        }

        Assert.Equal(1, await CountConsentLogsAsync(ConnectionString));

        using (var withdraw = await PostAsync(participant, EventsUrl, new { type = "audio", @event = "withdrawn" }))
        {
            Assert.Equal(HttpStatusCode.OK, withdraw.StatusCode);
        }

        Assert.Equal(2, await CountConsentLogsAsync(ConnectionString));

        // Zaten geri çekilmiş rızayı yeniden geri çekme no-op.
        using (var withdrawAgain = await PostAsync(participant, EventsUrl, new { type = "audio", @event = "withdrawn" }))
        {
            Assert.Equal(HttpStatusCode.OK, withdrawAgain.StatusCode);
            using var json = await ReadJsonAsync(withdrawAgain);
            Assert.Equal("withdrawn", StatusOf(json, "audio"));
        }

        Assert.Equal(2, await CountConsentLogsAsync(ConnectionString));
    }

    [Fact]
    public async Task Consent_RejectsInvalidBodyWithTurkishBadRequest_AndRequiresAntiforgery()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "katilimci-invalid", UserRole.Participant);

        using (var withoutToken = await RawPostEventAsync(
                   participant, """{"type":"audio","event":"granted"}""", includeAntiforgeryToken: false))
        {
            Assert.Equal(HttpStatusCode.BadRequest, withoutToken.StatusCode);
            using var problem = JsonDocument.Parse(await withoutToken.Content.ReadAsStringAsync());
            Assert.Equal("İstek doğrulanamadı.", problem.RootElement.GetProperty("title").GetString());
        }

        var cases = new[]
        {
            (Body: """{"type":"biometric","event":"granted"}""", Title: "Geçersiz rıza türü."),
            (Body: """{"type":"audio","event":"revoked"}""", Title: "Geçersiz rıza olayı."),
            (Body: "{", Title: "Geçersiz istek."),
            (Body: "{}", Title: "Geçersiz istek."),
            (Body: """{"type":1,"event":"granted"}""", Title: "Geçersiz istek."),
            (Body: """{"type":"audio"}""", Title: "Geçersiz istek.")
        };

        foreach (var testCase in cases)
        {
            using var response = await RawPostEventAsync(participant, testCase.Body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            using var problem = JsonDocument.Parse(body);
            Assert.Equal(testCase.Title, problem.RootElement.GetProperty("title").GetString());
            Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
            Assert.DoesNotContain("   at ", body, StringComparison.Ordinal);
        }

        Assert.Equal(0, await CountConsentLogsAsync(ConnectionString));
    }

    [Fact]
    public async Task Consent_Records_AreAppendOnly_UpdateDeleteBlocked_AndNoWriteEndpoints()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "katilimci-append", UserRole.Participant);

        using (var grant = await PostAsync(participant, EventsUrl, new { type = "audio", @event = "granted" }))
        {
            Assert.Equal(HttpStatusCode.OK, grant.StatusCode);
        }

        await using (var connection = new NpgsqlConnection(ConnectionString))
        {
            await connection.OpenAsync();
            await using (var update = new NpgsqlCommand(
                             "UPDATE consent_logs SET event = 'withdrawn'", connection))
            {
                var updateError = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync());
                Assert.Contains("consent_logs is append-only", updateError.MessageText, StringComparison.Ordinal);
            }

            await using (var delete = new NpgsqlCommand("DELETE FROM consent_logs", connection))
            {
                var deleteError = await Assert.ThrowsAsync<PostgresException>(() => delete.ExecuteNonQueryAsync());
                Assert.Contains("consent_logs is append-only", deleteError.MessageText, StringComparison.Ordinal);
            }
        }

        Assert.Equal(1, await CountConsentLogsAsync(ConnectionString));

        // Güncelleme/silme uçları yoktur.
        foreach (var missing in new[]
                 {
                     SignageApiFactory.SendJsonAsync(participant, HttpMethod.Put, EventsUrl, new { type = "audio", @event = "withdrawn" }, null),
                     SignageApiFactory.SendJsonAsync(participant, HttpMethod.Delete, EventsUrl, null, null),
                     participant.DeleteAsync(MeUrl),
                     participant.DeleteAsync(RecordsUrl)
                 })
        {
            using var response = await missing;
            Assert.Contains(response.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
        }
    }

    [Fact]
    public async Task Consent_AdminRecords_ListPersonnelWithLatestState_ExcludeViewers()
    {
        var admin = await CreateAdminAtNowAsync();
        var (specialist, _) = await CreateActiveUserAsync(admin, "isg-records", UserRole.SafetySpecialist);
        var (participant, _) = await CreateActiveUserAsync(admin, "katilimci-records", UserRole.Participant);
        var (deactivated, _) = await CreateActiveUserAsync(admin, "pasif-records", UserRole.Participant);
        var (viewer, _) = await CreateActiveUserAsync(admin, "viewer-records", UserRole.Viewer);
        var deactivatedId = await GetUserIdAsync(deactivated);
        var viewerId = await GetUserIdAsync(viewer);

        Clock.Set(Now.AddMinutes(1));
        using (var grant = await PostAsync(participant, EventsUrl, new { type = "audio", @event = "granted" }))
        {
            Assert.Equal(HttpStatusCode.OK, grant.StatusCode);
        }

        Clock.Set(Now.AddMinutes(2));
        using (var grant = await PostAsync(specialist, EventsUrl, new { type = "video", @event = "granted" }))
        {
            Assert.Equal(HttpStatusCode.OK, grant.StatusCode);
        }

        Clock.Set(Now.AddMinutes(3));
        using (var grant = await PostAsync(deactivated, EventsUrl, new { type = "video", @event = "granted" }))
        {
            Assert.Equal(HttpStatusCode.OK, grant.StatusCode);
        }

        // Görüntüleyici hesabına doğrudan satır yazılsa bile listede yer almaz.
        await using (var connection = new NpgsqlConnection(ConnectionString))
        {
            await connection.OpenAsync();
            await using var insert = new NpgsqlCommand(
                """
                INSERT INTO consent_logs (id, user_id, consent_type, event, text_version, occurred_at_utc)
                VALUES (@id, @user_id, 'audio', 'granted', 'v1', @occurred_at_utc)
                """,
                connection);
            insert.Parameters.AddWithValue("id", Guid.CreateVersion7());
            insert.Parameters.AddWithValue("user_id", viewerId);
            insert.Parameters.AddWithValue("occurred_at_utc", Now.AddMinutes(4).ToUniversalTime());
            await insert.ExecuteNonQueryAsync();
        }

        using (var deactivate = await PostWithoutBodyAsync(admin, $"/api/users/{deactivatedId}/deactivate"))
        {
            Assert.Equal(HttpStatusCode.NoContent, deactivate.StatusCode);
        }

        using var response = await admin.GetAsync(RecordsUrl);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(body);

        Assert.Equal(
            new[] { "items" },
            json.RootElement.EnumerateObject().Select(property => property.Name).ToArray());

        var rows = json.RootElement.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(8, rows.Length); // admin + isg + katılımcı + pasif, her biri Ses + Görüntü
        Assert.Equal(
            new[]
            {
                "admin:audio", "admin:video",
                "isg-records:audio", "isg-records:video",
                "katilimci-records:audio", "katilimci-records:video",
                "pasif-records:audio", "pasif-records:video"
            },
            rows.Select(row => $"{row.GetProperty("username").GetString()}:{row.GetProperty("type").GetString()}").ToArray());
        Assert.DoesNotContain(rows, row => row.GetProperty("userId").GetGuid() == viewerId);

        foreach (var row in rows)
        {
            Assert.Equal(
                new[]
                {
                    "displayName", "lastEventAtUtc", "status", "statusLabel",
                    "type", "typeLabel", "userId", "username"
                },
                row.EnumerateObject().Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray());
            var expectedDisplayName = row.GetProperty("username").GetString() == "admin"
                ? "Sistem Yöneticisi"
                : "Test Kullanıcı";
            Assert.Equal(expectedDisplayName, row.GetProperty("displayName").GetString());
        }

        var participantAudio = rows.Single(row =>
            row.GetProperty("username").GetString() == "katilimci-records"
            && row.GetProperty("type").GetString() == "audio");
        Assert.Equal("granted", participantAudio.GetProperty("status").GetString());
        Assert.Equal("Verildi", participantAudio.GetProperty("statusLabel").GetString());
        Assert.Equal("Ses", participantAudio.GetProperty("typeLabel").GetString());
        Assert.Equal(Now.AddMinutes(1), participantAudio.GetProperty("lastEventAtUtc").GetDateTimeOffset());

        var specialistVideo = rows.Single(row =>
            row.GetProperty("username").GetString() == "isg-records"
            && row.GetProperty("type").GetString() == "video");
        Assert.Equal("Görüntü", specialistVideo.GetProperty("typeLabel").GetString());
        Assert.Equal("granted", specialistVideo.GetProperty("status").GetString());

        var deactivatedVideo = rows.Single(row =>
            row.GetProperty("username").GetString() == "pasif-records"
            && row.GetProperty("type").GetString() == "video");
        Assert.Equal("granted", deactivatedVideo.GetProperty("status").GetString());
        Assert.Equal(Now.AddMinutes(3), deactivatedVideo.GetProperty("lastEventAtUtc").GetDateTimeOffset());

        var neverAudio = rows.Single(row =>
            row.GetProperty("username").GetString() == "katilimci-records"
            && row.GetProperty("type").GetString() == "video");
        Assert.Equal("not_given", neverAudio.GetProperty("status").GetString());
        Assert.Equal("Verilmedi", neverAudio.GetProperty("statusLabel").GetString());
        Assert.Equal(JsonValueKind.Null, neverAudio.GetProperty("lastEventAtUtc").ValueKind);
    }

    [Fact]
    public async Task Consent_DoesNotWriteAuditLog_OrAlterExistingFlows()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "katilimci-audit", UserRole.Participant);

        async Task<long> CountAuditAsync()
        {
            await using var connection = new NpgsqlConnection(ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("SELECT count(*) FROM audit_logs", connection);
            return Convert.ToInt64(await command.ExecuteScalarAsync());
        }

        var auditBefore = await CountAuditAsync();

        using (var me = await GetMyConsentAsync(participant))
        {
            Assert.Equal("not_given", StatusOf(me, "audio"));
        }

        using (var grant = await PostAsync(participant, EventsUrl, new { type = "audio", @event = "granted" }))
        {
            Assert.Equal(HttpStatusCode.OK, grant.StatusCode);
        }

        using (var records = await admin.GetAsync(RecordsUrl))
        {
            Assert.Equal(HttpStatusCode.OK, records.StatusCode);
        }

        Assert.Equal(auditBefore, await CountAuditAsync());

        // Rıza durumu mevcut akışlara ön koşul değildir: rıza vermeden ya da geri çektikten sonra da
        // signage ekranı yanıtı alınabilir.
        using (var withdraw = await PostAsync(participant, EventsUrl, new { type = "audio", @event = "withdrawn" }))
        {
            Assert.Equal(HttpStatusCode.OK, withdraw.StatusCode);
        }

        using (var screen = await participant.GetAsync("/api/signage/screen"))
        {
            Assert.Equal(HttpStatusCode.OK, screen.StatusCode);
        }

        Assert.Equal(auditBefore, await CountAuditAsync());
    }

    [Fact]
    public async Task Consent_ConcurrentEvents_EndConsistently_WithoutServerError()
    {
        var admin = await CreateAdminAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "katilimci-race", UserRole.Participant);
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(participant);

        async Task<HttpResponseMessage> SendAsync(object body)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, EventsUrl)
            {
                Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
            };
            request.Headers.Add("X-XSRF-TOKEN", token);
            return await participant.SendAsync(request);
        }

        var responses = await Task.WhenAll(
            SendAsync(new { type = "audio", @event = "granted" }),
            SendAsync(new { type = "audio", @event = "withdrawn" }));
        foreach (var response in responses)
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        }

        string latestEvent;
        await using (var connection = new NpgsqlConnection(ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                "SELECT event FROM consent_logs ORDER BY occurred_at_utc DESC, id DESC LIMIT 1",
                connection);
            latestEvent = (string)(await command.ExecuteScalarAsync())!;
        }

        using var me = await GetMyConsentAsync(participant);
        var expectedStatus = latestEvent == "granted" ? "granted" : "withdrawn";
        Assert.Equal(expectedStatus, StatusOf(me, "audio"));
    }
}
