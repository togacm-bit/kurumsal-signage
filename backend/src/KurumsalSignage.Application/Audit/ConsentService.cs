using KurumsalSignage.Application.Audit.Abstractions;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Identity.Abstractions;
using KurumsalSignage.Domain.Audit;
using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Application.Audit;

/// <summary>
/// Açık rıza servisi (spec 0017 R-1..R-6): personel kullanıcıları (`Yönetici`, `İSG Sorumlusu`,
/// `Katılımcı`) kendi Ses/Görüntü rıza durumlarını görür, verir veya geri çeker; her durum
/// değiştiren olay `ConsentLog`'a ekle-yalnızca yazılır. `Yönetici` tüm personel kullanıcılarının
/// güncel rıza durumlarını salt-okunur listeler. `AuditLog` yazmaz; veri minimizasyonu uygulanır.
/// </summary>
public sealed class ConsentService
{
    private static readonly IReadOnlySet<UserRole> OwnFlowRoles = new HashSet<UserRole>
    {
        UserRole.Admin,
        UserRole.SafetySpecialist,
        UserRole.Participant
    };

    private readonly IConsentLogRepository _consents;
    private readonly IUserRepository _users;
    private readonly TimeProvider _clock;
    private readonly IConsentChangeObserver? _observer;

    public ConsentService(
        IConsentLogRepository consents,
        IUserRepository users,
        TimeProvider clock,
        IConsentChangeObserver? observer = null)
    {
        _consents = consents;
        _users = users;
        _clock = clock;
        _observer = observer;
    }

    public async Task<ServiceResult<MyConsentView>> GetMyConsentAsync(
        Guid userId,
        UserRole actorRole,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty || !OwnFlowRoles.Contains(actorRole))
        {
            return ServiceResult<MyConsentView>.Failure(ConsentLogErrors.Forbidden());
        }

        var entries = await _consents.ListAsync(userId, cancellationToken);
        return ServiceResult<MyConsentView>.Success(BuildMyConsent(userId, entries));
    }

    public async Task<ServiceResult<MyConsentView>> SubmitEventAsync(
        Guid userId,
        UserRole actorRole,
        string? type,
        string? eventName,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty || !OwnFlowRoles.Contains(actorRole))
        {
            return ServiceResult<MyConsentView>.Failure(ConsentLogErrors.Forbidden());
        }

        if (!ConsentLogRules.IsKnownType(type))
        {
            return ServiceResult<MyConsentView>.Failure(ConsentLogErrors.InvalidType());
        }

        if (!ConsentLogRules.IsKnownEvent(eventName))
        {
            return ServiceResult<MyConsentView>.Failure(ConsentLogErrors.InvalidEvent());
        }

        var entries = await _consents.ListAsync(userId, cancellationToken);
        var currentStatus = StatusOf(LatestFor(entries, userId, type!));
        var stateUnchanged = eventName == ConsentLogEntry.EventGranted
            ? currentStatus == ConsentLogRules.StatusGranted
            : currentStatus != ConsentLogRules.StatusGranted;

        if (stateUnchanged)
        {
            // Durumu değiştirmeyen tekrar no-op'tur: yeni kayıt yazılmaz (spec 0017 R-3, AC-5).
            return ServiceResult<MyConsentView>.Success(BuildMyConsent(userId, entries));
        }

        var entry = ConsentLogEntry.Create(
            userId,
            type!,
            eventName!,
            ConsentLogTexts.VersionFor(type!),
            _clock.GetUtcNow());
        var granted = eventName == ConsentLogEntry.EventGranted;
        if (_observer is not null)
        {
            // Outbox satırı rıza kaydıyla aynı SaveChanges'te yazılır (spec 0035 R-4).
            await _observer.PrepareChangeAsync(userId, actorRole, type!, granted, cancellationToken);
        }

        await _consents.AppendAsync(entry, cancellationToken);
        if (_observer is not null)
        {
            await _observer.OnCommittedAsync(userId, actorRole, type!, granted, cancellationToken);
        }

        var updated = new List<ConsentLogEntry>(entries) { entry };
        return ServiceResult<MyConsentView>.Success(BuildMyConsent(userId, updated));
    }

    public async Task<ServiceResult<ConsentRecordsView>> ListRecordsAsync(
        UserRole actorRole,
        CancellationToken cancellationToken)
    {
        if (actorRole != UserRole.Admin)
        {
            return ServiceResult<ConsentRecordsView>.Failure(ConsentLogErrors.Forbidden());
        }

        var users = await _users.ListAsync(cancellationToken);
        var entries = await _consents.ListAsync(null, cancellationToken);

        var latest = new Dictionary<(Guid UserId, string Type), ConsentLogEntry>();
        foreach (var entry in entries)
        {
            var key = (entry.UserId, entry.ConsentType);
            if (!latest.TryGetValue(key, out var existing) || IsNewer(entry, existing))
            {
                latest[key] = entry;
            }
        }

        var rows = new List<ConsentRecordRowView>();
        var knownUserIds = users.Select(user => user.Id).ToHashSet();
        var personnel = users
            .Where(user => user.Role != UserRole.Viewer)
            .OrderBy(user => user.Username, StringComparer.Ordinal);
        foreach (var user in personnel)
        {
            AddRows(rows, user.Id, user.Username, user.DisplayName, latest);
        }

        // Kullanıcı kaydı bulunamayan olaylar (FK nedeniyle normalde oluşmaz): yalnız kimlikle listelenir.
        foreach (var orphanId in entries
                     .Select(entry => entry.UserId)
                     .Distinct()
                     .Where(id => !knownUserIds.Contains(id))
                     .OrderBy(id => id.ToString(), StringComparer.Ordinal))
        {
            AddRows(rows, orphanId, null, null, latest);
        }

        return ServiceResult<ConsentRecordsView>.Success(new ConsentRecordsView(rows));
    }

    private static void AddRows(
        List<ConsentRecordRowView> rows,
        Guid userId,
        string? username,
        string? displayName,
        IReadOnlyDictionary<(Guid UserId, string Type), ConsentLogEntry> latest)
    {
        foreach (var type in ConsentLogRules.Types)
        {
            latest.TryGetValue((userId, type), out var entry);
            var status = StatusOf(entry);
            rows.Add(new ConsentRecordRowView(
                userId,
                username,
                displayName,
                type,
                ConsentLogLabels.TypeLabel(type),
                status,
                ConsentLogLabels.StatusLabel(status),
                entry?.OccurredAtUtc));
        }
    }

    private static MyConsentView BuildMyConsent(Guid userId, IReadOnlyList<ConsentLogEntry> entries)
    {
        var items = new List<MyConsentItemView>(ConsentLogRules.Types.Count);
        foreach (var type in ConsentLogRules.Types)
        {
            var status = StatusOf(LatestFor(entries, userId, type));
            items.Add(new MyConsentItemView(
                type,
                ConsentLogLabels.TypeLabel(type),
                ConsentLogTexts.VersionFor(type),
                ConsentLogTexts.TextFor(type),
                status,
                ConsentLogLabels.StatusLabel(status)));
        }

        return new MyConsentView(items);
    }

    private static ConsentLogEntry? LatestFor(
        IReadOnlyList<ConsentLogEntry> entries,
        Guid userId,
        string type)
    {
        ConsentLogEntry? latest = null;
        foreach (var entry in entries)
        {
            if (entry.UserId != userId || entry.ConsentType != type)
            {
                continue;
            }

            if (latest is null || IsNewer(entry, latest))
            {
                latest = entry;
            }
        }

        return latest;
    }

    private static bool IsNewer(ConsentLogEntry candidate, ConsentLogEntry current)
    {
        var byTime = candidate.OccurredAtUtc.CompareTo(current.OccurredAtUtc);
        return byTime > 0 || (byTime == 0 && candidate.Id.CompareTo(current.Id) > 0);
    }

    private static string StatusOf(ConsentLogEntry? latest) => latest is null
        ? ConsentLogRules.StatusNotGiven
        : latest.Event == ConsentLogEntry.EventGranted
            ? ConsentLogRules.StatusGranted
            : ConsentLogRules.StatusWithdrawn;
}
