using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.UnitTests.Signage;

public sealed class SignageContentRulesTests
{
    private const long Mb = 1024 * 1024;

    private static readonly byte[] JpegHeader = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01];
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
    private static readonly byte[] WebPHeader = [(byte)'R', (byte)'I', (byte)'F', (byte)'F', 0x10, 0x00, 0x00, 0x00, (byte)'W', (byte)'E', (byte)'B', (byte)'P'];
    private static readonly byte[] Mp4Header = [0x00, 0x00, 0x00, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'i', (byte)'s', (byte)'o', (byte)'m'];
    private static readonly byte[] WebMHeader = [0x1A, 0x45, 0xDF, 0xA3, 0x93, 0x42, 0x82, 0x84, 0x77, 0x65, 0x62, 0x6D];
    private static readonly byte[] PdfHeader = [(byte)'%', (byte)'P', (byte)'D', (byte)'F', (byte)'-', (byte)'1', (byte)'.', (byte)'7', 0x0A, 0x00, 0x00, 0x00];

    [Fact]
    public void Defaults_MatchSpecLimits()
    {
        var limits = SignageContentLimits.Default;

        Assert.Equal(5 * Mb, limits.ImageMaxBytes);
        Assert.Equal(100 * Mb, limits.VideoMaxBytes);
        Assert.Equal(20 * Mb, limits.PdfMaxBytes);
        Assert.Equal(5 * Mb, limits.MaxFileBytes(SignageContentType.Image));
        Assert.Equal(5 * Mb, limits.MaxFileBytes(SignageContentType.Slide));
        Assert.Equal(100 * Mb, limits.MaxFileBytes(SignageContentType.Video));
        Assert.Equal(20 * Mb, limits.MaxFileBytes(SignageContentType.Pdf));
        Assert.Equal(100 * Mb, limits.MaxUploadBytes);
        Assert.Equal(101 * Mb, limits.MultipartBodyLengthLimit);
        Assert.Equal(10, SignageContent.DefaultDurationSeconds);
        Assert.Equal(3, SignageContent.DurationMinSeconds);
        Assert.Equal(300, SignageContent.DurationMaxSeconds);
        Assert.Equal(120, SignageContent.TitleMaxLength);
        Assert.Equal(2000, SignageContent.BodyMaxLength);
        Assert.Equal(2048, SignageContent.UrlMaxLength);
    }

    [Fact]
    public void FileSignature_AcceptsSupportedFormatsAndRejectsMismatches()
    {
        var limits = SignageContentLimits.Default;

        var validCases = new (SignageContentType Type, string Mime, byte[] Header)[]
        {
            (SignageContentType.Image, SignageContentRules.JpegMime, JpegHeader),
            (SignageContentType.Image, SignageContentRules.PngMime, PngHeader),
            (SignageContentType.Image, SignageContentRules.WebPMime, WebPHeader),
            (SignageContentType.Slide, SignageContentRules.PngMime, PngHeader),
            (SignageContentType.Video, SignageContentRules.Mp4Mime, Mp4Header),
            (SignageContentType.Video, SignageContentRules.WebMMime, WebMHeader),
            (SignageContentType.Pdf, SignageContentRules.PdfMime, PdfHeader)
        };

        foreach (var (type, mime, header) in validCases)
        {
            var result = SignageContentRules.ValidateFile(type, mime, header.Length, header, limits);
            Assert.Equal(ContentFileError.None, result.Error);
        }

        // MIME doğru, içerik başka bir türün imzasını taşıyor: uyuşmazlık.
        Assert.Equal(
            ContentFileError.SignatureMismatch,
            SignageContentRules.ValidateFile(SignageContentType.Image, SignageContentRules.PngMime, 12, JpegHeader, limits).Error);
        Assert.Equal(
            ContentFileError.SignatureMismatch,
            SignageContentRules.ValidateFile(SignageContentType.Pdf, SignageContentRules.PdfMime, 12, PngHeader, limits).Error);
        Assert.Equal(
            ContentFileError.SignatureMismatch,
            SignageContentRules.ValidateFile(SignageContentType.Video, SignageContentRules.Mp4Mime, 12, WebMHeader, limits).Error);

        // Kısa/boş önek imza sayılmaz.
        Assert.Equal(
            ContentFileError.SignatureMismatch,
            SignageContentRules.ValidateFile(SignageContentType.Video, SignageContentRules.Mp4Mime, 4, Mp4Header.AsSpan(0, 4), limits).Error);
        Assert.Equal(
            ContentFileError.SignatureMismatch,
            SignageContentRules.ValidateFile(SignageContentType.Image, SignageContentRules.JpegMime, 12, ReadOnlySpan<byte>.Empty, limits).Error);

        // MIME türe göre izinli değil (görüntüye PDF, videoya görüntü, metne dosya).
        Assert.Equal(
            ContentFileError.UnsupportedMime,
            SignageContentRules.ValidateFile(SignageContentType.Image, SignageContentRules.PdfMime, 12, PdfHeader, limits).Error);
        Assert.Equal(
            ContentFileError.UnsupportedMime,
            SignageContentRules.ValidateFile(SignageContentType.Video, SignageContentRules.JpegMime, 12, JpegHeader, limits).Error);
        Assert.Equal(
            ContentFileError.UnsupportedMime,
            SignageContentRules.ValidateFile(SignageContentType.Image, "image/gif", 12, JpegHeader, limits).Error);
        Assert.Equal(
            ContentFileError.FileNotAllowed,
            SignageContentRules.ValidateFile(SignageContentType.Text, SignageContentRules.JpegMime, 12, JpegHeader, limits).Error);
        Assert.Equal(
            ContentFileError.FileNotAllowed,
            SignageContentRules.ValidateFile(SignageContentType.WebPage, SignageContentRules.PdfMime, 12, PdfHeader, limits).Error);

        // Boyut sınırı: tam sınır kabul, bir bayt üstü red.
        Assert.Equal(
            ContentFileError.None,
            SignageContentRules.ValidateFile(SignageContentType.Image, SignageContentRules.PngMime, 5 * Mb, PngHeader, limits).Error);
        Assert.Equal(
            ContentFileError.TooLarge,
            SignageContentRules.ValidateFile(SignageContentType.Image, SignageContentRules.PngMime, 5 * Mb + 1, PngHeader, limits).Error);
        Assert.Equal(
            ContentFileError.TooLarge,
            SignageContentRules.ValidateFile(SignageContentType.Video, SignageContentRules.Mp4Mime, 100 * Mb + 1, Mp4Header, limits).Error);
        Assert.Equal(
            ContentFileError.TooLarge,
            SignageContentRules.ValidateFile(SignageContentType.Pdf, SignageContentRules.PdfMime, 20 * Mb + 1, PdfHeader, limits).Error);
        Assert.Equal(
            ContentFileError.EmptyFile,
            SignageContentRules.ValidateFile(SignageContentType.Image, SignageContentRules.PngMime, 0, PngHeader, limits).Error);

        // MIME parametreleri ve büyük harf normalleştirilir.
        Assert.Equal(
            ContentFileError.None,
            SignageContentRules.ValidateFile(SignageContentType.Image, "IMAGE/PNG; charset=binary", 12, PngHeader, limits).Error);
    }

    [Fact]
    public void ConfiguredLimits_AreClampedToSpecMaxima()
    {
        var defaults = SignageContentLimits.Default;

        // Azami üstü değerler spec azamilerine indirgenir.
        var clamped = SignageContentLimits.FromConfigured(999 * Mb, 999 * Mb, 999 * Mb);
        Assert.Equal(defaults.ImageMaxBytes, clamped.ImageMaxBytes);
        Assert.Equal(defaults.VideoMaxBytes, clamped.VideoMaxBytes);
        Assert.Equal(defaults.PdfMaxBytes, clamped.PdfMaxBytes);

        // Azami altı değerler aynen korunur.
        var lowered = SignageContentLimits.FromConfigured(1 * Mb, 2 * Mb, 1 * Mb);
        Assert.Equal(new SignageContentLimits(1 * Mb, 2 * Mb, 1 * Mb), lowered);

        // Null olanlar varsayılanı alır; karışık durumda da kırpma doğru çalışır.
        var mixed = SignageContentLimits.FromConfigured(imageBytes: 1 * Mb, videoBytes: 999 * Mb, pdfBytes: null);
        Assert.Equal(1 * Mb, mixed.ImageMaxBytes);
        Assert.Equal(100 * Mb, mixed.VideoMaxBytes);
        Assert.Equal(20 * Mb, mixed.PdfMaxBytes);

        Assert.Equal(defaults, SignageContentLimits.FromConfigured(null, null, null));
    }

    [Fact]
    public void ValidateFile_UsesConfiguredLimits()
    {
        var tiny = new SignageContentLimits(ImageMaxBytes: 100, VideoMaxBytes: 200, PdfMaxBytes: 300);

        Assert.Equal(
            ContentFileError.TooLarge,
            SignageContentRules.ValidateFile(SignageContentType.Image, SignageContentRules.PngMime, 101, PngHeader, tiny).Error);
        Assert.Equal(
            ContentFileError.None,
            SignageContentRules.ValidateFile(SignageContentType.Video, SignageContentRules.Mp4Mime, 200, Mp4Header, tiny).Error);
        Assert.Equal(300 + SignageContentLimits.MultipartOverheadBytes, tiny.MultipartBodyLengthLimit);
    }

    [Fact]
    public void WebUrl_AcceptsOnlyAbsoluteHttpAndHttps()
    {
        Assert.True(SignageContentRules.IsValidWebUrl("http://example.com"));
        Assert.True(SignageContentRules.IsValidWebUrl("https://example.com/path?q=1"));
        Assert.True(SignageContentRules.IsValidWebUrl("HTTPS://EXAMPLE.COM"));

        Assert.False(SignageContentRules.IsValidWebUrl("javascript:alert(1)"));
        Assert.False(SignageContentRules.IsValidWebUrl("data:text/html;base64,PHNjcmlwdD4="));
        Assert.False(SignageContentRules.IsValidWebUrl("file:///etc/passwd"));
        Assert.False(SignageContentRules.IsValidWebUrl("/relative/path"));
        Assert.False(SignageContentRules.IsValidWebUrl("example.com"));
        Assert.False(SignageContentRules.IsValidWebUrl(""));
        Assert.False(SignageContentRules.IsValidWebUrl(null));
        Assert.False(SignageContentRules.IsValidWebUrl("https://example.com/" + new string('a', 2048)));
    }

    [Fact]
    public void Duration_IsWithinThreeToThreeHundredSeconds()
    {
        Assert.False(SignageContentRules.IsValidDuration(2));
        Assert.True(SignageContentRules.IsValidDuration(3));
        Assert.True(SignageContentRules.IsValidDuration(300));
        Assert.False(SignageContentRules.IsValidDuration(301));
    }

    [Fact]
    public void Entity_EnforcesFieldRulesAndKeepsTypeImmutable()
    {
        var now = new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

        var content = SignageContent.Create(
            Guid.CreateVersion7(),
            SignageContentType.Text,
            "Başlık",
            "Gövde",
            null,
            SignageContent.DefaultDurationSeconds,
            isActive: true,
            sortOrder: 1,
            now);

        content.Update("Yeni başlık", "Yeni gövde", null, 30, isActive: false, now.AddMinutes(1));
        Assert.Equal("Yeni başlık", content.Title);
        Assert.Equal(30, content.DurationSeconds);
        Assert.False(content.IsActive);
        Assert.Equal(SignageContentType.Text, content.Type);

        content.SetMedia("abc.png", SignageContentRules.PngMime, 1234, now.AddMinutes(2));
        Assert.Equal("abc.png", content.MediaFileName);
        content.ClearMedia(now.AddMinutes(3));
        Assert.Null(content.MediaFileName);
        Assert.Null(content.MediaContentType);
        Assert.Null(content.MediaSizeBytes);

        Assert.Throws<ArgumentException>(() => SignageContent.Create(
            Guid.CreateVersion7(), SignageContentType.Text, "", "gövde", null, 10, true, 1, now));
        Assert.Throws<ArgumentException>(() => SignageContent.Create(
            Guid.CreateVersion7(), SignageContentType.Text, new string('a', 121), "gövde", null, 10, true, 1, now));
        Assert.Throws<ArgumentException>(() => SignageContent.Create(
            Guid.CreateVersion7(), SignageContentType.Text, "başlık", "", null, 10, true, 1, now));
        Assert.Throws<ArgumentException>(() => SignageContent.Create(
            Guid.CreateVersion7(), SignageContentType.Text, "başlık", new string('a', 2001), null, 10, true, 1, now));
        Assert.Throws<ArgumentException>(() => SignageContent.Create(
            Guid.CreateVersion7(), SignageContentType.WebPage, "başlık", null, "javascript:alert(1)", 10, true, 1, now));
        Assert.Throws<ArgumentException>(() => SignageContent.Create(
            Guid.CreateVersion7(), SignageContentType.WebPage, "başlık", "gövde", "https://example.com", 10, true, 1, now));
        Assert.Throws<ArgumentOutOfRangeException>(() => SignageContent.Create(
            Guid.CreateVersion7(), SignageContentType.Text, "başlık", "gövde", null, 2, true, 1, now));
        Assert.Throws<ArgumentOutOfRangeException>(() => SignageContent.Create(
            Guid.CreateVersion7(), SignageContentType.Text, "başlık", "gövde", null, 301, true, 1, now));
        Assert.Throws<ArgumentOutOfRangeException>(() => SignageContent.Create(
            Guid.CreateVersion7(), SignageContentType.Text, "başlık", "gövde", null, 10, true, 0, now));
    }
}
