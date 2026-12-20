using KurumsalSignage.Application.Reporting.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace KurumsalSignage.Infrastructure.Persistence;

/// <summary>
/// Reporting modülünün eğitim tabloları üzerindeki salt-okunur projeksiyonu (spec 0013 R-1..R-2).
/// Yalnız <c>AsNoTracking</c> okuma yapar; eğitim verisine yazmaz.
/// </summary>
public sealed class TrainingReportRepository : ITrainingReportRepository
{
    private readonly SignageDbContext _db;

    public TrainingReportRepository(SignageDbContext db) => _db = db;

    public async Task<IReadOnlyList<TrainingReportSummaryRow>> ListEndedAsync(
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
        {
            return [];
        }

        var sessions = await _db.TrainingSessions
            .AsNoTracking()
            .Where(session => session.EndedAtUtc != null)
            .OrderByDescending(session => session.EndedAtUtc)
            .ThenByDescending(session => session.StartedAtUtc)
            .ThenBy(session => session.Id)
            .Take(limit)
            .Select(session => new
            {
                session.Id,
                session.Title,
                session.StartedAtUtc,
                EndedAtUtc = session.EndedAtUtc!.Value
            })
            .ToListAsync(cancellationToken);
        if (sessions.Count == 0)
        {
            return [];
        }

        var sessionIds = sessions.Select(session => session.Id).ToList();
        var participations = await _db.TrainingParticipations
            .AsNoTracking()
            .Where(participation => sessionIds.Contains(participation.SessionId))
            .ToListAsync(cancellationToken);
        var bySession = participations
            .GroupBy(participation => participation.SessionId)
            .ToDictionary(group => group.Key, group => group.ToList());

        return sessions
            .Select(session =>
            {
                var entries = bySession.TryGetValue(session.Id, out var found) ? found : [];
                var totalDuration = entries.Sum(participation => participation.DurationSeconds(session.EndedAtUtc));
                return new TrainingReportSummaryRow(
                    session.Id,
                    session.Title,
                    session.StartedAtUtc,
                    session.EndedAtUtc,
                    entries.Count,
                    totalDuration);
            })
            .ToList();
    }

    public async Task<TrainingReportDetailRow?> FindEndedDetailAsync(
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var session = await _db.TrainingSessions
            .AsNoTracking()
            .Include(item => item.Equipment)
            .FirstOrDefaultAsync(
                item => item.Id == sessionId && item.EndedAtUtc != null,
                cancellationToken);
        if (session is null)
        {
            return null;
        }

        var participations = await _db.TrainingParticipations
            .AsNoTracking()
            .Where(participation => participation.SessionId == sessionId)
            .ToListAsync(cancellationToken);

        return new TrainingReportDetailRow(
            session.Id,
            session.Title,
            session.Description,
            session.EquipmentIds,
            session.StartedAtUtc,
            session.EndedAtUtc!.Value,
            participations);
    }
}
