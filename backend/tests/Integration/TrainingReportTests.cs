using System.Net;
using System.Text.Json;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;
using Npgsql;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TrainingReportTests : IdentityTestBase
{
    private const string SessionsUrl = "/api/training/reports/sessions";
    private const string StartUrl = "/api/training/sessions";
    private const string EndUrl = "/api/training/sessions/active/end";
    private const string JoinUrl = "/api/training/participation/join";
    private const string LeaveUrl = "/api/training/participation/leave";

    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    public TrainingReportTests(PostgresFixture postgres) : base(postgres)
    {
    }

    private async Task<HttpClient> CreateAdminAtNowAsync()
    {
        Clock.Set(Now);
        return await CreateAdminClientAsync();
    }

    private async Task<HttpClient> CreateRoleClientAsync(
        HttpClient admin,
        string username,
        UserRole role,
        string displayName = "Test Kullanıcı")
    {
        using var created = await CreateUserAsync(admin, username, role, displayName: displayName);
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
        return client;
    }

    private async Task<Guid> StartSessionAsync(
        HttpClient admin,
        string title = "Günün toolbox konusu",
        string? description = "Kısa bilgilendirme",
        IReadOnlyList<string>? equipmentIds = null)
    {
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);
        using var response = await SignageApiFactory.SendJsonAsync(
            admin,
            HttpMethod.Post,
            StartUrl,
            new
            {
                title,
                description,
                equipmentIds = equipmentIds ?? ["fire-extinguisher"]
            },
            token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task PostNoBodyAsync(HttpClient client, string url)
    {
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(client);
        using var response = await SignageApiFactory.SendJsonAsync(
            client, HttpMethod.Post, url, body: null, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static Task JoinAsync(HttpClient participant) => PostNoBodyAsync(participant, JoinUrl);

    private static Task LeaveAsync(HttpClient participant) => PostNoBodyAsync(participant, LeaveUrl);

    private static Task EndAsync(HttpClient admin) => PostNoBodyAsync(admin, EndUrl);

    private static async Task<JsonElement> ReadBodyAsync(HttpResponseMessage response)
    {
        using var json = await ReadJsonAsync(response);
        return json.RootElement.Clone();
    }

    private static async Task<string> ReadTitleAsync(HttpResponseMessage response)
    {
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("title").GetString() ?? string.Empty;
    }

    private static async Task<JsonElement> GetJsonOkAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadBodyAsync(response);
    }

    private async Task<long> CountAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private sealed record CellView(string? Value, string? DataType, bool HasFormula);

    private sealed record SheetView(string Name, List<List<CellView>> Rows);

    private static List<SheetView> ParseWorkbook(byte[] content)
    {
        using var stream = new MemoryStream(content);
        using var document = SpreadsheetDocument.Open(stream, false);
        var workbookPart = document.WorkbookPart!;
        var sharedStrings = workbookPart.SharedStringTablePart?.SharedStringTable
            ?.Elements<SharedStringItem>()
            .Select(item => item.InnerText)
            .ToList() ?? [];
        var sheets = new List<SheetView>();
        foreach (var sheet in workbookPart.Workbook!.Sheets!.Elements<Sheet>())
        {
            var worksheetPart = (WorksheetPart)workbookPart.GetPartById(sheet.Id!.Value!);
            var rows = new List<List<CellView>>();
            var sheetData = worksheetPart.Worksheet?.GetFirstChild<SheetData>()
                ?? throw new InvalidOperationException("Sayfa gövdesi yok.");
            foreach (var row in sheetData.Elements<Row>())
            {
                var cells = new List<CellView>();
                foreach (var cell in row.Elements<Cell>())
                {
                    var dataType = cell.DataType?.InnerText;
                    var value = dataType switch
                    {
                        "inlineStr" => cell.InlineString?.InnerText,
                        "s" => int.TryParse(cell.CellValue?.InnerText, out var index)
                            ? sharedStrings[index]
                            : cell.CellValue?.InnerText,
                        _ => cell.CellValue?.InnerText
                    };
                    cells.Add(new CellView(value, dataType, cell.CellFormula is not null));
                }

                rows.Add(cells);
            }

            sheets.Add(new SheetView(sheet.Name!.Value!, rows));
        }

        return sheets;
    }

    private static string[] RowValues(SheetView sheet, int rowIndex) =>
        sheet.Rows[rowIndex].Select(cell => cell.Value ?? string.Empty).ToArray();

    [Fact]
    public async Task ReportList_ShowsEndedSessionsNewestFirstWithCountsAndTotalDuration_AndExcludesActive()
    {
        var admin = await CreateAdminAtNowAsync();
        var participant = await CreateRoleClientAsync(admin, "training-list-p", UserRole.Participant, "Ayşe Yılmaz");

        // Oturum A: 10 saniyede katılır, 40. saniyede ayrılır → 30 sn; oturum 60. saniyede biter.
        var sessionA = await StartSessionAsync(admin, "Liste oturumu A");
        Clock.Set(Now.AddSeconds(10));
        await JoinAsync(participant);
        Clock.Set(Now.AddSeconds(40));
        await LeaveAsync(participant);
        Clock.Set(Now.AddSeconds(60));
        await EndAsync(admin);

        // Oturum B: 10. saniyede katılır, ayrılmaz; oturum 5. dakikada biter → 290 sn.
        var startB = Now.AddHours(1);
        Clock.Set(startB);
        var sessionB = await StartSessionAsync(admin, "Liste oturumu B");
        Clock.Set(startB.AddSeconds(10));
        await JoinAsync(participant);
        Clock.Set(startB.AddMinutes(5));
        await EndAsync(admin);

        // Oturum C: hâlâ aktif, listede görünmemeli.
        var startC = Now.AddHours(2);
        Clock.Set(startC);
        var sessionC = await StartSessionAsync(admin, "Liste oturumu C");

        var firstList = await GetJsonOkAsync(admin, SessionsUrl);
        var firstSessions = firstList.GetProperty("sessions");
        Assert.Equal(2, firstSessions.GetArrayLength());
        Assert.Equal(sessionB, firstSessions[0].GetProperty("sessionId").GetGuid());
        Assert.Equal("Liste oturumu B", firstSessions[0].GetProperty("title").GetString());
        Assert.Equal(startB, firstSessions[0].GetProperty("startedAtUtc").GetDateTimeOffset());
        Assert.Equal(startB.AddMinutes(5), firstSessions[0].GetProperty("endedAtUtc").GetDateTimeOffset());
        Assert.Equal(1, firstSessions[0].GetProperty("participantCount").GetInt32());
        Assert.Equal(290, firstSessions[0].GetProperty("totalDurationSeconds").GetInt32());
        Assert.Equal(sessionA, firstSessions[1].GetProperty("sessionId").GetGuid());
        Assert.Equal("Liste oturumu A", firstSessions[1].GetProperty("title").GetString());
        Assert.Equal(Now, firstSessions[1].GetProperty("startedAtUtc").GetDateTimeOffset());
        Assert.Equal(Now.AddSeconds(60), firstSessions[1].GetProperty("endedAtUtc").GetDateTimeOffset());
        Assert.Equal(1, firstSessions[1].GetProperty("participantCount").GetInt32());
        Assert.Equal(30, firstSessions[1].GetProperty("totalDurationSeconds").GetInt32());

        // Aktif oturum bitince hemen listeye en üste gelir; katılımcısız süre 0'dır.
        Clock.Set(startC.AddMinutes(2));
        await EndAsync(admin);
        var secondList = await GetJsonOkAsync(admin, SessionsUrl);
        var secondSessions = secondList.GetProperty("sessions");
        Assert.Equal(3, secondSessions.GetArrayLength());
        Assert.Equal(sessionC, secondSessions[0].GetProperty("sessionId").GetGuid());
        Assert.Equal(0, secondSessions[0].GetProperty("participantCount").GetInt32());
        Assert.Equal(0, secondSessions[0].GetProperty("totalDurationSeconds").GetInt32());

        // Liste görüntüleme denetim kaydı yazmaz.
        Assert.Equal(0, await CountAsync("SELECT count(*) FROM audit_logs"));
    }

    [Fact]
    public async Task ReportList_ReturnsAtMostHundredEndedSessions()
    {
        var admin = await CreateAdminAtNowAsync();
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);
        var startedIds = new List<Guid>();
        for (var i = 0; i < 101; i++)
        {
            var start = Now.AddMinutes(i * 2);
            Clock.Set(start);
            using (var startResponse = await SignageApiFactory.SendJsonAsync(
                       admin,
                       HttpMethod.Post,
                       StartUrl,
                       new { title = $"Tavan {i}", description = (string?)null, equipmentIds = new[] { "fire-extinguisher" } },
                       token))
            {
                Assert.Equal(HttpStatusCode.OK, startResponse.StatusCode);
                using var startedJson = await ReadJsonAsync(startResponse);
                startedIds.Add(startedJson.RootElement.GetProperty("id").GetGuid());
            }

            Clock.Set(start.AddSeconds(30));
            using var endResponse = await SignageApiFactory.SendJsonAsync(
                admin, HttpMethod.Post, EndUrl, body: null, token);
            Assert.Equal(HttpStatusCode.OK, endResponse.StatusCode);
        }

        Assert.Equal(101, await CountAsync("SELECT count(*) FROM training_sessions WHERE ended_at_utc IS NOT NULL"));

        var list = await GetJsonOkAsync(admin, SessionsUrl);
        var sessions = list.GetProperty("sessions");
        Assert.Equal(100, sessions.GetArrayLength());
        Assert.Equal(startedIds[100], sessions[0].GetProperty("sessionId").GetGuid());
        Assert.Equal(startedIds[1], sessions[99].GetProperty("sessionId").GetGuid());
        Assert.DoesNotContain(
            sessions.EnumerateArray().Select(item => item.GetProperty("sessionId").GetGuid()),
            id => id == startedIds[0]);
        Assert.All(sessions.EnumerateArray(), item =>
        {
            Assert.Equal(0, item.GetProperty("participantCount").GetInt32());
            Assert.Equal(0, item.GetProperty("totalDurationSeconds").GetInt32());
        });
        Assert.Equal(0, await CountAsync("SELECT count(*) FROM audit_logs"));
    }

    [Fact]
    public async Task ReportDetail_ComposesSummaryEquipmentAndParticipantDurations()
    {
        var admin = await CreateAdminAtNowAsync();
        var ayse = await CreateRoleClientAsync(admin, "training-detail-ayse", UserRole.Participant, "Ayşe Yılmaz");
        var mehmet = await CreateRoleClientAsync(admin, "training-detail-mehmet", UserRole.Participant, "Mehmet Kaya");
        var specialist = await CreateRoleClientAsync(admin, "training-detail-specialist", UserRole.SafetySpecialist);

        // Ekipmanlar katalog sırasına göre yazılır: yangın söndürücü, KKD.
        var sessionId = await StartSessionAsync(
            admin,
            "Kimyasal depolama eğitimi",
            "Etiket ve depolama kuralları",
            ["ppe", "fire-extinguisher"]);

        Clock.Set(Now.AddSeconds(10));
        await JoinAsync(ayse);
        Clock.Set(Now.AddSeconds(20));
        await JoinAsync(mehmet);
        Clock.Set(Now.AddSeconds(40));
        await LeaveAsync(ayse);
        Clock.Set(Now.AddSeconds(90));
        await EndAsync(admin);

        var detail = await GetJsonOkAsync(specialist, $"{SessionsUrl}/{sessionId}");
        Assert.Equal(sessionId, detail.GetProperty("sessionId").GetGuid());
        Assert.Equal("Kimyasal depolama eğitimi", detail.GetProperty("title").GetString());
        Assert.Equal("Etiket ve depolama kuralları", detail.GetProperty("description").GetString());
        Assert.Equal(
            ["Yangın söndürücü", "Kişisel koruyucu donanım (KKD)"],
            detail.GetProperty("equipmentNames").EnumerateArray().Select(item => item.GetString() ?? string.Empty).ToArray());
        Assert.Equal(Now, detail.GetProperty("startedAtUtc").GetDateTimeOffset());
        Assert.Equal(Now.AddSeconds(90), detail.GetProperty("endedAtUtc").GetDateTimeOffset());
        Assert.Equal(2, detail.GetProperty("participantCount").GetInt32());
        Assert.Equal(100, detail.GetProperty("totalDurationSeconds").GetInt32());

        var participants = detail.GetProperty("participants");
        Assert.Equal(2, participants.GetArrayLength());
        Assert.Equal("Ayşe Yılmaz", participants[0].GetProperty("displayName").GetString());
        Assert.Equal(Now.AddSeconds(10), participants[0].GetProperty("joinedAtUtc").GetDateTimeOffset());
        Assert.Equal(Now.AddSeconds(40), participants[0].GetProperty("leftAtUtc").GetDateTimeOffset());
        Assert.Equal(30, participants[0].GetProperty("durationSeconds").GetInt32());
        Assert.Equal("Mehmet Kaya", participants[1].GetProperty("displayName").GetString());
        Assert.Equal(Now.AddSeconds(20), participants[1].GetProperty("joinedAtUtc").GetDateTimeOffset());
        // Oturum bitişiyle kapanan katılım "Oturum sonu" olarak görünür: leftAtUtc null.
        Assert.Equal(JsonValueKind.Null, participants[1].GetProperty("leftAtUtc").ValueKind);
        Assert.Equal(70, participants[1].GetProperty("durationSeconds").GetInt32());
    }

    [Fact]
    public async Task ReportDetail_WithNoParticipants_ShowsEmptyParticipantsAndZeroTotal()
    {
        var admin = await CreateAdminAtNowAsync();
        var sessionId = await StartSessionAsync(admin, "Katılımcısız eğitim", null, ["forklift"]);
        Clock.Set(Now.AddMinutes(2));
        await EndAsync(admin);

        var detail = await GetJsonOkAsync(admin, $"{SessionsUrl}/{sessionId}");
        Assert.Equal("Katılımcısız eğitim", detail.GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("description").ValueKind);
        Assert.Equal(
            ["Forklift"],
            detail.GetProperty("equipmentNames").EnumerateArray().Select(item => item.GetString() ?? string.Empty).ToArray());
        Assert.Equal(0, detail.GetProperty("participantCount").GetInt32());
        Assert.Equal(0, detail.GetProperty("totalDurationSeconds").GetInt32());
        Assert.Equal(0, detail.GetProperty("participants").GetArrayLength());
    }

    [Fact]
    public async Task ReportExport_ProducesTurkishWorkbookWithSummaryAndParticipants_AndIstanbulTimes()
    {
        var admin = await CreateAdminAtNowAsync();
        var ayse = await CreateRoleClientAsync(admin, "training-export-ayse", UserRole.Participant, "Ayşe Yılmaz");
        var mehmet = await CreateRoleClientAsync(admin, "training-export-mehmet", UserRole.Participant, "Mehmet Kaya");

        var sessionId = await StartSessionAsync(
            admin,
            "Kimya güvenliği",
            "Kimyasal kutular",
            ["ppe", "fire-extinguisher"]);

        Clock.Set(Now.AddSeconds(30));
        await JoinAsync(ayse);
        Clock.Set(Now.AddSeconds(60));
        await JoinAsync(mehmet);
        Clock.Set(Now.AddSeconds(120));
        await LeaveAsync(ayse);
        Clock.Set(Now.AddMinutes(5));
        await EndAsync(admin);

        using var response = await admin.GetAsync($"{SessionsUrl}/{sessionId}/export");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);
        var disposition = response.Content.Headers.ContentDisposition;
        Assert.NotNull(disposition);
        Assert.Equal("egitim-raporu-20261218-1300.xlsx", disposition!.FileNameStar ?? disposition.FileName);
        Assert.True(response.Headers.TryGetValues("X-Content-Type-Options", out var nosniff));
        Assert.Contains("nosniff", nosniff);

        var content = await response.Content.ReadAsByteArrayAsync();
        Assert.True(content.Length > 4);
        Assert.Equal("PK\u0003\u0004", System.Text.Encoding.ASCII.GetString(content, 0, 4));

        var sheets = ParseWorkbook(content);
        Assert.Equal(["Özet", "Katılımcılar"], sheets.Select(sheet => sheet.Name).ToArray());

        var summary = sheets[0];
        Assert.Equal(["Başlık", "Kimya güvenliği"], RowValues(summary, 0));
        Assert.Equal(["Açıklama", "Kimyasal kutular"], RowValues(summary, 1));
        Assert.Equal(["Ekipmanlar", "Yangın söndürücü, Kişisel koruyucu donanım (KKD)"], RowValues(summary, 2));
        Assert.Equal(["Başlangıç", "18.12.2026 13:00"], RowValues(summary, 3));
        Assert.Equal(["Bitiş", "18.12.2026 13:05"], RowValues(summary, 4));
        Assert.Equal(["Katılımcı Sayısı", "2"], RowValues(summary, 5));
        Assert.Equal(["Toplam Katılım Süresi", "5 dk 30 sn"], RowValues(summary, 6));
        Assert.Equal(7, summary.Rows.Count);
        Assert.NotEqual("inlineStr", summary.Rows[5][1].DataType);
        Assert.Equal("inlineStr", summary.Rows[0][1].DataType);

        var participants = sheets[1];
        Assert.Equal(["Ad Soyad", "Katılım Zamanı", "Ayrılma Zamanı", "Katılım Süresi"], RowValues(participants, 0));
        Assert.Equal(["Ayşe Yılmaz", "18.12.2026 13:00", "18.12.2026 13:02", "1 dk 30 sn"], RowValues(participants, 1));
        Assert.Equal(["Mehmet Kaya", "18.12.2026 13:01", "18.12.2026 13:05", "4 dk 0 sn"], RowValues(participants, 2));
        Assert.Equal(3, participants.Rows.Count);
        Assert.Equal("inlineStr", participants.Rows[1][3].DataType);
        Assert.Equal("inlineStr", participants.Rows[2][2].DataType);
    }

    [Fact]
    public async Task ReportExport_WithNoParticipants_WritesHeaderRowOnly()
    {
        var admin = await CreateAdminAtNowAsync();
        var sessionId = await StartSessionAsync(admin, "Boş eğitim", null, ["first-aid"]);
        Clock.Set(Now.AddMinutes(2));
        await EndAsync(admin);

        using var response = await admin.GetAsync($"{SessionsUrl}/{sessionId}/export");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var sheets = ParseWorkbook(await response.Content.ReadAsByteArrayAsync());
        var summary = sheets[0];
        Assert.Equal(["Açıklama", "—"], RowValues(summary, 1));
        Assert.Equal(["Katılımcı Sayısı", "0"], RowValues(summary, 5));
        Assert.Equal(["Toplam Katılım Süresi", "0 dk 0 sn"], RowValues(summary, 6));
        var participants = sheets[1];
        Assert.Single(participants.Rows);
        Assert.Equal(["Ad Soyad", "Katılım Zamanı", "Ayrılma Zamanı", "Katılım Süresi"], RowValues(participants, 0));
    }

    [Fact]
    public async Task ReportExport_TreatsFormulaLikeTextCellsAsText()
    {
        var admin = await CreateAdminAtNowAsync();
        var participant = await CreateRoleClientAsync(admin, "training-formula-p", UserRole.Participant, "=1+1");
        var sessionId = await StartSessionAsync(admin, "=SUM(A1:A2)", "+Açıklama", ["ppe"]);
        Clock.Set(Now.AddSeconds(10));
        await JoinAsync(participant);
        Clock.Set(Now.AddMinutes(1));
        await EndAsync(admin);

        using var response = await admin.GetAsync($"{SessionsUrl}/{sessionId}/export");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var sheets = ParseWorkbook(await response.Content.ReadAsByteArrayAsync());

        var allCells = sheets.SelectMany(sheet => sheet.Rows).SelectMany(row => row).ToList();
        Assert.All(allCells, cell =>
        {
            Assert.False(cell.HasFormula);
            Assert.NotEqual("f", cell.DataType);
            Assert.NotEqual("str", cell.DataType);
        });

        var summary = sheets[0];
        Assert.Equal("=SUM(A1:A2)", summary.Rows[0][1].Value);
        Assert.Equal("inlineStr", summary.Rows[0][1].DataType);
        Assert.Equal("+Açıklama", summary.Rows[1][1].Value);
        Assert.Equal("inlineStr", summary.Rows[1][1].DataType);

        var participantRow = sheets[1].Rows[1];
        Assert.Equal("=1+1", participantRow[0].Value);
        Assert.Equal("inlineStr", participantRow[0].DataType);
    }

    [Fact]
    public async Task ReportEndpoints_RoleMatrixAndAnonymousRejections()
    {
        var admin = await CreateAdminAtNowAsync();
        var participant = await CreateRoleClientAsync(admin, "training-role-p", UserRole.Participant, "Ayşe Yılmaz");
        var viewer = await CreateRoleClientAsync(admin, "training-role-v", UserRole.Viewer, "Ekran");
        var specialist = await CreateRoleClientAsync(admin, "training-role-s", UserRole.SafetySpecialist);

        var sessionId = await StartSessionAsync(admin, "Rol matrisi eğitimi");
        Clock.Set(Now.AddSeconds(10));
        await JoinAsync(participant);
        Clock.Set(Now.AddMinutes(1));
        await EndAsync(admin);

        foreach (var allowed in new[] { admin, specialist })
        {
            using var list = await allowed.GetAsync(SessionsUrl);
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            using var detail = await allowed.GetAsync($"{SessionsUrl}/{sessionId}");
            Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
            using var export = await allowed.GetAsync($"{SessionsUrl}/{sessionId}/export");
            Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        }

        foreach (var forbidden in new[] { participant, viewer })
        {
            using var list = await forbidden.GetAsync(SessionsUrl);
            Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(list));
            using var detail = await forbidden.GetAsync($"{SessionsUrl}/{sessionId}");
            Assert.Equal(HttpStatusCode.Forbidden, detail.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(detail));
            using var export = await forbidden.GetAsync($"{SessionsUrl}/{sessionId}/export");
            Assert.Equal(HttpStatusCode.Forbidden, export.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(export));
        }

        var anonymous = Factory.CreateApiClient();
        foreach (var url in new[] { SessionsUrl, $"{SessionsUrl}/{sessionId}", $"{SessionsUrl}/{sessionId}/export" })
        {
            using var response = await anonymous.GetAsync(url);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task ReportViewAndExport_WriteAppendOnlyAuditLogWithoutPersonalContent_AndListDoesNotLog()
    {
        var admin = await CreateAdminAtNowAsync();
        var participant = await CreateRoleClientAsync(admin, "training-audit-p", UserRole.Participant, "Ayşe Gizli");
        var sessionId = await StartSessionAsync(
            admin,
            "Denetim gizli eğitim başlığı",
            "Denetim gizli açıklaması",
            ["ppe"]);
        Clock.Set(Now.AddSeconds(10));
        await JoinAsync(participant);
        Clock.Set(Now.AddMinutes(1));
        await EndAsync(admin);

        var me = await GetJsonOkAsync(admin, "/api/auth/me");
        var adminId = me.GetProperty("id").GetGuid();

        using (var list = await admin.GetAsync(SessionsUrl))
        {
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        }

        Assert.Equal(0, await CountAsync("SELECT count(*) FROM audit_logs"));

        Clock.Set(Now.AddMinutes(10));
        using (var detail = await admin.GetAsync($"{SessionsUrl}/{sessionId}"))
        {
            Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        }

        // Aynı detayın her yeniden yüklenmesi ayrı bir görüntüleme kaydıdır.
        Clock.Set(Now.AddMinutes(10).AddSeconds(30));
        using (var reloaded = await admin.GetAsync($"{SessionsUrl}/{sessionId}"))
        {
            Assert.Equal(HttpStatusCode.OK, reloaded.StatusCode);
        }

        Clock.Set(Now.AddMinutes(11));
        using (var export = await admin.GetAsync($"{SessionsUrl}/{sessionId}/export"))
        {
            Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        }

        await using (var connection = new NpgsqlConnection(ConnectionString))
        {
            await connection.OpenAsync();
            await using var countCommand = new NpgsqlCommand(
                "SELECT count(*) FROM audit_logs WHERE entity_id = @id", connection);
            countCommand.Parameters.AddWithValue("id", sessionId);
            Assert.Equal(3L, Convert.ToInt64(await countCommand.ExecuteScalarAsync()));

            await using var select = new NpgsqlCommand(
                "SELECT actor_user_id, action, entity_type, entity_id, occurred_at_utc, row_to_json(a)::text " +
                "FROM audit_logs a WHERE entity_id = @id ORDER BY occurred_at_utc", connection);
            select.Parameters.AddWithValue("id", sessionId);
            var entries = new List<(Guid Actor, string Action, string EntityType, Guid EntityId, DateTimeOffset Occurred, string Json)>();
            await using (var reader = await select.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    entries.Add((
                        reader.GetGuid(0),
                        reader.GetString(1),
                        reader.GetString(2),
                        reader.GetGuid(3),
                        reader.GetFieldValue<DateTimeOffset>(4),
                        reader.GetString(5)));
                }
            }

            Assert.Equal(3, entries.Count);
            Assert.Equal(("training_report_view", Now.AddMinutes(10)), (entries[0].Action, entries[0].Occurred));
            Assert.Equal(
                ("training_report_view", Now.AddMinutes(10).AddSeconds(30)),
                (entries[1].Action, entries[1].Occurred));
            Assert.Equal(("training_report_export", Now.AddMinutes(11)), (entries[2].Action, entries[2].Occurred));
            Assert.All(entries, entry =>
            {
                Assert.Equal(adminId, entry.Actor);
                Assert.Equal("TrainingSession", entry.EntityType);
                Assert.Equal(sessionId, entry.EntityId);
                Assert.DoesNotContain("Denetim gizli eğitim başlığı", entry.Json, StringComparison.Ordinal);
                Assert.DoesNotContain("Denetim gizli açıklaması", entry.Json, StringComparison.Ordinal);
                Assert.DoesNotContain("Ayşe Gizli", entry.Json, StringComparison.Ordinal);
                Assert.DoesNotContain("Kişisel koruyucu", entry.Json, StringComparison.Ordinal);
                Assert.DoesNotContain("dk", entry.Json, StringComparison.Ordinal);
            });

            // Append-only trigger: UPDATE ve DELETE veritabanında reddedilir.
            await using var update = new NpgsqlCommand("UPDATE audit_logs SET action = 'tampered'", connection);
            var updateError = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync());
            Assert.Contains("append-only", updateError.MessageText, StringComparison.OrdinalIgnoreCase);
            await using var delete = new NpgsqlCommand("DELETE FROM audit_logs", connection);
            await Assert.ThrowsAsync<PostgresException>(() => delete.ExecuteNonQueryAsync());
        }

        Assert.Equal(3, await CountAsync("SELECT count(*) FROM audit_logs"));
        Assert.Equal(2, await CountAsync("SELECT count(*) FROM audit_logs WHERE action = 'training_report_view'"));
        Assert.Equal(1, await CountAsync("SELECT count(*) FROM audit_logs WHERE action = 'training_report_export'"));
    }

    [Fact]
    public async Task ReportEndpoints_ReturnTurkishErrorsForMissingActiveAndInvalidIds()
    {
        var admin = await CreateAdminAtNowAsync();
        var activeSessionId = await StartSessionAsync(admin, "Hata testi eğitimi");
        var missingId = Guid.CreateVersion7();

        foreach (var missingUrl in new[]
                 {
                     $"{SessionsUrl}/{missingId}",
                     $"{SessionsUrl}/{activeSessionId}",
                     $"{SessionsUrl}/{missingId}/export",
                     $"{SessionsUrl}/{activeSessionId}/export"
                 })
        {
            using var response = await admin.GetAsync(missingUrl);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("Eğitim bulunamadı.", await ReadTitleAsync(response));
        }

        foreach (var invalidUrl in new[]
                 {
                     $"{SessionsUrl}/not-a-guid",
                     $"{SessionsUrl}/not-a-guid/export",
                     $"{SessionsUrl}/{Guid.Empty}",
                     $"{SessionsUrl}/{Guid.Empty}/export"
                 })
        {
            using var response = await admin.GetAsync(invalidUrl);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("Geçersiz istek.", await ReadTitleAsync(response));
        }

        Assert.Equal(0, await CountAsync("SELECT count(*) FROM audit_logs"));

        var trainerCurrent = await GetJsonOkAsync(admin, "/api/training/sessions/current");
        Assert.Equal(activeSessionId, trainerCurrent.GetProperty("active").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task TrainingReports_PersistAcrossRestart_AndAreReadOnly()
    {
        var admin = await CreateAdminAtNowAsync();
        var participant = await CreateRoleClientAsync(admin, "training-restart-p", UserRole.Participant, "Ayşe Yılmaz");
        var sessionId = await StartSessionAsync(admin, "Kalıcı eğitim raporu", "Kalıcı açıklama", ["forklift"]);
        Clock.Set(Now.AddSeconds(10));
        await JoinAsync(participant);
        Clock.Set(Now.AddMinutes(1));
        await EndAsync(admin);

        var before = await GetJsonOkAsync(admin, $"{SessionsUrl}/{sessionId}");
        using (var export = await admin.GetAsync($"{SessionsUrl}/{sessionId}/export"))
        {
            Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        }

        var after = await GetJsonOkAsync(admin, $"{SessionsUrl}/{sessionId}");
        Assert.Equal(before.GetRawText(), after.GetRawText());
        Assert.Equal(1, await CountAsync("SELECT count(*) FROM training_sessions"));
        Assert.Equal(1, await CountAsync("SELECT count(*) FROM training_participations"));

        await using var restarted = new SignageApiFactory(ConnectionString);
        restarted.Clock.Set(Now.AddMinutes(5));
        var restartedAdmin = restarted.CreateApiClient();
        await restarted.WaitForIdentityReadyAsync();
        using var login = await SignageApiFactory.LoginAsync(
            restartedAdmin, SignageApiFactory.AdminUsername, "admin-new-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var list = await GetJsonOkAsync(restartedAdmin, SessionsUrl);
        var sessions = list.GetProperty("sessions");
        Assert.Equal(1, sessions.GetArrayLength());
        Assert.Equal(sessionId, sessions[0].GetProperty("sessionId").GetGuid());
        Assert.Equal(1, sessions[0].GetProperty("participantCount").GetInt32());

        var reloaded = await GetJsonOkAsync(restartedAdmin, $"{SessionsUrl}/{sessionId}");
        Assert.Equal(before.GetRawText(), reloaded.GetRawText());
        using var restartedExport = await restartedAdmin.GetAsync($"{SessionsUrl}/{sessionId}/export");
        Assert.Equal(HttpStatusCode.OK, restartedExport.StatusCode);
        Assert.Equal(1, await CountAsync("SELECT count(*) FROM training_sessions"));
        Assert.Equal(1, await CountAsync("SELECT count(*) FROM training_participations"));
    }
}
