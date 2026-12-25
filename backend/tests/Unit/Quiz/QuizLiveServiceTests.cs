using KurumsalSignage.Application.Quiz;
using KurumsalSignage.Application.Quiz.Abstractions;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Quiz;

namespace KurumsalSignage.UnitTests.Quiz;

public sealed class QuizLiveServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    private static readonly QuizLiveActor Admin = new(Guid.CreateVersion7(), "Sistem Yöneticisi", UserRole.Admin);
    private static readonly QuizLiveActor Specialist = new(Guid.CreateVersion7(), "İSG Sorumlusu", UserRole.SafetySpecialist);
    private static readonly QuizLiveActor ParticipantOne = new(Guid.CreateVersion7(), "Ayşe Yılmaz", UserRole.Participant);
    private static readonly QuizLiveActor ParticipantTwo = new(Guid.CreateVersion7(), "Mehmet Kaya", UserRole.Participant);
    private static readonly QuizLiveActor Viewer = new(Guid.CreateVersion7(), "Ekran", UserRole.Viewer);

    private static QuizQuestion Question(string text, string correctLetter = "B", int duration = 20) =>
        QuizQuestion.Create(
            text,
            ["Birinci", "İkinci", "Üçüncü"],
            QuizQuestion.TryParseAnswerLetter(correctLetter, out var index) ? index : 0,
            duration,
            Now);

    private static (QuizLiveService Service, FakeQuizLiveSessionRepository Live, RecordingNotifier Notifier, FakeQuizQuestionRepository Bank, FixedClock Clock)
        CreateService(params QuizQuestion[] questions)
    {
        var clock = new FixedClock(Now);
        var live = new FakeQuizLiveSessionRepository();
        var notifier = new RecordingNotifier();
        var bank = new FakeQuizQuestionRepository(questions);
        return (new QuizLiveService(live, bank, notifier, clock), live, notifier, bank, clock);
    }

    [Fact]
    public async Task StartAsync_ValidatesSelectionAndSnapshotsQuestions()
    {
        var first = Question("İlk soru", "B", 20);
        var second = Question("İkinci soru", "A", 30);
        var otherQuestions = Enumerable.Range(0, 50).Select(index => Question($"Ek {index}")).ToList();
        var (service, live, notifier, _, _) = CreateService([first, second, .. otherQuestions]);

        var empty = await service.StartAsync(Admin, new QuizLiveStartRequest([]), CancellationToken.None);
        Assert.False(empty.Succeeded);
        Assert.Equal("quiz_live_empty_selection", empty.Error!.Code);

        var nullRequest = await service.StartAsync(Admin, null, CancellationToken.None);
        Assert.False(nullRequest.Succeeded);
        Assert.Equal("quiz_live_empty_selection", nullRequest.Error!.Code);

        var tooManyIds = otherQuestions.Select(question => question.Id).Append(first.Id).Append(second.Id).ToList();
        Assert.Equal(52, tooManyIds.Count);
        var tooMany = await service.StartAsync(Admin, new QuizLiveStartRequest(tooManyIds), CancellationToken.None);
        Assert.False(tooMany.Succeeded);
        Assert.Equal("quiz_live_too_many_questions", tooMany.Error!.Code);

        var duplicate = await service.StartAsync(
            Admin,
            new QuizLiveStartRequest([first.Id, first.Id]),
            CancellationToken.None);
        Assert.False(duplicate.Succeeded);
        Assert.Equal("quiz_live_duplicate_question", duplicate.Error!.Code);

        var missing = await service.StartAsync(
            Admin,
            new QuizLiveStartRequest([first.Id, Guid.CreateVersion7()]),
            CancellationToken.None);
        Assert.False(missing.Succeeded);
        Assert.Equal("quiz_live_question_not_found", missing.Error!.Code);
        Assert.Empty(live.Sessions);

        var started = await service.StartAsync(
            Specialist,
            new QuizLiveStartRequest([second.Id, first.Id]),
            CancellationToken.None);
        Assert.True(started.Succeeded);
        var view = started.Value!;
        Assert.NotNull(view.ActiveSessionId);
        var session = Assert.Single(live.Sessions);
        Assert.Equal(["İkinci soru", "İlk soru"], session.Questions.Select(question => question.Text).ToList());
        Assert.Equal(1, view.CurrentQuestion!.Question.Order);
        Assert.Equal("İkinci soru", view.CurrentQuestion.Question.Text);
        Assert.Equal(0, view.CurrentQuestion.Distribution.TotalParticipants);
        Assert.Equal([0, 0, 0], view.CurrentQuestion.Distribution.OptionCounts);
        Assert.Single(notifier.PublicViews);
        Assert.Single(notifier.TrainerViews);

        // Snapshot: bankadaki sonraki değişiklik aktif sınavı etkilemez.
        second.Update("Değişen metin", ["X", "Y"], 0, 10, Now.AddMinutes(1));
        Assert.Equal("İkinci soru", session.Questions[0].Text);

        var secondStart = await service.StartAsync(
            Admin,
            new QuizLiveStartRequest([first.Id]),
            CancellationToken.None);
        Assert.False(secondStart.Succeeded);
        Assert.Equal("quiz_live_already_active", secondStart.Error!.Code);
        Assert.Equal("Zaten aktif bir canlı sınav var.", secondStart.Error.Message);
        Assert.Single(live.Sessions);
    }

    [Fact]
    public async Task RoleGates_RejectNonManagersAndNonParticipants()
    {
        var question = Question("Yetki sorusu");
        var (service, _, _, _, _) = CreateService(question);

        foreach (var nonManager in new[] { Viewer, ParticipantOne })
        {
            Assert.Equal("forbidden", (await service.GetTrainerCurrentAsync(nonManager, CancellationToken.None)).Error!.Code);
            Assert.Equal("forbidden", (await service.StartAsync(nonManager, new QuizLiveStartRequest([question.Id]), CancellationToken.None)).Error!.Code);
            Assert.Equal("forbidden", (await service.CloseQuestionAsync(nonManager, CancellationToken.None)).Error!.Code);
            Assert.Equal("forbidden", (await service.OpenNextAsync(nonManager, CancellationToken.None)).Error!.Code);
            Assert.Equal("forbidden", (await service.EndAsync(nonManager, CancellationToken.None)).Error!.Code);
        }

        foreach (var manager in new[] { Admin, Specialist })
        {
            Assert.True((await service.GetTrainerCurrentAsync(manager, CancellationToken.None)).Succeeded);
            Assert.Equal("forbidden", (await service.GetParticipantCurrentAsync(manager, CancellationToken.None)).Error!.Code);
            Assert.Equal("forbidden", (await service.JoinAsync(manager, CancellationToken.None)).Error!.Code);
            Assert.Equal("forbidden", (await service.SubmitAnswerAsync(manager, new QuizLiveAnswerRequest(Guid.CreateVersion7(), 0), CancellationToken.None)).Error!.Code);
        }

        var participantCurrent = await service.GetParticipantCurrentAsync(ParticipantOne, CancellationToken.None);
        Assert.True(participantCurrent.Succeeded);
        Assert.Null(participantCurrent.Value!.ActiveSessionId);
        Assert.Null(participantCurrent.Value.LastFinished);

        var trainerCurrent = await service.GetTrainerCurrentAsync(Admin, CancellationToken.None);
        Assert.True(trainerCurrent.Succeeded);
    }

    [Fact]
    public async Task AnswerRules_RejectDuplicateLateUnjoinedAndClosed()
    {
        var question = Question("Süreli soru", "B", 10);
        var (service, live, notifier, _, clock) = CreateService(question);

        var started = await service.StartAsync(Admin, new QuizLiveStartRequest([question.Id]), CancellationToken.None);
        Assert.True(started.Succeeded);
        var session = Assert.Single(live.Sessions);
        var questionId = session.Questions[0].Id;

        var notJoined = await service.SubmitAnswerAsync(
            ParticipantOne,
            new QuizLiveAnswerRequest(questionId, 1),
            CancellationToken.None);
        Assert.False(notJoined.Succeeded);
        Assert.Equal("quiz_live_not_joined", notJoined.Error!.Code);

        var joined = await service.JoinAsync(ParticipantOne, CancellationToken.None);
        Assert.True(joined.Succeeded);
        Assert.True(joined.Value!.HasJoined);
        Assert.True(joined.Value.CurrentQuestion!.IsOpen);
        Assert.Equal(10, joined.Value.CurrentQuestion.RemainingSeconds);

        // İkinci katılım idempotenttir; yeni katılım satırı oluşmaz.
        var joinedAgain = await service.JoinAsync(ParticipantOne, CancellationToken.None);
        Assert.True(joinedAgain.Succeeded);
        Assert.Single(live.Participations);

        var wrongQuestion = await service.SubmitAnswerAsync(
            ParticipantOne,
            new QuizLiveAnswerRequest(Guid.CreateVersion7(), 1),
            CancellationToken.None);
        Assert.Equal("quiz_live_question_closed", wrongQuestion.Error!.Code);

        var invalidOption = await service.SubmitAnswerAsync(
            ParticipantOne,
            new QuizLiveAnswerRequest(questionId, 9),
            CancellationToken.None);
        Assert.Equal("quiz_live_invalid_option", invalidOption.Error!.Code);

        var nullRequest = await service.SubmitAnswerAsync(ParticipantOne, null, CancellationToken.None);
        Assert.Equal("quiz_live_invalid_request", nullRequest.Error!.Code);

        clock.Now = Now.AddSeconds(2);
        var answered = await service.SubmitAnswerAsync(
            ParticipantOne,
            new QuizLiveAnswerRequest(questionId, 1),
            CancellationToken.None);
        Assert.True(answered.Succeeded);
        Assert.Equal(1, answered.Value!.MyAnswerOptionIndex);
        Assert.Null(answered.Value.MyAnswerCorrect);
        Assert.Single(live.Answers);
        Assert.True(live.Answers[0].IsCorrect);
        Assert.Contains(notifier.ParticipantViews, entry => entry.UserId == ParticipantOne.UserId);

        var duplicate = await service.SubmitAnswerAsync(
            ParticipantOne,
            new QuizLiveAnswerRequest(questionId, 0),
            CancellationToken.None);
        Assert.False(duplicate.Succeeded);
        Assert.Equal("quiz_live_already_answered", duplicate.Error!.Code);
        Assert.Single(live.Answers);

        var joinedTwo = await service.JoinAsync(ParticipantTwo, CancellationToken.None);
        Assert.True(joinedTwo.Succeeded);
        clock.Now = Now.AddSeconds(10);
        var late = await service.SubmitAnswerAsync(
            ParticipantTwo,
            new QuizLiveAnswerRequest(questionId, 1),
            CancellationToken.None);
        Assert.False(late.Succeeded);
        Assert.Equal("quiz_live_question_closed", late.Error!.Code);
        Assert.Single(live.Answers);

        // Süre dolmuş olsa da eğitmen soruyu kapatabilir; sonraki soru yoksa OpenNext reddedilir.
        var closed = await service.CloseQuestionAsync(Admin, CancellationToken.None);
        Assert.True(closed.Succeeded);
        Assert.False(closed.Value!.CurrentQuestion!.Question.IsOpen);
        Assert.Equal("B", closed.Value.CurrentQuestion.Question.CorrectAnswer);
        Assert.Equal("quiz_live_invalid_state", (await service.OpenNextAsync(Admin, CancellationToken.None)).Error!.Code);

        var ended = await service.EndAsync(Admin, CancellationToken.None);
        Assert.True(ended.Succeeded);
        Assert.False(session.IsActive);
        Assert.Equal(2, ended.Value!.Participants.Count);
        Assert.Equal(1, ended.Value.Participants.Single(participant => participant.UserId == ParticipantOne.UserId).CorrectCount);
        Assert.Equal(0, ended.Value.Participants.Single(participant => participant.UserId == ParticipantTwo.UserId).CorrectCount);

        var finished = await service.GetParticipantCurrentAsync(ParticipantOne, CancellationToken.None);
        Assert.True(finished.Succeeded);
        Assert.NotNull(finished.Value!.LastFinished);
        Assert.Equal(1, finished.Value.LastFinished!.CorrectCount);
        Assert.Equal(1, finished.Value.LastFinished.TotalQuestions);
    }

    [Fact]
    public async Task End_WhileAnswerInFlight_ProducesConsistentSummaryAndLastFinished()
    {
        // B-18: End ile eşzamanlı cevap, eğitmen özeti ile katılımcının lastFinished sayımını ayrıştırmamalı.
        var question = Question("Yarış sorusu", "B", 30);
        var clock = new FixedClock(Now);
        var live = new FakeQuizLiveSessionRepository();
        var publishScopes = new List<bool>();
        var notifier = new RecordingNotifier(() => publishScopes.Add(live.InSerializedScope));
        var service = new QuizLiveService(live, new FakeQuizQuestionRepository([question]), notifier, clock);
        Assert.True((await service.StartAsync(
            Admin,
            new QuizLiveStartRequest([question.Id]),
            CancellationToken.None)).Succeeded);
        Assert.True((await service.JoinAsync(ParticipantOne, CancellationToken.None)).Succeeded);
        var session = Assert.Single(live.Sessions);
        var questionId = session.Questions[0].Id;
        publishScopes.Clear();

        live.BlockAnswerSave = true;
        var answerTask = service.SubmitAnswerAsync(
            ParticipantOne,
            new QuizLiveAnswerRequest(questionId, 1),
            CancellationToken.None);
        await live.AnswerSaveEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        clock.Now = Now.AddSeconds(2);
        var endTask = service.EndAsync(Admin, CancellationToken.None);
        await Task.WhenAny(endTask, live.LockWaiterEntered.Task).WaitAsync(TimeSpan.FromSeconds(5));
        live.AnswerSaveRelease.TrySetResult();

        var ended = await endTask.WaitAsync(TimeSpan.FromSeconds(5));
        var answered = await answerTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(ended.Succeeded);
        Assert.True(answered.Succeeded);

        var finished = await service.GetParticipantCurrentAsync(ParticipantOne, CancellationToken.None);
        Assert.True(finished.Succeeded);
        var trainerCount = ended.Value!.Participants
            .Single(participant => participant.UserId == ParticipantOne.UserId)
            .CorrectCount;
        Assert.Equal(finished.Value!.LastFinished!.CorrectCount, trainerCount);

        // Bildirimler transaction/kilidi serileştiren kapsamın dışına, commit sonrasına taşınmalı.
        Assert.NotEmpty(publishScopes);
        Assert.All(publishScopes, inSerializedScope => Assert.False(inSerializedScope));
    }

    [Fact]
    public async Task ConflictExhaustedRetries_ReturnOperationConflict()
    {
        var question = Question("Çakışma sorusu");
        var repository = new AlwaysConflictingQuizLiveRepository();
        var service = new QuizLiveService(
            repository,
            new FakeQuizQuestionRepository([question]),
            new RecordingNotifier(),
            new FixedClock(Now));

        var started = await service.StartAsync(
            Admin,
            new QuizLiveStartRequest([question.Id]),
            CancellationToken.None);

        Assert.False(started.Succeeded);
        Assert.Equal("operation_conflict", started.Error!.Code);
        Assert.Equal("İşlem yoğunluğu nedeniyle tamamlanamadı, lütfen tekrar deneyin.", started.Error.Message);
        Assert.Equal(5, repository.SaveAttempts);
    }

    private sealed class FixedClock : TimeProvider
    {
        public FixedClock(DateTimeOffset now) => Now = now;

        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeQuizQuestionRepository : IQuizQuestionRepository
    {
        public FakeQuizQuestionRepository(IEnumerable<QuizQuestion> questions) =>
            Questions = questions.ToList();

        public List<QuizQuestion> Questions { get; }

        public Task<IReadOnlyList<QuizQuestion>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<QuizQuestion>>(Questions.ToList());

        public Task<QuizQuestion?> FindAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Questions.FirstOrDefault(question => question.Id == id));

        public void Add(QuizQuestion question) => Questions.Add(question);

        public void Remove(QuizQuestion question) => Questions.Remove(question);

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeQuizLiveSessionRepository : IQuizLiveSessionRepository
    {
        public List<QuizLiveSession> Sessions { get; } = [];

        public List<QuizLiveParticipation> Participations { get; } = [];

        public List<QuizLiveAnswer> Answers { get; } = [];

        public bool BlockAnswerSave { get; set; }

        public TaskCompletionSource AnswerSaveEntered { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource AnswerSaveRelease { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource LockWaiterEntered { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool InSerializedScope => _inSerializedScope.Value;

        private readonly object _lockSync = new();
        private readonly Queue<TaskCompletionSource> _lockWaiters = new();
        // Async akışa bağlı kapsam: eşzamanlı End kapsam açsa bile SubmitAnswer'ın commit-sonrası
        // publish'i kendi akışında false görür (B-18 fix-2).
        private readonly AsyncLocal<bool> _inSerializedScope = new();
        private bool _writeLocked;
        private QuizLiveAnswer? _pendingAnswer;

        public async Task<T> ExecuteSerializedAsync<T>(
            Func<Task<T>> operation,
            CancellationToken cancellationToken)
        {
            await AcquireWriteLockAsync(cancellationToken);
            _inSerializedScope.Value = true;
            try
            {
                return await operation();
            }
            finally
            {
                _inSerializedScope.Value = false;
                ReleaseWriteLock();
            }
        }

        private async Task AcquireWriteLockAsync(CancellationToken cancellationToken)
        {
            Task waitTask;
            lock (_lockSync)
            {
                if (!_writeLocked)
                {
                    _writeLocked = true;
                    return;
                }

                var waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _lockWaiters.Enqueue(waiter);
                LockWaiterEntered.TrySetResult();
                waitTask = waiter.Task;
            }

            await waitTask.WaitAsync(cancellationToken);
        }

        private void ReleaseWriteLock()
        {
            lock (_lockSync)
            {
                if (_lockWaiters.Count > 0)
                {
                    _lockWaiters.Dequeue().SetResult();
                    return;
                }

                _writeLocked = false;
            }
        }

        public Task<QuizLiveSession?> FindActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Sessions.FirstOrDefault(session => session.IsActive));

        public Task<QuizLiveSession?> FindLastEndedAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Sessions
                .Where(session => !session.IsActive)
                .OrderByDescending(session => session.EndedAtUtc)
                .FirstOrDefault());

        public Task<QuizLiveSession?> FindLastEndedForUserAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(Sessions
                .Where(session => !session.IsActive
                    && Participations.Any(participation =>
                        participation.SessionId == session.Id && participation.UserId == userId))
                .OrderByDescending(session => session.EndedAtUtc)
                .FirstOrDefault());

        public Task<QuizLiveParticipation?> FindParticipationAsync(
            Guid sessionId,
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Participations.FirstOrDefault(participation =>
                participation.SessionId == sessionId && participation.UserId == userId));

        public Task<IReadOnlyList<QuizLiveParticipation>> ListParticipationsAsync(
            Guid sessionId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<QuizLiveParticipation>>(Participations
                .Where(participation => participation.SessionId == sessionId)
                .ToList());

        public Task<IReadOnlyList<QuizLiveAnswer>> ListAnswersAsync(
            Guid sessionId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<QuizLiveAnswer>>(Answers
                .Where(answer => answer.SessionId == sessionId)
                .ToList());

        public Task<QuizLiveAnswer?> FindAnswerAsync(
            Guid questionId,
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Answers.FirstOrDefault(answer =>
                answer.QuestionId == questionId && answer.UserId == userId));

        public void AddSession(QuizLiveSession session) => Sessions.Add(session);

        public void AddParticipation(QuizLiveParticipation participation) => Participations.Add(participation);

        public void AddAnswer(QuizLiveAnswer answer) => _pendingAnswer = answer;

        public async Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            var pending = _pendingAnswer;
            if (pending is null)
            {
                return;
            }

            _pendingAnswer = null;
            if (BlockAnswerSave)
            {
                AnswerSaveEntered.TrySetResult();
                await AnswerSaveRelease.Task.WaitAsync(cancellationToken);
            }

            Answers.Add(pending);
        }
    }

    private sealed class AlwaysConflictingQuizLiveRepository : IQuizLiveSessionRepository
    {
        public int SaveAttempts { get; private set; }

        public Task<QuizLiveSession?> FindActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult<QuizLiveSession?>(null);

        public Task<QuizLiveSession?> FindLastEndedAsync(CancellationToken cancellationToken) =>
            Task.FromResult<QuizLiveSession?>(null);

        public Task<QuizLiveSession?> FindLastEndedForUserAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<QuizLiveSession?>(null);

        public Task<QuizLiveParticipation?> FindParticipationAsync(Guid sessionId, Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<QuizLiveParticipation?>(null);

        public Task<IReadOnlyList<QuizLiveParticipation>> ListParticipationsAsync(Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<QuizLiveParticipation>>([]);

        public Task<IReadOnlyList<QuizLiveAnswer>> ListAnswersAsync(Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<QuizLiveAnswer>>([]);

        public Task<QuizLiveAnswer?> FindAnswerAsync(Guid questionId, Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<QuizLiveAnswer?>(null);

        public void AddSession(QuizLiveSession session)
        {
        }

        public void AddParticipation(QuizLiveParticipation participation)
        {
        }

        public void AddAnswer(QuizLiveAnswer answer)
        {
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveAttempts += 1;
            throw new SignageConflictException("Canlı sınav kaydı çakıştı.");
        }

        public Task<T> ExecuteSerializedAsync<T>(
            Func<Task<T>> operation,
            CancellationToken cancellationToken) => operation();
    }

    private sealed class RecordingNotifier : IQuizLiveNotifier
    {
        private readonly Action? _onPublish;

        public RecordingNotifier(Action? onPublish = null) => _onPublish = onPublish;

        public List<QuizLivePublicView?> PublicViews { get; } = [];

        public List<QuizLiveTrainerView?> TrainerViews { get; } = [];

        public List<(Guid UserId, QuizLiveParticipantView? View)> ParticipantViews { get; } = [];

        public Task PublishPublicAsync(QuizLivePublicView? active, CancellationToken cancellationToken)
        {
            _onPublish?.Invoke();
            PublicViews.Add(active);
            return Task.CompletedTask;
        }

        public Task PublishTrainerAsync(QuizLiveTrainerView? active, CancellationToken cancellationToken)
        {
            _onPublish?.Invoke();
            TrainerViews.Add(active);
            return Task.CompletedTask;
        }

        public Task PublishParticipantAsync(Guid userId, QuizLiveParticipantView? view, CancellationToken cancellationToken)
        {
            _onPublish?.Invoke();
            ParticipantViews.Add((userId, view));
            return Task.CompletedTask;
        }
    }
}
