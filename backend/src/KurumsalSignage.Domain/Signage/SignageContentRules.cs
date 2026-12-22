namespace KurumsalSignage.Domain.Signage;

/// <summary>Yüklenen dosyanın reddedilme nedeni (spec 0006 R-2).</summary>
public enum ContentFileError
{
    None,
    FileNotAllowed,
    UnsupportedMime,
    EmptyFile,
    SignatureMismatch,
    TooLarge
}

/// <summary>Dosya doğrulama sonucu: hata nedeni (<see cref="ContentFileError.None"/> = geçerli) ve o tür için azami bayt.</summary>
public sealed record FileValidationResult(ContentFileError Error, long MaxBytes);

/// <summary>
/// İçerik dosyalarının boyut limitleri (spec 0006 R-2). Varsayılanlar spec azami değerleridir:
/// görüntü/slayt görseli 5 MB, video 100 MB, PDF 20 MB. Yapılandırma değerleri
/// <c>Signage:Content</c> bölümünden okunur (B-7: azami değerlerle sınırlama ertelendi).
/// </summary>
public sealed record SignageContentLimits(
    long ImageMaxBytes,
    long VideoMaxBytes,
    long PdfMaxBytes)
{
    public const long OneMegabyte = 1024 * 1024;

    /// <summary>Multipart sınır/başlık payı: form ve sınır baytları için 1 MB ek gövde alanı.</summary>
    public const long MultipartOverheadBytes = OneMegabyte;

    public static SignageContentLimits Default { get; } = new(
        ImageMaxBytes: 5 * OneMegabyte,
        VideoMaxBytes: 100 * OneMegabyte,
        PdfMaxBytes: 20 * OneMegabyte);

    /// <summary>En büyük dosya limiti; gövde limitleri bundan türetilir.</summary>
    public long MaxUploadBytes => Math.Max(ImageMaxBytes, Math.Max(VideoMaxBytes, PdfMaxBytes));

    /// <summary>Multipart gövde üst sınırı (FormOptions.MultipartBodyLengthLimit ve endpoint limiti).</summary>
    public long MultipartBodyLengthLimit => MaxUploadBytes + MultipartOverheadBytes;

    public long MaxFileBytes(SignageContentType contentType) => contentType switch
    {
        SignageContentType.Image or SignageContentType.Slide => ImageMaxBytes,
        SignageContentType.Video => VideoMaxBytes,
        SignageContentType.Pdf => PdfMaxBytes,
        _ => 0
    };

    /// <summary>
    /// Yapılandırılan limitleri spec azamileriyle sınırlar (config yalnız küçültebilir; B-7):
    /// null olan değer varsayılandan alınır, azami üstü değer azamiye indirgenir. Doğrulama
    /// (pozitiflik, ayrıştırma) çağıran API katmanındadır.
    /// </summary>
    public static SignageContentLimits FromConfigured(long? imageBytes, long? videoBytes, long? pdfBytes)
    {
        var maxima = Default;
        return new SignageContentLimits(
            Math.Min(imageBytes ?? maxima.ImageMaxBytes, maxima.ImageMaxBytes),
            Math.Min(videoBytes ?? maxima.VideoMaxBytes, maxima.VideoMaxBytes),
            Math.Min(pdfBytes ?? maxima.PdfMaxBytes, maxima.PdfMaxBytes));
    }
}

/// <summary>
/// İçerik alan ve dosya kurallarının saf kararları (spec 0006 R-1, R-2, R-3): web adresi şeması,
/// türe göre izinli MIME ve gerçek içerik imzası (magic-byte) eşleşmesi.
/// </summary>
public static class SignageContentRules
{
    public const string JpegMime = "image/jpeg";
    public const string PngMime = "image/png";
    public const string WebPMime = "image/webp";
    public const string Mp4Mime = "video/mp4";
    public const string WebMMime = "video/webm";
    public const string PdfMime = "application/pdf";

    /// <summary>Doğrulanmış MIME türünden depolama dosya uzantısı (kopyalama dahil tüm çağıranlar kullanır).</summary>
    public static string ExtensionForMime(string mime) => mime switch
    {
        JpegMime => ".jpg",
        PngMime => ".png",
        WebPMime => ".webp",
        Mp4Mime => ".mp4",
        WebMMime => ".webm",
        PdfMime => ".pdf",
        _ => ".bin"
    };

    /// <summary>İmza kontrolü için gereken en uzun önek (WebP: 12 bayt).</summary>
    public const int SignaturePrefixLength = 12;

    public static bool RequiresFile(SignageContentType contentType) =>
        contentType is SignageContentType.Image or SignageContentType.Video or SignageContentType.Pdf;

    public static bool AllowsFile(SignageContentType contentType) =>
        contentType is SignageContentType.Image or SignageContentType.Video or SignageContentType.Slide or SignageContentType.Pdf;

    public static bool RequiresBody(SignageContentType contentType) =>
        contentType is SignageContentType.Text or SignageContentType.Slide;

    public static bool RequiresUrl(SignageContentType contentType) =>
        contentType == SignageContentType.WebPage;

    public static bool IsValidDuration(int durationSeconds) =>
        durationSeconds is >= SignageContent.DurationMinSeconds and <= SignageContent.DurationMaxSeconds;

    /// <summary>Yalnız mutlak http:// veya https:// adresleri; göreli adres ve diğer şemalar reddedilir.</summary>
    public static bool IsValidWebUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || url.Length > SignageContent.UrlMaxLength)
        {
            return false;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return false;
        }

        return uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
    }

    /// <summary>MIME parametrelerini (charset vb.) atar; karşılaştırma küçük harfle yapılır.</summary>
    public static string NormalizeMime(string? declaredMime)
    {
        if (string.IsNullOrWhiteSpace(declaredMime))
        {
            return string.Empty;
        }

        var value = declaredMime.Trim();
        var semicolon = value.IndexOf(';');
        if (semicolon >= 0)
        {
            value = value[..semicolon];
        }

        return value.Trim().ToLowerInvariant();
    }

    public static bool IsAllowedMime(SignageContentType contentType, string? declaredMime)
    {
        var mime = NormalizeMime(declaredMime);
        return contentType switch
        {
            SignageContentType.Image or SignageContentType.Slide => mime is JpegMime or PngMime or WebPMime,
            SignageContentType.Video => mime is Mp4Mime or WebMMime,
            SignageContentType.Pdf => mime == PdfMime,
            _ => false
        };
    }

    /// <summary>Beyan edilen MIME'ın gerçek dosya imzasıyla uyuşup uyuşmadığı.</summary>
    public static bool MatchesSignature(string? declaredMime, ReadOnlySpan<byte> prefix)
    {
        switch (NormalizeMime(declaredMime))
        {
            case JpegMime:
                return prefix.Length >= 3
                    && prefix[0] == 0xFF && prefix[1] == 0xD8 && prefix[2] == 0xFF;
            case PngMime:
                return prefix.Length >= 8
                    && prefix[0] == 0x89 && prefix[1] == 0x50 && prefix[2] == 0x4E && prefix[3] == 0x47
                    && prefix[4] == 0x0D && prefix[5] == 0x0A && prefix[6] == 0x1A && prefix[7] == 0x0A;
            case WebPMime:
                return prefix.Length >= 12
                    && prefix[0] == (byte)'R' && prefix[1] == (byte)'I' && prefix[2] == (byte)'F' && prefix[3] == (byte)'F'
                    && prefix[8] == (byte)'W' && prefix[9] == (byte)'E' && prefix[10] == (byte)'B' && prefix[11] == (byte)'P';
            case Mp4Mime:
                return prefix.Length >= 8
                    && prefix[4] == (byte)'f' && prefix[5] == (byte)'t' && prefix[6] == (byte)'y' && prefix[7] == (byte)'p';
            case WebMMime:
                return prefix.Length >= 4
                    && prefix[0] == 0x1A && prefix[1] == 0x45 && prefix[2] == 0xDF && prefix[3] == 0xA3;
            case PdfMime:
                return prefix.Length >= 5
                    && prefix[0] == (byte)'%' && prefix[1] == (byte)'P' && prefix[2] == (byte)'D'
                    && prefix[3] == (byte)'F' && prefix[4] == (byte)'-';
            default:
                return false;
        }
    }

    /// <summary>
    /// Türe göre dosya doğrulaması: dosya türü izinli mi, MIME bu içerik türünde izinli mi, boyut
    /// sınırın içinde mi ve gerçek imza beyan edilen MIME ile uyuşuyor mu (spec 0006 R-2).
    /// </summary>
    public static FileValidationResult ValidateFile(
        SignageContentType contentType,
        string? declaredMime,
        long sizeBytes,
        ReadOnlySpan<byte> prefix,
        SignageContentLimits limits)
    {
        var maxBytes = limits.MaxFileBytes(contentType);
        if (!AllowsFile(contentType))
        {
            return new FileValidationResult(ContentFileError.FileNotAllowed, 0);
        }

        if (!IsAllowedMime(contentType, declaredMime))
        {
            return new FileValidationResult(ContentFileError.UnsupportedMime, maxBytes);
        }

        if (sizeBytes <= 0)
        {
            return new FileValidationResult(ContentFileError.EmptyFile, maxBytes);
        }

        if (sizeBytes > maxBytes)
        {
            return new FileValidationResult(ContentFileError.TooLarge, maxBytes);
        }

        if (!MatchesSignature(declaredMime, prefix))
        {
            return new FileValidationResult(ContentFileError.SignatureMismatch, maxBytes);
        }

        return new FileValidationResult(ContentFileError.None, maxBytes);
    }
}
