using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Domain.Training;

/// <summary>
/// Oturum başlatıldığı andaki bir sunum içeriğinin anlık görüntüsü (spec 0018 R-2): kaynak
/// içerik kimliği bilgi amaçlı taşınır; gösterilen alanlar ve medya dosyası oturuma aittir.
/// Satır yalnız <see cref="TrainingSession"/> üzerinden oluşturulur ve sonradan değiştirilemez.
/// </summary>
public sealed class TrainingPresentationItem
{
    private TrainingPresentationItem()
    {
    }

    internal TrainingPresentationItem(
        Guid sessionId,
        int position,
        Guid sourceContentId,
        SignageContentType type,
        string title,
        string? body,
        string? url,
        string? mediaFileName,
        string? mediaContentType,
        long? mediaSizeBytes)
    {
        SessionId = sessionId;
        Position = position;
        SourceContentId = sourceContentId;
        Type = type;
        Title = title;
        Body = body;
        Url = url;
        MediaFileName = mediaFileName;
        MediaContentType = mediaContentType;
        MediaSizeBytes = mediaSizeBytes;
    }

    public Guid SessionId { get; private set; }

    /// <summary>Sunum sırası (1 tabanlı); seçim sırası korunur.</summary>
    public int Position { get; private set; }

    public Guid SourceContentId { get; private set; }

    public SignageContentType Type { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string? Body { get; private set; }

    public string? Url { get; private set; }

    /// <summary>Oturuma kopyalanmış medya dosyasının depodaki rastgele adı; istemciye dönmez.</summary>
    public string? MediaFileName { get; private set; }

    public string? MediaContentType { get; private set; }

    public long? MediaSizeBytes { get; private set; }
}

/// <summary>
/// <see cref="TrainingSession.Start"/> girdisi olarak kaynak içerikten alınan sunum anlık
/// görüntüsü alanları (spec 0018 R-1, R-2). Medya dosyası adı servis tarafından kopyalanır.
/// </summary>
public sealed record TrainingPresentationSeed(
    Guid SourceContentId,
    SignageContentType Type,
    string Title,
    string? Body,
    string? Url,
    string? MediaFileName = null,
    string? MediaContentType = null,
    long? MediaSizeBytes = null);
