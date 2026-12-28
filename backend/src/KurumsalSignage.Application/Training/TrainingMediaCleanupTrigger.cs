using KurumsalSignage.Application.Training.Abstractions;

namespace KurumsalSignage.Application.Training;

public sealed class TrainingMediaCleanupTrigger : ITrainingMediaCleanupTrigger
{
    private readonly SemaphoreSlim _signal = new(0, 1);

    public void RequestCleanup()
    {
        try
        {
            _signal.Release();
        }
        catch (SemaphoreFullException)
        {
            // Zaten bekleyen bir sinyal var; koalesce edilir.
        }
    }

    public async Task WaitForRequestAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            await _signal.WaitAsync(timeout, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Durdurma sinyali çağıran döngüde ele alınır.
        }
    }
}
