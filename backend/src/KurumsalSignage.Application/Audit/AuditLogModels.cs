using KurumsalSignage.Application.Identity;
using KurumsalSignage.Domain.Audit;
using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Application.Audit;

/// <summary>Ekranda gösterilen denetim kaydı satırı (spec 0016 R-3, AC-10); yalnız audit alanları + eşlenen aktör.</summary>
public sealed record AuditLogEntryView(
    Guid Id,
    DateTimeOffset OccurredAtUtc,
    Guid ActorUserId,
    string? ActorUsername,
    string? ActorDisplayName,
    string Action,
    string ActionLabel,
    string EntityType,
    string EntityTypeLabel,
    Guid EntityId);

/// <summary>Denetim kaydı sayfası: kayıtlar + sayfalama bilgisi (spec 0016 R-2, AC-10).</summary>
public sealed record AuditLogPageView(
    IReadOnlyList<AuditLogEntryView> Items,
    int Page,
    int PageSize,
    int TotalCount);

/// <summary>Denetim kaydı sorgu kuralları (spec 0016 R-2, R-4): sayfa boyutu ve İstanbul gün sınırları.</summary>
public static class AuditLogRules
{
    public const int PageSize = 50;

    private static readonly TimeZoneInfo FactoryTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById(SafetyCounterCalculator.FactoryTimeZoneId);

    /// <summary>Verilen İstanbul takvim gününün 00:00 anını UTC'ye çevirir (dahil sınır).</summary>
    public static DateTimeOffset StartOfIstanbulDayUtc(DateOnly date)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        var utc = TimeZoneInfo.ConvertTimeToUtc(local, FactoryTimeZone);
        return new DateTimeOffset(utc, TimeSpan.Zero);
    }
}

/// <summary>Bilinen denetim işlemlerinin ve hedef türlerinin Türkçe etiketleri; bilinmeyen kod ham haliyle döner.</summary>
public static class AuditLogLabels
{
    private static readonly IReadOnlyDictionary<string, string> Actions =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AuditLogEntry.QuizReportView] = "Sınav raporu görüntüleme",
            [AuditLogEntry.QuizReportExport] = "Sınav raporu dışa aktarma",
            [AuditLogEntry.TrainingReportView] = "Eğitim raporu görüntüleme",
            [AuditLogEntry.TrainingReportExport] = "Eğitim raporu dışa aktarma",
            [AuditLogEntry.TrainingMediaChannelOpen] = "Eğitim medya kanalı açma",
            [AuditLogEntry.TrainingMediaChannelClose] = "Eğitim medya kanalı kapatma",
            [AuditLogEntry.TrainingFloorGrant] = "Katılımcıya söz verme",
            [AuditLogEntry.TrainingFloorRevoke] = "Katılımcının sözünü kesme",
            [AuditLogEntry.TrainingMediaConsentBlocked] = "Rıza dışı medya denemesi"
        };

    private static readonly IReadOnlyDictionary<string, string> EntityTypes =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AuditLogEntry.QuizReportEntityType] = "Canlı Sınav",
            [AuditLogEntry.TrainingReportEntityType] = "Eğitim Oturumu"
        };

    public static bool IsKnownAction(string action) => Actions.ContainsKey(action);

    public static bool IsKnownEntityType(string entityType) => EntityTypes.ContainsKey(entityType);

    public static string ActionLabel(string action) =>
        Actions.TryGetValue(action, out var label) ? label : action;

    public static string EntityTypeLabel(string entityType) =>
        EntityTypes.TryGetValue(entityType, out var label) ? label : entityType;
}

public static class AuditLogErrors
{
    public static ServiceError Forbidden() =>
        new("forbidden", "Bu işlem için yetkiniz yok.");

    public static ServiceError InvalidRequest() =>
        new("invalid_request", "Geçersiz istek.");

    public static ServiceError InvalidFilter() =>
        new("invalid_filter", "Geçersiz filtre.");

    public static ServiceError InvalidDateRange() =>
        new("invalid_date_range", "Başlangıç günü bitiş gününden sonra olamaz.");

    public static ServiceError InvalidDate() =>
        new("invalid_date", "Geçersiz tarih.");

    public static ServiceError InvalidPage() =>
        new("invalid_page", "Geçersiz sayfa numarası.");
}
