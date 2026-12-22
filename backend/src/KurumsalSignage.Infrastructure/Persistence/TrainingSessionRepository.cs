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

    public void AddParticipation(TrainingParticipation participation) =>
        _db.TrainingParticipations.Add(participation);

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
