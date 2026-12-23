using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.UnitTests.Signage;

public sealed class SignageConflictTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);

    private static readonly SignageContentInput TextInput = new(
        SignageContentType.Text,
        "Başlık",
        "Gövde",
        null,
        SignageContent.DefaultDurationSeconds,
        true);

    private static readonly SignageAlertInput AlertInput = new(
        SignageAlertLevel.Warning,
        "Başlık",
        "Mesaj",
        30);

    [Fact]
    public async Task ContentCreate_RetriesOnConflictAndSucceeds()
    {
        var repository = new FakeContentRepository { SaveFailuresRemaining = 2 };
        repository.MaxSortOrders.Enqueue(0);
        repository.MaxSortOrders.Enqueue(1);
        repository.MaxSortOrders.Enqueue(2);
        var service = CreateContentService(repository);

        var result = await service.CreateAsync(UserRole.Admin, TextInput, file: null, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(3, result.Value!.SortOrder);
        Assert.Equal(3, repository.SaveChangesCalls);
        Assert.Equal(3, repository.AddCalls);
        Assert.Single(repository.Contents);
    }

    [Fact]
    public async Task ContentCreate_ReturnsOperationConflictAfterRetriesExhausted()
    {
        var repository = new FakeContentRepository { SaveFailuresRemaining = 99 };
        var service = CreateContentService(repository);

        var result = await service.CreateAsync(UserRole.Admin, TextInput, file: null, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal("operation_conflict", result.Error!.Code);
        Assert.Equal("İşlem yoğunluğu nedeniyle tamamlanamadı, lütfen tekrar deneyin.", result.Error.Message);
        Assert.Equal(5, repository.SaveChangesCalls);
        Assert.Equal(5, repository.AddCalls);
        Assert.Empty(repository.Contents);
    }

    [Fact]
    public async Task ContentReorder_RetriesOnConflictAndSucceeds()
    {
        var repository = new FakeContentRepository { ReorderFailuresRemaining = 1 };
        var first = SignageContent.Create(Guid.CreateVersion7(), SignageContentType.Text, "Birinci", "Gövde", null, 10, true, 1, Now);
        var second = SignageContent.Create(Guid.CreateVersion7(), SignageContentType.Text, "İkinci", "Gövde", null, 10, true, 2, Now);
        repository.Contents.Add(first);
        repository.Contents.Add(second);
        var service = CreateContentService(repository);

        var result = await service.ReorderAsync(
            UserRole.Admin,
            [second.Id, first.Id],
            CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal([second.Id, first.Id], result.Value!.Select(content => content.Id).ToArray());
        Assert.Equal([1, 2], result.Value!.Select(content => content.SortOrder).ToArray());
        Assert.Equal(2, repository.ReorderCalls);
        Assert.Equal(2, repository.ListCalls);
    }

    [Fact]
    public async Task ContentReorder_ReturnsOperationConflictAfterRetriesExhausted()
    {
        var repository = new FakeContentRepository { ReorderFailuresRemaining = 99 };
        var first = SignageContent.Create(Guid.CreateVersion7(), SignageContentType.Text, "Birinci", "Gövde", null, 10, true, 1, Now);
        var second = SignageContent.Create(Guid.CreateVersion7(), SignageContentType.Text, "İkinci", "Gövde", null, 10, true, 2, Now);
        repository.Contents.Add(first);
        repository.Contents.Add(second);
        var service = CreateContentService(repository);

        var result = await service.ReorderAsync(
            UserRole.Admin,
            [second.Id, first.Id],
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal("operation_conflict", result.Error!.Code);
        Assert.Equal("İşlem yoğunluğu nedeniyle tamamlanamadı, lütfen tekrar deneyin.", result.Error.Message);
        Assert.Equal(5, repository.ReorderCalls);
        Assert.Equal(5, repository.ListCalls);
    }

    [Fact]
    public async Task AlertSend_RetriesOnConflictAndSucceeds()
    {
        var repository = new FakeAlertRepository { SaveFailuresRemaining = 1 };
        var notifier = new FakeAlertNotifier();
        var service = new SignageAlertService(repository, notifier, new FixedClock(Now));

        var result = await service.SendAsync(UserRole.Admin, AlertInput, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal("Başlık", result.Value!.Title);
        Assert.Equal(30, result.Value.RemainingSeconds);
        Assert.Equal(2, repository.SaveChangesCalls);
        Assert.Equal(2, repository.FindCalls);
        Assert.Equal(1, notifier.PublishCalls);
        Assert.NotNull(notifier.LastPublished);
    }

    [Fact]
    public async Task AlertSend_ReturnsOperationConflictAfterRetriesExhausted()
    {
        var repository = new FakeAlertRepository { SaveFailuresRemaining = 99 };
        var notifier = new FakeAlertNotifier();
        var service = new SignageAlertService(repository, notifier, new FixedClock(Now));

        var result = await service.SendAsync(UserRole.Admin, AlertInput, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal("operation_conflict", result.Error!.Code);
        Assert.Equal("İşlem yoğunluğu nedeniyle tamamlanamadı, lütfen tekrar deneyin.", result.Error.Message);
        Assert.Equal(5, repository.SaveChangesCalls);
        Assert.Equal(0, notifier.PublishCalls);
    }

    private static SignageContentService CreateContentService(ISignageContentRepository repository) =>
        new(
            repository,
            new FakeContentFileStorage(),
            SignageContentLimits.Default,
            new FakeScreenNotifier(),
            new FixedClock(Now));

    private sealed class FakeScreenNotifier : ISignageScreenNotifier
    {
        public Task PublishChangedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FixedClock : TimeProvider
    {
        private readonly DateTimeOffset _now;

        public FixedClock(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class FakeContentFileStorage : IContentFileStorage
    {
        public Task<string> SaveAsync(Stream content, string extension, CancellationToken cancellationToken) =>
            Task.FromResult("stored" + extension);

        public Stream? OpenRead(string fileName) => null;

        public void Delete(string fileName)
        {
        }
    }

    private sealed class FakeContentRepository : ISignageContentRepository
    {
        private SignageContent? _pending;

        public List<SignageContent> Contents { get; } = [];

        public Queue<int> MaxSortOrders { get; } = new();

        public int SaveFailuresRemaining { get; set; }

        public int ReorderFailuresRemaining { get; set; }

        public int SaveChangesCalls { get; private set; }

        public int ReorderCalls { get; private set; }

        public int ListCalls { get; private set; }

        public int AddCalls { get; private set; }

        public Task<IReadOnlyList<SignageContent>> ListAsync(CancellationToken cancellationToken)
        {
            ListCalls++;
            return Task.FromResult<IReadOnlyList<SignageContent>>(
                Contents.OrderBy(content => content.SortOrder).ToList());
        }

        public Task<IReadOnlyList<SignageContent>> ListActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SignageContent>>(
                Contents.Where(content => content.IsActive).OrderBy(content => content.SortOrder).ToList());

        public Task<SignageContent?> FindAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Contents.FirstOrDefault(content => content.Id == id));

        public Task<int> GetMaxSortOrderAsync(CancellationToken cancellationToken)
        {
            if (MaxSortOrders.Count > 0)
            {
                return Task.FromResult(MaxSortOrders.Dequeue());
            }

            return Task.FromResult(Contents.Count == 0 ? 0 : Contents.Max(content => content.SortOrder));
        }

        public void Add(SignageContent content)
        {
            AddCalls++;
            _pending = content;
        }

        public void Remove(SignageContent content) => Contents.Remove(content);

        public Task ReorderAsync(IReadOnlyList<SignageContent> orderedContents, CancellationToken cancellationToken)
        {
            ReorderCalls++;
            if (ReorderFailuresRemaining > 0)
            {
                ReorderFailuresRemaining--;
                throw new SignageConflictException("çakışma");
            }

            for (var index = 0; index < orderedContents.Count; index++)
            {
                orderedContents[index].ChangeSortOrder(index + 1);
            }

            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveChangesCalls++;
            if (SaveFailuresRemaining > 0)
            {
                SaveFailuresRemaining--;
                _pending = null;
                throw new SignageConflictException("çakışma");
            }

            if (_pending is not null)
            {
                Contents.Add(_pending);
                _pending = null;
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FakeAlertRepository : ISignageAlertRepository
    {
        public SignageAlert? Alert { get; private set; }

        public int SaveFailuresRemaining { get; set; }

        public int SaveChangesCalls { get; private set; }

        public int FindCalls { get; private set; }

        public Task<SignageAlert?> FindAsync(CancellationToken cancellationToken)
        {
            FindCalls++;
            return Task.FromResult(Alert);
        }

        public void Add(SignageAlert alert) => Alert = alert;

        public void Remove(SignageAlert alert)
        {
            if (ReferenceEquals(Alert, alert))
            {
                Alert = null;
            }
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveChangesCalls++;
            if (SaveFailuresRemaining > 0)
            {
                SaveFailuresRemaining--;
                Alert = null;
                throw new SignageConflictException("çakışma");
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FakeAlertNotifier : ISignageAlertNotifier
    {
        public int PublishCalls { get; private set; }

        public SignageScreenAlert? LastPublished { get; private set; }

        public Task PublishAsync(SignageScreenAlert? alert, CancellationToken cancellationToken)
        {
            PublishCalls++;
            LastPublished = alert;
            return Task.CompletedTask;
        }
    }
}
