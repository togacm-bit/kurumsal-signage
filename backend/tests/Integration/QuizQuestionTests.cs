using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuizQuestionTests : IdentityTestBase
{
    private const string QuestionsUrl = "/api/quiz/questions";
    private const string TemplateUrl = "/api/quiz/questions/template";
    private const string ImportUrl = "/api/quiz/questions/import";
    private const string XlsxMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    // Sabit saat: 2026-12-18 10:00 UTC.
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    public QuizQuestionTests(PostgresFixture postgres) : base(postgres)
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

    private static object QuestionBody(
        string? text = "2 + 2 kaçtır?",
        List<string?>? options = null,
        string? correctAnswer = "B",
        object? durationSeconds = null)
    {
        return new
        {
            text,
            options = options ?? ["3", "4", "5"],
            correctAnswer,
            durationSeconds = durationSeconds ?? 20
        };
    }

    private async Task<HttpResponseMessage> CreateQuestionAsync(
        HttpClient client,
        object body,
        bool includeAntiforgeryToken = true)
    {
        var token = includeAntiforgeryToken ? await SignageApiFactory.GetAntiforgeryTokenAsync(client) : null;
        return await SignageApiFactory.SendJsonAsync(client, HttpMethod.Post, QuestionsUrl, body, token);
    }

    private async Task<HttpResponseMessage> UpdateQuestionAsync(
        HttpClient client,
        Guid id,
        object body,
        bool includeAntiforgeryToken = true)
    {
        var token = includeAntiforgeryToken ? await SignageApiFactory.GetAntiforgeryTokenAsync(client) : null;
        return await SignageApiFactory.SendJsonAsync(client, HttpMethod.Put, $"{QuestionsUrl}/{id}", body, token);
    }

    private async Task<HttpResponseMessage> DeleteQuestionAsync(
        HttpClient client,
        Guid id,
        bool includeAntiforgeryToken = true)
    {
        var token = includeAntiforgeryToken ? await SignageApiFactory.GetAntiforgeryTokenAsync(client) : null;
        return await SignageApiFactory.SendJsonAsync(client, HttpMethod.Delete, $"{QuestionsUrl}/{id}", body: null, token);
    }

    private async Task<HttpResponseMessage> ImportAsync(
        HttpClient client,
        byte[]? content,
        string? contentType = XlsxMime,
        bool includeFile = true,
        bool includeAntiforgeryToken = true,
        string fileName = "sorular.xlsx")
    {
        var token = includeAntiforgeryToken ? await SignageApiFactory.GetAntiforgeryTokenAsync(client) : null;
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("test"), "source");
        if (includeFile && content is not null)
        {
            var fileContent = new ByteArrayContent(content);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType ?? XlsxMime);
            form.Add(fileContent, "file", fileName);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, ImportUrl) { Content = form };
        if (token is not null)
        {
            request.Headers.Add("X-XSRF-TOKEN", token);
        }

        return await client.SendAsync(request);
    }

    private static async Task<List<JsonElement>> ReadQuestionsAsync(HttpClient client)
    {
        using var response = await client.GetAsync(QuestionsUrl);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.EnumerateArray().Select(element => element.Clone()).ToList();
    }

    private static string?[] Row(
        string? text,
        string? a,
        string? b,
        string? c = null,
        string? d = null,
        string? e = null,
        string? f = null,
        string? correct = null,
        string? duration = null) =>
        [text, a, b, c, d, e, f, correct, duration];

    private static List<string?[]> ReadWorkbookRows(byte[] content)
    {
        var rows = new List<string?[]>();
        using var stream = new MemoryStream(content);
        using var document = SpreadsheetDocument.Open(stream, false);
        var workbookPart = document.WorkbookPart!;
        var sheet = workbookPart.Workbook!.Sheets!.Elements<Sheet>().First();
        var worksheetPart = (WorksheetPart)workbookPart.GetPartById(sheet.Id!.Value!);
        var sharedStrings = workbookPart.SharedStringTablePart?.SharedStringTable
            ?.Elements<SharedStringItem>()
            .Select(item => item.InnerText)
            .ToList() ?? [];
        foreach (var row in worksheetPart.Worksheet!.GetFirstChild<SheetData>()!.Elements<Row>())
        {
            var values = new string?[9];
            var sequential = 0;
            foreach (var cell in row.Elements<Cell>())
            {
                sequential++;
                var column = ColumnIndex(cell.CellReference?.Value) ?? sequential;
                if (column is < 1 or > 9)
                {
                    continue;
                }

                string? raw;
                if (cell.DataType?.Value == CellValues.SharedString)
                {
                    raw = sharedStrings[int.Parse(cell.CellValue!.Text)];
                }
                else if (cell.DataType?.Value == CellValues.InlineString)
                {
                    raw = cell.InlineString?.InnerText;
                }
                else
                {
                    raw = cell.CellValue?.Text;
                }

                values[column - 1] = raw;
            }

            rows.Add(values);
        }

        return rows;
    }

    private static int? ColumnIndex(string? reference)
    {
        if (string.IsNullOrEmpty(reference))
        {
            return null;
        }

        var column = 0;
        foreach (var character in reference)
        {
            if (!char.IsLetter(character))
            {
                break;
            }

            column = (column * 26) + (char.ToUpperInvariant(character) - 'A' + 1);
        }

        return column > 0 ? column : null;
    }

    [Fact]
    public async Task CreateQuestion_ValidatesFieldsAndAppliesDefaults()
    {
        var admin = await CreateAdminAtNowAsync();

        var invalidCases = new (object Body, string ExpectedMessage)[]
        {
            (QuestionBody(text: "   "), "Soru metni zorunludur."),
            (QuestionBody(text: new string('S', 501)), "Soru metni en fazla 500 karakter olabilir."),
            (QuestionBody(options: []), "Soru 2 ile 6 arasında seçenek içermelidir."),
            (QuestionBody(options: ["Yalnız"]), "Soru 2 ile 6 arasında seçenek içermelidir."),
            (QuestionBody(options: ["1", "2", "3", "4", "5", "6", "7"]), "Soru 2 ile 6 arasında seçenek içermelidir."),
            (QuestionBody(options: ["A", "", "C"]), "Seçenekler boşluk bırakılmadan doldurulmalıdır."),
            (QuestionBody(options: ["A", new string('B', 201)]), "Seçenek en fazla 200 karakter olabilir."),
            (QuestionBody(options: ["A", "B", "C"], correctAnswer: "D"), "Doğru cevap dolu seçeneklerden biri olmalıdır (A–F)."),
            (QuestionBody(options: ["A", "B", "C"], correctAnswer: "G"), "Doğru cevap dolu seçeneklerden biri olmalıdır (A–F)."),
            (QuestionBody(durationSeconds: 4), "Süre 5 ile 120 saniye arasında tam sayı olmalıdır."),
            (QuestionBody(durationSeconds: 121), "Süre 5 ile 120 saniye arasında tam sayı olmalıdır."),
            (QuestionBody(durationSeconds: 20.5), "Süre 5 ile 120 saniye arasında tam sayı olmalıdır.")
        };

        foreach (var (body, expectedMessage) in invalidCases)
        {
            using var response = await CreateQuestionAsync(admin, body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(expectedMessage, await ReadTitleAsync(response));
        }

        Assert.Empty(await ReadQuestionsAsync(admin));

        // Kırpma, sondaki boş seçeneğin yok sayılması, harf duyarsızlığı ve varsayılan süre.
        using var created = await CreateQuestionAsync(
            admin,
            new
            {
                text = "  2 + 2 kaçtır?  ",
                options = new[] { " 3 ", " 4 ", " 5 ", "  " },
                correctAnswer = " b ",
                durationSeconds = (object?)null
            });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdJson = await ReadJsonAsync(created);
        var question = createdJson.RootElement;
        Assert.Equal("2 + 2 kaçtır?", question.GetProperty("text").GetString());
        Assert.Equal(["3", "4", "5"], question.GetProperty("options").EnumerateArray().Select(item => item.GetString()).ToList());
        Assert.Equal("B", question.GetProperty("correctAnswer").GetString());
        Assert.Equal(20, question.GetProperty("durationSeconds").GetInt32());
        Assert.NotEqual(Guid.Empty, question.GetProperty("id").GetGuid());

        // Aynı metinli ikinci soru kabul edilir.
        using var duplicate = await CreateQuestionAsync(admin, QuestionBody(text: "2 + 2 kaçtır?"));
        Assert.Equal(HttpStatusCode.Created, duplicate.StatusCode);
        Assert.Equal(2, (await ReadQuestionsAsync(admin)).Count);
    }

    [Fact]
    public async Task CreateQuestion_AcceptsBoundariesAndDuplicateTexts()
    {
        var admin = await CreateAdminAtNowAsync();
        List<string?> sixOptions = Enumerable.Range(0, 6).Select(index => (string?)new string((char)('A' + index), 200)).ToList();

        using var minDuration = await CreateQuestionAsync(
            admin,
            QuestionBody(text: new string('S', 500), options: sixOptions, correctAnswer: "F", durationSeconds: 5));
        Assert.Equal(HttpStatusCode.Created, minDuration.StatusCode);
        using var minJson = await ReadJsonAsync(minDuration);
        Assert.Equal(new string('S', 500), minJson.RootElement.GetProperty("text").GetString());
        Assert.Equal(6, minJson.RootElement.GetProperty("options").GetArrayLength());
        Assert.Equal("F", minJson.RootElement.GetProperty("correctAnswer").GetString());
        Assert.Equal(5, minJson.RootElement.GetProperty("durationSeconds").GetInt32());

        using var maxDuration = await CreateQuestionAsync(
            admin,
            QuestionBody(options: ["Evet", "Hayır"], correctAnswer: "A", durationSeconds: 120));
        Assert.Equal(HttpStatusCode.Created, maxDuration.StatusCode);

        foreach (var text in new[] { "Tekrar soru", "Tekrar soru" })
        {
            using var duplicate = await CreateQuestionAsync(admin, QuestionBody(text: text));
            Assert.Equal(HttpStatusCode.Created, duplicate.StatusCode);
        }

        var questions = await ReadQuestionsAsync(admin);
        Assert.Equal(4, questions.Count);
        Assert.Equal("Tekrar soru", questions[0].GetProperty("text").GetString());
        Assert.Contains(questions, item => item.GetProperty("durationSeconds").GetInt32() == 120);
    }

    [Fact]
    public async Task UpdateAndDeleteQuestion_ChangeOrRemovePersistently()
    {
        var admin = await CreateAdminAtNowAsync();
        using var created = await CreateQuestionAsync(admin, QuestionBody(text: "Eski metin"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdJson = await ReadJsonAsync(created);
        var id = createdJson.RootElement.GetProperty("id").GetGuid();

        Clock.Set(Now.AddMinutes(5));
        using var updated = await UpdateQuestionAsync(
            admin,
            id,
            QuestionBody(text: "Yeni metin", options: ["Evet", "Hayır"], correctAnswer: "A", durationSeconds: 45));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        using var updatedJson = await ReadJsonAsync(updated);
        Assert.Equal("Yeni metin", updatedJson.RootElement.GetProperty("text").GetString());
        Assert.Equal(["Evet", "Hayır"], updatedJson.RootElement.GetProperty("options").EnumerateArray().Select(item => item.GetString()).ToList());
        Assert.Equal("A", updatedJson.RootElement.GetProperty("correctAnswer").GetString());
        Assert.Equal(45, updatedJson.RootElement.GetProperty("durationSeconds").GetInt32());

        var questions = await ReadQuestionsAsync(admin);
        Assert.Single(questions);
        Assert.Equal("Yeni metin", questions[0].GetProperty("text").GetString());

        using var invalidUpdate = await UpdateQuestionAsync(admin, id, QuestionBody(text: "   "));
        Assert.Equal(HttpStatusCode.BadRequest, invalidUpdate.StatusCode);
        Assert.Equal("Soru metni zorunludur.", await ReadTitleAsync(invalidUpdate));
        Assert.Equal("Yeni metin", (await ReadQuestionsAsync(admin))[0].GetProperty("text").GetString());

        using var deleted = await DeleteQuestionAsync(admin, id);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Empty(await ReadQuestionsAsync(admin));

        using var deleteAgain = await DeleteQuestionAsync(admin, id);
        Assert.Equal(HttpStatusCode.NotFound, deleteAgain.StatusCode);
        Assert.Equal("Soru bulunamadı.", await ReadTitleAsync(deleteAgain));
    }

    [Fact]
    public async Task UpdateAndDeleteMissingQuestion_ReturnsTurkishNotFound()
    {
        var admin = await CreateAdminAtNowAsync();
        var missingId = Guid.CreateVersion7();

        using var update = await UpdateQuestionAsync(admin, missingId, QuestionBody());
        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        Assert.Equal("Soru bulunamadı.", await ReadTitleAsync(update));

        using var delete = await DeleteQuestionAsync(admin, missingId);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        Assert.Equal("Soru bulunamadı.", await ReadTitleAsync(delete));
    }

    [Fact]
    public async Task TemplateDownload_ReturnsXlsxWithExpectedHeaders()
    {
        var admin = await CreateAdminAtNowAsync();

        using var response = await admin.GetAsync(TemplateUrl);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(XlsxMime, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("soru-bankasi-sablonu.xlsx", response.Content.Headers.ContentDisposition?.ToString() ?? string.Empty);

        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 4);
        Assert.Equal([0x50, 0x4B, 0x03, 0x04], bytes.Take(4).ToArray());

        var rows = ReadWorkbookRows(bytes);
        Assert.Single(rows);
        Assert.Equal(QuizWorkbookBuilder.DefaultHeaders, rows[0].Select(value => value ?? string.Empty).ToArray());
    }

    [Fact]
    public async Task ImportValidWorkbook_AddsAllQuestionsAtomically()
    {
        var admin = await CreateAdminAtNowAsync();

        // Paylaşılan metin tablosu kullanan, süresi boş/numeric karışık çalışma kitabı.
        var sharedStringsWorkbook = QuizWorkbookBuilder.Build(
            [
                Row("İlk soru", "1", "2", "3", "4", correct: "B", duration: "30"),
                Row("İkinci soru", "Evet", "Hayır", correct: "A", duration: ""),
                Row("Üçüncü soru", "X", "Y", "Z", correct: "C", duration: "120")
            ],
            useSharedStrings: true);

        using var imported = await ImportAsync(admin, sharedStringsWorkbook);
        Assert.Equal(HttpStatusCode.OK, imported.StatusCode);
        using var importedJson = await ReadJsonAsync(imported);
        Assert.Equal(3, importedJson.RootElement.GetProperty("importedCount").GetInt32());

        var questions = await ReadQuestionsAsync(admin);
        Assert.Equal(3, questions.Count);

        JsonElement Find(string text) => questions.Single(item => item.GetProperty("text").GetString() == text);

        var first = Find("İlk soru");
        Assert.Equal(["1", "2", "3", "4"], first.GetProperty("options").EnumerateArray().Select(item => item.GetString()).ToList());
        Assert.Equal("B", first.GetProperty("correctAnswer").GetString());
        Assert.Equal(30, first.GetProperty("durationSeconds").GetInt32());

        var second = Find("İkinci soru");
        Assert.Equal(["Evet", "Hayır"], second.GetProperty("options").EnumerateArray().Select(item => item.GetString()).ToList());
        Assert.Equal("A", second.GetProperty("correctAnswer").GetString());
        Assert.Equal(20, second.GetProperty("durationSeconds").GetInt32());

        var third = Find("Üçüncü soru");
        Assert.Equal("C", third.GetProperty("correctAnswer").GetString());
        Assert.Equal(120, third.GetProperty("durationSeconds").GetInt32());

        // Satır içi metinli ikinci dosya aynı bankaya ekler.
        var inlineWorkbook = QuizWorkbookBuilder.Build(
        [
            Row("Dördüncü soru", "Doğru", "Yanlış", correct: "B", duration: "15")
        ]);
        using var importedSecond = await ImportAsync(admin, inlineWorkbook);
        Assert.Equal(HttpStatusCode.OK, importedSecond.StatusCode);
        using var importedSecondJson = await ReadJsonAsync(importedSecond);
        Assert.Equal(1, importedSecondJson.RootElement.GetProperty("importedCount").GetInt32());
        Assert.Equal(4, (await ReadQuestionsAsync(admin)).Count);
    }

    [Fact]
    public async Task ImportInvalidRows_RejectsWholeFileWithRowErrors()
    {
        var admin = await CreateAdminAtNowAsync();
        using var existing = await CreateQuestionAsync(admin, QuestionBody(text: "Mevcut soru"));
        Assert.Equal(HttpStatusCode.Created, existing.StatusCode);

        var workbook = QuizWorkbookBuilder.Build(
        [
            Row("Geçersiz süre", "A", "B", "C", correct: "A", duration: "4"),
            Row(string.Empty, "A", "B", correct: "A", duration: "20"),
            Row("Boşluklu seçenek", "A", string.Empty, "C", correct: "A", duration: "20"),
            Row("Hatalı doğru cevap", "A", "B", correct: "F", duration: "20"),
            Row("Geçerli satır", "A", "B", correct: "A", duration: "20")
        ]);

        using var response = await ImportAsync(admin, workbook);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal("Excel içe aktarılamadı.", json.RootElement.GetProperty("title").GetString());
        var errors = json.RootElement.GetProperty("errors").EnumerateArray().ToList();
        Assert.Equal([2, 3, 4, 5], errors.Select(error => error.GetProperty("rowNumber").GetInt32()).ToList());

        string MessagesOf(int rowNumber) => string.Join(
            " ",
            errors.Single(error => error.GetProperty("rowNumber").GetInt32() == rowNumber)
                .GetProperty("messages")
                .EnumerateArray()
                .Select(item => item.GetString()));

        Assert.Contains("Süre 5 ile 120 saniye arasında tam sayı olmalıdır.", MessagesOf(2));
        Assert.Contains("Soru metni zorunludur.", MessagesOf(3));
        Assert.Contains("Seçenekler boşluk bırakılmadan doldurulmalıdır.", MessagesOf(4));
        Assert.Contains("Doğru cevap dolu seçeneklerden biri olmalıdır (A–F).", MessagesOf(5));

        // Atomik: geçerli 6. satır dahil hiçbir soru eklenmez.
        var questions = await ReadQuestionsAsync(admin);
        Assert.Single(questions);
        Assert.Equal("Mevcut soru", questions[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task ImportRejectsInvalidFilesAndEmptyOversizedOrTooManyRows()
    {
        var admin = await CreateAdminAtNowAsync();

        using var noFile = await ImportAsync(admin, content: null, includeFile: false);
        Assert.Equal(HttpStatusCode.BadRequest, noFile.StatusCode);
        Assert.Equal("Excel dosyası seçmelisiniz.", await ReadTitleAsync(noFile));

        using var wrongMime = await ImportAsync(admin, Encoding.UTF8.GetBytes("merhaba"), contentType: "text/plain");
        Assert.Equal(HttpStatusCode.BadRequest, wrongMime.StatusCode);
        Assert.Equal("Yalnız Excel (.xlsx) dosyaları yükleyebilirsiniz.", await ReadTitleAsync(wrongMime));

        using var notZip = await ImportAsync(admin, Encoding.UTF8.GetBytes("bu bir xlsx değil"));
        Assert.Equal(HttpStatusCode.BadRequest, notZip.StatusCode);
        Assert.Equal("Yalnız Excel (.xlsx) dosyaları yükleyebilirsiniz.", await ReadTitleAsync(notZip));

        using var corruptZip = await ImportAsync(admin, [0x50, 0x4B, 0x03, 0x04, 0x00, 0x01, 0x02, 0x03, 0x04]);
        Assert.Equal(HttpStatusCode.BadRequest, corruptZip.StatusCode);
        Assert.Equal("Dosya geçerli bir Excel (.xlsx) çalışma kitabı değil.", await ReadTitleAsync(corruptZip));

        using var emptyFile = await ImportAsync(admin, []);
        Assert.Equal(HttpStatusCode.BadRequest, emptyFile.StatusCode);
        Assert.Equal("Dosya boş görünüyor.", await ReadTitleAsync(emptyFile));

        var headerOnly = QuizWorkbookBuilder.Build([]);
        using var noRows = await ImportAsync(admin, headerOnly);
        Assert.Equal(HttpStatusCode.BadRequest, noRows.StatusCode);
        Assert.Equal("Dosyada soru satırı bulunamadı.", await ReadTitleAsync(noRows));

        var wrongHeaders = QuizWorkbookBuilder.Build(
            [Row("Soru", "A", "B", correct: "A", duration: "20")],
            headers: ["Subject", "A", "B", "C", "D", "E", "F", "Answer", "Duration"]);
        using var badHeaders = await ImportAsync(admin, wrongHeaders);
        Assert.Equal(HttpStatusCode.BadRequest, badHeaders.StatusCode);
        Assert.Equal("Excel başlıkları şablonla uyuşmuyor. Lütfen hazır şablonu kullanın.", await ReadTitleAsync(badHeaders));

        var tooManyRows = QuizWorkbookBuilder.Build(
            Enumerable.Range(0, 501)
                .Select(index => Row($"Soru {index}", "A", "B", correct: "A", duration: "20"))
                .ToList());
        using var tooMany = await ImportAsync(admin, tooManyRows);
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Equal("En fazla 500 soru içe aktarılabilir.", await ReadTitleAsync(tooMany));

        var oversized = new byte[(5 * 1024 * 1024) + 1];
        oversized[0] = 0x50;
        oversized[1] = 0x4B;
        oversized[2] = 0x03;
        oversized[3] = 0x04;
        using var tooLarge = await ImportAsync(admin, oversized);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.StatusCode);
        Assert.Equal("Dosya boyutu çok büyük. En fazla 5 MB yükleyebilirsiniz.", await ReadTitleAsync(tooLarge));

        Assert.Empty(await ReadQuestionsAsync(admin));
    }

    [Fact]
    public async Task QuestionBank_RoleMatrixAndAnonymousRejections()
    {
        var admin = await CreateAdminAtNowAsync();
        var (specialist, _) = await CreateActiveUserAsync(admin, "quiz-specialist", UserRole.SafetySpecialist);
        var (viewer, _) = await CreateActiveUserAsync(admin, "quiz-viewer", UserRole.Viewer);
        var (participant, _) = await CreateActiveUserAsync(admin, "quiz-participant", UserRole.Participant);

        using var created = await CreateQuestionAsync(admin, QuestionBody(text: "Yönetici sorusu"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdJson = await ReadJsonAsync(created);
        var questionId = createdJson.RootElement.GetProperty("id").GetGuid();
        var validWorkbook = QuizWorkbookBuilder.Build(
        [
            Row("İçe aktarılan soru", "A", "B", correct: "A", duration: "20")
        ]);

        foreach (var client in new[] { viewer, participant })
        {
            using var list = await client.GetAsync(QuestionsUrl);
            Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(list));

            using var template = await client.GetAsync(TemplateUrl);
            Assert.Equal(HttpStatusCode.Forbidden, template.StatusCode);

            using var create = await CreateQuestionAsync(client, QuestionBody());
            Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(create));

            using var update = await UpdateQuestionAsync(client, questionId, QuestionBody());
            Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);

            using var delete = await DeleteQuestionAsync(client, questionId);
            Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);

            using var import = await ImportAsync(client, validWorkbook);
            Assert.Equal(HttpStatusCode.Forbidden, import.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(import));
        }

        // İSG Sorumlusu tüm soru bankası işlemlerini yapabilir.
        using var specialistList = await specialist.GetAsync(QuestionsUrl);
        Assert.Equal(HttpStatusCode.OK, specialistList.StatusCode);
        using var specialistTemplate = await specialist.GetAsync(TemplateUrl);
        Assert.Equal(HttpStatusCode.OK, specialistTemplate.StatusCode);
        using var specialistCreate = await CreateQuestionAsync(specialist, QuestionBody(text: "İSG sorusu"));
        Assert.Equal(HttpStatusCode.Created, specialistCreate.StatusCode);
        using var specialistCreatedJson = await ReadJsonAsync(specialistCreate);
        var specialistQuestionId = specialistCreatedJson.RootElement.GetProperty("id").GetGuid();
        using var specialistUpdate = await UpdateQuestionAsync(specialist, specialistQuestionId, QuestionBody(text: "Güncel İSG sorusu"));
        Assert.Equal(HttpStatusCode.OK, specialistUpdate.StatusCode);
        using var specialistImport = await ImportAsync(specialist, validWorkbook);
        Assert.Equal(HttpStatusCode.OK, specialistImport.StatusCode);
        using var specialistDelete = await DeleteQuestionAsync(specialist, specialistQuestionId);
        Assert.Equal(HttpStatusCode.NoContent, specialistDelete.StatusCode);

        // Anonim istekler 401 ile reddedilir.
        var anonymous = await CreateClientAndWaitAsync();
        using var anonList = await anonymous.GetAsync(QuestionsUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, anonList.StatusCode);
        using var anonTemplate = await anonymous.GetAsync(TemplateUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, anonTemplate.StatusCode);
        using var anonCreate = await SignageApiFactory.SendJsonAsync(
            anonymous, HttpMethod.Post, QuestionsUrl, QuestionBody(), null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonCreate.StatusCode);
        using var anonUpdate = await SignageApiFactory.SendJsonAsync(
            anonymous, HttpMethod.Put, $"{QuestionsUrl}/{questionId}", QuestionBody(), null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonUpdate.StatusCode);
        using var anonDelete = await SignageApiFactory.SendJsonAsync(
            anonymous, HttpMethod.Delete, $"{QuestionsUrl}/{questionId}", null, null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonDelete.StatusCode);
        using var anonImport = await ImportAsync(anonymous, validWorkbook, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.Unauthorized, anonImport.StatusCode);
    }

    [Fact]
    public async Task QuestionMutations_WithoutAntiforgeryToken_Return400()
    {
        var admin = await CreateAdminAtNowAsync();

        using var createWithoutToken = await CreateQuestionAsync(admin, QuestionBody(text: "Tokensız"), includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, createWithoutToken.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(createWithoutToken));

        using var created = await CreateQuestionAsync(admin, QuestionBody(text: "Tokenlı"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdJson = await ReadJsonAsync(created);
        var id = createdJson.RootElement.GetProperty("id").GetGuid();

        using var updateWithoutToken = await UpdateQuestionAsync(admin, id, QuestionBody(text: "Güncellenmedi"), includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, updateWithoutToken.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(updateWithoutToken));

        using var deleteWithoutToken = await DeleteQuestionAsync(admin, id, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, deleteWithoutToken.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(deleteWithoutToken));

        var workbook = QuizWorkbookBuilder.Build(
        [
            Row("Tokenlı import", "A", "B", correct: "A", duration: "20")
        ]);
        using var importWithoutToken = await ImportAsync(admin, workbook, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, importWithoutToken.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(importWithoutToken));

        // Token'sız istekler durumu değiştirmedi.
        var questions = await ReadQuestionsAsync(admin);
        Assert.Single(questions);
        Assert.Equal("Tokenlı", questions[0].GetProperty("text").GetString());

        using var updateWithToken = await UpdateQuestionAsync(admin, id, QuestionBody(text: "Güncellendi"));
        Assert.Equal(HttpStatusCode.OK, updateWithToken.StatusCode);
        using var importWithToken = await ImportAsync(admin, workbook);
        Assert.Equal(HttpStatusCode.OK, importWithToken.StatusCode);
        using var deleteWithToken = await DeleteQuestionAsync(admin, id);
        Assert.Equal(HttpStatusCode.NoContent, deleteWithToken.StatusCode);
    }

    [Fact]
    public async Task Questions_SurviveServerRestart_AndConcurrentCreatesDoNotFail()
    {
        var admin = await CreateAdminAtNowAsync();
        using var created = await CreateQuestionAsync(admin, QuestionBody(text: "Kalıcı soru"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);
        var concurrent = await Task.WhenAll(Enumerable.Range(1, 4).Select(index =>
            SignageApiFactory.SendJsonAsync(
                admin,
                HttpMethod.Post,
                QuestionsUrl,
                QuestionBody(text: $"Eşzamanlı soru {index}"),
                token)));

        foreach (var response in concurrent)
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        // Sunucu yeniden başlatma simülasyonu: aynı veritabanına bağlanan yeni bir uygulama örneği.
        await using var restarted = new SignageApiFactory(ConnectionString);
        restarted.Clock.Set(Now.AddMinutes(10));
        var restartedClient = restarted.CreateApiClient();
        await restarted.WaitForIdentityReadyAsync();
        using var login = await SignageApiFactory.LoginAsync(
            restartedClient,
            SignageApiFactory.AdminUsername,
            "admin-new-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var questions = await ReadQuestionsAsync(restartedClient);
        Assert.Equal(5, questions.Count);
        Assert.Contains(questions, item => item.GetProperty("text").GetString() == "Kalıcı soru");
    }
}
