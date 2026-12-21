using KurumsalSignage.Application.Audit.Abstractions;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Identity.Abstractions;
using KurumsalSignage.Domain.Audit;
using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Application.Audit;

/// <summary>
/// Denetim kaydı görüntüleme servisi (spec 0016 R-1..R-4, R-6): yalnız `Yönetici`; en yeniden
/// eskiye 50/sayfa + toplam; VE filtreleri; İstanbul takvim günü sınırları UTC aralığına çevrilir;
/// aktör bilgisi mevcut kullanıcı kaydıyla eşlenir. Salt-okunurdur; yazma/audit yapmaz.
/// </summary>
public sealed class AuditLogService
{
    private readonly IAuditLogRepository _auditLogs;
    private readonly IUserRepository _users;

    public AuditLogService(IAuditLogRepository auditLogs, IUserRepository users)
    {
        _auditLogs = auditLogs;
        _users = users;
    }

    public async Task<ServiceResult<AuditLogPageView>> ListAsync(
        UserRole actorRole,
        string? action,
        string? entityType,
        DateOnly? fromDate,
        DateOnly? toDate,
        int page,
        CancellationToken cancellationToken)
    {
        if (actorRole != UserRole.Admin)
        {
            return ServiceResult<AuditLogPageView>.Failure(AuditLogErrors.Forbidden());
        }

        if (page < 1)
        {
            return ServiceResult<AuditLogPageView>.Failure(AuditLogErrors.InvalidPage());
        }

        if (action is not null && !AuditLogLabels.IsKnownAction(action))
        {
            return ServiceResult<AuditLogPageView>.Failure(AuditLogErrors.InvalidFilter());
        }

        if (entityType is not null && !AuditLogLabels.IsKnownEntityType(entityType))
        {
            return ServiceResult<AuditLogPageView>.Failure(AuditLogErrors.InvalidFilter());
        }

        // Uç günler ertesi-gün/İstanbul→UTC dönüşümünde taşar; Türkçe 400 ile reddedilir (plan A-1).
        if (fromDate == DateOnly.MinValue || toDate == DateOnly.MaxValue)
        {
            return ServiceResult<AuditLogPageView>.Failure(AuditLogErrors.InvalidDate());
        }

        if (fromDate is { } from && toDate is { } to && from > to)
        {
            return ServiceResult<AuditLogPageView>.Failure(AuditLogErrors.InvalidDateRange());
        }

        DateTimeOffset? fromUtc = fromDate is { } fromDay
            ? AuditLogRules.StartOfIstanbulDayUtc(fromDay)
            : null;
        DateTimeOffset? toExclusiveUtc = toDate is { } toDay
            ? AuditLogRules.StartOfIstanbulDayUtc(toDay.AddDays(1))
            : null;

        var total = await _auditLogs.CountAsync(action, entityType, fromUtc, toExclusiveUtc, cancellationToken);
        var offset = (long)(page - 1) * AuditLogRules.PageSize;
        IReadOnlyList<AuditLogEntry> entries = offset < total
            ? await _auditLogs.ListAsync(
                action,
                entityType,
                fromUtc,
                toExclusiveUtc,
                (int)offset,
                AuditLogRules.PageSize,
                cancellationToken)
            : [];

        var users = entries.Count == 0
            ? new Dictionary<Guid, User>()
            : (await _users.ListAsync(cancellationToken)).ToDictionary(user => user.Id);
        var items = entries
            .Select(entry => Map(entry, users))
            .ToList();

        return ServiceResult<AuditLogPageView>.Success(
            new AuditLogPageView(items, page, AuditLogRules.PageSize, total));
    }

    private static AuditLogEntryView Map(AuditLogEntry entry, IReadOnlyDictionary<Guid, User> users)
    {
        users.TryGetValue(entry.ActorUserId, out var user);
        return new AuditLogEntryView(
            entry.Id,
            entry.OccurredAtUtc,
            entry.ActorUserId,
            user?.Username,
            user?.DisplayName,
            entry.Action,
            AuditLogLabels.ActionLabel(entry.Action),
            entry.EntityType,
            AuditLogLabels.EntityTypeLabel(entry.EntityType),
            entry.EntityId);
    }
}
