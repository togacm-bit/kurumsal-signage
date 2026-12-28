using KurumsalSignage.Application.Quiz.Abstractions;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Training.Abstractions;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Quiz;
using KurumsalSignage.Domain.Signage;
using KurumsalSignage.Domain.Training;

namespace KurumsalSignage.UnitTests.Signage;

public sealed class SignageBroadcastServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

    private static QuizLiveQuestionSnapshot Snapshot(string text, int durationSeconds = 20, int correctIndex = 1) =>
        new(Guid.CreateVersion7(), text, ["Birinci", "İkinci", "Üçüncü"], correctIndex, durationSeconds);

    [Fact]
    public async Task GetCurrentAsync_OpenQuiz_ExposesQuestionWithoutCorrectAnswer()
    {
        var clock = new FixedClock(Now.AddSeconds(5));
        var session = QuizLiveSession.Start([Snapshot("İlk soru", 20), Snapshot("İkinci soru", 30)], Now);
        var quiz = new FakeQuizRepository { Active = session };
        var training = new FakeTrainingRepository();
        var service = new SignageBroadcastService(training, quiz, clock);

        var result = await service.GetCurrentAsync(UserRole.Viewer, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Null(result!.Training);
        Assert.NotNull(result.Quiz);
        var question = result.Quiz!.CurrentQuestion;
        Assert.NotNull(question);
        Assert.Equal(session.Id, result.Quiz.SessionId);
        Assert.Equal(1, question!.Order);
        Assert.Equal(2, question.TotalQuestions);
        Assert.Equal("İlk soru", question.Text);
        Assert.Equal(["Birinci", "İkinci", "Üçüncü"], question.Options);
        Assert.True(question.IsOpen);
        Assert.Equal(15, question.RemainingSeconds);
        Assert.Null(question.CorrectAnswer);
    }

    [Fact]
    public async Task GetCurrentAsync_ClosedQuiz_ExposesCorrectAnswerAndZeroRemaining()
    {
        var clock = new FixedClock(Now.AddSeconds(21));
        var session = QuizLiveSession.Start([Snapshot("İlk soru", 20, correctIndex: 1)], Now);
        var quiz = new FakeQuizRepository { Active = session };
        var service = new SignageBroadcastService(new FakeTrainingRepository(), quiz, clock);

        // Süre dolmuş ama açıkça kapatılmamış: okuma anında kapalı kabul edilir (0011).
        var expired = await service.GetCurrentAsync(UserRole.Viewer, CancellationToken.None);

        var expiredQuestion = expired!.Quiz!.CurrentQuestion!;
        Assert.False(expiredQuestion.IsOpen);
        Assert.Equal(0, expiredQuestion.RemainingSeconds);
        Assert.Equal("B", expiredQuestion.CorrectAnswer);

        // Erken kapatma da aynı kuralı uygular.
        clock.Set(Now.AddSeconds(4));
        session.CloseQuestion(Now.AddSeconds(4));
        var closed = await service.GetCurrentAsync(UserRole.Viewer, CancellationToken.None);

        var closedQuestion = closed!.Quiz!.CurrentQuestion!;
        Assert.False(closedQuestion.IsOpen);
        Assert.Equal(0, closedQuestion.RemainingSeconds);
        Assert.Equal("B", closedQuestion.CorrectAnswer);
    }

    [Fact]
    public async Task GetCurrentAsync_ActiveTraining_UsesCatalogOrderAndOmitsEmptyDescription()
    {
        var clock = new FixedClock(Now);
        var session = TrainingSession.Start(
            "Yangın güvenliği",
            null,
            ["ppe", "fire-extinguisher"],
            Now.AddMinutes(-5));
        var training = new FakeTrainingRepository { Active = session };
        var service = new SignageBroadcastService(training, new FakeQuizRepository(), clock);

        var result = await service.GetCurrentAsync(UserRole.Viewer, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Null(result!.Quiz);
        var view = result.Training;
        Assert.NotNull(view);
        Assert.Equal(session.Id, view!.Id);
        Assert.Equal("Yangın güvenliği", view.Title);
        Assert.Null(view.Description);
        Assert.Equal(["Yangın söndürücü", "Kişisel koruyucu donanım (KKD)"], view.EquipmentNames);
        Assert.Equal(Now.AddMinutes(-5), view.StartedAtUtc);
    }

    [Fact]
    public async Task GetCurrentAsync_NoActiveBroadcast_ReturnsNull()
    {
        var service = new SignageBroadcastService(
            new FakeTrainingRepository(),
            new FakeQuizRepository(),
            new FixedClock(Now));

        var result = await service.GetCurrentAsync(UserRole.Viewer, CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetCurrentAsync_IsReadOnly_NoWrites()
    {
        var clock = new FixedClock(Now);
        var session = QuizLiveSession.Start([Snapshot("İlk soru")], Now);
        var quiz = new FakeQuizRepository { Active = session };
        var training = new FakeTrainingRepository
        {
            Active = TrainingSession.Start("Konu", "Açıklama", ["forklift"], Now)
        };
        var service = new SignageBroadcastService(training, quiz, clock);

        var result = await service.GetCurrentAsync(UserRole.Viewer, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(0, quiz.WriteCalls);
        Assert.Equal(0, training.WriteCalls);
    }

    private static TrainingSession PresentationSession()
    {
        var imageId = Guid.CreateVersion7();
        return TrainingSession.Start(
            "Sunumlu eğitim",
            null,
            ["forklift"],
            [
                new TrainingPresentationSeed(
                    Guid.CreateVersion7(), SignageContentType.Text, "Giriş", "Gövde", null),
                new TrainingPresentationSeed(
                    imageId, SignageContentType.Image, "Uyarı levhası", null, null, "stored.png", "image/png", 128)
            ],
            Now);
    }

    [Theory]
    [InlineData(UserRole.Viewer)]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.SafetySpecialist)]
    public async Task GetCurrentAsync_ActiveTrainingWithPresentation_ExposesCurrentItemForNonParticipants(
        UserRole role)
    {
        var training = new FakeTrainingRepository { Active = PresentationSession() };
        var service = new SignageBroadcastService(training, new FakeQuizRepository(), new FixedClock(Now));

        var result = await service.GetCurrentAsync(role, CancellationToken.None);

        var presentation = result!.Training!.Presentation;
        Assert.NotNull(presentation);
        Assert.Equal(1, presentation!.Position);
        Assert.Equal(2, presentation.Total);
        Assert.Equal(SignageContentType.Text, presentation.Type);
        Assert.Equal("Giriş", presentation.Title);
        Assert.Equal("Gövde", presentation.Body);
        Assert.Null(presentation.Url);
        Assert.Null(presentation.MediaUrl);
    }

    [Fact]
    public async Task GetCurrentAsync_ParticipantRole_OmitsTrainingPresentation()
    {
        var training = new FakeTrainingRepository { Active = PresentationSession() };
        var service = new SignageBroadcastService(training, new FakeQuizRepository(), new FixedClock(Now));

        var result = await service.GetCurrentAsync(UserRole.Participant, CancellationToken.None);

        // Katılımcı, katılmamış olsa bile /api/signage/screen'den sunum içeriğini görmez (R-4, AC-6).
        Assert.NotNull(result!.Training);
        Assert.Null(result.Training!.Presentation);
        Assert.Equal("Sunumlu eğitim", result.Training.Title);
    }

    [Fact]
    public async Task GetCurrentAsync_EmptyPresentation_Keeps0014TrainingView()
    {
        var training = new FakeTrainingRepository
        {
            Active = TrainingSession.Start("Sunumsuz", null, ["forklift"], Now)
        };
        var service = new SignageBroadcastService(training, new FakeQuizRepository(), new FixedClock(Now));

        var result = await service.GetCurrentAsync(UserRole.Viewer, CancellationToken.None);

        Assert.Null(result!.Training!.Presentation);
    }

    private sealed class FixedClock : TimeProvider
    {
        private DateTimeOffset _now;

        public FixedClock(DateTimeOffset now) => _now = now;

        public void Set(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class FakeQuizRepository : IQuizLiveSessionRepository
    {
        public QuizLiveSession? Active { get; init; }

        public int WriteCalls { get; private set; }

        public Task<QuizLiveSession?> FindActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Active is { IsActive: true } ? Active : null);

        public Task<QuizLiveSession?> FindLastEndedAsync(CancellationToken cancellationToken) =>
            Task.FromResult<QuizLiveSession?>(null);

        public Task<QuizLiveSession?> FindLastEndedForUserAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<QuizLiveSession?>(null);

        public Task<QuizLiveParticipation?> FindParticipationAsync(
            Guid sessionId,
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult<QuizLiveParticipation?>(null);

        public Task<IReadOnlyList<QuizLiveParticipation>> ListParticipationsAsync(
            Guid sessionId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<QuizLiveParticipation>>([]);

        public Task<IReadOnlyList<QuizLiveAnswer>> ListAnswersAsync(
            Guid sessionId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<QuizLiveAnswer>>([]);

        public Task<QuizLiveAnswer?> FindAnswerAsync(
            Guid questionId,
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult<QuizLiveAnswer?>(null);

        public void AddSession(QuizLiveSession session) => WriteCalls += 1;

        public void AddParticipation(QuizLiveParticipation participation) => WriteCalls += 1;

        public void AddAnswer(QuizLiveAnswer answer) => WriteCalls += 1;

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            WriteCalls += 1;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeTrainingRepository : ITrainingSessionRepository
    {
        public TrainingSession? Active { get; init; }

        public int WriteCalls { get; private set; }

        public Task<TrainingSession?> FindActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Active is { IsActive: true } ? Active : null);

        public Task<TrainingSession?> FindLastEndedAsync(CancellationToken cancellationToken) =>
            Task.FromResult<TrainingSession?>(null);

        public Task<TrainingSession?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<TrainingSession?>(null);

        public Task<IReadOnlyList<TrainingParticipation>> ListParticipationsAsync(
            Guid sessionId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TrainingParticipation>>([]);

        public Task<TrainingParticipation?> FindParticipationAsync(
            Guid sessionId,
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult<TrainingParticipation?>(null);

        public Task<(TrainingSession Session, TrainingParticipation Participation)?> FindLastEndedForUserAsync(
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult<(TrainingSession, TrainingParticipation)?>(null);

        public void AddSession(TrainingSession session) => WriteCalls += 1;

        public void AddParticipation(TrainingParticipation participation) => WriteCalls += 1;

        public Task<IReadOnlyList<TrainingFloorParticipant>> ListFloorAsync(Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TrainingFloorParticipant>>([]);

        public Task<TrainingFloorParticipant?> FindFloorAsync(Guid sessionId, Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<TrainingFloorParticipant?>(null);

        public void AddFloor(TrainingFloorParticipant floor) => WriteCalls += 1;

        public void RemoveFloor(TrainingFloorParticipant floor) => WriteCalls += 1;

        public Task<IReadOnlyList<TrainingMediaCleanupJob>> ListCleanupJobsAsync(int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TrainingMediaCleanupJob>>([]);

        public void AddCleanupJob(TrainingMediaCleanupJob job) => WriteCalls += 1;

        public void RemoveCleanupJob(TrainingMediaCleanupJob job) => WriteCalls += 1;

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            WriteCalls += 1;
            return Task.CompletedTask;
        }
    }
}
