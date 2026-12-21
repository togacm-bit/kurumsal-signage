namespace KurumsalSignage.Domain.Audit;

/// <summary>
/// Değişmez (append-only) açık rıza olayı (spec 0017 R-2, R-4): kullanıcının Ses veya Görüntü
/// rızasını verme/geri çekme olayını, rıza metni sürümünü ve UTC zamanı taşır. IP, cihaz bilgisi
/// veya serbest metin taşımaz. Kayıtlar yalnız eklemeye açıktır; güncelleme/silme yoktur.
/// </summary>
public sealed class ConsentLogEntry
{
    public const int MaxTypeLength = 16;
    public const int MaxEventLength = 16;
    public const int MaxTextVersionLength = 16;

    public const string TypeAudio = "audio";
    public const string TypeVideo = "video";

    public const string EventGranted = "granted";
    public const string EventWithdrawn = "withdrawn";

    private ConsentLogEntry()
    {
    }

    private ConsentLogEntry(
        Guid id,
        Guid userId,
        string consentType,
        string consentEvent,
        string textVersion,
        DateTimeOffset occurredAtUtc)
    {
        Id = id;
        UserId = userId;
        ConsentType = consentType;
        Event = consentEvent;
        TextVersion = textVersion;
        OccurredAtUtc = occurredAtUtc;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public string ConsentType { get; private set; } = string.Empty;

    public string Event { get; private set; } = string.Empty;

    public string TextVersion { get; private set; } = string.Empty;

    public DateTimeOffset OccurredAtUtc { get; private set; }

    public static ConsentLogEntry Create(
        Guid userId,
        string consentType,
        string consentEvent,
        string textVersion,
        DateTimeOffset occurredAtUtc)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği gerekli.", nameof(userId));
        }

        if (consentType is not (TypeAudio or TypeVideo))
        {
            throw new ArgumentException($"Geçersiz rıza türü: '{consentType}'.", nameof(consentType));
        }

        if (consentEvent is not (EventGranted or EventWithdrawn))
        {
            throw new ArgumentException($"Geçersiz rıza olayı: '{consentEvent}'.", nameof(consentEvent));
        }

        if (string.IsNullOrWhiteSpace(textVersion) || textVersion.Length > MaxTextVersionLength)
        {
            throw new ArgumentException(
                $"Rıza metni sürümü boş olamaz ve en fazla {MaxTextVersionLength} karakter olabilir.",
                nameof(textVersion));
        }

        return new ConsentLogEntry(
            Guid.CreateVersion7(),
            userId,
            consentType,
            consentEvent,
            textVersion,
            occurredAtUtc.ToUniversalTime());
    }
}
