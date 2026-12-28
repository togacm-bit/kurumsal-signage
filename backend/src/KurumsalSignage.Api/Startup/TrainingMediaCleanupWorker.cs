using KurumsalSignage.Application.Training;
using KurumsalSignage.Application.Training.Abstractions;

namespace KurumsalSignage.Api.Startup;

/// <summary>
/// Medya temizlik outbox'ını kısa aralıkla işleyen arka plan servisi (spec 0035). LiveKit
/// erişilemezken eğitim/API akışı bloklanmaz; işler satırda kalır ve sonraki turda yeniden denenir.
/// </summary>
public sealed class TrainingMediaCleanupWorker : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ITrainingMediaCleanupTrigger _trigger;
    private readonly ILogger<TrainingMediaCleanupWorker> _logger;

    public TrainingMediaCleanupWorker(
        IServiceScopeFactory scopeFactory,
        ITrainingMediaCleanupTrigger trigger,
        ILogger<TrainingMediaCleanupWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _trigger = trigger;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _trigger.WaitForRequestAsync(PollInterval, stoppingToken);
                using var scope = _scopeFactory.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<TrainingMediaCleanupProcessor>();
                await processor.ProcessOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Medya temizlik kuyruğu turu başarısız oldu; sonraki turda yeniden denenecek.");
            }
        }
    }
}
