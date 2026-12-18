using KurumsalSignage.Application.Quiz;
using KurumsalSignage.Application.Quiz.Abstractions;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Quiz;

namespace KurumsalSignage.UnitTests.Quiz;

public sealed class QuizQuestionServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ConflictExhaustedRetries_ReturnOperationConflict()
    {
        var repository = new AlwaysConflictingRepository();
        var service = new QuizQuestionService(repository, new EmptyWorkbook(), new FixedClock(Now));

        var created = await service.CreateAsync(
            UserRole.Admin,
            new QuizQuestionInput("Soru?", ["A", "B"], "A", 20),
            CancellationToken.None);
        Assert.False(created.Succeeded);
        Assert.Equal("operation_conflict", created.Error!.Code);
        Assert.Equal("İşlem yoğunluğu nedeniyle tamamlanamadı, lütfen tekrar deneyin.", created.Error.Message);
        Assert.Equal(5, repository.SaveAttempts);

        var updated = await service.UpdateAsync(
            UserRole.Admin,
            Guid.CreateVersion7(),
            new QuizQuestionInput("Soru?", ["A", "B"], "A", 20),
            CancellationToken.None);
        Assert.False(updated.Succeeded);
        Assert.Equal("operation_conflict", updated.Error!.Code);

        var deleted = await service.DeleteAsync(UserRole.Admin, Guid.CreateVersion7(), CancellationToken.None);
        Assert.False(deleted.Succeeded);
        Assert.Equal("operation_conflict", deleted.Error!.Code);
    }

    [Fact]
    public async Task CreateAsync_ValidatesOptionsDurationAndPermissions()
    {
        var repository = new RecordingRepository();
        var service = new QuizQuestionService(repository, new EmptyWorkbook(), new FixedClock(Now));

        var forbidden = await service.CreateAsync(
            UserRole.Participant,
            new QuizQuestionInput("Soru?", ["A", "B"], "A", 20),
            CancellationToken.None);
        Assert.False(forbidden.Succeeded);
        Assert.Equal("forbidden", forbidden.Error!.Code);

        var middleGap = await service.CreateAsync(
            UserRole.Admin,
            new QuizQuestionInput("Soru?", ["A", "", "C"], "A", 20),
            CancellationToken.None);
        Assert.False(middleGap.Succeeded);
        Assert.Equal("quiz_option_empty", middleGap.Error!.Code);

        var leadingGap = await service.CreateAsync(
            UserRole.Admin,
            new QuizQuestionInput("Soru?", ["", "B"], "B", 20),
            CancellationToken.None);
        Assert.False(leadingGap.Succeeded);
        Assert.Equal("quiz_option_empty", leadingGap.Error!.Code);

        var tooFew = await service.CreateAsync(
            UserRole.Admin,
            new QuizQuestionInput("Soru?", ["A", " ", ""], "A", 20),
            CancellationToken.None);
        Assert.False(tooFew.Succeeded);
        Assert.Equal("quiz_option_count", tooFew.Error!.Code);

        var badDuration = await service.CreateAsync(
            UserRole.Admin,
            new QuizQuestionInput("Soru?", ["A", "B"], "A", 121),
            CancellationToken.None);
        Assert.False(badDuration.Succeeded);
        Assert.Equal("quiz_duration_invalid", badDuration.Error!.Code);

        // Sondaki boş seçenekler yok sayılır; harf küçük yazımı ve varsayılan süre kabul edilir.
        var created = await service.CreateAsync(
            UserRole.SafetySpecialist,
            new QuizQuestionInput("  Soru?  ", ["  A  ", "  B  ", "   "], " b ", null),
            CancellationToken.None);
        Assert.True(created.Succeeded);
        Assert.Equal("Soru?", created.Value!.Text);
        Assert.Equal(["A", "B"], created.Value.Options);
        Assert.Equal("B", created.Value.CorrectAnswer);
        Assert.Equal(QuizQuestion.DefaultDurationSeconds, created.Value.DurationSeconds);
    }

    private sealed class FixedClock : TimeProvider
    {
        private readonly DateTimeOffset _now;

        public FixedClock(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class EmptyWorkbook : IQuizWorkbook
    {
        public byte[] CreateTemplate() => [0x50, 0x4B, 0x03, 0x04];

        public QuizWorkbookReadResult Read(Stream content) =>
            new(QuizWorkbookStatus.InvalidWorkbook, []);
    }

    private sealed class AlwaysConflictingRepository : IQuizQuestionRepository
    {
        private readonly QuizQuestion _question = QuizQuestion.Create("Soru?", ["A", "B"], 0, 20, Now);

        public int SaveAttempts { get; private set; }

        public Task<IReadOnlyList<QuizQuestion>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<QuizQuestion>>([_question]);

        public Task<QuizQuestion?> FindAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<QuizQuestion?>(_question);

        public void Add(QuizQuestion question)
        {
        }

        public void Remove(QuizQuestion question)
        {
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveAttempts++;
            throw new SignageConflictException("Test çakışması.");
        }
    }

    private sealed class RecordingRepository : IQuizQuestionRepository
    {
        public List<QuizQuestion> Items { get; } = [];

        public Task<IReadOnlyList<QuizQuestion>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<QuizQuestion>>(Items);

        public Task<QuizQuestion?> FindAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Items.FirstOrDefault(question => question.Id == id));

        public void Add(QuizQuestion question) => Items.Add(question);

        public void Remove(QuizQuestion question) => Items.Remove(question);

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
