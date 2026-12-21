using KurumsalSignage.Domain.Audit;

namespace KurumsalSignage.Application.Audit.Abstractions;

/// <summary>
/// Denetim kaydı deposu: yalnız ekleme (append-only) ve salt-okunur sorgu; güncelleme/silme
/// yoktur (spec 0012 R-5; spec 0016 R-2, R-6).
/// </summary>
public interface IAuditLogRepository
{
    Task AppendAsync(AuditLogEntry entry, CancellationToken cancellationToken);

    /// <summary>
    /// En yeniden eskiye (oluşma zamanı azalan, eşitlikte kayıt kimliği azalan) sayfalı kayıtlar.
    /// Filtreler birlikte (VE) uygulanır; <paramref name="fromUtc"/> dahil, <paramref name="toUtcExclusive"/> hariçtir.
    /// </summary>
    Task<IReadOnlyList<AuditLogEntry>> ListAsync(
        string? action,
        string? entityType,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtcExclusive,
        int offset,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>Aynı filtrelerle toplam kayıt sayısı.</summary>
    Task<int> CountAsync(
        string? action,
        string? entityType,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtcExclusive,
        CancellationToken cancellationToken);
}
