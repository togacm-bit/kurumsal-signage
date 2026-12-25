using KurumsalSignage.Application.Quiz.Abstractions;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Domain.Quiz;
using Microsoft.EntityFrameworkCore;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class QuizLiveSessionRepository : IQuizLiveSessionRepository
{
    private readonly SignageDbContext _db;

    public QuizLiveSessionRepository(SignageDbContext db) => _db = db;

    public Task<QuizLiveSession?> FindActiveAsync(CancellationToken cancellationToken) =>
        SessionsWithQuestions()
            .FirstOrDefaultAsync(session => session.EndedAtUtc == null, cancellationToken);

    public Task<QuizLiveSession?> FindLastEndedAsync(CancellationToken cancellationToken) =>
        SessionsWithQuestions()
            .Where(session => session.EndedAtUtc != null)
            .OrderByDescending(session => session.EndedAtUtc)
            .ThenByDescending(session => session.StartedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<QuizLiveSession?> FindLastEndedForUserAsync(Guid userId, CancellationToken cancellationToken) =>
        SessionsWithQuestions()
            .Where(session => session.EndedAtUtc != null
                && _db.QuizLiveParticipations.Any(participation =>
                    participation.SessionId == session.Id && participation.UserId == userId))
            .OrderByDescending(session => session.EndedAtUtc)
            .ThenByDescending(session => session.StartedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<QuizLiveParticipation?> FindParticipationAsync(
        Guid sessionId,
        Guid userId,
        CancellationToken cancellationToken) =>
        _db.QuizLiveParticipations.FirstOrDefaultAsync(
            participation => participation.SessionId == sessionId && participation.UserId == userId,
            cancellationToken);

    public async Task<IReadOnlyList<QuizLiveParticipation>> ListParticipationsAsync(
        Guid sessionId,
        CancellationToken cancellationToken) =>
        await _db.QuizLiveParticipations
            .AsNoTracking()
            .Where(participation => participation.SessionId == sessionId)
            .OrderBy(participation => participation.JoinedAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<QuizLiveAnswer>> ListAnswersAsync(
        Guid sessionId,
        CancellationToken cancellationToken) =>
        await _db.QuizLiveAnswers
            .AsNoTracking()
            .Where(answer => answer.SessionId == sessionId)
            .ToListAsync(cancellationToken);

    public Task<QuizLiveAnswer?> FindAnswerAsync(
        Guid questionId,
        Guid userId,
        CancellationToken cancellationToken) =>
        _db.QuizLiveAnswers.FirstOrDefaultAsync(
            answer => answer.QuestionId == questionId && answer.UserId == userId,
            cancellationToken);

    public void AddSession(QuizLiveSession session) => _db.QuizLiveSessions.Add(session);

    public void AddParticipation(QuizLiveParticipation participation) =>
        _db.QuizLiveParticipations.Add(participation);

    public void AddAnswer(QuizLiveAnswer answer) => _db.QuizLiveAnswers.Add(answer);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (PostgresConflict.IsConflict(exception))
        {
            _db.ChangeTracker.Clear();
            throw new SignageConflictException("Canlı sınav kaydı çakıştı.", exception);
        }
    }

    public async Task<T> ExecuteSerializedAsync<T>(
        Func<Task<T>> operation,
        CancellationToken cancellationToken)
    {
        // B-18: tek aktif sınav olduğundan tüm canlı sınav yazmaları tek advisory transaction
        // kilidiyle serileşir; End/cevap/katılım/soru geçişi birbirinin arasına giremez.
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await _db.Database
            .SqlQuery<int>($"""
                WITH lock AS (SELECT pg_advisory_xact_lock(hashtextextended({"quiz_live_write"}, 0)))
                SELECT 1 AS "Value" FROM lock
                """)
            .SingleAsync(cancellationToken);

        var result = await operation();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private IQueryable<QuizLiveSession> SessionsWithQuestions() =>
        _db.QuizLiveSessions
            .Include(session => session.Questions)
            .ThenInclude(question => question.Options);
}
