using KurumsalSignage.Application.Identity;
using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Application.Signage;

/// <summary>Signage ekranının tüm durumunu taşıyan payload (spec 0003 R-1, R-2, R-4, R-7; 0004 R-1; 0006 R-6; 0007 R-3; 0014 R-1).</summary>
public sealed record SignageScreenState(
    bool CounterConfigured,
    int? DaysWithoutAccident,
    string InfoText,
    SignageWeather? Weather,
    IReadOnlyList<SignageScreenContent> Contents,
    SignageScreenAlert? Alert,
    SignageBroadcast? Broadcast);

/// <summary>
/// Ekrandaki canlı yayın durumu (spec 0014 R-1..R-3): aktif canlı sınav ve aktif canlı eğitim.
/// İkisi de yoksa payload'da null gelir. Öncelik (uyarı → sınav → eğitim) istemcide uygulanır.
/// </summary>
public sealed record SignageBroadcast(
    SignageBroadcastQuiz? Quiz,
    SignageBroadcastTraining? Training);

/// <summary>Ekranda gösterilen aktif canlı sınav (spec 0014 R-2); katılımcı/cevap verisi yoktur.</summary>
public sealed record SignageBroadcastQuiz(
    Guid SessionId,
    DateTimeOffset StartedAtUtc,
    SignageBroadcastQuestion? CurrentQuestion);

/// <summary>
/// Ekranda gösterilen canlı sınav sorusu. <see cref="CorrectAnswer"/> yalnız soru kapalıyken
/// dolu olur; açık soruda null'dır (0011 genel görünüm kuralı).
/// </summary>
public sealed record SignageBroadcastQuestion(
    Guid Id,
    int Order,
    int TotalQuestions,
    string Text,
    IReadOnlyList<string> Options,
    bool IsOpen,
    int DurationSeconds,
    int RemainingSeconds,
    string? CorrectAnswer);

/// <summary>
/// Ekranda gösterilen aktif canlı eğitim (spec 0014 R-3; 0018 R-5). Sunum içeriği yalnız
/// yetkili rollere döner; <c>Katılımcı</c> rolünde <see cref="Presentation"/> null'dır (R-4).
/// </summary>
public sealed record SignageBroadcastTraining(
    Guid Id,
    string Title,
    string? Description,
    IReadOnlyList<string> EquipmentNames,
    DateTimeOffset StartedAtUtc,
    SignageBroadcastPresentation? Presentation = null,
    SignageBroadcastMedia? Media = null);

/// <summary>
/// Signage ekranının eğitmen medyasını izlemesi için kısa ömürlü, yalnız-abone LiveKit jetonu
/// (spec 0035 R-5). Yalnız eğitmen ana odasına bağlanır; katılımcı medyası veya adı içermez.
/// </summary>
public sealed record SignageBroadcastMedia(
    string Url,
    string Room,
    string Token,
    DateTimeOffset ExpiresAtUtc);

/// <summary>Signage ekranında gösterilen o anki eğitim sunumu (spec 0018 R-5); salt-okunurdur.</summary>
public sealed record SignageBroadcastPresentation(
    int Position,
    int Total,
    SignageContentType Type,
    string Title,
    string? Body,
    string? Url,
    string? MediaUrl);

/// <summary>Ekranın gösterdiği aktif anlık uyarı (spec 0007 R-3, R-4): kalan süre sunucu saatinden.</summary>
public sealed record SignageScreenAlert(
    SignageAlertLevel Level,
    string Title,
    string Message,
    DateTimeOffset SentAtUtc,
    DateTimeOffset ExpiresAtUtc,
    int RemainingSeconds);

/// <summary>Yönetim arayüzüne dönen aktif uyarı görünümü (kalan süre dahil).</summary>
public sealed record SignageAlertView(
    SignageAlertLevel Level,
    string Title,
    string Message,
    DateTimeOffset SentAtUtc,
    DateTimeOffset ExpiresAtUtc,
    int RemainingSeconds);

public sealed record SignageActiveAlertResponse(SignageAlertView? Alert);

/// <summary>Uyarı gönderme girdisi; <see cref="Level"/> endpoint'te ayrıştırılır, süre boşsa 30 sn.</summary>
public sealed record SignageAlertInput(
    SignageAlertLevel? Level,
    string? Title,
    string? Message,
    int? DurationSeconds);

/// <summary>Ekranın döngüde göstereceği aktif içerik özeti (sıra numarasına göre).</summary>
public sealed record SignageScreenContent(
    Guid Id,
    SignageContentType Type,
    string Title,
    string? Body,
    string? Url,
    int DurationSeconds,
    string? MediaUrl);

/// <summary>Yönetim listesinde dönen içerik özeti; depolama yolu veya uydu detayı içermez.</summary>
public sealed record SignageContentSummary(
    Guid Id,
    SignageContentType Type,
    string Title,
    string? Body,
    string? Url,
    int DurationSeconds,
    bool IsActive,
    int SortOrder,
    string? MediaUrl,
    string? MediaContentType,
    long? MediaSizeBytes,
    DateTimeOffset UpdatedAtUtc);

/// <summary>İçerik oluşturma/düzenleme girdisi (multipart form alanlarından ayrıştırılmış).</summary>
public sealed record SignageContentInput(
    SignageContentType Type,
    string? Title,
    string? Body,
    string? Url,
    int DurationSeconds,
    bool IsActive);

/// <summary>
/// Yüklenen dosya soyutlaması: Application katmanı ASP.NET tiplerine bağımlı olmadan iki kez
/// akış açabilir (imza öneki + depolama).
/// </summary>
public sealed record ContentFileUpload(
    Func<Stream> OpenReadStream,
    long SizeBytes,
    string? DeclaredContentType);

/// <summary>Dosya indirme yanıtı: doğrulanmış MIME türüyle akış.</summary>
public sealed record ContentFileDownload(Stream Content, string ContentType, long Length);

/// <summary>İçerik medya dosyasının istemciye açılan göreli adresi.</summary>
public static class SignageContentUrls
{
    public static string File(Guid id) => $"/api/signage/contents/{id}/file";
}

/// <summary>Ekranda gösterilen hava durumu (kısa Türkçe açıklama + tam sayı °C; spec 0004).</summary>
public sealed record SignageWeather(
    string Description,
    int TemperatureC,
    IReadOnlyList<SignageWeatherDetail> Details);

/// <summary>Ekranda gösterilen seçili hava durumu detayı satırı (spec 0015 R-4).</summary>
public sealed record SignageWeatherDetail(string Key, string Label, string Value);

/// <summary>Hava durumu çekiminde kullanılan enlem/boylam (spec 0004; 0034 konum seçimi).</summary>
public sealed record WeatherCoordinates(double Latitude, double Longitude);

/// <summary>Yönetim ekranından kaydedilen hava durumu konumu (spec 0034).</summary>
public sealed record WeatherLocation(string Name, double Latitude, double Longitude);

/// <summary>Dış geocoding servisinden dönen konum adayı (spec 0034).</summary>
public sealed record WeatherGeocodingResult(
    string Name,
    string? Region,
    string Country,
    double Latitude,
    double Longitude);

/// <summary>Konum arama yanıtı (spec 0034).</summary>
public sealed record WeatherLocationSearchResponse(IReadOnlyList<WeatherGeocodingResult> Results);

/// <summary>Hava durumu detay ayarı ekranının durumu (spec 0015 R-2, R-7; 0034 konum); kanonik sıralı anahtarlar.</summary>
public sealed record WeatherSettingsState(IReadOnlyList<string> Details, WeatherLocation? Location);

public sealed record AccidentSummary(
    Guid Id,
    DateOnly Date,
    string? Description,
    DateTimeOffset RecordedAtUtc);

public sealed record SignageSettingsState(
    DateOnly? CounterStartDate,
    string InfoText);

public static class SignageErrors
{
    public static ServiceError Forbidden() =>
        new("forbidden", "Bu işlem için yetkiniz yok.");

    public static ServiceError FutureAccidentDate() =>
        new("future_accident_date", "Kaza tarihi bugünden sonraki bir gün olamaz.");

    public static ServiceError FutureStartDate() =>
        new("future_start_date", "Başlangıç günü bugünden sonraki bir gün olamaz.");

    public static ServiceError DescriptionTooLong() =>
        new("description_too_long", $"Açıklama en fazla {AccidentRecord.DescriptionMaxLength} karakter olabilir.");

    public static ServiceError InfoTextTooLong() =>
        new("info_text_too_long", $"Bilgi metni en fazla {SignageSettings.InfoTextMaxLength} karakter olabilir.");

    public static ServiceError InvalidWeatherDetail() =>
        new("weather_invalid_detail", "Geçersiz hava durumu detayı.");

    public static ServiceError InvalidWeatherLocation() =>
        new("weather_invalid_location", "Geçersiz hava durumu konumu.");

    public static ServiceError InvalidWeatherQuery() =>
        new("weather_invalid_query", "Arama metni en az 2, en fazla 80 karakter olmalıdır.");

    public static ServiceError WeatherGeocodingUnavailable() =>
        new("weather_geocoding_unavailable", "Konum araması şu an yapılamadı. Lütfen daha sonra tekrar deneyin.");

    public static ServiceError InvalidContentType() =>
        new("invalid_content_type", "Geçersiz içerik türü.");

    public static ServiceError ContentNotFound() =>
        new("content_not_found", "İçerik bulunamadı.");

    public static ServiceError ContentTypeImmutable() =>
        new("content_type_immutable", "İçerik türü sonradan değiştirilemez.");

    public static ServiceError TitleRequired() =>
        new("title_required", "Başlık zorunludur.");

    public static ServiceError TitleTooLong() =>
        new("title_too_long", $"Başlık en fazla {SignageContent.TitleMaxLength} karakter olabilir.");

    public static ServiceError BodyRequired() =>
        new("body_required", "Metin gövdesi zorunludur.");

    public static ServiceError BodyTooLong() =>
        new("body_too_long", $"Gövde en fazla {SignageContent.BodyMaxLength} karakter olabilir.");

    public static ServiceError UrlRequired() =>
        new("url_required", "Web sayfası adresi zorunludur.");

    public static ServiceError UrlTooLong() =>
        new("url_too_long", $"Adres en fazla {SignageContent.UrlMaxLength} karakter olabilir.");

    public static ServiceError UrlInvalid() =>
        new("url_invalid", "Adres http:// veya https:// ile başlayan geçerli bir adres olmalıdır.");

    public static ServiceError InvalidDuration() =>
        new("invalid_duration", $"Süre {SignageContent.DurationMinSeconds} ile {SignageContent.DurationMaxSeconds} saniye arasında olmalıdır.");

    public static ServiceError FileRequired() =>
        new("file_required", "Bu içerik türü için dosya seçmelisiniz.");

    public static ServiceError FileNotAllowed() =>
        new("file_not_allowed", "Bu içerik türüne dosya eklenemez.");

    public static ServiceError UnsupportedFileType() =>
        new("unsupported_file_type", "Dosya türü desteklenmiyor. Görüntü için JPEG, PNG veya WebP; video için MP4 veya WebM; PDF için PDF yükleyin.");

    public static ServiceError FileSignatureMismatch() =>
        new("file_signature_mismatch", "Dosyanın içeriği beyan edilen dosya türüyle uyuşmuyor.");

    public static ServiceError FileEmpty() =>
        new("file_empty", "Dosya boş görünüyor.");

    public static ServiceError FileTooLarge(long maxBytes) =>
        new("file_too_large", $"Dosya boyutu çok büyük. En fazla {maxBytes / SignageContentLimits.OneMegabyte} MB yükleyebilirsiniz.");

    public static ServiceError InvalidContentOrder() =>
        new("invalid_content_order", "Sıralama isteği mevcut içeriklerle uyuşmuyor.");

    public static ServiceError InvalidActiveState() =>
        new("invalid_active_state", "Aktiflik değeri true veya false olmalıdır.");

    public static ServiceError InvalidAlertLevel() =>
        new("invalid_alert_level", "Geçersiz uyarı seviyesi.");

    public static ServiceError AlertTitleRequired() =>
        new("alert_title_required", "Uyarı başlığı zorunludur.");

    public static ServiceError AlertTitleTooLong() =>
        new("alert_title_too_long", $"Uyarı başlığı en fazla {SignageAlert.TitleMaxLength} karakter olabilir.");

    public static ServiceError AlertMessageRequired() =>
        new("alert_message_required", "Uyarı mesajı zorunludur.");

    public static ServiceError AlertMessageTooLong() =>
        new("alert_message_too_long", $"Uyarı mesajı en fazla {SignageAlert.MessageMaxLength} karakter olabilir.");

    public static ServiceError InvalidAlertDuration() =>
        new("invalid_alert_duration", $"Süre {SignageAlert.MinDurationSeconds} ile {SignageAlert.MaxDurationSeconds} saniye arasında olmalıdır.");

    public static ServiceError AlertNotFound() =>
        new("alert_not_found", "Aktif uyarı yok.");

    public static ServiceError OperationConflict() =>
        new("operation_conflict", "İşlem yoğunluğu nedeniyle tamamlanamadı, lütfen tekrar deneyin.");
}
