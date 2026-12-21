using KurumsalSignage.Domain.Audit;

namespace KurumsalSignage.Application.Audit.Abstractions;

/// <summary>
/// Açık rıza kaydı deposu: yalnız ekleme (append-only) ve salt-okunur sorgu; güncelleme/silme
/// yoktur (spec 0017 R-4).
/// </summary>
public interface IConsentLogRepository
{
    Task AppendAsync(ConsentLogEntry entry, CancellationToken cancellationToken);

    /// <summary>
    /// Olayları <paramref name="userId"/> verilirse yalnız o kullanıcı için, verilmezse tümü için
    /// döndürür; oluşma zamanı azalan, eşitlikte kayıt kimliği azalan sırayla.
    /// </summary>
    Task<IReadOnlyList<ConsentLogEntry>> ListAsync(Guid? userId, CancellationToken cancellationToken);
}
