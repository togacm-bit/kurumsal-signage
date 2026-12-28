namespace KurumsalSignage.Application.Training.Abstractions;

/// <summary>
/// Kalıcı medya temizlik outbox'ı için anlık tetikleyici (spec 0035). İstek yolu yalnız sinyal
/// verir ve LiveKit temizliğini beklemez; worker sinyalde veya 2 saniyelik yedek turda işler.
/// </summary>
public interface ITrainingMediaCleanupTrigger
{
    void RequestCleanup();

    Task WaitForRequestAsync(TimeSpan timeout, CancellationToken cancellationToken);
}
