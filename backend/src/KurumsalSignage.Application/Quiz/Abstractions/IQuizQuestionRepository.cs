using KurumsalSignage.Domain.Quiz;

namespace KurumsalSignage.Application.Quiz.Abstractions;

public interface IQuizQuestionRepository
{
    Task<IReadOnlyList<QuizQuestion>> ListAsync(CancellationToken cancellationToken);

    Task<QuizQuestion?> FindAsync(Guid id, CancellationToken cancellationToken);

    void Add(QuizQuestion question);

    void Remove(QuizQuestion question);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
