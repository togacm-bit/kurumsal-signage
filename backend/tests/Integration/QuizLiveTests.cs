using System.Net;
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
public sealed class QuizLiveTests : IdentityTestBase
{
    private const string TrainerCurrentUrl = "/api/quiz/live/trainer/current";
    private const string StartUrl = "/api/quiz/live/sessions";
    private const string CloseUrl = "/api/quiz/live/sessions/active/question/close";
    private const string NextUrl = "/api/quiz/live/sessions/active/question/next";
    private const string EndUrl = "/api/quiz/live/sessions/active/end";
    private const string ParticipantCurrentUrl = "/api/quiz/live/participant/current";
    private const string JoinUrl = "/api/quiz/live/participant/join";
    private const string AnswerUrl = "/api/quiz/live/participant/answers";
    private const string QuestionsUrl = "/api/quiz/questions";
    private const string HubUrl = "https://localhost/hubs/quiz";

    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    public QuizLiveTests(PostgresFixture postgres) : base(postgres)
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

    private async Task<Guid> AddQuestionAsync(
        HttpClient admin,
        string text,
        string correctAnswer = "B",
        int durationSeconds = 20,
        List<string?>? options = null)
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

    private async Task<HttpResponseMessage> StartQuizAsync(
        HttpClient client,
        IReadOnlyList<Guid> questionIds,
        bool includeAntiforgeryToken = true)
    {
        var token = includeAntiforgeryToken ? await SignageApiFactory.GetAntiforgeryTokenAsync(client) : null;
        return await SignageApiFactory.SendJsonAsync(
            client,
            HttpMethod.Post,
            StartUrl,
            new { questionIds },
            token);
    }

    private static Task<HttpResponseMessage> CloseAsync(HttpClient client, bool includeAntiforgeryToken = true) =>
        PostNoBodyAsync(client, CloseUrl, includeAntiforgeryToken);

    private static Task<HttpResponseMessage> NextAsync(HttpClient client, bool includeAntiforgeryToken = true) =>
        PostNoBodyAsync(client, NextUrl, includeAntiforgeryToken);

    private static Task<HttpResponseMessage> EndAsync(HttpClient client, bool includeAntiforgeryToken = true) =>
        PostNoBodyAsync(client, EndUrl, includeAntiforgeryToken);

    private static Task<HttpResponseMessage> JoinAsync(HttpClient client, bool includeAntiforgeryToken = true) =>
        PostNoBodyAsync(client, JoinUrl, includeAntiforgeryToken);

    private async Task<HttpResponseMessage> AnswerAsync(
        HttpClient client,
        Guid questionId,
        int selectedOptionIndex,
        bool includeAntiforgeryToken = true)
    {
        var token = includeAntiforgeryToken ? await SignageApiFactory.GetAntiforgeryTokenAsync(client) : null;
        return await SignageApiFactory.SendJsonAsync(
            client,
            HttpMethod.Post,
            AnswerUrl,
            new { questionId, selectedOptionIndex },
            token);
    }

    private static async Task<HttpResponseMessage> PostNoBodyAsync(
        HttpClient client,
        string url,
        bool includeAntiforgeryToken)
    {
        var token = includeAntiforgeryToken ? await SignageApiFactory.GetAntiforgeryTokenAsync(client) : null;
        return await SignageApiFactory.SendJsonAsync(client, HttpMethod.Post, url, body: null, token);
    }

    private async Task<(HttpClient Client, CookieContainerHandler Handler)> CreateCookieClientAsync()
    {
        var handler = new CookieContainerHandler();
        var client = Factory.CreateDefaultClient(new Uri("https://localhost"), handler);
        return (client, handler);
    }

    private async Task<(HttpClient Client, CookieContainerHandler Handler)> CreateAdminWithHandlerAsync()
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
        using var created = await CreateUserAsync(admin, username, UserRole.Participant, displayName: displayName);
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

    private static async Task<JsonElement> ReadBodyAsync(HttpResponseMessage response)
    {
        using var json = await ReadJsonAsync(response);
        return json.RootElement.Clone();
    }

    private static async Task<JsonElement> ReadTrainerCurrentAsync(HttpClient client)
    {
        using var response = await client.GetAsync(TrainerCurrentUrl);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadBodyAsync(response);
    }

    private static async Task<JsonElement> ReadParticipantCurrentAsync(HttpClient client)
    {
        using var response = await client.GetAsync(ParticipantCurrentUrl);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadBodyAsync(response);
    }

    [Fact]
    public async Task StartQuiz_SnapshotsSelectedQuestionsInOrderAndRejectsInvalidSelections()
    {
        var admin = await CreateAdminAtNowAsync();
        var firstId = await AddQuestionAsync(admin, "Birinci banka sorusu");
        var secondId = await AddQuestionAsync(admin, "İkinci banka sorusu", "A", 30);

        using var empty = await StartQuizAsync(admin, []);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal("En az bir soru seçmelisiniz.", await ReadTitleAsync(empty));

        using var duplicate = await StartQuizAsync(admin, [firstId, firstId]);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Equal("Aynı soru canlı sınavda birden fazla kez kullanılamaz.", await ReadTitleAsync(duplicate));

        using var missing = await StartQuizAsync(admin, [firstId, Guid.CreateVersion7()]);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal("Seçilen sorulardan biri bulunamadı.", await ReadTitleAsync(missing));

        using var started = await StartQuizAsync(admin, [secondId, firstId]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var view = await ReadBodyAsync(started);
        Assert.NotEqual(Guid.Empty, view.GetProperty("activeSessionId").GetGuid());
        var question = view.GetProperty("currentQuestion");
        Assert.Equal("İkinci banka sorusu", question.GetProperty("question").GetProperty("text").GetString());
        Assert.Equal(1, question.GetProperty("question").GetProperty("order").GetInt32());
        Assert.Equal(2, question.GetProperty("question").GetProperty("totalQuestions").GetInt32());
        Assert.True(question.GetProperty("question").GetProperty("isOpen").GetBoolean());
        Assert.Equal(30, question.GetProperty("question").GetProperty("durationSeconds").GetInt32());
        Assert.Equal(30, question.GetProperty("question").GetProperty("remainingSeconds").GetInt32());
        Assert.Equal(JsonValueKind.Null, question.GetProperty("question").GetProperty("correctAnswer").ValueKind);
        Assert.Equal(0, question.GetProperty("distribution").GetProperty("totalParticipants").GetInt32());
        Assert.Equal(3, question.GetProperty("distribution").GetProperty("optionCounts").GetArrayLength());

        using var secondStart = await StartQuizAsync(admin, [firstId]);
        Assert.Equal(HttpStatusCode.Conflict, secondStart.StatusCode);
        Assert.Equal("Zaten aktif bir canlı sınav var.", await ReadTitleAsync(secondStart));

        var current = await ReadTrainerCurrentAsync(admin);
        Assert.Equal(
            view.GetProperty("activeSessionId").GetGuid(),
            current.GetProperty("activeSessionId").GetGuid());
        Assert.Equal(
            "İkinci banka sorusu",
            current.GetProperty("currentQuestion").GetProperty("question").GetProperty("text").GetString());
    }

    [Fact]
    public async Task QuestionLifecycle_OpensClosesOnDurationAndEarlyClose()
    {
        var admin = await CreateAdminAtNowAsync();
        var firstId = await AddQuestionAsync(admin, "Süreli birinci", "B", 20);
        var secondId = await AddQuestionAsync(admin, "Süreli ikinci", "A", 30);

        using var started = await StartQuizAsync(admin, [firstId, secondId]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);

        Clock.Set(Now.AddSeconds(19));
        var beforeDeadline = await ReadTrainerCurrentAsync(admin);
        var firstQuestion = beforeDeadline.GetProperty("currentQuestion").GetProperty("question");
        Assert.True(firstQuestion.GetProperty("isOpen").GetBoolean());
        Assert.Equal(1, firstQuestion.GetProperty("remainingSeconds").GetInt32());

        Clock.Set(Now.AddSeconds(20));
        var atDeadline = await ReadTrainerCurrentAsync(admin);
        var closedFirst = atDeadline.GetProperty("currentQuestion").GetProperty("question");
        Assert.False(closedFirst.GetProperty("isOpen").GetBoolean());
        Assert.Equal(0, closedFirst.GetProperty("remainingSeconds").GetInt32());
        Assert.Equal("B", closedFirst.GetProperty("correctAnswer").GetString());

        using var next = await NextAsync(admin);
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
        var nextView = await ReadBodyAsync(next);
        var secondQuestion = nextView.GetProperty("currentQuestion").GetProperty("question");
        Assert.Equal("Süreli ikinci", secondQuestion.GetProperty("text").GetString());
        Assert.Equal(2, secondQuestion.GetProperty("order").GetInt32());
        Assert.True(secondQuestion.GetProperty("isOpen").GetBoolean());
        Assert.Equal(30, secondQuestion.GetProperty("remainingSeconds").GetInt32());

        using var nextWhileOpen = await NextAsync(admin);
        Assert.Equal(HttpStatusCode.Conflict, nextWhileOpen.StatusCode);
        Assert.Equal("Açık soru kapanmadan sonraki soruya geçilemez.", await ReadTitleAsync(nextWhileOpen));

        Clock.Set(Now.AddSeconds(25));
        using var closedEarly = await CloseAsync(admin);
        Assert.Equal(HttpStatusCode.OK, closedEarly.StatusCode);
        var closedEarlyView = await ReadBodyAsync(closedEarly);
        Assert.False(closedEarlyView.GetProperty("currentQuestion").GetProperty("question").GetProperty("isOpen").GetBoolean());
        Assert.Equal("A", closedEarlyView.GetProperty("currentQuestion").GetProperty("question").GetProperty("correctAnswer").GetString());

        using var noNext = await NextAsync(admin);
        Assert.Equal(HttpStatusCode.Conflict, noNext.StatusCode);
        Assert.Equal("Sonraki soru yok.", await ReadTitleAsync(noNext));

        using var closedAgain = await CloseAsync(admin);
        Assert.Equal(HttpStatusCode.Conflict, closedAgain.StatusCode);
        Assert.Equal("Açık soru yok.", await ReadTitleAsync(closedAgain));

        using var ended = await EndAsync(admin);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        var summary = await ReadBodyAsync(ended);
        Assert.Equal(2, summary.GetProperty("totalQuestions").GetInt32());
        Assert.Equal(Now.AddSeconds(25), summary.GetProperty("endedAtUtc").GetDateTimeOffset());

        var current = await ReadTrainerCurrentAsync(admin);
        Assert.Equal(JsonValueKind.Null, current.GetProperty("activeSessionId").ValueKind);
        Assert.Equal(2, current.GetProperty("lastEnded").GetProperty("totalQuestions").GetInt32());

        using var endWithoutActive = await EndAsync(admin);
        Assert.Equal(HttpStatusCode.Conflict, endWithoutActive.StatusCode);
        Assert.Equal("Aktif canlı sınav yok.", await ReadTitleAsync(endWithoutActive));
    }

    [Fact]
    public async Task LateAnswerAfterDuration_IsRejected()
    {
        var admin = await CreateAdminAtNowAsync();
        var questionId = await AddQuestionAsync(admin, "Beş saniyelik soru", "B", 5);
        var (inTime, _) = await CreateParticipantWithHandlerAsync(admin, "quiz-live-intime", "Ayşe Yılmaz");
        var (late, _) = await CreateParticipantWithHandlerAsync(admin, "quiz-live-late", "Mehmet Kaya");

        using var started = await StartQuizAsync(admin, [questionId]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var startedView = await ReadBodyAsync(started);
        var liveQuestionId = startedView.GetProperty("currentQuestion").GetProperty("question").GetProperty("id").GetGuid();

        using var joinInTime = await JoinAsync(inTime);
        Assert.Equal(HttpStatusCode.OK, joinInTime.StatusCode);
        using var joinLate = await JoinAsync(late);
        Assert.Equal(HttpStatusCode.OK, joinLate.StatusCode);

        Clock.Set(Now.AddSeconds(4).AddMilliseconds(900));
        using var answered = await AnswerAsync(inTime, liveQuestionId, 1);
        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);

        Clock.Set(Now.AddSeconds(5));
        using var rejected = await AnswerAsync(late, liveQuestionId, 1);
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        Assert.Equal("Soru kapandı; cevap kabul edilmiyor.", await ReadTitleAsync(rejected));

        using var ended = await EndAsync(admin);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        var summary = await ReadBodyAsync(ended);
        var participants = summary.GetProperty("participants").EnumerateArray().ToList();
        Assert.Equal(1, participants.Single(participant => participant.GetProperty("displayName").GetString() == "Ayşe Yılmaz").GetProperty("correctCount").GetInt32());
        Assert.Equal(0, participants.Single(participant => participant.GetProperty("displayName").GetString() == "Mehmet Kaya").GetProperty("correctCount").GetInt32());
    }

    [Fact]
    public async Task ParticipantJoinsOnceAndAnswersOnce_ThenCannotChangeOrAnswerClosed()
    {
        var admin = await CreateAdminAtNowAsync();
        var firstId = await AddQuestionAsync(admin, "Tek cevap birinci", "B", 20);
        var secondId = await AddQuestionAsync(admin, "Tek cevap ikinci", "A", 20);
        var (participant, _) = await CreateParticipantWithHandlerAsync(admin, "quiz-live-single", "Ayşe Yılmaz");

        using var started = await StartQuizAsync(admin, [firstId, secondId]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var startedView = await ReadBodyAsync(started);
        var firstLiveId = startedView.GetProperty("currentQuestion").GetProperty("question").GetProperty("id").GetGuid();

        using var joined = await JoinAsync(participant);
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        var joinedView = await ReadBodyAsync(joined);
        Assert.True(joinedView.GetProperty("hasJoined").GetBoolean());
        Assert.True(joinedView.GetProperty("currentQuestion").GetProperty("isOpen").GetBoolean());

        using var joinedAgain = await JoinAsync(participant);
        Assert.Equal(HttpStatusCode.OK, joinedAgain.StatusCode);

        var trainerAfterJoin = await ReadTrainerCurrentAsync(admin);
        Assert.Equal(
            1,
            trainerAfterJoin.GetProperty("currentQuestion").GetProperty("distribution").GetProperty("totalParticipants").GetInt32());

        using var wrongQuestion = await AnswerAsync(participant, Guid.CreateVersion7(), 1);
        Assert.Equal(HttpStatusCode.Conflict, wrongQuestion.StatusCode);
        Assert.Equal("Soru kapandı; cevap kabul edilmiyor.", await ReadTitleAsync(wrongQuestion));

        using var invalidOption = await AnswerAsync(participant, firstLiveId, 9);
        Assert.Equal(HttpStatusCode.BadRequest, invalidOption.StatusCode);
        Assert.Equal("Geçersiz seçenek.", await ReadTitleAsync(invalidOption));

        using var answered = await AnswerAsync(participant, firstLiveId, 1);
        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
        var answeredView = await ReadBodyAsync(answered);
        Assert.Equal(1, answeredView.GetProperty("myAnswerOptionIndex").GetInt32());
        Assert.Equal(JsonValueKind.Null, answeredView.GetProperty("myAnswerCorrect").ValueKind);

        using var duplicate = await AnswerAsync(participant, firstLiveId, 0);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("Bu soruya zaten cevap verdiniz.", await ReadTitleAsync(duplicate));

        Clock.Set(Now.AddSeconds(20));
        using var next = await NextAsync(admin);
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
        var nextView = await ReadBodyAsync(next);
        var secondLiveId = nextView.GetProperty("currentQuestion").GetProperty("question").GetProperty("id").GetGuid();
        Assert.NotEqual(firstLiveId, secondLiveId);

        using var answerOld = await AnswerAsync(participant, firstLiveId, 0);
        Assert.Equal(HttpStatusCode.Conflict, answerOld.StatusCode);
        Assert.Equal("Soru kapandı; cevap kabul edilmiyor.", await ReadTitleAsync(answerOld));

        var participantCurrent = await ReadParticipantCurrentAsync(participant);
        Assert.Equal(JsonValueKind.Null, participantCurrent.GetProperty("myAnswerOptionIndex").ValueKind);
        Assert.Equal(2, participantCurrent.GetProperty("currentQuestion").GetProperty("order").GetInt32());

        using var ended = await EndAsync(admin);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        var summary = await ReadBodyAsync(ended);
        var result = summary.GetProperty("participants").EnumerateArray().Single();
        Assert.Equal(1, result.GetProperty("correctCount").GetInt32());
        Assert.Equal(2, result.GetProperty("totalQuestions").GetInt32());
    }

    [Fact]
    public async Task LiveCountsAndDistribution_AreVisibleToTrainerOnly_AndCorrectAnswerOnlyAfterClose()
    {
        var admin = await CreateAdminAtNowAsync();
        var questionId = await AddQuestionAsync(admin, "Dağılım sorusu", "B", 20);
        var (first, _) = await CreateParticipantWithHandlerAsync(admin, "quiz-live-dist-one", "Ayşe Yılmaz");
        var (second, _) = await CreateParticipantWithHandlerAsync(admin, "quiz-live-dist-two", "Mehmet Kaya");

        using var started = await StartQuizAsync(admin, [questionId]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var startedView = await ReadBodyAsync(started);
        var liveQuestionId = startedView.GetProperty("currentQuestion").GetProperty("question").GetProperty("id").GetGuid();

        using var firstJoin = await JoinAsync(first);
        using var secondJoin = await JoinAsync(second);
        Assert.Equal(HttpStatusCode.OK, firstJoin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondJoin.StatusCode);

        using var firstAnswer = await AnswerAsync(first, liveQuestionId, 1);
        using var secondAnswer = await AnswerAsync(second, liveQuestionId, 0);
        Assert.Equal(HttpStatusCode.OK, firstAnswer.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondAnswer.StatusCode);

        var trainerOpen = await ReadTrainerCurrentAsync(admin);
        var trainerQuestion = trainerOpen.GetProperty("currentQuestion");
        Assert.Equal(JsonValueKind.Null, trainerQuestion.GetProperty("question").GetProperty("correctAnswer").ValueKind);
        var distribution = trainerQuestion.GetProperty("distribution");
        Assert.Equal(2, distribution.GetProperty("totalParticipants").GetInt32());
        Assert.Equal(2, distribution.GetProperty("answeredCount").GetInt32());
        Assert.Equal([1, 1, 0], distribution.GetProperty("optionCounts").EnumerateArray().Select(item => item.GetInt32()).ToList());

        var firstOpen = await ReadParticipantCurrentAsync(first);
        Assert.Equal(JsonValueKind.Null, firstOpen.GetProperty("currentQuestion").GetProperty("correctAnswer").ValueKind);
        Assert.Equal(1, firstOpen.GetProperty("myAnswerOptionIndex").GetInt32());
        Assert.Equal(JsonValueKind.Null, firstOpen.GetProperty("myAnswerCorrect").ValueKind);

        using var closed = await CloseAsync(admin);
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);

        var trainerClosed = await ReadTrainerCurrentAsync(admin);
        Assert.Equal(
            "B",
            trainerClosed.GetProperty("currentQuestion").GetProperty("question").GetProperty("correctAnswer").GetString());
        Assert.Equal(
            [1, 1, 0],
            trainerClosed.GetProperty("currentQuestion").GetProperty("distribution").GetProperty("optionCounts")
                .EnumerateArray().Select(item => item.GetInt32()).ToList());

        var firstClosed = await ReadParticipantCurrentAsync(first);
        Assert.False(firstClosed.GetProperty("currentQuestion").GetProperty("isOpen").GetBoolean());
        Assert.Equal("B", firstClosed.GetProperty("currentQuestion").GetProperty("correctAnswer").GetString());
        Assert.True(firstClosed.GetProperty("myAnswerCorrect").GetBoolean());

        var secondClosed = await ReadParticipantCurrentAsync(second);
        Assert.Equal("B", secondClosed.GetProperty("currentQuestion").GetProperty("correctAnswer").GetString());
        Assert.False(secondClosed.GetProperty("myAnswerCorrect").GetBoolean());
    }

    [Fact]
    public async Task QuizSummary_ShowsParticipantResultsToTrainerAndOwnResultToParticipant()
    {
        var admin = await CreateAdminAtNowAsync();
        var firstId = await AddQuestionAsync(admin, "Özet birinci", "B", 20);
        var secondId = await AddQuestionAsync(admin, "Özet ikinci", "A", 20);
        var (first, _) = await CreateParticipantWithHandlerAsync(admin, "quiz-live-sum-one", "Ayşe Yılmaz");
        var (second, _) = await CreateParticipantWithHandlerAsync(admin, "quiz-live-sum-two", "Mehmet Kaya");

        using var started = await StartQuizAsync(admin, [firstId, secondId]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var startedView = await ReadBodyAsync(started);
        var firstLiveId = startedView.GetProperty("currentQuestion").GetProperty("question").GetProperty("id").GetGuid();

        using var joinOne = await JoinAsync(first);
        using var joinTwo = await JoinAsync(second);
        Assert.Equal(HttpStatusCode.OK, joinOne.StatusCode);
        Assert.Equal(HttpStatusCode.OK, joinTwo.StatusCode);

        using var firstQ1 = await AnswerAsync(first, firstLiveId, 1);
        using var secondQ1 = await AnswerAsync(second, firstLiveId, 0);
        Assert.Equal(HttpStatusCode.OK, firstQ1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondQ1.StatusCode);

        Clock.Set(Now.AddSeconds(20));
        using var next = await NextAsync(admin);
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
        var nextView = await ReadBodyAsync(next);
        var secondLiveId = nextView.GetProperty("currentQuestion").GetProperty("question").GetProperty("id").GetGuid();

        using var firstQ2 = await AnswerAsync(first, secondLiveId, 1);
        Assert.Equal(HttpStatusCode.OK, firstQ2.StatusCode);

        using var ended = await EndAsync(admin);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        var summary = await ReadBodyAsync(ended);
        var participants = summary.GetProperty("participants").EnumerateArray().ToList();
        var firstResult = participants.Single(participant => participant.GetProperty("displayName").GetString() == "Ayşe Yılmaz");
        var secondResult = participants.Single(participant => participant.GetProperty("displayName").GetString() == "Mehmet Kaya");
        Assert.Equal(1, firstResult.GetProperty("correctCount").GetInt32());
        Assert.Equal(2, firstResult.GetProperty("totalQuestions").GetInt32());
        Assert.Equal(0, secondResult.GetProperty("correctCount").GetInt32());
        Assert.Equal(2, secondResult.GetProperty("totalQuestions").GetInt32());

        var firstCurrent = await ReadParticipantCurrentAsync(first);
        Assert.Equal(JsonValueKind.Null, firstCurrent.GetProperty("activeSessionId").ValueKind);
        Assert.Equal(1, firstCurrent.GetProperty("lastFinished").GetProperty("correctCount").GetInt32());
        Assert.Equal(2, firstCurrent.GetProperty("lastFinished").GetProperty("totalQuestions").GetInt32());

        var secondCurrent = await ReadParticipantCurrentAsync(second);
        Assert.Equal(0, secondCurrent.GetProperty("lastFinished").GetProperty("correctCount").GetInt32());
        Assert.Equal(2, secondCurrent.GetProperty("lastFinished").GetProperty("totalQuestions").GetInt32());

        var trainerCurrent = await ReadTrainerCurrentAsync(admin);
        Assert.Equal(JsonValueKind.Null, trainerCurrent.GetProperty("activeSessionId").ValueKind);
        Assert.Equal(2, trainerCurrent.GetProperty("lastEnded").GetProperty("participants").GetArrayLength());
    }

    [Fact]
    public async Task LiveQuiz_RoleMatrixAndAnonymousRejections()
    {
        var admin = await CreateAdminAtNowAsync();
        var questionId = await AddQuestionAsync(admin, "Rol matrisi sorusu");
        var (specialist, _) = await CreateActiveUserAsync(admin, "quiz-live-specialist", UserRole.SafetySpecialist);
        var (viewer, _) = await CreateActiveUserAsync(admin, "quiz-live-viewer", UserRole.Viewer);
        var (participant, _) = await CreateParticipantWithHandlerAsync(admin, "quiz-live-matrix-p", "Katılımcı Kullanıcı");

        using var started = await StartQuizAsync(specialist, [questionId]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var startedView = await ReadBodyAsync(started);
        var liveQuestionId = startedView.GetProperty("currentQuestion").GetProperty("question").GetProperty("id").GetGuid();

        foreach (var nonManager in new[] { viewer, participant })
        {
            using var current = await nonManager.GetAsync(TrainerCurrentUrl);
            Assert.Equal(HttpStatusCode.Forbidden, current.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(current));
            using var start = await StartQuizAsync(nonManager, [questionId]);
            Assert.Equal(HttpStatusCode.Forbidden, start.StatusCode);
            using var close = await CloseAsync(nonManager);
            Assert.Equal(HttpStatusCode.Forbidden, close.StatusCode);
            using var next = await NextAsync(nonManager);
            Assert.Equal(HttpStatusCode.Forbidden, next.StatusCode);
            using var end = await EndAsync(nonManager);
            Assert.Equal(HttpStatusCode.Forbidden, end.StatusCode);
        }

        foreach (var manager in new[] { admin, specialist })
        {
            using var current = await manager.GetAsync(ParticipantCurrentUrl);
            Assert.Equal(HttpStatusCode.Forbidden, current.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(current));
            using var join = await JoinAsync(manager);
            Assert.Equal(HttpStatusCode.Forbidden, join.StatusCode);
            using var answer = await AnswerAsync(manager, liveQuestionId, 0);
            Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode);
        }

        using var trainerCurrent = await specialist.GetAsync(TrainerCurrentUrl);
        Assert.Equal(HttpStatusCode.OK, trainerCurrent.StatusCode);
        using var participantCurrent = await participant.GetAsync(ParticipantCurrentUrl);
        Assert.Equal(HttpStatusCode.OK, participantCurrent.StatusCode);

        var anonymous = await CreateClientAndWaitAsync();
        using var anonTrainer = await anonymous.GetAsync(TrainerCurrentUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, anonTrainer.StatusCode);
        using var anonParticipant = await anonymous.GetAsync(ParticipantCurrentUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, anonParticipant.StatusCode);
        using var anonStart = await StartQuizAsync(anonymous, [questionId], includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.Unauthorized, anonStart.StatusCode);
        using var anonJoin = await JoinAsync(anonymous, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.Unauthorized, anonJoin.StatusCode);
        using var anonAnswer = await AnswerAsync(anonymous, liveQuestionId, 0, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.Unauthorized, anonAnswer.StatusCode);
        using var anonClose = await CloseAsync(anonymous, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.Unauthorized, anonClose.StatusCode);
        using var anonNext = await NextAsync(anonymous, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.Unauthorized, anonNext.StatusCode);
        using var anonEnd = await EndAsync(anonymous, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.Unauthorized, anonEnd.StatusCode);
    }

    [Fact]
    public async Task QuizLiveMutations_WithoutAntiforgeryToken_Return400()
    {
        var admin = await CreateAdminAtNowAsync();
        var questionId = await AddQuestionAsync(admin, "CSRF sorusu");
        var (participant, _) = await CreateParticipantWithHandlerAsync(admin, "quiz-live-csrf-p", "Katılımcı Kullanıcı");

        using var startWithoutToken = await StartQuizAsync(admin, [questionId], includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, startWithoutToken.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(startWithoutToken));

        using var started = await StartQuizAsync(admin, [questionId]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var startedView = await ReadBodyAsync(started);
        var liveQuestionId = startedView.GetProperty("currentQuestion").GetProperty("question").GetProperty("id").GetGuid();

        using var closeWithoutToken = await CloseAsync(admin, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, closeWithoutToken.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(closeWithoutToken));

        using var nextWithoutToken = await NextAsync(admin, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, nextWithoutToken.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(nextWithoutToken));

        using var endWithoutToken = await EndAsync(admin, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, endWithoutToken.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(endWithoutToken));

        using var joinWithoutToken = await JoinAsync(participant, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, joinWithoutToken.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(joinWithoutToken));

        using var joinWithToken = await JoinAsync(participant);
        Assert.Equal(HttpStatusCode.OK, joinWithToken.StatusCode);

        using var answerWithoutToken = await AnswerAsync(participant, liveQuestionId, 1, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, answerWithoutToken.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(answerWithoutToken));

        var unchanged = await ReadTrainerCurrentAsync(admin);
        Assert.NotEqual(Guid.Empty, unchanged.GetProperty("activeSessionId").GetGuid());
        Assert.True(unchanged.GetProperty("currentQuestion").GetProperty("question").GetProperty("isOpen").GetBoolean());
        Assert.Equal(0, unchanged.GetProperty("currentQuestion").GetProperty("distribution").GetProperty("answeredCount").GetInt32());

        using var answerWithToken = await AnswerAsync(participant, liveQuestionId, 1);
        Assert.Equal(HttpStatusCode.OK, answerWithToken.StatusCode);
        using var closeWithToken = await CloseAsync(admin);
        Assert.Equal(HttpStatusCode.OK, closeWithToken.StatusCode);
        using var endWithToken = await EndAsync(admin);
        Assert.Equal(HttpStatusCode.OK, endWithToken.StatusCode);
    }

    [Fact]
    public async Task QuizHub_AnonymousConnection_IsRejected()
    {
        await CreateClientAndWaitAsync();

        var anonymousHandler = new CookieContainerHandler();
        using var anonymousClient = Factory.CreateDefaultClient(new Uri("https://localhost"), anonymousHandler);
        await using var anonymousConnection = CreateHubConnection(anonymousHandler);

        var exception = await Assert.ThrowsAnyAsync<Exception>(() => anonymousConnection.StartAsync());
        Assert.Contains("401", exception.ToString());
        Assert.Equal(HubConnectionState.Disconnected, anonymousConnection.State);

        var admin = await CreateAdminAtNowAsync();
        await CreateParticipantWithHandlerAsync(admin, "quiz-live-hub-auth", "Ayşe Yılmaz");
        var adminHandler = new CookieContainerHandler();
        using var adminClient = Factory.CreateDefaultClient(new Uri("https://localhost"), adminHandler);
        using var adminLogin = await SignageApiFactory.LoginAsync(
            adminClient,
            SignageApiFactory.AdminUsername,
            "admin-new-pass-123");
        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);
        await using var trainerConnection = CreateHubConnection(adminHandler);
        await trainerConnection.StartAsync();
        Assert.Equal(HubConnectionState.Connected, trainerConnection.State);
        await trainerConnection.StopAsync();

        var participantHandler = await CreateParticipantHubHandlerAsync("quiz-live-hub-auth");
        await using var participantConnection = CreateHubConnection(participantHandler);
        await participantConnection.StartAsync();
        Assert.Equal(HubConnectionState.Connected, participantConnection.State);
        await participantConnection.StopAsync();
    }

    [Fact]
    public async Task ConcurrentStarts_AllowOnlyOneActiveQuiz()
    {
        var admin = await CreateAdminAtNowAsync();
        var questionId = await AddQuestionAsync(admin, "Eşzamanlı sınav sorusu");
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);

        var responses = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ =>
            SignageApiFactory.SendJsonAsync(
                admin,
                HttpMethod.Post,
                StartUrl,
                new { questionIds = new[] { questionId } },
                token)));

        var successful = responses.Where(response => response.StatusCode == HttpStatusCode.OK).ToList();
        var conflicts = responses.Where(response => response.StatusCode == HttpStatusCode.Conflict).ToList();
        Assert.Single(successful);
        Assert.Equal(2, conflicts.Count);
        foreach (var conflict in conflicts)
        {
            Assert.Equal("Zaten aktif bir canlı sınav var.", await ReadTitleAsync(conflict));
        }

        var current = await ReadTrainerCurrentAsync(admin);
        var activeId = current.GetProperty("activeSessionId").GetGuid();
        using var successfulJson = await ReadJsonAsync(successful[0]);
        Assert.Equal(activeId, successfulJson.RootElement.GetProperty("activeSessionId").GetGuid());
    }

    [Fact]
    public async Task QuizLiveData_PersistsAcrossRestart_AndSnapshotUnaffectedByBankEdits()
    {
        var admin = await CreateAdminAtNowAsync();
        var firstId = await AddQuestionAsync(admin, "Kalıcı birinci soru", "B", 20);
        var secondId = await AddQuestionAsync(admin, "Kalıcı ikinci soru", "A", 25);
        var (participant, _) = await CreateParticipantWithHandlerAsync(admin, "quiz-live-restart-p", "Ayşe Yılmaz");

        using var started = await StartQuizAsync(admin, [firstId, secondId]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var startedView = await ReadBodyAsync(started);
        var sessionId = startedView.GetProperty("activeSessionId").GetGuid();
        var liveQuestionId = startedView.GetProperty("currentQuestion").GetProperty("question").GetProperty("id").GetGuid();

        // Bankadaki düzenleme ve silme aktif sınavı etkilemez (snapshot).
        var updateToken = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);
        using var updated = await SignageApiFactory.SendJsonAsync(
            admin,
            HttpMethod.Put,
            $"{QuestionsUrl}/{firstId}",
            new { text = "Bankada değişti", options = new[] { "X", "Y" }, correctAnswer = "A", durationSeconds = 5 },
            updateToken);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var deleteToken = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);
        using var deleted = await SignageApiFactory.SendJsonAsync(
            admin,
            HttpMethod.Delete,
            $"{QuestionsUrl}/{secondId}",
            body: null,
            deleteToken);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        var afterEdits = await ReadTrainerCurrentAsync(admin);
        Assert.Equal(
            "Kalıcı birinci soru",
            afterEdits.GetProperty("currentQuestion").GetProperty("question").GetProperty("text").GetString());
        Assert.Equal(
            ["Birinci", "İkinci", "Üçüncü"],
            afterEdits.GetProperty("currentQuestion").GetProperty("question").GetProperty("options")
                .EnumerateArray().Select(item => item.GetString()).ToList());
        Assert.Equal(20, afterEdits.GetProperty("currentQuestion").GetProperty("question").GetProperty("durationSeconds").GetInt32());

        using var joined = await JoinAsync(participant);
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        using var answered = await AnswerAsync(participant, liveQuestionId, 1);
        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);

        // Sunucu yeniden başlatma simülasyonu.
        await using var restarted = new SignageApiFactory(ConnectionString);
        restarted.Clock.Set(Now.AddSeconds(5));
        var restartedAdmin = restarted.CreateApiClient();
        await restarted.WaitForIdentityReadyAsync();
        using var adminLogin = await SignageApiFactory.LoginAsync(
            restartedAdmin,
            SignageApiFactory.AdminUsername,
            "admin-new-pass-123");
        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);

        using var restartedTrainerCurrent = await restartedAdmin.GetAsync(TrainerCurrentUrl);
        Assert.Equal(HttpStatusCode.OK, restartedTrainerCurrent.StatusCode);
        using var trainerJson = await ReadJsonAsync(restartedTrainerCurrent);
        Assert.Equal(sessionId, trainerJson.RootElement.GetProperty("activeSessionId").GetGuid());
        Assert.Equal(
            "Kalıcı birinci soru",
            trainerJson.RootElement.GetProperty("currentQuestion").GetProperty("question").GetProperty("text").GetString());
        Assert.Equal(15, trainerJson.RootElement.GetProperty("currentQuestion").GetProperty("question").GetProperty("remainingSeconds").GetInt32());
        Assert.Equal(1, trainerJson.RootElement.GetProperty("currentQuestion").GetProperty("distribution").GetProperty("answeredCount").GetInt32());

        var restartedParticipant = restarted.CreateApiClient();
        using var participantLogin = await SignageApiFactory.LoginAsync(
            restartedParticipant,
            "quiz-live-restart-p",
            "user-pass-123");
        Assert.Equal(HttpStatusCode.OK, participantLogin.StatusCode);
        using var restartedParticipantCurrent = await restartedParticipant.GetAsync(ParticipantCurrentUrl);
        Assert.Equal(HttpStatusCode.OK, restartedParticipantCurrent.StatusCode);
        using var participantJson = await ReadJsonAsync(restartedParticipantCurrent);
        Assert.True(participantJson.RootElement.GetProperty("hasJoined").GetBoolean());
        Assert.Equal(1, participantJson.RootElement.GetProperty("myAnswerOptionIndex").GetInt32());
        Assert.Equal(sessionId, participantJson.RootElement.GetProperty("activeSessionId").GetGuid());

        var endToken = await SignageApiFactory.GetAntiforgeryTokenAsync(restartedAdmin);
        using var ended = await SignageApiFactory.SendJsonAsync(restartedAdmin, HttpMethod.Post, EndUrl, null, endToken);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        using var endedJson = await ReadJsonAsync(ended);
        Assert.Equal(1, endedJson.RootElement.GetProperty("participants").EnumerateArray().Single().GetProperty("correctCount").GetInt32());
    }

    [Fact]
    public async Task ParticipantAndTrainerCurrent_ResyncAfterReconnect()
    {
        var admin = await CreateAdminAtNowAsync();
        var questionId = await AddQuestionAsync(admin, "Resync sorusu", "B", 20);
        var (participant, _) = await CreateParticipantWithHandlerAsync(admin, "quiz-live-resync-p", "Ayşe Yılmaz");

        using var started = await StartQuizAsync(admin, [questionId]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var startedView = await ReadBodyAsync(started);
        var liveQuestionId = startedView.GetProperty("currentQuestion").GetProperty("question").GetProperty("id").GetGuid();

        using var joined = await JoinAsync(participant);
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        using var answered = await AnswerAsync(participant, liveQuestionId, 0);
        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);

        // İstemci bağlantısı kopup yeniden kurulur; durum REST current ile geri yüklenir.
        var firstHubHandler = await CreateParticipantHubHandlerAsync("quiz-live-resync-p");
        await using (var firstConnection = CreateHubConnection(firstHubHandler))
        {
            await firstConnection.StartAsync();
            await firstConnection.StopAsync();
        }

        Clock.Set(Now.AddSeconds(5));
        var reconnectedHandler = await CreateParticipantHubHandlerAsync("quiz-live-resync-p");
        await using var reconnected = CreateHubConnection(reconnectedHandler);
        await reconnected.StartAsync();
        try
        {
            Assert.Equal(HubConnectionState.Connected, reconnected.State);
            var participantCurrent = await ReadParticipantCurrentAsync(participant);
            Assert.True(participantCurrent.GetProperty("hasJoined").GetBoolean());
            Assert.True(participantCurrent.GetProperty("currentQuestion").GetProperty("isOpen").GetBoolean());
            Assert.Equal(15, participantCurrent.GetProperty("currentQuestion").GetProperty("remainingSeconds").GetInt32());
            Assert.Equal(0, participantCurrent.GetProperty("myAnswerOptionIndex").GetInt32());
            Assert.Equal(JsonValueKind.Null, participantCurrent.GetProperty("myAnswerCorrect").ValueKind);

            // Cevap verilmiş soruya yeniden gönderim reddedilir.
            using var duplicate = await AnswerAsync(participant, liveQuestionId, 1);
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
            Assert.Equal("Bu soruya zaten cevap verdiniz.", await ReadTitleAsync(duplicate));

            var trainerCurrent = await ReadTrainerCurrentAsync(admin);
            Assert.Equal(1, trainerCurrent.GetProperty("currentQuestion").GetProperty("distribution").GetProperty("answeredCount").GetInt32());
            Assert.Equal([1, 0, 0], trainerCurrent.GetProperty("currentQuestion").GetProperty("distribution").GetProperty("optionCounts")
                .EnumerateArray().Select(item => item.GetInt32()).ToList());
        }
        finally
        {
            await reconnected.StopAsync();
        }

        using var ended = await EndAsync(admin);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);

        var afterEnd = await ReadParticipantCurrentAsync(participant);
        Assert.Equal(JsonValueKind.Null, afterEnd.GetProperty("activeSessionId").ValueKind);
        Assert.Equal(0, afterEnd.GetProperty("lastFinished").GetProperty("correctCount").GetInt32());
        Assert.Equal(1, afterEnd.GetProperty("lastFinished").GetProperty("totalQuestions").GetInt32());

        var trainerAfterEnd = await ReadTrainerCurrentAsync(admin);
        Assert.Equal(JsonValueKind.Null, trainerAfterEnd.GetProperty("activeSessionId").ValueKind);
        Assert.Equal(1, trainerAfterEnd.GetProperty("lastEnded").GetProperty("participants").GetArrayLength());
    }

    [Fact]
    public async Task LiveUpdatesPushStateToTrainerAndParticipant()
    {
        var (admin, adminHandler) = await CreateAdminWithHandlerAsync();
        Clock.Set(Now);
        var questionId = await AddQuestionAsync(admin, "Canlı yayın sorusu", "B", 20);
        var (participant, participantHandler) = await CreateParticipantWithHandlerAsync(admin, "quiz-live-hub-p", "Ayşe Yılmaz");

        var trainerUpdates = Channel.CreateUnbounded<JsonElement>();
        var publicUpdates = Channel.CreateUnbounded<JsonElement?>();
        var participantUpdates = Channel.CreateUnbounded<JsonElement>();

        await using var trainerConnection = CreateHubConnection(adminHandler);
        trainerConnection.On<JsonElement>("TrainerStateChanged", payload => trainerUpdates.Writer.TryWrite(payload));
        await using var participantConnection = CreateHubConnection(participantHandler);
        participantConnection.On<JsonElement?>("PublicStateChanged", payload =>
        {
            if (payload is not null)
            {
                publicUpdates.Writer.TryWrite(payload);
            }
        });
        participantConnection.On<JsonElement>("ParticipantStateChanged", payload => participantUpdates.Writer.TryWrite(payload));
        await trainerConnection.StartAsync();
        await participantConnection.StartAsync();

        try
        {
            using var started = await StartQuizAsync(admin, [questionId]);
            Assert.Equal(HttpStatusCode.OK, started.StatusCode);
            var startedView = await ReadBodyAsync(started);
            var liveQuestionId = startedView.GetProperty("currentQuestion").GetProperty("question").GetProperty("id").GetGuid();

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var trainerActive = await ReadUntilAsync(trainerUpdates, payload =>
                payload.GetProperty("activeSessionId").ValueKind != JsonValueKind.Null, timeout.Token);
            Assert.Equal(
                "Canlı yayın sorusu",
                trainerActive.GetProperty("currentQuestion").GetProperty("question").GetProperty("text").GetString());
            var publicActive = await ReadUntilAsync(publicUpdates, payload =>
                payload is not null && payload.Value.GetProperty("currentQuestion").ValueKind != JsonValueKind.Null, timeout.Token);
            Assert.Equal(
                "Canlı yayın sorusu",
                publicActive!.Value.GetProperty("currentQuestion").GetProperty("text").GetString());
            Assert.False(publicActive.Value.GetProperty("currentQuestion").TryGetProperty("distribution", out _));
            Assert.Equal(JsonValueKind.Null, publicActive.Value.GetProperty("currentQuestion").GetProperty("correctAnswer").ValueKind);

            using var joined = await JoinAsync(participant);
            Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
            var trainerAfterJoin = await ReadUntilAsync(trainerUpdates, payload =>
                payload.GetProperty("activeSessionId").ValueKind != JsonValueKind.Null
                && payload.GetProperty("currentQuestion").GetProperty("distribution").GetProperty("totalParticipants").GetInt32() == 1,
                timeout.Token);
            Assert.Equal(1, trainerAfterJoin.GetProperty("currentQuestion").GetProperty("distribution").GetProperty("totalParticipants").GetInt32());
            var participantJoined = await ReadUntilAsync(participantUpdates, payload =>
                payload.GetProperty("hasJoined").GetBoolean(), timeout.Token);
            Assert.True(participantJoined.GetProperty("hasJoined").GetBoolean());

            using var answered = await AnswerAsync(participant, liveQuestionId, 1);
            Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
            var trainerAfterAnswer = await ReadUntilAsync(trainerUpdates, payload =>
                payload.GetProperty("activeSessionId").ValueKind != JsonValueKind.Null
                && payload.GetProperty("currentQuestion").GetProperty("distribution").GetProperty("answeredCount").GetInt32() == 1,
                timeout.Token);
            Assert.Equal(
                [0, 1, 0],
                trainerAfterAnswer.GetProperty("currentQuestion").GetProperty("distribution").GetProperty("optionCounts")
                    .EnumerateArray().Select(item => item.GetInt32()).ToList());

            using var closed = await CloseAsync(admin);
            Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
            var participantClosed = await ReadUntilAsync(participantUpdates, payload =>
                payload.GetProperty("activeSessionId").ValueKind != JsonValueKind.Null
                && !payload.GetProperty("currentQuestion").GetProperty("isOpen").GetBoolean(), timeout.Token);
            Assert.Equal("B", participantClosed.GetProperty("currentQuestion").GetProperty("correctAnswer").GetString());
            Assert.True(participantClosed.GetProperty("myAnswerCorrect").GetBoolean());
        }
        finally
        {
            await participantConnection.StopAsync();
            await trainerConnection.StopAsync();
        }
    }

    [Fact]
    public async Task ParticipantCannotSeeOtherParticipantsAnswers()
    {
        var admin = await CreateAdminAtNowAsync();
        var questionId = await AddQuestionAsync(admin, "Gizlilik sorusu", "B", 20);
        var (first, _) = await CreateParticipantWithHandlerAsync(admin, "quiz-live-priv-one", "Ayşe Yılmaz");
        var (second, _) = await CreateParticipantWithHandlerAsync(admin, "quiz-live-priv-two", "Mehmet Kaya");

        using var started = await StartQuizAsync(admin, [questionId]);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var startedView = await ReadBodyAsync(started);
        var liveQuestionId = startedView.GetProperty("currentQuestion").GetProperty("question").GetProperty("id").GetGuid();

        using var joinOne = await JoinAsync(first);
        using var joinTwo = await JoinAsync(second);
        Assert.Equal(HttpStatusCode.OK, joinOne.StatusCode);
        Assert.Equal(HttpStatusCode.OK, joinTwo.StatusCode);
        using var answerOne = await AnswerAsync(first, liveQuestionId, 1);
        using var answerTwo = await AnswerAsync(second, liveQuestionId, 0);
        Assert.Equal(HttpStatusCode.OK, answerOne.StatusCode);
        Assert.Equal(HttpStatusCode.OK, answerTwo.StatusCode);

        using var secondCurrent = await second.GetAsync(ParticipantCurrentUrl);
        Assert.Equal(HttpStatusCode.OK, secondCurrent.StatusCode);
        var secondBody = await secondCurrent.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Ayşe Yılmaz", secondBody);
        Assert.DoesNotContain("distribution", secondBody);
        Assert.DoesNotContain("optionCounts", secondBody);
        using var secondJson = JsonDocument.Parse(secondBody);
        Assert.Equal(0, secondJson.RootElement.GetProperty("myAnswerOptionIndex").GetInt32());
        Assert.Equal(JsonValueKind.Null, secondJson.RootElement.GetProperty("myAnswerCorrect").ValueKind);

        using var closed = await CloseAsync(admin);
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        using var secondClosed = await second.GetAsync(ParticipantCurrentUrl);
        var secondClosedBody = await secondClosed.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Ayşe Yılmaz", secondClosedBody);
        using var secondClosedJson = JsonDocument.Parse(secondClosedBody);
        Assert.False(secondClosedJson.RootElement.GetProperty("myAnswerCorrect").GetBoolean());

        using var ended = await EndAsync(admin);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        using var secondFinished = await second.GetAsync(ParticipantCurrentUrl);
        var secondFinishedBody = await secondFinished.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Ayşe Yılmaz", secondFinishedBody);
        Assert.DoesNotContain("participants", secondFinishedBody);
        using var secondFinishedJson = JsonDocument.Parse(secondFinishedBody);
        Assert.Equal(0, secondFinishedJson.RootElement.GetProperty("lastFinished").GetProperty("correctCount").GetInt32());

        var trainerCurrent = await ReadTrainerCurrentAsync(admin);
        Assert.Equal(2, trainerCurrent.GetProperty("lastEnded").GetProperty("participants").GetArrayLength());
    }

    private static async Task<T> ReadUntilAsync<T>(
        Channel<T> channel,
        Func<T, bool> predicate,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var item = await channel.Reader.ReadAsync(cancellationToken);
            if (predicate(item))
            {
                return item;
            }
        }
    }
}
