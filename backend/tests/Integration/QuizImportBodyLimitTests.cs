using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using KurumsalSignage.IntegrationTests.Fixtures;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuizImportBodyLimitTests : IdentityTestBase
{
    private const string QuestionsUrl = "/api/quiz/questions";
    private const string ImportUrl = "/api/quiz/questions/import";
    private const string XlsxMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public QuizImportBodyLimitTests(PostgresFixture postgres) : base(postgres)
    {
    }

    // Global multipart gövde limiti = en büyük içerik limiti (2 MB video) + 1 MB pay = 3 MB.
    protected override SignageApiFactory CreateFactory() =>
        new(ConnectionString)
        {
            SignageSettings = new Dictionary<string, string?>
            {
                ["Signage:Content:ImageMaxMb"] = "1",
                ["Signage:Content:VideoMaxMb"] = "2",
                ["Signage:Content:PdfMaxMb"] = "1"
            }
        };

    [Fact]
    public async Task QuizImport_OversizeFormBody_ReturnsDosyaProblemDetails()
    {
        var admin = await CreateAdminClientAsync();

        // CB-3: 413 sonrası mevcut soru kaydı değişmeden kalmalı.
        var createToken = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);
        using var created = await SignageApiFactory.SendJsonAsync(
            admin,
            HttpMethod.Post,
            QuestionsUrl,
            new
            {
                text = "Mevcut soru",
                options = new[] { "Birinci", "İkinci" },
                correctAnswer = "A",
                durationSeconds = 20
            },
            createToken);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdJson = await ReadJsonAsync(created);
        var existingId = createdJson.RootElement.GetProperty("id").GetGuid();

        // 3 MB global multipart limitini aşan 3 MB + 1 KB gövde: ReadFormAsync InvalidDataException → handler.
        var oversized = new byte[3 * 1024 * 1024 + 1024];
        oversized[0] = 0x50;
        oversized[1] = 0x4B;
        oversized[2] = 0x03;
        oversized[3] = 0x04;
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("test"), "source");
        var file = new ByteArrayContent(oversized);
        file.Headers.ContentType = new MediaTypeHeaderValue(XlsxMime);
        form.Add(file, "file", "sorular.xlsx");

        using var request = new HttpRequestMessage(HttpMethod.Post, ImportUrl) { Content = form };
        request.Headers.Add("X-XSRF-TOKEN", await SignageApiFactory.GetAntiforgeryTokenAsync(admin));
        using var response = await admin.SendAsync(request);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var problem = await ReadJsonAsync(response);
        Assert.Equal("Dosya boyutu izin verilen sınırı aşıyor.", problem.RootElement.GetProperty("title").GetString());

        using var list = await admin.GetAsync(QuestionsUrl);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var listJson = await ReadJsonAsync(list);
        var questions = listJson.RootElement.EnumerateArray().ToList();
        var only = Assert.Single(questions);
        Assert.Equal(existingId, only.GetProperty("id").GetGuid());
        Assert.Equal("Mevcut soru", only.GetProperty("text").GetString());
    }
}
