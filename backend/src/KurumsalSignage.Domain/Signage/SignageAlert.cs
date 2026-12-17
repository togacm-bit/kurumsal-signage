namespace KurumsalSignage.Domain.Signage;

/// <summary>Anlık uyarı seviyeleri (spec 0007 R-1).</summary>
public enum SignageAlertLevel
{
    Info,
    Warning,
    Critical
}

/// <summary>
/// Signage ekranlarında gösterilen anlık uyarı (spec 0007 R-1, R-2, R-6, R-7). Aynı anda tek
/// aktif uyarı vardır; kayıt sabit bir kimlikle tekildir, yeni gönderim mevcut satırı ezerek
/// günceller. Süre bitişi <see cref="IsActive"/> ile gerçek zamana göre belirlenir.
/// </summary>
public sealed class SignageAlert
{
    public const int TitleMaxLength = 120;
    public const int MessageMaxLength = 500;
    public const int MinDurationSeconds = 10;
    public const int MaxDurationSeconds = 300;
    public const int DefaultDurationSeconds = 30;

    public static readonly Guid SingletonId = Guid.Parse("00000000-0000-0000-0000-000000000002");

    private SignageAlert()
    {
    }

    public Guid Id { get; private set; }

    public SignageAlertLevel Level { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string Message { get; private set; } = string.Empty;

    public DateTimeOffset SentAtUtc { get; private set; }

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public static SignageAlert SendNew(
        SignageAlertLevel level,
        string title,
        string message,
        int durationSeconds,
        DateTimeOffset nowUtc)
    {
        var alert = new SignageAlert { Id = SingletonId };
        alert.Send(level, title, message, durationSeconds, nowUtc);
        return alert;
    }

    /// <summary>Yeni gönderim mevcut aktif uyarının yerini alır (R-2).</summary>
    public void Send(
        SignageAlertLevel level,
        string title,
        string message,
        int durationSeconds,
        DateTimeOffset nowUtc)
    {
        if (!Enum.IsDefined(level))
        {
            throw new ArgumentException("Geçersiz uyarı seviyesi.", nameof(level));
        }

        if (title is null)
        {
            throw new ArgumentNullException(nameof(title));
        }

        if (title.Length is 0 or > TitleMaxLength)
        {
            throw new ArgumentException($"Başlık 1 ile {TitleMaxLength} karakter arasında olmalıdır.", nameof(title));
        }

        if (message is null)
        {
            throw new ArgumentNullException(nameof(message));
        }

        if (message.Length is 0 or > MessageMaxLength)
        {
            throw new ArgumentException($"Mesaj 1 ile {MessageMaxLength} karakter arasında olmalıdır.", nameof(message));
        }

        if (durationSeconds is < MinDurationSeconds or > MaxDurationSeconds)
        {
            throw new ArgumentOutOfRangeException(
                nameof(durationSeconds),
                $"Süre {MinDurationSeconds} ile {MaxDurationSeconds} saniye arasında olmalıdır.");
        }

        Level = level;
        Title = title;
        Message = message;
        SentAtUtc = nowUtc;
        ExpiresAtUtc = nowUtc.AddSeconds(durationSeconds);
    }

    /// <summary>Süre tam dolduğu anda uyarı aktif sayılmaz (ExpiresAtUtc &gt; now).</summary>
    public bool IsActive(DateTimeOffset nowUtc) => ExpiresAtUtc > nowUtc;

    /// <summary>Kalan süre saniye cinsinden yukarı yuvarlanır; süresi dolmuşsa 0.</summary>
    public int RemainingSeconds(DateTimeOffset nowUtc)
    {
        var remaining = (ExpiresAtUtc - nowUtc).TotalSeconds;
        return remaining <= 0 ? 0 : (int)Math.Ceiling(remaining);
    }
}
