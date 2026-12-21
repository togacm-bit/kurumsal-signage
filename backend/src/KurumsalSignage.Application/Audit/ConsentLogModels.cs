using KurumsalSignage.Application.Identity;
using KurumsalSignage.Domain.Audit;

namespace KurumsalSignage.Application.Audit;

/// <summary>Rıza türleri, olayları ve türetilmiş durum kodları (spec 0017 R-2, R-3).</summary>
public static class ConsentLogRules
{
    public const string StatusGranted = "granted";
    public const string StatusNotGiven = "not_given";
    public const string StatusWithdrawn = "withdrawn";

    public const string TextVersion = "v1";

    public static readonly IReadOnlyList<string> Types =
    [
        ConsentLogEntry.TypeAudio,
        ConsentLogEntry.TypeVideo
    ];

    public static bool IsKnownType(string? type) =>
        type is ConsentLogEntry.TypeAudio or ConsentLogEntry.TypeVideo;

    public static bool IsKnownEvent(string? eventName) =>
        eventName is ConsentLogEntry.EventGranted or ConsentLogEntry.EventWithdrawn;
}

/// <summary>Rıza türü ve durum kodlarının Türkçe etiketleri (spec 0017 R-3, R-6).</summary>
public static class ConsentLogLabels
{
    public static string TypeLabel(string type) => type switch
    {
        ConsentLogEntry.TypeAudio => "Ses",
        ConsentLogEntry.TypeVideo => "Görüntü",
        _ => type
    };

    public static string StatusLabel(string status) => status switch
    {
        ConsentLogRules.StatusGranted => "Verildi",
        ConsentLogRules.StatusWithdrawn => "Geri çekildi",
        _ => "Verilmedi"
    };
}

/// <summary>Sürüm etiketli sabit Türkçe aydınlatma metinleri (spec 0017 R-2).</summary>
public static class ConsentLogTexts
{
    public static string VersionFor(string type) => ConsentLogRules.TextVersion;

    public static string TextFor(string type) => type switch
    {
        ConsentLogEntry.TypeAudio =>
            "Canlı eğitim ve sınav oturumlarında sesimin işlenmesine (kayıt, iletim ve eğitmen "
            + "tarafından dinlenmesi) açık rıza veriyorum. Bu rızayı dilediğim zaman geri "
            + "çekebileceğimi biliyorum.",
        ConsentLogEntry.TypeVideo =>
            "Canlı eğitim ve sınav oturumlarında görüntümün işlenmesine (kamera görüntüsünün kaydı, "
            + "iletimi ve eğitmen tarafından görülmesi) açık rıza veriyorum. Bu rızayı dilediğim "
            + "zaman geri çekebileceğimi biliyorum.",
        _ => string.Empty
    };
}

/// <summary>Kullanıcının kendi rıza durumu: tür başına sürüm etiketli metin ve güncel durum.</summary>
public sealed record MyConsentItemView(
    string Type,
    string TypeLabel,
    string TextVersion,
    string Text,
    string Status,
    string StatusLabel);

/// <summary>Kullanıcının kendi rıza görünümü (spec 0017 R-2, R-3): Ses → Görüntü sırasıyla iki satır.</summary>
public sealed record MyConsentView(IReadOnlyList<MyConsentItemView> Items);

/// <summary>Yönetici Rıza Kayıtları satırı (spec 0017 R-6): dar alan kümesi, en son olaydan türetilmiş durum.</summary>
public sealed record ConsentRecordRowView(
    Guid UserId,
    string? Username,
    string? DisplayName,
    string Type,
    string TypeLabel,
    string Status,
    string StatusLabel,
    DateTimeOffset? LastEventAtUtc);

/// <summary>Yönetici Rıza Kayıtları listesi: personel kullanıcıları × Ses/Görüntü satırları.</summary>
public sealed record ConsentRecordsView(IReadOnlyList<ConsentRecordRowView> Items);

public static class ConsentLogErrors
{
    public static ServiceError Forbidden() =>
        new("forbidden", "Bu işlem için yetkiniz yok.");

    public static ServiceError InvalidRequest() =>
        new("invalid_request", "Geçersiz istek.");

    public static ServiceError InvalidType() =>
        new("invalid_type", "Geçersiz rıza türü.");

    public static ServiceError InvalidEvent() =>
        new("invalid_event", "Geçersiz rıza olayı.");
}
