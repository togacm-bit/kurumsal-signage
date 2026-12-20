using KurumsalSignage.Application.Quiz.Abstractions;
using KurumsalSignage.Application.Training.Abstractions;
using KurumsalSignage.Domain.Training;

namespace KurumsalSignage.Application.Signage;

/// <summary>
/// Signage ekranı için canlı yayın görünümü (spec 0014 R-1..R-3): aktif canlı sınavı ve aktif
/// canlı eğitimi salt-okunur projekte eder. Training/Quiz modüllerinin Application sözleşmelerini
/// kullanır (tablo erişimi ve yazma yok); katılımcı/cevap verisi taşımaz; audit/consent yazmaz.
/// </summary>
public sealed class SignageBroadcastService
{
    private readonly ITrainingSessionRepository _trainingRepository;
    private readonly IQuizLiveSessionRepository _quizRepository;
    private readonly TimeProvider _clock;

    public SignageBroadcastService(
        ITrainingSessionRepository trainingRepository,
        IQuizLiveSessionRepository quizRepository,
        TimeProvider clock)
    {
        _trainingRepository = trainingRepository;
        _quizRepository = quizRepository;
        _clock = clock;
    }

    public async Task<SignageBroadcast?> GetCurrentAsync(CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow().ToUniversalTime();
        var quiz = await BuildQuizAsync(now, cancellationToken);
        var training = await BuildTrainingAsync(cancellationToken);
        return quiz is null && training is null
            ? null
            : new SignageBroadcast(quiz, training);
    }

    private async Task<SignageBroadcastQuiz?> BuildQuizAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var session = await _quizRepository.FindActiveAsync(cancellationToken);
        if (session is null)
        {
            return null;
        }

        var current = session.CurrentQuestion;
        if (current is null)
        {
            return new SignageBroadcastQuiz(session.Id, session.StartedAtUtc, null);
        }

        var isOpen = current.IsOpenAt(now);
        var question = new SignageBroadcastQuestion(
            current.Id,
            current.Order,
            session.Questions.Count,
            current.Text,
            current.OptionTexts,
            isOpen,
            current.DurationSeconds,
            current.RemainingSeconds(now),
            isOpen ? null : current.CorrectAnswerLetter);

        return new SignageBroadcastQuiz(session.Id, session.StartedAtUtc, question);
    }

    private async Task<SignageBroadcastTraining?> BuildTrainingAsync(CancellationToken cancellationToken)
    {
        var session = await _trainingRepository.FindActiveAsync(cancellationToken);
        if (session is null)
        {
            return null;
        }

        var equipmentIds = session.EquipmentIds;
        var equipmentNames = TrainingEquipmentCatalog.All
            .Where(equipment => equipmentIds.Contains(equipment.Id))
            .Select(equipment => equipment.Name)
            .ToList();

        return new SignageBroadcastTraining(
            session.Id,
            session.Title,
            session.Description,
            equipmentNames,
            session.StartedAtUtc);
    }
}
