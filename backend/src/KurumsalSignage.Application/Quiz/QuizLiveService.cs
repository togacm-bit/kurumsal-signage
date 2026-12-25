using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Quiz.Abstractions;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Quiz;

namespace KurumsalSignage.Application.Quiz;

/// <summary>
/// Canlı sınav akışı (spec 0011 R-1..R-7). Eğitmen işlemleri <see cref="Permission.ManageQuiz"/>,
/// katılım ve cevap işlemleri yalnız <see cref="UserRole.Participant"/> ister. Süre sunucudaki
/// UTC zamana göre değerlendirilir; cevap ve katılım çakışmaları 0008 retry desenine döner.
/// </summary>
public sealed class QuizLiveService
{
    private const int MaxWriteAttempts = 5;

    private readonly IQuizLiveSessionRepository _repository;
    private readonly IQuizQuestionRepository _questionRepository;
    private readonly IQuizLiveNotifier _notifier;
    private readonly TimeProvider _clock;

    public QuizLiveService(
        IQuizLiveSessionRepository repository,
        IQuizQuestionRepository questionRepository,
        IQuizLiveNotifier notifier,
        TimeProvider clock)
    {
        _repository = repository;
        _questionRepository = questionRepository;
        _notifier = notifier;
        _clock = clock;
    }

    public async Task<ServiceResult<QuizLiveTrainerView>> GetTrainerCurrentAsync(
        QuizLiveActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsManager(actor))
        {
            return ServiceResult<QuizLiveTrainerView>.Failure(QuizLiveErrors.Forbidden());
        }

        var now = _clock.GetUtcNow().ToUniversalTime();
        var active = await _repository.FindActiveAsync(cancellationToken);
        var lastEnded = await _repository.FindLastEndedAsync(cancellationToken);
        if (active is null)
        {
            var summary = lastEnded is null ? null : await BuildSummaryAsync(lastEnded, cancellationToken);
            return ServiceResult<QuizLiveTrainerView>.Success(
                new QuizLiveTrainerView(null, null, null, summary));
        }

        var participations = await _repository.ListParticipationsAsync(active.Id, cancellationToken);
        var answers = await _repository.ListAnswersAsync(active.Id, cancellationToken);
        var lastSummary = lastEnded is null ? null : await BuildSummaryAsync(lastEnded, cancellationToken);
        return ServiceResult<QuizLiveTrainerView>.Success(
            BuildTrainerView(active, participations, answers, lastSummary, now));
    }

    public async Task<ServiceResult<QuizLiveTrainerView>> StartAsync(
        QuizLiveActor actor,
        QuizLiveStartRequest? request,
        CancellationToken cancellationToken)
    {
        if (!IsManager(actor))
        {
            return ServiceResult<QuizLiveTrainerView>.Failure(QuizLiveErrors.Forbidden());
        }

        var ids = request?.QuestionIds?.ToList() ?? [];
        if (ids.Count == 0)
        {
            return ServiceResult<QuizLiveTrainerView>.Failure(QuizLiveErrors.EmptySelection());
        }

        if (ids.Count > QuizLiveRules.MaxQuestions)
        {
            return ServiceResult<QuizLiveTrainerView>.Failure(QuizLiveErrors.TooManyQuestions());
        }

        if (ids.Distinct().Count() != ids.Count)
        {
            return ServiceResult<QuizLiveTrainerView>.Failure(QuizLiveErrors.DuplicateQuestion());
        }

        if (ids.Any(id => id == Guid.Empty))
        {
            return ServiceResult<QuizLiveTrainerView>.Failure(QuizLiveErrors.QuestionNotFound());
        }

        var bank = await _questionRepository.ListAsync(cancellationToken);
        var byId = bank.ToDictionary(question => question.Id);
        var snapshots = new List<QuizLiveQuestionSnapshot>(ids.Count);
        foreach (var id in ids)
        {
            if (!byId.TryGetValue(id, out var question))
            {
                return ServiceResult<QuizLiveTrainerView>.Failure(QuizLiveErrors.QuestionNotFound());
            }

            snapshots.Add(new QuizLiveQuestionSnapshot(
                question.Id,
                question.Text,
                question.OptionTexts,
                question.CorrectOptionIndex,
                question.DurationSeconds));
        }

        for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
        {
            try
            {
                return await _repository.ExecuteSerializedAsync(
                    async () =>
                    {
                        var existing = await _repository.FindActiveAsync(cancellationToken);
                        if (existing is not null)
                        {
                            return ServiceResult<QuizLiveTrainerView>.Failure(QuizLiveErrors.AlreadyActive());
                        }

                        var now = _clock.GetUtcNow().ToUniversalTime();
                        var session = QuizLiveSession.Start(snapshots, now);
                        _repository.AddSession(session);
                        await _repository.SaveChangesAsync(cancellationToken);
                        await PublishPublicAndTrainerAsync(session, now, cancellationToken);
                        return ServiceResult<QuizLiveTrainerView>.Success(
                            BuildTrainerView(session, [], [], null, now));
                    },
                    cancellationToken);
            }
            catch (SignageConflictException)
            {
                if (attempt == MaxWriteAttempts)
                {
                    return ServiceResult<QuizLiveTrainerView>.Failure(QuizLiveErrors.OperationConflict());
                }
            }
        }

        return ServiceResult<QuizLiveTrainerView>.Failure(QuizLiveErrors.OperationConflict());
    }

    public Task<ServiceResult<QuizLiveTrainerView>> CloseQuestionAsync(
        QuizLiveActor actor,
        CancellationToken cancellationToken) =>
        MutateActiveSessionAsync(
            actor,
            (session, now) => session.CloseQuestion(now),
            cancellationToken);

    public Task<ServiceResult<QuizLiveTrainerView>> OpenNextAsync(
        QuizLiveActor actor,
        CancellationToken cancellationToken) =>
        MutateActiveSessionAsync(
            actor,
            (session, now) => session.OpenNext(now),
            cancellationToken);

    public async Task<ServiceResult<QuizLiveTrainerSummaryView>> EndAsync(
        QuizLiveActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsManager(actor))
        {
            return ServiceResult<QuizLiveTrainerSummaryView>.Failure(QuizLiveErrors.Forbidden());
        }

        for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
        {
            try
            {
                return await _repository.ExecuteSerializedAsync(
                    async () =>
                    {
                        var active = await _repository.FindActiveAsync(cancellationToken);
                        if (active is null)
                        {
                            return ServiceResult<QuizLiveTrainerSummaryView>.Failure(QuizLiveErrors.NoActiveQuiz());
                        }

                        var now = _clock.GetUtcNow().ToUniversalTime();
                        try
                        {
                            active.End(now);
                        }
                        catch (InvalidOperationException exception)
                        {
                            return ServiceResult<QuizLiveTrainerSummaryView>.Failure(
                                QuizLiveErrors.InvalidState(exception.Message));
                        }

                        await _repository.SaveChangesAsync(cancellationToken);
                        var participations = await _repository.ListParticipationsAsync(active.Id, cancellationToken);
                        var answers = await _repository.ListAnswersAsync(active.Id, cancellationToken);
                        var summary = BuildSummary(active, participations, answers);

                        await _notifier.PublishPublicAsync(null, cancellationToken);
                        await _notifier.PublishTrainerAsync(
                            new QuizLiveTrainerView(null, null, null, summary),
                            cancellationToken);
                        foreach (var participation in participations)
                        {
                            await _notifier.PublishParticipantAsync(
                                participation.UserId,
                                BuildFinishedParticipantView(active, participation.UserId, answers),
                                cancellationToken);
                        }

                        return ServiceResult<QuizLiveTrainerSummaryView>.Success(summary);
                    },
                    cancellationToken);
            }
            catch (SignageConflictException)
            {
                if (attempt == MaxWriteAttempts)
                {
                    return ServiceResult<QuizLiveTrainerSummaryView>.Failure(QuizLiveErrors.OperationConflict());
                }
            }
        }

        return ServiceResult<QuizLiveTrainerSummaryView>.Failure(QuizLiveErrors.OperationConflict());
    }

    public async Task<ServiceResult<QuizLiveParticipantView>> GetParticipantCurrentAsync(
        QuizLiveActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsParticipant(actor))
        {
            return ServiceResult<QuizLiveParticipantView>.Failure(QuizLiveErrors.Forbidden());
        }

        var now = _clock.GetUtcNow().ToUniversalTime();
        var active = await _repository.FindActiveAsync(cancellationToken);
        if (active is not null)
        {
            var participation = await _repository.FindParticipationAsync(active.Id, actor.UserId, cancellationToken);
            if (participation is null)
            {
                return ServiceResult<QuizLiveParticipantView>.Success(
                    new QuizLiveParticipantView(active.Id, active.StartedAtUtc, false, null, null, null, null));
            }

            var answers = await _repository.ListAnswersAsync(active.Id, cancellationToken);
            return ServiceResult<QuizLiveParticipantView>.Success(
                BuildActiveParticipantView(active, actor.UserId, answers, now));
        }

        var lastEnded = await _repository.FindLastEndedForUserAsync(actor.UserId, cancellationToken);
        if (lastEnded is null)
        {
            return ServiceResult<QuizLiveParticipantView>.Success(
                new QuizLiveParticipantView(null, null, false, null, null, null, null));
        }

        var finishedAnswers = await _repository.ListAnswersAsync(lastEnded.Id, cancellationToken);
        return ServiceResult<QuizLiveParticipantView>.Success(
            BuildFinishedParticipantView(lastEnded, actor.UserId, finishedAnswers));
    }

    public async Task<ServiceResult<QuizLiveParticipantView>> JoinAsync(
        QuizLiveActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsParticipant(actor))
        {
            return ServiceResult<QuizLiveParticipantView>.Failure(QuizLiveErrors.Forbidden());
        }

        for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
        {
            try
            {
                return await _repository.ExecuteSerializedAsync(
                    async () =>
                    {
                        var active = await _repository.FindActiveAsync(cancellationToken);
                        if (active is null)
                        {
                            return ServiceResult<QuizLiveParticipantView>.Failure(QuizLiveErrors.NoActiveQuiz());
                        }

                        var now = _clock.GetUtcNow().ToUniversalTime();
                        var existing = await _repository.FindParticipationAsync(active.Id, actor.UserId, cancellationToken);
                        if (existing is not null)
                        {
                            var existingAnswers = await _repository.ListAnswersAsync(active.Id, cancellationToken);
                            return ServiceResult<QuizLiveParticipantView>.Success(
                                BuildActiveParticipantView(active, actor.UserId, existingAnswers, now));
                        }

                        var participation = QuizLiveParticipation.Create(
                            active.Id,
                            actor.UserId,
                            actor.DisplayName,
                            now);
                        _repository.AddParticipation(participation);
                        await _repository.SaveChangesAsync(cancellationToken);

                        var participations = await _repository.ListParticipationsAsync(active.Id, cancellationToken);
                        var answers = await _repository.ListAnswersAsync(active.Id, cancellationToken);
                        await _notifier.PublishTrainerAsync(
                            BuildTrainerView(active, participations, answers, null, now),
                            cancellationToken);
                        var view = BuildActiveParticipantView(active, actor.UserId, answers, now);
                        await _notifier.PublishParticipantAsync(actor.UserId, view, cancellationToken);
                        return ServiceResult<QuizLiveParticipantView>.Success(view);
                    },
                    cancellationToken);
            }
            catch (SignageConflictException)
            {
                if (attempt == MaxWriteAttempts)
                {
                    return ServiceResult<QuizLiveParticipantView>.Failure(QuizLiveErrors.OperationConflict());
                }
            }
        }

        return ServiceResult<QuizLiveParticipantView>.Failure(QuizLiveErrors.OperationConflict());
    }

    public async Task<ServiceResult<QuizLiveParticipantView>> SubmitAnswerAsync(
        QuizLiveActor actor,
        QuizLiveAnswerRequest? request,
        CancellationToken cancellationToken)
    {
        if (!IsParticipant(actor))
        {
            return ServiceResult<QuizLiveParticipantView>.Failure(QuizLiveErrors.Forbidden());
        }

        if (request is null)
        {
            return ServiceResult<QuizLiveParticipantView>.Failure(QuizLiveErrors.InvalidRequest());
        }

        for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
        {
            try
            {
                return await _repository.ExecuteSerializedAsync(
                    async () =>
                    {
                        var active = await _repository.FindActiveAsync(cancellationToken);
                        if (active is null)
                        {
                            return ServiceResult<QuizLiveParticipantView>.Failure(QuizLiveErrors.NoActiveQuiz());
                        }

                        var participation = await _repository.FindParticipationAsync(active.Id, actor.UserId, cancellationToken);
                        if (participation is null)
                        {
                            return ServiceResult<QuizLiveParticipantView>.Failure(QuizLiveErrors.NotJoined());
                        }

                        var current = active.CurrentQuestion;
                        if (current is null || current.Id != request.QuestionId)
                        {
                            return ServiceResult<QuizLiveParticipantView>.Failure(QuizLiveErrors.QuestionClosed());
                        }

                        var now = _clock.GetUtcNow().ToUniversalTime();
                        if (!active.IsQuestionOpen(now))
                        {
                            return ServiceResult<QuizLiveParticipantView>.Failure(QuizLiveErrors.QuestionClosed());
                        }

                        var existing = await _repository.FindAnswerAsync(current.Id, actor.UserId, cancellationToken);
                        if (existing is not null)
                        {
                            return ServiceResult<QuizLiveParticipantView>.Failure(QuizLiveErrors.AlreadyAnswered());
                        }

                        QuizLiveAnswer answer;
                        try
                        {
                            answer = QuizLiveAnswer.Create(current, actor.UserId, request.SelectedOptionIndex, now);
                        }
                        catch (ArgumentOutOfRangeException)
                        {
                            return ServiceResult<QuizLiveParticipantView>.Failure(QuizLiveErrors.InvalidOption());
                        }

                        _repository.AddAnswer(answer);
                        await _repository.SaveChangesAsync(cancellationToken);

                        var participations = await _repository.ListParticipationsAsync(active.Id, cancellationToken);
                        var answers = await _repository.ListAnswersAsync(active.Id, cancellationToken);
                        await _notifier.PublishTrainerAsync(
                            BuildTrainerView(active, participations, answers, null, now),
                            cancellationToken);
                        var view = BuildActiveParticipantView(active, actor.UserId, answers, now);
                        await _notifier.PublishParticipantAsync(actor.UserId, view, cancellationToken);
                        return ServiceResult<QuizLiveParticipantView>.Success(view);
                    },
                    cancellationToken);
            }
            catch (SignageConflictException)
            {
                if (attempt == MaxWriteAttempts)
                {
                    return ServiceResult<QuizLiveParticipantView>.Failure(QuizLiveErrors.OperationConflict());
                }
            }
        }

        return ServiceResult<QuizLiveParticipantView>.Failure(QuizLiveErrors.OperationConflict());
    }

    private async Task<ServiceResult<QuizLiveTrainerView>> MutateActiveSessionAsync(
        QuizLiveActor actor,
        Action<QuizLiveSession, DateTimeOffset> mutation,
        CancellationToken cancellationToken)
    {
        if (!IsManager(actor))
        {
            return ServiceResult<QuizLiveTrainerView>.Failure(QuizLiveErrors.Forbidden());
        }

        for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
        {
            try
            {
                return await _repository.ExecuteSerializedAsync(
                    async () =>
                    {
                        var active = await _repository.FindActiveAsync(cancellationToken);
                        if (active is null)
                        {
                            return ServiceResult<QuizLiveTrainerView>.Failure(QuizLiveErrors.NoActiveQuiz());
                        }

                        var now = _clock.GetUtcNow().ToUniversalTime();
                        try
                        {
                            mutation(active, now);
                        }
                        catch (InvalidOperationException exception)
                        {
                            return ServiceResult<QuizLiveTrainerView>.Failure(
                                QuizLiveErrors.InvalidState(exception.Message));
                        }

                        await _repository.SaveChangesAsync(cancellationToken);
                        await PublishPublicAndTrainerAsync(active, now, cancellationToken);
                        var participations = await _repository.ListParticipationsAsync(active.Id, cancellationToken);
                        var answers = await _repository.ListAnswersAsync(active.Id, cancellationToken);
                        foreach (var participation in participations)
                        {
                            await _notifier.PublishParticipantAsync(
                                participation.UserId,
                                BuildActiveParticipantView(active, participation.UserId, answers, now),
                                cancellationToken);
                        }

                        return ServiceResult<QuizLiveTrainerView>.Success(
                            BuildTrainerView(active, participations, answers, null, now));
                    },
                    cancellationToken);
            }
            catch (SignageConflictException)
            {
                if (attempt == MaxWriteAttempts)
                {
                    return ServiceResult<QuizLiveTrainerView>.Failure(QuizLiveErrors.OperationConflict());
                }
            }
        }

        return ServiceResult<QuizLiveTrainerView>.Failure(QuizLiveErrors.OperationConflict());
    }

    private async Task PublishPublicAndTrainerAsync(
        QuizLiveSession session,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await _notifier.PublishPublicAsync(BuildPublicView(session, now), cancellationToken);
        var participations = await _repository.ListParticipationsAsync(session.Id, cancellationToken);
        var answers = await _repository.ListAnswersAsync(session.Id, cancellationToken);
        await _notifier.PublishTrainerAsync(
            BuildTrainerView(session, participations, answers, null, now),
            cancellationToken);
    }

    private async Task<QuizLiveTrainerSummaryView> BuildSummaryAsync(
        QuizLiveSession session,
        CancellationToken cancellationToken)
    {
        var participations = await _repository.ListParticipationsAsync(session.Id, cancellationToken);
        var answers = await _repository.ListAnswersAsync(session.Id, cancellationToken);
        return BuildSummary(session, participations, answers);
    }

    private static QuizLiveTrainerSummaryView BuildSummary(
        QuizLiveSession session,
        IReadOnlyList<QuizLiveParticipation> participations,
        IReadOnlyList<QuizLiveAnswer> answers)
    {
        var totalQuestions = session.Questions.Count;
        var participants = participations
            .OrderBy(participation => participation.JoinedAtUtc)
            .ThenBy(participation => participation.DisplayName, StringComparer.Ordinal)
            .Select(participation => new QuizLiveTrainerSummaryParticipantView(
                participation.UserId,
                participation.DisplayName,
                session.CorrectCount(answers.Where(answer => answer.UserId == participation.UserId)),
                totalQuestions))
            .ToList();
        return new QuizLiveTrainerSummaryView(
            session.Id,
            session.StartedAtUtc,
            session.EndedAtUtc ?? session.StartedAtUtc,
            totalQuestions,
            participants);
    }

    private static QuizLivePublicView BuildPublicView(QuizLiveSession session, DateTimeOffset now)
    {
        var current = session.CurrentQuestion;
        return new QuizLivePublicView(
            session.Id,
            session.StartedAtUtc,
            current is null ? null : BuildQuestionView(session, current, now));
    }

    private static QuizLiveQuestionView BuildQuestionView(
        QuizLiveSession session,
        QuizLiveQuestion question,
        DateTimeOffset now)
    {
        var isOpen = question.IsOpenAt(now);
        return new QuizLiveQuestionView(
            question.Id,
            question.Order,
            session.Questions.Count,
            question.Text,
            question.OptionTexts,
            isOpen,
            question.DurationSeconds,
            question.RemainingSeconds(now),
            isOpen ? null : question.CorrectAnswerLetter);
    }

    private static QuizLiveTrainerView BuildTrainerView(
        QuizLiveSession? session,
        IReadOnlyList<QuizLiveParticipation> participations,
        IReadOnlyList<QuizLiveAnswer> answers,
        QuizLiveTrainerSummaryView? lastEnded,
        DateTimeOffset now)
    {
        if (session is null)
        {
            return new QuizLiveTrainerView(null, null, null, lastEnded);
        }

        QuizLiveTrainerQuestionView? currentView = null;
        var current = session.CurrentQuestion;
        if (current is not null)
        {
            var questionView = BuildQuestionView(session, current, now);
            var counts = new int[current.Options.Count];
            var currentAnswers = answers.Where(answer => answer.QuestionId == current.Id).ToList();
            foreach (var answer in currentAnswers)
            {
                if (answer.SelectedOptionIndex >= 0 && answer.SelectedOptionIndex < counts.Length)
                {
                    counts[answer.SelectedOptionIndex] += 1;
                }
            }

            currentView = new QuizLiveTrainerQuestionView(
                questionView,
                new QuizLiveQuestionDistributionView(
                    participations.Count,
                    currentAnswers.Select(answer => answer.UserId).Distinct().Count(),
                    counts));
        }

        return new QuizLiveTrainerView(
            session.Id,
            session.StartedAtUtc,
            currentView,
            lastEnded);
    }

    private static QuizLiveParticipantView BuildActiveParticipantView(
        QuizLiveSession session,
        Guid userId,
        IReadOnlyList<QuizLiveAnswer> answers,
        DateTimeOffset now)
    {
        var current = session.CurrentQuestion;
        if (current is null)
        {
            return new QuizLiveParticipantView(session.Id, session.StartedAtUtc, true, null, null, null, null);
        }

        var questionView = BuildQuestionView(session, current, now);
        var answer = answers.FirstOrDefault(entry => entry.QuestionId == current.Id && entry.UserId == userId);
        var answerCorrect = answer is not null && !questionView.IsOpen ? answer.IsCorrect : (bool?)null;
        return new QuizLiveParticipantView(
            session.Id,
            session.StartedAtUtc,
            true,
            questionView,
            answer?.SelectedOptionIndex,
            answerCorrect,
            null);
    }

    private static QuizLiveParticipantView BuildFinishedParticipantView(
        QuizLiveSession session,
        Guid userId,
        IReadOnlyList<QuizLiveAnswer> answers)
    {
        var result = new QuizLiveParticipantResultView(
            session.Id,
            session.StartedAtUtc,
            session.EndedAtUtc ?? session.StartedAtUtc,
            session.CorrectCount(answers.Where(answer => answer.UserId == userId)),
            session.Questions.Count);
        return new QuizLiveParticipantView(null, null, false, null, null, null, result);
    }

    private static bool IsManager(QuizLiveActor actor) =>
        RolePermissions.Has(actor.Role, Permission.ManageQuiz);

    private static bool IsParticipant(QuizLiveActor actor) =>
        actor.Role == UserRole.Participant;
}
