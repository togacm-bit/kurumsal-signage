namespace KurumsalSignage.Domain.Signage;

/// <summary>
/// Signage ekranının tekil ayar kaydı (Id = sabit): sayaç başlangıç günü ve orta alan bilgi metni
/// (spec 0003 R-4, R-7). Boş bilgi metni geçerli bir durumdur.
/// </summary>
public sealed class SignageSettings
{
    public const int InfoTextMaxLength = 4000;
    public static readonly Guid SingletonId = Guid.Parse("00000000-0000-0000-0000-000000000001");

    private SignageSettings()
    {
    }

    private SignageSettings(DateOnly? counterStartDate, string infoText)
    {
        CounterStartDate = counterStartDate;
        InfoText = infoText;
    }

    /// <summary>Kaza kaydı yokken sayacın saymaya başladığı gün; null = sayaç yapılandırılmadı.</summary>
    public DateOnly? CounterStartDate { get; private set; }

    public string InfoText { get; private set; } = string.Empty;

    public static SignageSettings Create(DateOnly? counterStartDate, string infoText)
    {
        if (infoText is null)
        {
            throw new ArgumentNullException(nameof(infoText));
        }

        if (infoText.Length > InfoTextMaxLength)
        {
            throw new ArgumentException($"Bilgi metni en fazla {InfoTextMaxLength} karakter olabilir.", nameof(infoText));
        }

        return new SignageSettings(counterStartDate, infoText);
    }

    public void Update(DateOnly? counterStartDate, string infoText)
    {
        if (infoText is null)
        {
            throw new ArgumentNullException(nameof(infoText));
        }

        if (infoText.Length > InfoTextMaxLength)
        {
            throw new ArgumentException($"Bilgi metni en fazla {InfoTextMaxLength} karakter olabilir.", nameof(infoText));
        }

        CounterStartDate = counterStartDate;
        InfoText = infoText;
    }
}
