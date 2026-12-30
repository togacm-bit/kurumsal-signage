namespace KurumsalSignage.Domain.Audit;

/// <summary>
/// Değişmez (append-only) denetim kaydı (spec 0012 R-5). ISO 27001 / KVKK denetim izi için
/// aktörü, işlemi, hedefi ve UTC zamanı taşır; cevap içeriği, seçenek veya doğru cevap gibi
/// kişisel içerik alanları taşımaz. Tablo yalnız eklemeye açıktır; güncelleme/silme yoktur.
/// </summary>
public sealed class AuditLogEntry
{
    public const int MaxActionLength = 64;
    public const int MaxEntityTypeLength = 64;

    public const string QuizReportView = "quiz_report_view";
    public const string QuizReportExport = "quiz_report_export";
    public const string QuizReportEntityType = "QuizLiveSession";

    public const string TrainingReportView = "training_report_view";
    public const string TrainingReportExport = "training_report_export";
    public const string TrainingReportEntityType = "TrainingSession";

    public const string TrainingSessionEntityType = "TrainingSession";
    public const string TrainingMediaChannelOpen = "training_media_channel_open";
    public const string TrainingMediaChannelClose = "training_media_channel_close";
    public const string TrainingFloorGrant = "training_floor_grant";
    public const string TrainingFloorRevoke = "training_floor_revoke";
    public const string TrainingMediaConsentBlocked = "training_media_consent_blocked";

    private AuditLogEntry()
    {
    }

    private AuditLogEntry(
        Guid id,
        Guid actorUserId,
        string action,
        string entityType,
        Guid entityId,
        DateTimeOffset occurredAtUtc)
    {
        Id = id;
        ActorUserId = actorUserId;
        Action = action;
        EntityType = entityType;
        EntityId = entityId;
        OccurredAtUtc = occurredAtUtc;
    }

    public Guid Id { get; private set; }

    public Guid ActorUserId { get; private set; }

    public string Action { get; private set; } = string.Empty;

    public string EntityType { get; private set; } = string.Empty;

    public Guid EntityId { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    public static AuditLogEntry Create(
        Guid actorUserId,
        string action,
        string entityType,
        Guid entityId,
        DateTimeOffset occurredAtUtc)
    {
        if (actorUserId == Guid.Empty)
        {
            throw new ArgumentException("Aktör kullanıcı kimliği gerekli.", nameof(actorUserId));
        }

        ValidateText(action, MaxActionLength, nameof(action), "İşlem adı");
        ValidateText(entityType, MaxEntityTypeLength, nameof(entityType), "Hedef türü");

        if (entityId == Guid.Empty)
        {
            throw new ArgumentException("Hedef kimliği gerekli.", nameof(entityId));
        }

        return new AuditLogEntry(
            Guid.CreateVersion7(),
            actorUserId,
            action,
            entityType,
            entityId,
            occurredAtUtc.ToUniversalTime());
    }

    private static void ValidateText(string? value, int maxLength, string parameterName, string label)
    {
        if (value is null)
        {
            throw new ArgumentNullException(parameterName);
        }

        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
        {
            throw new ArgumentException(
                $"{label} boş olamaz ve en fazla {maxLength} karakter olabilir.",
                parameterName);
        }
    }
}
