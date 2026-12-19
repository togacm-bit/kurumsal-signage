using KurumsalSignage.Domain.Audit;

namespace KurumsalSignage.Application.Audit.Abstractions;

/// <summary>Denetim kaydı deposu: yalnız ekleme (append-only); güncelleme/silme yoktur.</summary>
public interface IAuditLogRepository
{
    Task AppendAsync(AuditLogEntry entry, CancellationToken cancellationToken);
}
