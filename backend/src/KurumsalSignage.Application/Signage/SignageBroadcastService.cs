using KurumsalSignage.Application.Quiz.Abstractions;
using KurumsalSignage.Application.Training;
using KurumsalSignage.Application.Training.Abstractions;
using KurumsalSignage.Domain.Identity;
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
    private readonly ITrainingMediaServer? _mediaServer;

    public SignageBroadcastService(
        ITrainingSessionRepository trainingRepository,
        IQuizLiveSessionRepository quizRepository,
        TimeProvider clock,
        ITrainingMediaServer? mediaServer = null)
    {
        _trainingRepository = trainingRepository;
        _quizRepository = quizRepository;
        _clock = clock;
        _mediaServer = mediaServer;
    }

    public async Task<SignageBroadcast?> GetCurrentAsync(UserRole actorRole, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow().ToUniversalTime();
        var quiz = await BuildQuizAsync(now, cancellationToken);
        var training = await BuildTrainingAsync(actorRole, cancellationToken);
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

    private async Task<SignageBroadcastTraining?> BuildTrainingAsync(
        UserRole actorRole,
        CancellationToken cancellationToken)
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

        // Katılımcı, katılmamış olsa bile /screen ve /api/signage/screen'den sunum içeriğini
        // göremez (spec 0018 R-4, R-6; plan 0018 A-2 — güvenli taraf kararı).
        SignageBroadcastPresentation? presentation = null;
        if (actorRole != UserRole.Participant && session.CurrentPresentationItem is { } item)
        {
            presentation = new SignageBroadcastPresentation(
                item.Position,
                session.PresentationItems.Count,
                item.Type,
                item.Title,
                item.Body,
                item.Url,
                item.MediaFileName is null
                    ? null
                    : TrainingPresentationUrls.File(session.Id, item.Position));
        }

        SignageBroadcastMedia? media = null;
        if (actorRole != UserRole.Participant
            && session.MediaChannelOpen
            && _mediaServer is { IsAvailable: true })
        {
            var now = _clock.GetUtcNow().ToUniversalTime();
            var expires = now.AddSeconds(_mediaServer.TokenTtlSeconds);
            var room = TrainingMediaRooms.Main(session.Id);
            var issued = _mediaServer.IssueToken(new TrainingMediaTokenGrant(
                room,
                $"signage-{Guid.NewGuid():N}",
                "Signage",
                false,
                true,
                [],
                false,
                now,
                expires));
            media = new SignageBroadcastMedia(_mediaServer.Url, room, issued.Token, issued.ExpiresAtUtc);
        }

        return new SignageBroadcastTraining(
            session.Id,
            session.Title,
            session.Description,
            equipmentNames,
            session.StartedAtUtc,
            presentation,
            media);
    }
}
