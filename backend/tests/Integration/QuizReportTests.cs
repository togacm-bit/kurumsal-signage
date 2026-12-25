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
public sealed class QuizReportTests : IdentityTestBase
{
    private const string SessionsUrl = "/api/quiz/reports/sessions";
    private const string QuestionsUrl = "/api/quiz/questions";
    private const string StartUrl = "/api/quiz/live/sessions";
    private const string CloseUrl = "/api/quiz/live/sessions/active/question/close";
    private const string NextUrl = "/api/quiz/live/sessions/active/question/next";
    private const string EndUrl = "/api/quiz/live/sessions/active/end";
    private const string JoinUrl = "/api/quiz/live/participant/join";
    private const string AnswerUrl = "/api/quiz/live/participant/answers";

    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    public QuizReportTests(PostgresFixture postgres) : base(postgres)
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

    private async Task<Guid> AddQuestionAsync(
        HttpClient admin,
        string text,
        string correctAnswer = "B",
        int durationSeconds = 120,
        string[]? options = null)
    {
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);
        using var response = await SignageApiFactory.SendJsonAsync(
            admin,
            HttpMethod.Post,
            QuestionsUrl,
            new
            {
                text,
                options = options ?? ["Birinci", "İkinci", "Üçüncü"],
                correctAnswer,
                durationSeconds
            },
            token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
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

    private async Task<(Guid SessionId, Guid QuestionId)> StartSessionAsync(
        HttpClient admin,
        IReadOnlyList<Guid> questionIds)
    {
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);
        using var response = await SignageApiFactory.SendJsonAsync(
            admin, HttpMethod.Post, StartUrl, new { questionIds }, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return (
            json.RootElement.GetProperty("activeSessionId").GetGuid(),
            json.RootElement.GetProperty("currentQuestion").GetProperty("question").GetProperty("id").GetGuid());
    }

    private async Task<Guid> CloseAndOpenNextAsync(HttpClient admin)
    {
        await PostNoBodyAsync(admin, CloseUrl);
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);
        using var response = await SignageApiFactory.SendJsonAsync(
            admin, HttpMethod.Post, NextUrl, body: null, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("currentQuestion").GetProperty("question").GetProperty("id").GetGuid();
    }

    private static Task JoinAsync(HttpClient participant) => PostNoBodyAsync(participant, JoinUrl);

    private async Task AnswerAsync(HttpClient participant, Guid questionId, int selectedOptionIndex)
    {
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(participant);
        using var response = await SignageApiFactory.SendJsonAsync(
            participant,
            HttpMethod.Post,
            AnswerUrl,
            new { questionId, selectedOptionIndex },
            token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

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
    public async Task ReportList_ShowsEndedSessionsNewestFirstWithCountsAndAverage_AndExcludesActive()
    {
        var admin = await CreateAdminAtNowAsync();
        var firstQuestion = await AddQuestionAsync(admin, "Liste birinci sorusu", "B");
        var secondQuestion = await AddQuestionAsync(admin, "Liste ikinci sorusu", "A");
        var thirdQuestion = await AddQuestionAsync(admin, "Liste üçüncü sorusu", "C");
        var participant = await CreateRoleClientAsync(admin, "report-list-p", UserRole.Participant, "Ayşe Yılmaz");

        // Oturum A: tek soru, 10:01'de biter.
        var (sessionA, questionA) = await StartSessionAsync(admin, [firstQuestion]);
        Clock.Set(Now.AddSeconds(30));
        await JoinAsync(participant);
        await AnswerAsync(participant, questionA, 1);
        Clock.Set(Now.AddMinutes(1));
        await PostNoBodyAsync(admin, EndUrl);

        // Oturum B: iki soru, 11:05'te biter, bir doğru cevap.
        var startB = Now.AddHours(1);
        Clock.Set(startB);
        var (sessionB, questionB1) = await StartSessionAsync(admin, [secondQuestion, thirdQuestion]);
        Clock.Set(startB.AddSeconds(10));
        await JoinAsync(participant);
        await AnswerAsync(participant, questionB1, 0);
        Clock.Set(startB.AddSeconds(30));
        _ = await CloseAndOpenNextAsync(admin);
        Clock.Set(startB.AddMinutes(5));
        await PostNoBodyAsync(admin, EndUrl);

        // Oturum C: hâlâ aktif, listede görünmemeli.
        var startC = Now.AddHours(2);
        Clock.Set(startC);
        var (sessionC, _) = await StartSessionAsync(admin, [firstQuestion]);

        var firstList = await GetJsonOkAsync(admin, SessionsUrl);
        var firstSessions = firstList.GetProperty("sessions");
        Assert.Equal(2, firstSessions.GetArrayLength());
        Assert.Equal(sessionB, firstSessions[0].GetProperty("sessionId").GetGuid());
        Assert.Equal(startB, firstSessions[0].GetProperty("startedAtUtc").GetDateTimeOffset());
        Assert.Equal(startB.AddMinutes(5), firstSessions[0].GetProperty("endedAtUtc").GetDateTimeOffset());
        Assert.Equal(2, firstSessions[0].GetProperty("questionCount").GetInt32());
        Assert.Equal(1, firstSessions[0].GetProperty("participantCount").GetInt32());
        Assert.Equal(1m, firstSessions[0].GetProperty("averageCorrect").GetDecimal());
        Assert.Equal(sessionA, firstSessions[1].GetProperty("sessionId").GetGuid());
        Assert.Equal(1, firstSessions[1].GetProperty("questionCount").GetInt32());
        Assert.Equal(1, firstSessions[1].GetProperty("participantCount").GetInt32());
        Assert.Equal(1m, firstSessions[1].GetProperty("averageCorrect").GetDecimal());

        // Aktif sınav bitince hemen listede görünür; katılımcısız ortalama null'dır.
        Clock.Set(startC.AddMinutes(10));
        await PostNoBodyAsync(admin, EndUrl);

        var secondList = await GetJsonOkAsync(admin, SessionsUrl);
        var secondSessions = secondList.GetProperty("sessions");
        Assert.Equal(3, secondSessions.GetArrayLength());
        Assert.Equal(sessionC, secondSessions[0].GetProperty("sessionId").GetGuid());
        Assert.Equal(1, secondSessions[0].GetProperty("questionCount").GetInt32());
        Assert.Equal(0, secondSessions[0].GetProperty("participantCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, secondSessions[0].GetProperty("averageCorrect").ValueKind);
        Assert.DoesNotContain(
            secondSessions.EnumerateArray().Select(item => item.GetProperty("sessionId").GetGuid()),
            id => id == Guid.Empty);

        // Liste görüntüleme denetim kaydı yazmaz.
        Assert.Equal(0, await CountAsync("SELECT count(*) FROM audit_logs"));
    }

    [Fact]
    public async Task ReportList_CapsAtLatestHundredEndedSessions()
    {
        // B-21: DB seviyesindeki Take(limit) sınırı 101 bitmiş oturumla doğrulanır.
        var admin = await CreateAdminAtNowAsync();
        await using (var connection = new NpgsqlConnection(ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                """
                INSERT INTO quiz_live_sessions (id, started_at_utc, ended_at_utc)
                SELECT md5(i::text)::uuid,
                       timestamptz '2026-01-01T00:00:00Z' + (i * interval '1 minute'),
                       timestamptz '2026-01-01T00:00:00Z' + (i * interval '1 minute') + interval '30 seconds'
                FROM generate_series(1, 101) AS i
                """,
                connection);
            Assert.Equal(101, await command.ExecuteNonQueryAsync());
        }

        var list = await GetJsonOkAsync(admin, SessionsUrl);
        var sessions = list.GetProperty("sessions");
        Assert.Equal(100, sessions.GetArrayLength());

        var baseTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal(baseTime.AddMinutes(101), sessions[0].GetProperty("startedAtUtc").GetDateTimeOffset());
        Assert.Equal(baseTime.AddMinutes(101).AddSeconds(30), sessions[0].GetProperty("endedAtUtc").GetDateTimeOffset());
        Assert.Equal(baseTime.AddMinutes(2), sessions[99].GetProperty("startedAtUtc").GetDateTimeOffset());
    }

    [Fact]
    public async Task ReportDetail_ComposesSummaryParticipantTableAndQuestionDistribution()
    {
        var admin = await CreateAdminAtNowAsync();
        var firstQuestion = await AddQuestionAsync(admin, "Birinci rapor sorusu", "B", 20, ["Birinci", "İkinci", "Üçüncü"]);
        var secondQuestion = await AddQuestionAsync(admin, "İkinci rapor sorusu", "A", 25, ["Doğru", "Yanlış"]);
        var ayse = await CreateRoleClientAsync(admin, "report-detail-ayse", UserRole.Participant, "Ayşe Yılmaz");
        var mehmet = await CreateRoleClientAsync(admin, "report-detail-mehmet", UserRole.Participant, "Mehmet Kaya");
        var zeynep = await CreateRoleClientAsync(admin, "report-detail-zeynep", UserRole.Participant, "Zeynep Demir");
        var specialist = await CreateRoleClientAsync(admin, "report-detail-specialist", UserRole.SafetySpecialist);

        var (sessionId, firstLiveId) = await StartSessionAsync(admin, [firstQuestion, secondQuestion]);
        Clock.Set(Now.AddSeconds(10));
        await JoinAsync(ayse);
        await AnswerAsync(ayse, firstLiveId, 1);
        Clock.Set(Now.AddSeconds(11));
        await JoinAsync(mehmet);
        await AnswerAsync(mehmet, firstLiveId, 0);

        Clock.Set(Now.AddSeconds(30));
        var secondLiveId = await CloseAndOpenNextAsync(admin);
        Clock.Set(Now.AddSeconds(40));
        await JoinAsync(zeynep);
        await AnswerAsync(zeynep, secondLiveId, 0);
        Clock.Set(Now.AddSeconds(50));
        await AnswerAsync(ayse, secondLiveId, 1);

        Clock.Set(Now.AddSeconds(90));
        await PostNoBodyAsync(admin, EndUrl);

        var detail = await GetJsonOkAsync(specialist, $"{SessionsUrl}/{sessionId}");
        Assert.Equal(sessionId, detail.GetProperty("sessionId").GetGuid());
        Assert.Equal(Now, detail.GetProperty("startedAtUtc").GetDateTimeOffset());
        Assert.Equal(Now.AddSeconds(90), detail.GetProperty("endedAtUtc").GetDateTimeOffset());
        Assert.Equal(2, detail.GetProperty("questionCount").GetInt32());
        Assert.Equal(3, detail.GetProperty("participantCount").GetInt32());
        Assert.Equal(0.67m, detail.GetProperty("averageCorrect").GetDecimal());

        var participants = detail.GetProperty("participants");
        Assert.Equal(3, participants.GetArrayLength());
        Assert.Equal("Ayşe Yılmaz", participants[0].GetProperty("displayName").GetString());
        Assert.Equal(1, participants[0].GetProperty("correctCount").GetInt32());
        Assert.Equal(2, participants[0].GetProperty("totalQuestions").GetInt32());
        Assert.Equal(Now.AddSeconds(10), participants[0].GetProperty("joinedAtUtc").GetDateTimeOffset());
        Assert.Equal("Mehmet Kaya", participants[1].GetProperty("displayName").GetString());
        Assert.Equal(0, participants[1].GetProperty("correctCount").GetInt32());
        Assert.Equal(2, participants[1].GetProperty("totalQuestions").GetInt32());
        Assert.Equal("Zeynep Demir", participants[2].GetProperty("displayName").GetString());
        Assert.Equal(1, participants[2].GetProperty("correctCount").GetInt32());
        Assert.Equal(2, participants[2].GetProperty("totalQuestions").GetInt32());

        var questions = detail.GetProperty("questions");
        Assert.Equal(2, questions.GetArrayLength());
        Assert.Equal(1, questions[0].GetProperty("order").GetInt32());
        Assert.Equal("Birinci rapor sorusu", questions[0].GetProperty("text").GetString());
        Assert.Equal("B", questions[0].GetProperty("correctAnswer").GetString());
        Assert.Equal(1, questions[0].GetProperty("correctAnswerCount").GetInt32());
        Assert.Equal(
            [1, 1, 0],
            questions[0].GetProperty("options").EnumerateArray()
                .Select(option => option.GetProperty("answerCount").GetInt32()).ToArray());
        Assert.Equal(
            ["Birinci", "İkinci", "Üçüncü"],
            questions[0].GetProperty("options").EnumerateArray()
                .Select(option => option.GetProperty("text").GetString() ?? string.Empty).ToArray());
        Assert.Equal(2, questions[1].GetProperty("order").GetInt32());
        Assert.Equal("İkinci rapor sorusu", questions[1].GetProperty("text").GetString());
        Assert.Equal("A", questions[1].GetProperty("correctAnswer").GetString());
        Assert.Equal(1, questions[1].GetProperty("correctAnswerCount").GetInt32());
        Assert.Equal(
            [1, 1],
            questions[1].GetProperty("options").EnumerateArray()
                .Select(option => option.GetProperty("answerCount").GetInt32()).ToArray());
    }

    [Fact]
    public async Task ReportDetail_WithNoParticipants_ShowsEmptyParticipantsAndQuestionsDistribution()
    {
        var admin = await CreateAdminAtNowAsync();
        var firstQuestion = await AddQuestionAsync(admin, "Katılımcısız birinci soru", "B");
        var secondQuestion = await AddQuestionAsync(admin, "Katılımcısız ikinci soru", "C");
        var (sessionId, _) = await StartSessionAsync(admin, [firstQuestion, secondQuestion]);
        Clock.Set(Now.AddMinutes(1));
        await PostNoBodyAsync(admin, EndUrl);

        var detail = await GetJsonOkAsync(admin, $"{SessionsUrl}/{sessionId}");
        Assert.Equal(0, detail.GetProperty("participantCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("averageCorrect").ValueKind);
        Assert.Equal(0, detail.GetProperty("participants").GetArrayLength());
        var questions = detail.GetProperty("questions");
        Assert.Equal(2, questions.GetArrayLength());
        Assert.Equal(0, questions[0].GetProperty("correctAnswerCount").GetInt32());
        Assert.Equal(
            [0, 0, 0],
            questions[0].GetProperty("options").EnumerateArray()
                .Select(option => option.GetProperty("answerCount").GetInt32()).ToArray());
        Assert.Equal(0, questions[1].GetProperty("correctAnswerCount").GetInt32());
    }

    [Fact]
    public async Task ReportExport_ProducesTurkishWorkbookWithSummaryParticipantsAndDistribution_AndIstanbulTimes()
    {
        var admin = await CreateAdminAtNowAsync();
        var firstQuestion = await AddQuestionAsync(admin, "Excel birinci soru", "B");
        var secondQuestion = await AddQuestionAsync(admin, "Excel ikinci soru", "A", 20, ["Doğru", "Yanlış"]);
        var thirdQuestion = await AddQuestionAsync(admin, "Excel üçüncü soru", "C");
        var ayse = await CreateRoleClientAsync(admin, "report-export-ayse", UserRole.Participant, "Ayşe Yılmaz");
        var mehmet = await CreateRoleClientAsync(admin, "report-export-mehmet", UserRole.Participant, "Mehmet Kaya");

        var (sessionId, firstLiveId) = await StartSessionAsync(admin, [firstQuestion, secondQuestion, thirdQuestion]);
        Clock.Set(Now.AddSeconds(30));
        await JoinAsync(ayse);
        await AnswerAsync(ayse, firstLiveId, 1);
        Clock.Set(Now.AddSeconds(60));
        await JoinAsync(mehmet);
        await AnswerAsync(mehmet, firstLiveId, 1);

        Clock.Set(Now.AddSeconds(90));
        var secondLiveId = await CloseAndOpenNextAsync(admin);
        await AnswerAsync(ayse, secondLiveId, 0);
        await AnswerAsync(mehmet, secondLiveId, 0);

        Clock.Set(Now.AddSeconds(120));
        var thirdLiveId = await CloseAndOpenNextAsync(admin);
        await AnswerAsync(ayse, thirdLiveId, 2);

        Clock.Set(Now.AddMinutes(5));
        await PostNoBodyAsync(admin, EndUrl);

        using var response = await admin.GetAsync($"{SessionsUrl}/{sessionId}/export");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);
        var disposition = response.Content.Headers.ContentDisposition;
        Assert.NotNull(disposition);
        Assert.Equal("sinav-raporu-20261218-1300.xlsx", disposition!.FileNameStar ?? disposition.FileName);
        Assert.True(response.Headers.TryGetValues("X-Content-Type-Options", out var nosniff));
        Assert.Contains("nosniff", nosniff);

        var content = await response.Content.ReadAsByteArrayAsync();
        Assert.True(content.Length > 4);
        Assert.Equal("PK\u0003\u0004", System.Text.Encoding.ASCII.GetString(content, 0, 4));

        var sheets = ParseWorkbook(content);
        Assert.Equal(["Özet", "Katılımcı Sonuçları", "Soru Bazlı Dağılım"], sheets.Select(sheet => sheet.Name).ToArray());

        var summary = sheets[0];
        Assert.Equal(["Başlangıç", "18.12.2026 13:00"], RowValues(summary, 0));
        Assert.Equal(["Bitiş", "18.12.2026 13:05"], RowValues(summary, 1));
        Assert.Equal(["Soru Sayısı", "3"], RowValues(summary, 2));
        Assert.Equal(["Katılımcı Sayısı", "2"], RowValues(summary, 3));
        Assert.Equal(["Ortalama Doğru", "2,50"], RowValues(summary, 4));

        var participants = sheets[1];
        Assert.Equal(["Ad Soyad", "Doğru", "Toplam Soru", "Katılım Zamanı"], RowValues(participants, 0));
        Assert.Equal(["Ayşe Yılmaz", "3", "3", "18.12.2026 13:00"], RowValues(participants, 1));
        Assert.Equal(["Mehmet Kaya", "2", "3", "18.12.2026 13:01"], RowValues(participants, 2));
        Assert.Equal(3, participants.Rows.Count);

        var distribution = sheets[2];
        Assert.Equal(
            ["Sıra", "Soru", "Doğru Cevap", "Doğru Cevap Veren", "Seçenek", "Seçenek Metni", "Cevap Sayısı"],
            RowValues(distribution, 0));
        Assert.Equal(["1", "Excel birinci soru", "B", "2", "A", "Birinci", "0"], RowValues(distribution, 1));
        Assert.Equal(["1", "Excel birinci soru", "B", "2", "B", "İkinci", "2"], RowValues(distribution, 2));
        Assert.Equal(["1", "Excel birinci soru", "B", "2", "C", "Üçüncü", "0"], RowValues(distribution, 3));
        Assert.Equal(["2", "Excel ikinci soru", "A", "2", "A", "Doğru", "2"], RowValues(distribution, 4));
        Assert.Equal(["2", "Excel ikinci soru", "A", "2", "B", "Yanlış", "0"], RowValues(distribution, 5));
        Assert.Equal(["3", "Excel üçüncü soru", "C", "1", "A", "Birinci", "0"], RowValues(distribution, 6));
        Assert.Equal(["3", "Excel üçüncü soru", "C", "1", "B", "İkinci", "0"], RowValues(distribution, 7));
        Assert.Equal(["3", "Excel üçüncü soru", "C", "1", "C", "Üçüncü", "1"], RowValues(distribution, 8));
        Assert.Equal(9, distribution.Rows.Count);
    }

    [Fact]
    public async Task ReportExport_WithNoParticipants_WritesHeaderRowOnly()
    {
        var admin = await CreateAdminAtNowAsync();
        var firstQuestion = await AddQuestionAsync(admin, "Boş birinci soru", "B");
        var secondQuestion = await AddQuestionAsync(admin, "Boş ikinci soru", "C");
        var (sessionId, _) = await StartSessionAsync(admin, [firstQuestion, secondQuestion]);
        Clock.Set(Now.AddMinutes(2));
        await PostNoBodyAsync(admin, EndUrl);

        using var response = await admin.GetAsync($"{SessionsUrl}/{sessionId}/export");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var sheets = ParseWorkbook(await response.Content.ReadAsByteArrayAsync());
        var summary = sheets[0];
        Assert.Equal(["Katılımcı Sayısı", "0"], RowValues(summary, 3));
        Assert.Equal(["Ortalama Doğru", "—"], RowValues(summary, 4));
        var participants = sheets[1];
        Assert.Single(participants.Rows);
        Assert.Equal(["Ad Soyad", "Doğru", "Toplam Soru", "Katılım Zamanı"], RowValues(participants, 0));
        Assert.Equal(7, sheets[2].Rows.Count);
    }

    [Fact]
    public async Task ReportExport_TreatsFormulaLikeTextCellsAsText()
    {
        var admin = await CreateAdminAtNowAsync();
        var questionId = await AddQuestionAsync(
            admin,
            "=SUM(A1:A2)",
            "B",
            20,
            ["+Birinci", "-İkinci", "@Üçüncü"]);
        var participant = await CreateRoleClientAsync(admin, "report-formula-p", UserRole.Participant, "=1+1");

        var (sessionId, liveQuestionId) = await StartSessionAsync(admin, [questionId]);
        Clock.Set(Now.AddSeconds(10));
        await JoinAsync(participant);
        await AnswerAsync(participant, liveQuestionId, 1);
        Clock.Set(Now.AddMinutes(1));
        await PostNoBodyAsync(admin, EndUrl);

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

        var participantRow = sheets[1].Rows[1];
        Assert.Equal("=1+1", participantRow[0].Value);
        Assert.Equal("inlineStr", participantRow[0].DataType);

        var distribution = sheets[2];
        Assert.Equal("=SUM(A1:A2)", distribution.Rows[1][1].Value);
        Assert.Equal("inlineStr", distribution.Rows[1][1].DataType);
        Assert.Equal("+Birinci", distribution.Rows[1][5].Value);
        Assert.Equal("-İkinci", distribution.Rows[2][5].Value);
        Assert.Equal("@Üçüncü", distribution.Rows[3][5].Value);
        Assert.Equal("inlineStr", distribution.Rows[2][5].DataType);
        Assert.Equal("inlineStr", distribution.Rows[3][5].DataType);
    }

    [Fact]
    public async Task ReportEndpoints_RoleMatrixAndAnonymousRejections()
    {
        var admin = await CreateAdminAtNowAsync();
        var questionId = await AddQuestionAsync(admin, "Rol matrisi sorusu", "B");
        var participant = await CreateRoleClientAsync(admin, "report-role-p", UserRole.Participant, "Ayşe Yılmaz");
        var viewer = await CreateRoleClientAsync(admin, "report-role-v", UserRole.Viewer, "Ekran");
        var specialist = await CreateRoleClientAsync(admin, "report-role-s", UserRole.SafetySpecialist);

        var (sessionId, liveQuestionId) = await StartSessionAsync(admin, [questionId]);
        Clock.Set(Now.AddSeconds(10));
        await JoinAsync(participant);
        await AnswerAsync(participant, liveQuestionId, 1);
        Clock.Set(Now.AddMinutes(1));
        await PostNoBodyAsync(admin, EndUrl);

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
    public async Task ReportViewAndExport_WriteAppendOnlyAuditLogWithoutAnswerContent_AndListDoesNotLog()
    {
        var admin = await CreateAdminAtNowAsync();
        var questionId = await AddQuestionAsync(
            admin,
            "Denetim gizli soru metni",
            "B",
            20,
            ["DenetimA", "DenetimB", "DenetimC"]);
        var participant = await CreateRoleClientAsync(admin, "report-audit-p", UserRole.Participant, "Ayşe Gizli");
        var (sessionId, liveQuestionId) = await StartSessionAsync(admin, [questionId]);
        Clock.Set(Now.AddSeconds(10));
        await JoinAsync(participant);
        await AnswerAsync(participant, liveQuestionId, 1);
        Clock.Set(Now.AddMinutes(1));
        await PostNoBodyAsync(admin, EndUrl);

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
            Assert.Equal(("quiz_report_view", Now.AddMinutes(10)), (entries[0].Action, entries[0].Occurred));
            Assert.Equal(
                ("quiz_report_view", Now.AddMinutes(10).AddSeconds(30)),
                (entries[1].Action, entries[1].Occurred));
            Assert.Equal(("quiz_report_export", Now.AddMinutes(11)), (entries[2].Action, entries[2].Occurred));
            Assert.All(entries, entry =>
            {
                Assert.Equal(adminId, entry.Actor);
                Assert.Equal("QuizLiveSession", entry.EntityType);
                Assert.Equal(sessionId, entry.EntityId);
                Assert.DoesNotContain("Denetim gizli soru metni", entry.Json, StringComparison.Ordinal);
                Assert.DoesNotContain("DenetimA", entry.Json, StringComparison.Ordinal);
                Assert.DoesNotContain("DenetimB", entry.Json, StringComparison.Ordinal);
                Assert.DoesNotContain("Ayşe Gizli", entry.Json, StringComparison.Ordinal);
            });

            // Append-only trigger: UPDATE ve DELETE veritabanında reddedilir.
            await using var update = new NpgsqlCommand("UPDATE audit_logs SET action = 'tampered'", connection);
            var updateError = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync());
            Assert.Contains("append-only", updateError.MessageText, StringComparison.OrdinalIgnoreCase);
            await using var delete = new NpgsqlCommand("DELETE FROM audit_logs", connection);
            await Assert.ThrowsAsync<PostgresException>(() => delete.ExecuteNonQueryAsync());
        }

        Assert.Equal(3, await CountAsync("SELECT count(*) FROM audit_logs"));
        Assert.Equal(2, await CountAsync("SELECT count(*) FROM audit_logs WHERE action = 'quiz_report_view'"));
        Assert.Equal(1, await CountAsync("SELECT count(*) FROM audit_logs WHERE action = 'quiz_report_export'"));
    }

    [Fact]
    public async Task ReportEndpoints_ReturnTurkishErrorsForMissingActiveAndInvalidIds()
    {
        var admin = await CreateAdminAtNowAsync();
        var questionId = await AddQuestionAsync(admin, "Hata testi sorusu", "B");
        var (activeSessionId, _) = await StartSessionAsync(admin, [questionId]);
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
            Assert.Equal("Sınav bulunamadı.", await ReadTitleAsync(response));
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

        var trainerCurrent = await GetJsonOkAsync(admin, "/api/quiz/live/trainer/current");
        Assert.Equal(activeSessionId, trainerCurrent.GetProperty("activeSessionId").GetGuid());
    }

    [Fact]
    public async Task QuizReports_PersistAcrossRestart_AndAreReadOnly()
    {
        var admin = await CreateAdminAtNowAsync();
        var questionId = await AddQuestionAsync(admin, "Kalıcı rapor sorusu", "B");
        var participant = await CreateRoleClientAsync(admin, "report-restart-p", UserRole.Participant, "Ayşe Yılmaz");
        var (sessionId, liveQuestionId) = await StartSessionAsync(admin, [questionId]);
        Clock.Set(Now.AddSeconds(10));
        await JoinAsync(participant);
        await AnswerAsync(participant, liveQuestionId, 1);
        Clock.Set(Now.AddMinutes(1));
        await PostNoBodyAsync(admin, EndUrl);

        var before = await GetJsonOkAsync(admin, $"{SessionsUrl}/{sessionId}");
        using (var export = await admin.GetAsync($"{SessionsUrl}/{sessionId}/export"))
        {
            Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        }

        var after = await GetJsonOkAsync(admin, $"{SessionsUrl}/{sessionId}");
        Assert.Equal(before.GetRawText(), after.GetRawText());
        Assert.Equal(1, await CountAsync("SELECT count(*) FROM quiz_live_sessions"));
        Assert.Equal(1, await CountAsync("SELECT count(*) FROM quiz_live_participations"));
        Assert.Equal(1, await CountAsync("SELECT count(*) FROM quiz_live_answers"));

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
    }
}
