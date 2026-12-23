namespace KurumsalSignage.Application.Signage.Abstractions;

/// <summary>
/// Ekran verisini etkileyen bir değişiklik olduğunu bağlı ekranlara bildirir (spec 0019 R-1..R-3).
/// Sinyal içeriksizdir; ekran verisi her zaman yetkili ekran ucundan yüklenir (R-6).
/// </summary>
public interface ISignageScreenNotifier
{
    Task PublishChangedAsync(CancellationToken cancellationToken);
}
