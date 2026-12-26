namespace KurumsalSignage.Application.Health;

/// <summary>
/// Tracks whether the database migrations and the initial seed have completed.
/// </summary>
public sealed class DatabaseInitializationState
{
    private volatile bool _isReady;

    public bool IsReady => _isReady;

    public void MarkReady() => _isReady = true;
}
