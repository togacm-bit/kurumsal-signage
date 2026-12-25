using KurumsalSignage.Domain.Quiz;

namespace KurumsalSignage.Application.Quiz.Abstractions;

public interface IQuizLiveSessionRepository
{
    Task<QuizLiveSession?> FindActiveAsync(CancellationToken cancellationToken);

    Task<QuizLiveSession?> FindLastEndedAsync(CancellationToken cancellationToken);

    Task<QuizLiveSession?> FindLastEndedForUserAsync(Guid userId, CancellationToken cancellationToken);

    Task<QuizLiveParticipation?> FindParticipationAsync(
        Guid sessionId,
        Guid userId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<QuizLiveParticipation>> ListParticipationsAsync(
        Guid sessionId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<QuizLiveAnswer>> ListAnswersAsync(
        Guid sessionId,
        CancellationToken cancellationToken);

    Task<QuizLiveAnswer?> FindAnswerAsync(
        Guid questionId,
        Guid userId,
        CancellationToken cancellationToken);

    void AddSession(QuizLiveSession session);

    void AddParticipation(QuizLiveParticipation participation);

    void AddAnswer(QuizLiveAnswer answer);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Canlı sınav yazma işlemlerini transaction içinde serileştirir (B-18): End, cevap, katılım
    /// ve soru geçişi aynı anda yürüyemez; çakışma durumunda transaction geri alınır.
    /// </summary>
    Task<T> ExecuteSerializedAsync<T>(
        Func<Task<T>> operation,
        CancellationToken cancellationToken);
}
