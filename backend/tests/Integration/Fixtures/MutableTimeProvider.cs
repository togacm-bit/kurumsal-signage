namespace KurumsalSignage.IntegrationTests.Fixtures;

public sealed class MutableTimeProvider : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan duration) => _now = _now.Add(duration);

    public void Set(DateTimeOffset now) => _now = now;
}
