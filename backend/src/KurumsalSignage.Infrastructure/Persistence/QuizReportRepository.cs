using KurumsalSignage.Application.Reporting.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace KurumsalSignage.Infrastructure.Persistence;

/// <summary>
/// Reporting modülünün quiz tabloları üzerindeki salt-okunur projeksiyonu (spec 0012 R-1..R-3).
/// Yalnız <c>AsNoTracking</c> okuma yapar; quiz verisine yazmaz.
/// </summary>
public sealed class QuizReportRepository : IQuizReportRepository
{
    private readonly SignageDbContext _db;

    public QuizReportRepository(SignageDbContext db) => _db = db;

    public async Task<IReadOnlyList<QuizReportSummaryRow>> ListEndedAsync(
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
        {
            return [];
        }

        var rows = await _db.QuizLiveSessions
            .AsNoTracking()
            .Where(session => session.EndedAtUtc != null)
            .OrderByDescending(session => session.EndedAtUtc)
            .ThenByDescending(session => session.StartedAtUtc)
            .ThenBy(session => session.Id)
            .Take(limit)
            .Select(session => new
            {
                session.Id,
                session.StartedAtUtc,
                EndedAtUtc = session.EndedAtUtc!.Value,
                QuestionCount = session.Questions.Count,
                ParticipantCount = _db.QuizLiveParticipations.Count(
                    participation => participation.SessionId == session.Id),
                TotalCorrect = _db.QuizLiveAnswers.Count(
                    answer => answer.SessionId == session.Id && answer.IsCorrect)
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new QuizReportSummaryRow(
                row.Id,
                row.StartedAtUtc,
                row.EndedAtUtc,
                row.QuestionCount,
                row.ParticipantCount,
                row.TotalCorrect))
            .ToList();
    }

    public async Task<QuizReportDetailRow?> FindEndedDetailAsync(
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var session = await _db.QuizLiveSessions
            .AsNoTracking()
            .Include(item => item.Questions)
            .ThenInclude(question => question.Options)
            .FirstOrDefaultAsync(
                item => item.Id == sessionId && item.EndedAtUtc != null,
                cancellationToken);
        if (session is null)
        {
            return null;
        }

        var participations = await _db.QuizLiveParticipations
            .AsNoTracking()
            .Where(participation => participation.SessionId == sessionId)
            .ToListAsync(cancellationToken);
        var answers = await _db.QuizLiveAnswers
            .AsNoTracking()
            .Where(answer => answer.SessionId == sessionId)
            .ToListAsync(cancellationToken);

        return new QuizReportDetailRow(
            session.Id,
            session.StartedAtUtc,
            session.EndedAtUtc!.Value,
            session.Questions.ToList(),
            participations,
            answers);
    }
}
