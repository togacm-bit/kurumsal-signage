using System.Net;
using System.Text.Json;
using KurumsalSignage.Domain.Audit;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;
using Npgsql;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class AuditLogTests : IdentityTestBase
{
    private const string LogsUrl = "/api/audit/logs";

    private static readonly DateTimeOffset Now = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);

    public AuditLogTests(PostgresFixture postgres) : base(postgres)
    {
    }

    private async Task<HttpClient> CreateAdminAtNowAsync()
    {
        Clock.Set(Now);
        return await CreateAdminClientAsync();
    }

    private async Task<Guid> GetUserIdAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<Guid> InsertAuditAsync(
        Guid actorUserId,
        string action,
        string entityType,
        DateTimeOffset occurredAtUtc,
        Guid? entityId = null)
    {
        var id = Guid.CreateVersion7();
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO audit_logs (id, actor_user_id, action, entity_type, entity_id, occurred_at_utc)
            VALUES (@id, @actor, @action, @entity_type, @entity_id, @occurred_at_utc)
            """,
            connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("actor", actorUserId);
        command.Parameters.AddWithValue("action", action);
        command.Parameters.AddWithValue("entity_type", entityType);
        command.Parameters.AddWithValue("entity_id", entityId ?? Guid.CreateVersion7());
        command.Parameters.AddWithValue("occurred_at_utc", occurredAtUtc.ToUniversalTime());
        await command.ExecuteNonQueryAsync();
        return id;
    }

    private async Task<long> CountAuditLogsAsync()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT count(*) FROM audit_logs", connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private async Task<JsonDocument> GetLogsAsync(HttpClient client, string query = "")
    {
        using var response = await client.GetAsync($"{LogsUrl}{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private static List<Guid> ItemIds(JsonDocument document) =>
        document.RootElement.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid())
            .ToList();

    [Fact]
    public async Task AuditLogs_OnlyAdminCanRead_OthersForbiddenAnonymousRejected()
    {
        var admin = await CreateAdminAtNowAsync();
        var adminId = await GetUserIdAsync(admin);
        await InsertAuditAsync(adminId, AuditLogEntry.QuizReportView, AuditLogEntry.QuizReportEntityType, Now);

        using (var adminLogs = await admin.GetAsync(LogsUrl))
        {
            Assert.Equal(HttpStatusCode.OK, adminLogs.StatusCode);
        }

        foreach (var role in new[] { UserRole.SafetySpecialist, UserRole.Viewer, UserRole.Participant })
        {
            var (client, _) = await CreateActiveUserAsync(admin, $"audit-{role}", role);
            using var response = await client.GetAsync(LogsUrl);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        var anonymous = await CreateClientAndWaitAsync();
        using var anon = await anonymous.GetAsync(LogsUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
    }

    [Fact]
    public async Task List_ReturnsNewestFirstWith50PerPageAndTotal()
    {
        var admin = await CreateAdminAtNowAsync();
        var adminId = await GetUserIdAsync(admin);

        var inserted = new List<(Guid Id, DateTimeOffset Occurred)>();
        for (var index = 0; index < 53; index++)
        {
            var occurred = Now.AddMinutes(-index);
            inserted.Add((await InsertAuditAsync(adminId, AuditLogEntry.QuizReportView, AuditLogEntry.QuizReportEntityType, occurred), occurred));
        }

        // Eşit zamanlı iki kayıt: sıra zaman azalan, eşitlikte kimlik azalan olmalı (AC-2).
        var tieTime = Now.AddMinutes(1);
        var tieOne = Guid.Parse("00000000-0000-0000-0000-000000000010");
        var tieTwo = Guid.Parse("00000000-0000-0000-0000-000000000020");
        await InsertAuditAsyncWithIdAsync(tieOne, adminId, tieTime);
        await InsertAuditAsyncWithIdAsync(tieTwo, adminId, tieTime);
        inserted.Add((tieOne, tieTime));
        inserted.Add((tieTwo, tieTime));

        var expectedOrder = inserted
            .OrderByDescending(entry => entry.Occurred)
            .ThenByDescending(entry => entry.Id)
            .Select(entry => entry.Id)
            .ToList();

        using var first = await GetLogsAsync(admin);
        Assert.Equal(55, first.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(1, first.RootElement.GetProperty("page").GetInt32());
        Assert.Equal(50, first.RootElement.GetProperty("pageSize").GetInt32());
        Assert.Equal(expectedOrder.Take(50), ItemIds(first));

        using var second = await GetLogsAsync(admin, "?page=2");
        Assert.Equal(55, second.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, second.RootElement.GetProperty("page").GetInt32());
        Assert.Equal(expectedOrder.Skip(50), ItemIds(second));
    }

    private async Task InsertAuditAsyncWithIdAsync(Guid id, Guid actorUserId, DateTimeOffset occurredAtUtc)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO audit_logs (id, actor_user_id, action, entity_type, entity_id, occurred_at_utc)
            VALUES (@id, @actor, @action, @entity_type, @entity_id, @occurred_at_utc)
            """,
            connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("actor", actorUserId);
        command.Parameters.AddWithValue("action", AuditLogEntry.QuizReportView);
        command.Parameters.AddWithValue("entity_type", AuditLogEntry.QuizReportEntityType);
        command.Parameters.AddWithValue("entity_id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("occurred_at_utc", occurredAtUtc.ToUniversalTime());
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task List_AppliesFiltersTogetherWithIstanbulDayBoundaries()
    {
        var admin = await CreateAdminAtNowAsync();
        var adminId = await GetUserIdAsync(admin);

        // 2026-12-20 İstanbul gün sonu 23:59:59 ve 2026-12-21 İstanbul günü başlangıcı 00:00.
        var beforeDay = await InsertAuditAsync(adminId, AuditLogEntry.QuizReportView, AuditLogEntry.QuizReportEntityType,
            new DateTimeOffset(2026, 12, 20, 20, 59, 59, TimeSpan.Zero));
        var dayStart = await InsertAuditAsync(adminId, AuditLogEntry.QuizReportView, AuditLogEntry.QuizReportEntityType,
            new DateTimeOffset(2026, 12, 20, 21, 0, 0, TimeSpan.Zero));
        var dayEnd = await InsertAuditAsync(adminId, AuditLogEntry.TrainingReportView, AuditLogEntry.TrainingReportEntityType,
            new DateTimeOffset(2026, 12, 21, 20, 59, 59, TimeSpan.Zero));
        var afterDay = await InsertAuditAsync(adminId, AuditLogEntry.QuizReportExport, AuditLogEntry.QuizReportEntityType,
            new DateTimeOffset(2026, 12, 21, 21, 0, 0, TimeSpan.Zero));

        using (var dayOnly = await GetLogsAsync(admin, "?from=2026-12-21&to=2026-12-21"))
        {
            Assert.Equal([dayEnd, dayStart], ItemIds(dayOnly));
            Assert.Equal(2, dayOnly.RootElement.GetProperty("totalCount").GetInt32());
        }

        using (var trainingOnDay = await GetLogsAsync(admin, "?from=2026-12-21&to=2026-12-21&action=training_report_view"))
        {
            Assert.Equal([dayEnd], ItemIds(trainingOnDay));
        }

        using (var quizOnDay = await GetLogsAsync(admin, "?from=2026-12-21&to=2026-12-21&entityType=QuizLiveSession"))
        {
            Assert.Equal([dayStart], ItemIds(quizOnDay));
        }

        using (var untilDayBefore = await GetLogsAsync(admin, "?to=2026-12-20"))
        {
            Assert.Equal([beforeDay], ItemIds(untilDayBefore));
        }

        using (var allQuiz = await GetLogsAsync(admin, "?action=quiz_report_view"))
        {
            Assert.Equal([dayStart, beforeDay], ItemIds(allQuiz));
        }

        using (var afterDayOnly = await GetLogsAsync(admin, "?from=2026-12-22"))
        {
            Assert.Equal([afterDay], ItemIds(afterDayOnly));
        }
    }

    [Fact]
    public async Task List_RejectsInvalidQueryWithTurkishBadRequest()
    {
        var admin = await CreateAdminAtNowAsync();
        var adminId = await GetUserIdAsync(admin);
        await InsertAuditAsync(adminId, AuditLogEntry.QuizReportView, AuditLogEntry.QuizReportEntityType, Now);

        var invalidQueries = new[]
        {
            "?from=2026-13-01",
            "?to=bozuk",
            "?from=",
            "?from=2026-12-22&to=2026-12-21",
            "?action=bilinmeyen_islem",
            "?entityType=BilinmeyenTür",
            "?action=",
            "?entityType=",
            "?page=0",
            "?page=-1",
            "?page=abc",
            "?page=",
            "?action=quiz_report_view&action=training_report_view",
            "?from=0001-01-01",
            "?to=9999-12-31"
        };

        foreach (var query in invalidQueries)
        {
            using var response = await admin.GetAsync($"{LogsUrl}{query}");
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            using var json = JsonDocument.Parse(body);
            var title = json.RootElement.GetProperty("title").GetString();
            Assert.False(string.IsNullOrWhiteSpace(title));
            Assert.True(
                title!.Contains("Geçersiz", StringComparison.Ordinal)
                || title.Contains("Tarih YYYY-MM-DD", StringComparison.Ordinal)
                || title.StartsWith("Başlangıç günü", StringComparison.Ordinal),
                $"Beklenmeyen Türkçe hata başlığı: {title}");
            Assert.DoesNotContain("Exception", body);
            Assert.DoesNotContain("   at ", body);
        }

        Assert.Equal(1, await CountAuditLogsAsync());
    }

    [Fact]
    public async Task List_OutOfRangePageReturnsEmptyWithTotal()
    {
        var admin = await CreateAdminAtNowAsync();
        var adminId = await GetUserIdAsync(admin);
        await InsertAuditAsync(adminId, AuditLogEntry.QuizReportView, AuditLogEntry.QuizReportEntityType, Now);

        using var response = await GetLogsAsync(admin, "?page=2");

        Assert.Empty(ItemIds(response));
        Assert.Equal(2, response.RootElement.GetProperty("page").GetInt32());
        Assert.Equal(50, response.RootElement.GetProperty("pageSize").GetInt32());
        Assert.Equal(1, response.RootElement.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task List_ShowsDeactivatedUserDetails()
    {
        var admin = await CreateAdminAtNowAsync();
        var (specialist, _) = await CreateActiveUserAsync(admin, "pasif-aktör", UserRole.SafetySpecialist);
        var specialistId = await GetUserIdAsync(specialist);
        await InsertAuditAsync(specialistId, AuditLogEntry.TrainingReportExport, AuditLogEntry.TrainingReportEntityType, Now);

        using (var deactivate = await PostWithoutBodyAsync(admin, $"/api/users/{specialistId}/deactivate"))
        {
            Assert.Equal(HttpStatusCode.NoContent, deactivate.StatusCode);
        }

        using var logs = await GetLogsAsync(admin);
        var item = Assert.Single(logs.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("pasif-aktör", item.GetProperty("actorUsername").GetString());
        Assert.Equal("Test Kullanıcı", item.GetProperty("actorDisplayName").GetString());
        Assert.Equal("Eğitim raporu dışa aktarma", item.GetProperty("actionLabel").GetString());
        Assert.Equal("Eğitim Oturumu", item.GetProperty("entityTypeLabel").GetString());
    }

    [Fact]
    public async Task AuditLogs_ListIsReadOnlyAndWritesNoAuditEntries()
    {
        var admin = await CreateAdminAtNowAsync();
        var adminId = await GetUserIdAsync(admin);
        var first = await InsertAuditAsync(adminId, AuditLogEntry.QuizReportView, AuditLogEntry.QuizReportEntityType, Now);
        var second = await InsertAuditAsync(adminId, AuditLogEntry.TrainingReportExport, AuditLogEntry.TrainingReportEntityType, Now.AddMinutes(-1));

        using (await GetLogsAsync(admin))
        {
        }

        using (await GetLogsAsync(admin, "?action=quiz_report_view&from=2026-12-21&to=2026-12-21&page=1"))
        {
        }

        using (await GetLogsAsync(admin, "?page=2"))
        {
        }

        Assert.Equal(2, await CountAuditLogsAsync());

        await using (var connection = new NpgsqlConnection(ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                "SELECT id, action FROM audit_logs ORDER BY occurred_at_utc DESC, id DESC",
                connection);
            await using var reader = await command.ExecuteReaderAsync();
            var rows = new List<(Guid Id, string Action)>();
            while (await reader.ReadAsync())
            {
                rows.Add((reader.GetGuid(0), reader.GetString(1)));
            }

            Assert.Equal([(first, AuditLogEntry.QuizReportView), (second, AuditLogEntry.TrainingReportExport)], rows);
        }

        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete, HttpMethod.Patch })
        {
            var token = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);
            using var response = await SignageApiFactory.SendJsonAsync(
                admin, method, LogsUrl, new { action = "tampered" }, token);
            Assert.True(
                response.StatusCode is HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotFound,
                $"{method} beklenmeyen durum döndü: {(int)response.StatusCode}");
        }

        Assert.Equal(2, await CountAuditLogsAsync());
    }

    [Fact]
    public async Task List_ReturnsOnlyAuditFieldsAndPaginationMetadata()
    {
        var admin = await CreateAdminAtNowAsync();
        var adminId = await GetUserIdAsync(admin);
        var entityId = Guid.CreateVersion7();
        await InsertAuditAsync(adminId, AuditLogEntry.QuizReportView, AuditLogEntry.QuizReportEntityType, Now, entityId);
        await InsertAuditAsync(adminId, "custom_action", "CustomEntity", Now.AddMinutes(-1));

        using var logs = await GetLogsAsync(admin);

        var root = logs.RootElement;
        Assert.Equal(["items", "page", "pageSize", "totalCount"], root.EnumerateObject().Select(p => p.Name).ToArray());
        var items = root.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);

        var known = items.Single(item => item.GetProperty("action").GetString() == AuditLogEntry.QuizReportView);
        Assert.Equal(
            [
                "id", "occurredAtUtc", "actorUserId", "actorUsername", "actorDisplayName", "action",
                "actionLabel", "entityType", "entityTypeLabel", "entityId"
            ],
            known.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.Equal("Sınav raporu görüntüleme", known.GetProperty("actionLabel").GetString());
        Assert.Equal("Canlı Sınav", known.GetProperty("entityTypeLabel").GetString());
        Assert.Equal(entityId, known.GetProperty("entityId").GetGuid());
        Assert.Equal(adminId, known.GetProperty("actorUserId").GetGuid());

        // Bilinmeyen işlem/tür kodu ham haliyle döner.
        var unknown = items.Single(item => item.GetProperty("action").GetString() == "custom_action");
        Assert.Equal("custom_action", unknown.GetProperty("actionLabel").GetString());
        Assert.Equal("CustomEntity", unknown.GetProperty("entityTypeLabel").GetString());
    }

    [Fact]
    public async Task MediaActions_ShowTurkishLabels_AndAreFilterable()
    {
        var admin = await CreateAdminAtNowAsync();
        var adminId = await GetUserIdAsync(admin);
        await InsertAuditAsync(
            adminId,
            AuditLogEntry.TrainingMediaChannelOpen,
            AuditLogEntry.TrainingSessionEntityType,
            Now);
        await InsertAuditAsync(
            adminId,
            AuditLogEntry.TrainingFloorGrant,
            AuditLogEntry.TrainingSessionEntityType,
            Now.AddMinutes(-1));

        using var filtered = await GetLogsAsync(admin, "?action=training_media_channel_open");
        var items = filtered.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Single(items);
        Assert.Equal("Eğitim medya kanalı açma", items[0].GetProperty("actionLabel").GetString());
        Assert.Equal("Eğitim Oturumu", items[0].GetProperty("entityTypeLabel").GetString());

        using var all = await GetLogsAsync(admin, "?entityType=TrainingSession");
        Assert.Equal(2, all.RootElement.GetProperty("items").GetArrayLength());
        Assert.Contains(
            all.RootElement.GetProperty("items").EnumerateArray(),
            item => item.GetProperty("actionLabel").GetString() == "Katılımcıya söz verme");
    }
}
