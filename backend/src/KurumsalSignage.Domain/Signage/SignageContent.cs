namespace KurumsalSignage.Domain.Signage;

/// <summary>Signage içerik türleri (spec 0006 R-1).</summary>
public enum SignageContentType
{
    Text,
    Image,
    Video,
    Slide,
    Pdf,
    WebPage
}

/// <summary>
/// Yönetilebilir bir signage içeriği (spec 0006 R-1, R-4, R-5): tür, başlık, türe özgü alan,
/// süre, aktiflik ve benzersiz sıra numarası. Tür oluşturulduktan sonra değişmez; medya
/// dosyasının fiziksel adı yalnız depolama katmanıyla paylaşılan iç alandır.
/// </summary>
public sealed class SignageContent
{
    public const int TitleMaxLength = 120;
    public const int BodyMaxLength = 2000;
    public const int UrlMaxLength = 2048;
    public const int DurationMinSeconds = 3;
    public const int DurationMaxSeconds = 300;
    public const int DefaultDurationSeconds = 10;

    private SignageContent()
    {
    }

    private SignageContent(
        Guid id,
        SignageContentType type,
        string title,
        string? body,
        string? url,
        int durationSeconds,
        bool isActive,
        int sortOrder,
        DateTimeOffset createdAtUtc)
    {
        Id = id;
        Type = type;
        Title = title;
        Body = body;
        Url = url;
        DurationSeconds = durationSeconds;
        IsActive = isActive;
        SortOrder = sortOrder;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public Guid Id { get; private set; }

    public SignageContentType Type { get; private set; }

    public string Title { get; private set; } = string.Empty;

    /// <summary>Metin ve slayt içeriklerinin gövdesi.</summary>
    public string? Body { get; private set; }

    /// <summary>Web sayfası içeriklerinin mutlak http/https adresi.</summary>
    public string? Url { get; private set; }

    public int DurationSeconds { get; private set; }

    public bool IsActive { get; private set; }

    public int SortOrder { get; private set; }

    /// <summary>Depodaki rastgele dosya adı; web kökü dışında, istemciye hiç dönmez.</summary>
    public string? MediaFileName { get; private set; }

    /// <summary>Sunucuda doğrulanmış MIME türü; yanıtta Content-Type olarak bu kullanılır.</summary>
    public string? MediaContentType { get; private set; }

    public long? MediaSizeBytes { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static SignageContent Create(
        Guid id,
        SignageContentType type,
        string title,
        string? body,
        string? url,
        int durationSeconds,
        bool isActive,
        int sortOrder,
        DateTimeOffset nowUtc)
    {
        GuardTitle(title);
        GuardBody(type, body);
        GuardUrl(type, url);
        GuardDuration(durationSeconds);
        GuardSortOrder(sortOrder);

        return new SignageContent(id, type, title, body, url, durationSeconds, isActive, sortOrder, nowUtc);
    }

    /// <summary>Tür sabittir; başlık, gövde/URL, süre ve aktiflik güncellenir (spec 0006 R-4, R-5).</summary>
    public void Update(
        string title,
        string? body,
        string? url,
        int durationSeconds,
        bool isActive,
        DateTimeOffset nowUtc)
    {
        GuardTitle(title);
        GuardBody(Type, body);
        GuardUrl(Type, url);
        GuardDuration(durationSeconds);

        Title = title;
        Body = body;
        Url = url;
        DurationSeconds = durationSeconds;
        IsActive = isActive;
        UpdatedAtUtc = nowUtc;
    }

    public void SetMedia(string fileName, string contentType, long sizeBytes, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new ArgumentException("Dosya adı boş olamaz.", nameof(fileName));
        }

        if (string.IsNullOrWhiteSpace(contentType))
        {
            throw new ArgumentException("İçerik türü boş olamaz.", nameof(contentType));
        }

        if (sizeBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeBytes), "Dosya boyutu sıfırdan büyük olmalıdır.");
        }

        MediaFileName = fileName;
        MediaContentType = contentType;
        MediaSizeBytes = sizeBytes;
        UpdatedAtUtc = nowUtc;
    }

    public void ClearMedia(DateTimeOffset nowUtc)
    {
        MediaFileName = null;
        MediaContentType = null;
        MediaSizeBytes = null;
        UpdatedAtUtc = nowUtc;
    }

    public void ChangeSortOrder(int sortOrder)
    {
        GuardSortOrder(sortOrder);
        SortOrder = sortOrder;
    }

    private static void GuardTitle(string title)
    {
        if (title is null)
        {
            throw new ArgumentNullException(nameof(title));
        }

        if (title.Length is 0 or > TitleMaxLength)
        {
            throw new ArgumentException($"Başlık 1 ile {TitleMaxLength} karakter arasında olmalıdır.", nameof(title));
        }
    }

    private static void GuardBody(SignageContentType type, string? body)
    {
        if (type is SignageContentType.Text or SignageContentType.Slide)
        {
            if (body is null || body.Length == 0 || body.Length > BodyMaxLength)
            {
                throw new ArgumentException($"Gövde 1 ile {BodyMaxLength} karakter arasında olmalıdır.", nameof(body));
            }
        }
        else if (body is not null)
        {
            throw new ArgumentException("Bu içerik türü gövde taşımaz.", nameof(body));
        }
    }

    private static void GuardUrl(SignageContentType type, string? url)
    {
        if (type == SignageContentType.WebPage)
        {
            if (url is null || url.Length == 0 || url.Length > UrlMaxLength || !SignageContentRules.IsValidWebUrl(url))
            {
                throw new ArgumentException("Geçerli bir http/https adresi zorunludur.", nameof(url));
            }
        }
        else if (url is not null)
        {
            throw new ArgumentException("Bu içerik türü adres taşımaz.", nameof(url));
        }
    }

    private static void GuardDuration(int durationSeconds)
    {
        if (durationSeconds is < DurationMinSeconds or > DurationMaxSeconds)
        {
            throw new ArgumentOutOfRangeException(
                nameof(durationSeconds),
                $"Süre {DurationMinSeconds} ile {DurationMaxSeconds} saniye arasında olmalıdır.");
        }
    }

    private static void GuardSortOrder(int sortOrder)
    {
        if (sortOrder < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(sortOrder), "Sıra numarası en az 1 olmalıdır.");
        }
    }
}
