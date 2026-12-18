using KurumsalSignage.Application.Quiz.Abstractions;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Domain.Quiz;
using Microsoft.EntityFrameworkCore;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class QuizQuestionRepository : IQuizQuestionRepository
{
    private readonly SignageDbContext _db;

    public QuizQuestionRepository(SignageDbContext db) => _db = db;

    public async Task<IReadOnlyList<QuizQuestion>> ListAsync(CancellationToken cancellationToken) =>
        await _db.QuizQuestions
            .Include(question => question.Options)
            .OrderByDescending(question => question.CreatedAtUtc)
            .ThenByDescending(question => question.Id)
            .ToListAsync(cancellationToken);

    public Task<QuizQuestion?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        _db.QuizQuestions
            .Include(question => question.Options)
            .FirstOrDefaultAsync(question => question.Id == id, cancellationToken);

    public void Add(QuizQuestion question) => _db.QuizQuestions.Add(question);

    public void Remove(QuizQuestion question) => _db.QuizQuestions.Remove(question);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (PostgresConflict.IsConflict(exception))
        {
            _db.ChangeTracker.Clear();
            throw new SignageConflictException("Soru bankası kaydı çakıştı.", exception);
        }
    }
}
