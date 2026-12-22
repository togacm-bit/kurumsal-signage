using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;
using Npgsql;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class SignageLiveBroadcastTests : IdentityTestBase
{
    private const string ScreenUrl = "/api/signage/screen";
    private const string QuestionsUrl = "/api/quiz/questions";
    private const string QuizStartUrl = "/api/quiz/live/sessions";
    private const string QuizCloseUrl = "/api/quiz/live/sessions/active/question/close";
    private const string QuizEndUrl = "/api/quiz/live/sessions/active/end";
    private const string TrainingStartUrl = "/api/training/sessions";
    private const string TrainingEndUrl = "/api/training/sessions/active/end";
    private const string TrainingJoinUrl = "/api/training/participation/join";

    private static readonly DateTimeOffset Now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

    public SignageLiveBroadcastTests(PostgresFixture postgres) : base(postgres)
    {
    }

    private async Task<(HttpClient Admin, HttpClient Viewer)> CreateClientsAtNowAsync()
    {
        Clock.Set(Now);
        var admin = await CreateAdminClientAsync();
        var (viewer, _) = await CreateActiveUserAsync(admin, "signage-screen", UserRole.Viewer);
        return (admin, viewer);
    }

    private async Task<Guid> AddQuestionAsync(HttpClient admin, string text, string correctAnswer = "B")
    {
        using var response = await PostAsync(admin, QuestionsUrl, new
        {
            text,
            options = new[] { "Birinci", "İkinci", "Üçüncü" },
            correctAnswer,
            durationSeconds = 20
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private async Task StartQuizAsync(HttpClient admin, params Guid[] questionIds)
    {
        using var response = await PostAsync(admin, QuizStartUrl, new { questionIds });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task StartTrainingAsync(HttpClient admin)
    {
        using var response = await PostAsync(admin, TrainingStartUrl, new
        {
            title = "Yangın güvenliği",
            description = (string?)null,
            equipmentIds = new[] { "ppe", "fire-extinguisher" }
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<ScreenPayload> GetScreenAsync(HttpClient client)
    {
        using var response = await client.GetAsync(ScreenUrl);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        return new ScreenPayload(JsonDocument.Parse(raw), raw);
    }

    private sealed record ScreenPayload(JsonDocument Json, string Raw) : IDisposable
    {
        public void Dispose() => Json.Dispose();
    }

    private async Task<long> CountAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task ScreenPayload_ExposesOpenQuizQuestionWithoutCorrectAnswer()
    {
        var (admin, viewer) = await CreateClientsAtNowAsync();
        var questionId = await AddQuestionAsync(admin, "Koruyucu eldiven ne zaman giyilir?");
        await StartQuizAsync(admin, questionId);

        Clock.Set(Now.AddSeconds(5));
        using var screen = await GetScreenAsync(viewer);
        var question = screen.Json.RootElement
            .GetProperty("broadcast")
            .GetProperty("quiz")
            .GetProperty("currentQuestion");

        Assert.Equal(1, question.GetProperty("order").GetInt32());
        Assert.Equal(1, question.GetProperty("totalQuestions").GetInt32());
        Assert.Equal("Koruyucu eldiven ne zaman giyilir?", question.GetProperty("text").GetString());
        Assert.Equal(
            new[] { "Birinci", "İkinci", "Üçüncü" },
            question.GetProperty("options").EnumerateArray().Select(item => item.GetString()).ToArray());
        Assert.True(question.GetProperty("isOpen").GetBoolean());
        Assert.Equal(15, question.GetProperty("remainingSeconds").GetInt32());
        Assert.Equal(JsonValueKind.Null, question.GetProperty("correctAnswer").ValueKind);
    }

    [Fact]
    public async Task ScreenPayload_ExposesCorrectAnswerAfterQuestionCloses()
    {
        var (admin, viewer) = await CreateClientsAtNowAsync();
        var questionId = await AddQuestionAsync(admin, "Koruyucu eldiven ne zaman giyilir?");
        await StartQuizAsync(admin, questionId);

        // Süre doldu: okuma anında kapalı kabul edilir ve doğru cevap açığa çıkar (0011 kuralı).
        Clock.Set(Now.AddSeconds(25));
        using (var expired = await GetScreenAsync(viewer))
        {
            var question = expired.Json.RootElement
                .GetProperty("broadcast")
                .GetProperty("quiz")
                .GetProperty("currentQuestion");
            Assert.False(question.GetProperty("isOpen").GetBoolean());
            Assert.Equal(0, question.GetProperty("remainingSeconds").GetInt32());
            Assert.Equal("B", question.GetProperty("correctAnswer").GetString());
        }

        // Sınav bitince canlı sınav görünümü kalkar.
        using (var end = await PostWithoutBodyAsync(admin, QuizEndUrl))
        {
            Assert.Equal(HttpStatusCode.OK, end.StatusCode);
        }

        using var afterEnd = await GetScreenAsync(viewer);
        Assert.False(afterEnd.Json.RootElement.TryGetProperty("broadcast", out var broadcast)
            && broadcast.ValueKind == JsonValueKind.Object);
    }

    [Fact]
    public async Task ScreenPayload_ExposesActiveTrainingWithoutParticipantData()
    {
        var (admin, viewer) = await CreateClientsAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "katilimci-1", UserRole.Participant);

        await StartTrainingAsync(admin);
        using (var join = await PostWithoutBodyAsync(participant, TrainingJoinUrl))
        {
            Assert.Equal(HttpStatusCode.OK, join.StatusCode);
        }

        using var screen = await GetScreenAsync(viewer);
        var training = screen.Json.RootElement.GetProperty("broadcast").GetProperty("training");

        Assert.Equal("Yangın güvenliği", training.GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, training.GetProperty("description").ValueKind);
        Assert.Equal(
            new[] { "Yangın söndürücü", "Kişisel koruyucu donanım (KKD)" },
            training.GetProperty("equipmentNames").EnumerateArray().Select(item => item.GetString()).ToArray());
        Assert.Equal(Now, training.GetProperty("startedAtUtc").GetDateTimeOffset());
        Assert.False(training.TryGetProperty("participants", out _));
        Assert.False(screen.Raw.Contains("Test Kullanıcı", StringComparison.Ordinal));

        using (var end = await PostWithoutBodyAsync(admin, TrainingEndUrl))
        {
            Assert.Equal(HttpStatusCode.OK, end.StatusCode);
        }

        using var afterEnd = await GetScreenAsync(viewer);
        Assert.False(afterEnd.Json.RootElement.TryGetProperty("broadcast", out var broadcast)
            && broadcast.ValueKind == JsonValueKind.Object);
    }

    [Fact]
    public async Task ScreenPayload_ExposesTrainingAndQuizWhenBothActive()
    {
        var (admin, viewer) = await CreateClientsAtNowAsync();
        var questionId = await AddQuestionAsync(admin, "İlk soru");
        await StartTrainingAsync(admin);
        await StartQuizAsync(admin, questionId);

        using (var both = await GetScreenAsync(viewer))
        {
            var broadcast = both.Json.RootElement.GetProperty("broadcast");
            Assert.Equal("Yangın güvenliği", broadcast.GetProperty("training").GetProperty("title").GetString());
            Assert.Equal(
                "İlk soru",
                broadcast.GetProperty("quiz").GetProperty("currentQuestion").GetProperty("text").GetString());
        }

        using (var endQuiz = await PostWithoutBodyAsync(admin, QuizEndUrl))
        {
            Assert.Equal(HttpStatusCode.OK, endQuiz.StatusCode);
        }

        using var trainingOnly = await GetScreenAsync(viewer);
        var afterQuiz = trainingOnly.Json.RootElement.GetProperty("broadcast");
        Assert.Equal("Yangın güvenliği", afterQuiz.GetProperty("training").GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, afterQuiz.GetProperty("quiz").ValueKind);
    }

    [Fact]
    public async Task ScreenPayload_IsReadOnlyAndWritesNoAuditOrParticipantData()
    {
        var (admin, viewer) = await CreateClientsAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "katilimci-2", UserRole.Participant);
        var questionId = await AddQuestionAsync(admin, "Salt okunur soru");
        await StartTrainingAsync(admin);
        await StartQuizAsync(admin, questionId);
        using (var join = await PostWithoutBodyAsync(participant, TrainingJoinUrl))
        {
            Assert.Equal(HttpStatusCode.OK, join.StatusCode);
        }

        var before = new Dictionary<string, long>
        {
            ["audit_logs"] = await CountAsync("SELECT count(*) FROM audit_logs"),
            ["training_sessions"] = await CountAsync("SELECT count(*) FROM training_sessions"),
            ["training_participations"] = await CountAsync("SELECT count(*) FROM training_participations"),
            ["quiz_live_sessions"] = await CountAsync("SELECT count(*) FROM quiz_live_sessions"),
            ["quiz_live_participations"] = await CountAsync("SELECT count(*) FROM quiz_live_participations"),
            ["quiz_live_answers"] = await CountAsync("SELECT count(*) FROM quiz_live_answers")
        };

        using var screen = await GetScreenAsync(viewer);
        using var again = await GetScreenAsync(viewer);

        foreach (var (table, count) in before)
        {
            Assert.Equal(count, await CountAsync($"SELECT count(*) FROM {table}"));
        }

        Assert.DoesNotContain("participants", screen.Raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("selectedOptionIndex", screen.Raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Test Kullanıcı", screen.Raw, StringComparison.Ordinal);
    }

    private async Task<Guid> CreateTextContentAsync(HttpClient admin, string title, string body)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("Text", Encoding.UTF8), "type");
        form.Add(new StringContent(title, Encoding.UTF8), "title");
        form.Add(new StringContent(body, Encoding.UTF8), "body");
        form.Add(new StringContent("10", Encoding.UTF8), "durationSeconds");
        form.Add(new StringContent("true", Encoding.UTF8), "isActive");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/signage/contents") { Content = form };
        request.Headers.Add("X-XSRF-TOKEN", await SignageApiFactory.GetAntiforgeryTokenAsync(admin));
        using var response = await admin.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private async Task StartTrainingWithContentAsync(HttpClient admin, params Guid[] contentIds)
    {
        using var response = await PostAsync(admin, TrainingStartUrl, new
        {
            title = "Yangın güvenliği",
            description = (string?)null,
            equipmentIds = new[] { "ppe" },
            contentIds = contentIds.Select(id => id.ToString()).ToArray()
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ScreenPayload_ShowsTrainingPresentationToViewerButNotParticipant_AndKeepsPriority()
    {
        var (admin, viewer) = await CreateClientsAtNowAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "katilimci-sunum", UserRole.Participant);
        var contentId = await CreateTextContentAsync(admin, "Sunum başlığı", "Sunum gövdesi");
        await StartTrainingWithContentAsync(admin, contentId);

        // Görüntüleyici o anki sunum içeriğini başlık ve X / N konumuyla görür.
        using (var screen = await GetScreenAsync(viewer))
        {
            var presentation = screen.Json.RootElement
                .GetProperty("broadcast")
                .GetProperty("training")
                .GetProperty("presentation");
            Assert.Equal(1, presentation.GetProperty("position").GetInt32());
            Assert.Equal(1, presentation.GetProperty("total").GetInt32());
            Assert.Equal("Text", presentation.GetProperty("type").GetString());
            Assert.Equal("Sunum başlığı", presentation.GetProperty("title").GetString());
            Assert.Equal("Sunum gövdesi", presentation.GetProperty("body").GetString());
            Assert.False(presentation.TryGetProperty("participants", out _));
        }

        // Katılımcı rolü /screen yanıtında sunum içeriğini görmez (R-4, AC-6).
        using (var participantScreen = await GetScreenAsync(participant))
        {
            var training = participantScreen.Json.RootElement.GetProperty("broadcast").GetProperty("training");
            Assert.Equal("Yangın güvenliği", training.GetProperty("title").GetString());
            Assert.Equal(JsonValueKind.Null, training.GetProperty("presentation").ValueKind);
        }

        // Öncelik değişmez: canlı sınav açılınca ekran sınavı gösterir; kapanınca sunumlu eğitime döner.
        var questionId = await AddQuestionAsync(admin, "Öncelik sorusu");
        await StartQuizAsync(admin, questionId);
        using (var quizScreen = await GetScreenAsync(viewer))
        {
            var broadcast = quizScreen.Json.RootElement.GetProperty("broadcast");
            Assert.Equal(
                "Öncelik sorusu",
                broadcast.GetProperty("quiz").GetProperty("currentQuestion").GetProperty("text").GetString());
            Assert.Equal(
                "Sunum başlığı",
                broadcast.GetProperty("training").GetProperty("presentation").GetProperty("title").GetString());
        }

        using (var endQuiz = await PostWithoutBodyAsync(admin, QuizEndUrl))
        {
            Assert.Equal(HttpStatusCode.OK, endQuiz.StatusCode);
        }

        // Oturum bitince eğitim yayını ve sunum kaybolur; normal içerik döngüsüne dönülür.
        using (var endTraining = await PostWithoutBodyAsync(admin, TrainingEndUrl))
        {
            Assert.Equal(HttpStatusCode.OK, endTraining.StatusCode);
        }

        using var afterEnd = await GetScreenAsync(viewer);
        Assert.False(afterEnd.Json.RootElement.TryGetProperty("broadcast", out var remainingBroadcast)
            && remainingBroadcast.ValueKind == JsonValueKind.Object);
        Assert.Equal(
            "Sunum başlığı",
            afterEnd.Json.RootElement.GetProperty("contents")[0].GetProperty("title").GetString());
    }

    [Fact]
    public async Task ScreenEndpoint_RejectsAnonymousRequests()
    {
        var anonymous = await CreateClientAndWaitAsync();

        using var response = await anonymous.GetAsync(ScreenUrl);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
