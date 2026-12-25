using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Training.Abstractions;
using KurumsalSignage.Domain.Training;
using Microsoft.EntityFrameworkCore;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class TrainingSessionRepository : ITrainingSessionRepository
{
    private readonly SignageDbContext _db;

    public TrainingSessionRepository(SignageDbContext db) => _db = db;

    public Task<TrainingSession?> FindActiveAsync(CancellationToken cancellationToken) =>
        _db.TrainingSessions
            .Include(session => session.Equipment)
            .Include(session => session.PresentationItems)
            .FirstOrDefaultAsync(session => session.EndedAtUtc == null, cancellationToken);

    public Task<TrainingSession?> FindLastEndedAsync(CancellationToken cancellationToken) =>
        _db.TrainingSessions
            .Include(session => session.Equipment)
            .Where(session => session.EndedAtUtc != null)
            .OrderByDescending(session => session.EndedAtUtc)
            .ThenByDescending(session => session.StartedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<TrainingSession?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        _db.TrainingSessions
            .Include(session => session.Equipment)
            .Include(session => session.PresentationItems)
            .FirstOrDefaultAsync(session => session.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TrainingParticipation>> ListParticipationsAsync(
        Guid sessionId,
        CancellationToken cancellationToken) =>
        await _db.TrainingParticipations
            .Where(participation => participation.SessionId == sessionId)
            .OrderBy(participation => participation.JoinedAtUtc)
            .ToListAsync(cancellationToken);

    public Task<TrainingParticipation?> FindParticipationAsync(
        Guid sessionId,
        Guid userId,
        CancellationToken cancellationToken) =>
        _db.TrainingParticipations
            .FirstOrDefaultAsync(
                participation => participation.SessionId == sessionId && participation.UserId == userId,
                cancellationToken);

    public async Task<(TrainingSession Session, TrainingParticipation Participation)?> FindLastEndedForUserAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var participation = await _db.TrainingParticipations
            .Include(entry => entry.Session)
            .ThenInclude(session => session.Equipment)
            .Where(entry => entry.UserId == userId && entry.Session.EndedAtUtc != null)
            .OrderByDescending(entry => entry.Session.EndedAtUtc)
            .ThenByDescending(entry => entry.Session.StartedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

        return participation is null ? null : (participation.Session, participation);
    }

    public void AddSession(TrainingSession session) => _db.TrainingSessions.Add(session);

    public async Task<TrainingParticipation?> TryJoinActiveSessionAsync(
        TrainingParticipation participation,
        CancellationToken cancellationToken)
    {
        // B-11: aktif oturum satırında FOR SHARE kilidi; EndAsync'in FOR UPDATE kilidiyle
        // serileşir. Oturum bu sırada bittiyse veya değiştiyse katılım eklenmez.
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var activeIds = await _db.Database
            .SqlQueryRaw<Guid>("SELECT id AS \"Value\" FROM training_sessions WHERE ended_at_utc IS NULL FOR SHARE")
            .ToListAsync(cancellationToken);
        if (activeIds.Count != 1 || activeIds[0] != participation.SessionId)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        _db.TrainingParticipations.Add(participation);
        await SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return participation;
    }

    public async Task<(TrainingSession Session, IReadOnlyList<TrainingParticipation> Participations)?> EndActiveSessionAsync(
        DateTimeOffset endedAtUtc,
        CancellationToken cancellationToken)
    {
        // B-11: aktif oturum satırında FOR UPDATE kilidi; eşzamanlı JoinAsync(ForShare) ile
        // serileşir; katılım listesi kilit altında okunup kapatılır.
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var activeIds = await _db.Database
            .SqlQueryRaw<Guid>("SELECT id AS \"Value\" FROM training_sessions WHERE ended_at_utc IS NULL FOR UPDATE")
            .ToListAsync(cancellationToken);
        if (activeIds.Count == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        var active = await _db.TrainingSessions
            .Include(session => session.Equipment)
            .Include(session => session.PresentationItems)
            .FirstOrDefaultAsync(session => session.Id == activeIds[0], cancellationToken);
        if (active is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        var participations = await ListParticipationsAsync(active.Id, cancellationToken);
        foreach (var participation in participations)
        {
            participation.Close(endedAtUtc);
        }

        active.End(endedAtUtc);
        await SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (active, participations);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            _db.ChangeTracker.Clear();
            throw new SignageConflictException("Eğitim oturumu başka bir işlemle değişti.", exception);
        }
        catch (Exception exception) when (PostgresConflict.IsConflict(exception))
        {
            _db.ChangeTracker.Clear();
            throw new SignageConflictException("Eğitim oturumu kaydı çakıştı.", exception);
        }
    }
}
