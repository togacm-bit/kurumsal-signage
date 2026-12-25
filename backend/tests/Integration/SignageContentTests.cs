using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class SignageContentTests : IdentityTestBase
{
    private const string ContentsUrl = "/api/signage/contents";

    public SignageContentTests(PostgresFixture postgres) : base(postgres)
    {
    }

    // Küçük limit override'ı: görüntü 1 MB, video 2 MB, PDF 1 MB → form gövde limiti 3 MB.
    protected override SignageApiFactory CreateFactory() =>
        new(ConnectionString)
        {
            SignageSettings = new Dictionary<string, string?>
            {
                ["Signage:Content:ImageMaxMb"] = "1",
                ["Signage:Content:VideoMaxMb"] = "2",
                ["Signage:Content:PdfMaxMb"] = "1"
            }
        };

    private static byte[] PngBytes(int totalLength = 64)
    {
        var bytes = new byte[Math.Max(totalLength, 8)];
        byte[] header = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        header.CopyTo(bytes, 0);
        return bytes;
    }

    private static byte[] JpegBytes(int totalLength = 64)
    {
        var bytes = new byte[Math.Max(totalLength, 4)];
        byte[] header = [0xFF, 0xD8, 0xFF, 0xE0];
        header.CopyTo(bytes, 0);
        return bytes;
    }

    private static byte[] Mp4Bytes(int totalLength = 64)
    {
        var bytes = new byte[Math.Max(totalLength, 12)];
        byte[] header = [0x00, 0x00, 0x00, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'i', (byte)'s', (byte)'o', (byte)'m'];
        header.CopyTo(bytes, 0);
        return bytes;
    }

    private static byte[] PdfBytes(int totalLength = 32)
    {
        var bytes = new byte[Math.Max(totalLength, 8)];
        byte[] header = [(byte)'%', (byte)'P', (byte)'D', (byte)'F', (byte)'-', (byte)'1', (byte)'.', (byte)'7'];
        header.CopyTo(bytes, 0);
        return bytes;
    }

    private async Task<HttpResponseMessage> SendContentFormAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        Dictionary<string, string?> fields,
        (string FieldName, string FileName, string ContentType, byte[] Content)? file = null,
        bool includeAntiforgeryToken = true,
        string? antiforgeryToken = null)
    {
        using var form = new MultipartFormDataContent();
        foreach (var (key, value) in fields)
        {
            if (value is not null)
            {
                form.Add(new StringContent(value, Encoding.UTF8), key);
            }
        }

        if (file is not null)
        {
            var fileContent = new ByteArrayContent(file.Value.Content);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(file.Value.ContentType);
            form.Add(fileContent, file.Value.FieldName, file.Value.FileName);
        }

        using var request = new HttpRequestMessage(method, url) { Content = form };
        if (includeAntiforgeryToken)
        {
            request.Headers.Add(
                "X-XSRF-TOKEN",
                antiforgeryToken ?? await SignageApiFactory.GetAntiforgeryTokenAsync(client));
        }

        return await client.SendAsync(request);
    }

    private Task<HttpResponseMessage> CreateTextAsync(
        HttpClient client,
        string title,
        string? body = "Bilgilendirme metni",
        int durationSeconds = 10,
        bool isActive = true,
        bool includeAntiforgeryToken = true) =>
        SendContentFormAsync(
            client,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Text",
                ["title"] = title,
                ["body"] = body,
                ["durationSeconds"] = durationSeconds.ToString(),
                ["isActive"] = isActive ? "true" : "false"
            },
            includeAntiforgeryToken: includeAntiforgeryToken);

    private async Task<Guid> CreateTextAndGetIdAsync(HttpClient client, string title, bool isActive = true)
    {
        using var response = await CreateTextAsync(client, title, isActive: isActive);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<HttpResponseMessage> DeleteContentAsync(
        HttpClient client,
        Guid id,
        bool includeAntiforgeryToken = true)
    {
        var token = includeAntiforgeryToken ? await SignageApiFactory.GetAntiforgeryTokenAsync(client) : null;
        return await SignageApiFactory.SendJsonAsync(client, HttpMethod.Delete, $"{ContentsUrl}/{id}", body: null, token);
    }

    private string[] StoredFiles() =>
        Directory.Exists(Factory.StoragePath) ? Directory.GetFiles(Factory.StoragePath) : [];

    [Fact]
    public async Task ContentManagement_Crud_PersistsAllContentTypes()
    {
        var admin = await CreateAdminClientAsync();

        using var text = await CreateTextAsync(admin, "Metin içerik");
        Assert.Equal(HttpStatusCode.Created, text.StatusCode);
        using var textJson = await ReadJsonAsync(text);
        var textId = textJson.RootElement.GetProperty("id").GetGuid();
        Assert.Equal("Text", textJson.RootElement.GetProperty("type").GetString());
        Assert.Equal(1, textJson.RootElement.GetProperty("sortOrder").GetInt32());
        Assert.Equal("Bilgilendirme metni", textJson.RootElement.GetProperty("body").GetString());

        using var slide = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Slide",
                ["title"] = "Slayt içerik",
                ["body"] = "Slayt gövdesi",
                ["durationSeconds"] = "15",
                ["isActive"] = "true"
            },
            ("file", "slide.png", "image/png", PngBytes()));
        Assert.Equal(HttpStatusCode.Created, slide.StatusCode);

        using var image = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Image",
                ["title"] = "Görsel içerik",
                ["durationSeconds"] = "12",
                ["isActive"] = "true"
            },
            ("file", "photo.png", "image/png", PngBytes()));
        Assert.Equal(HttpStatusCode.Created, image.StatusCode);
        using var imageJson = await ReadJsonAsync(image);
        var imageId = imageJson.RootElement.GetProperty("id").GetGuid();
        Assert.Equal($"{ContentsUrl}/{imageId}/file", imageJson.RootElement.GetProperty("mediaUrl").GetString());

        using var video = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Video",
                ["title"] = "Video içerik",
                ["durationSeconds"] = "20",
                ["isActive"] = "true"
            },
            ("file", "clip.mp4", "video/mp4", Mp4Bytes()));
        Assert.Equal(HttpStatusCode.Created, video.StatusCode);

        using var pdf = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Pdf",
                ["title"] = "PDF içerik",
                ["durationSeconds"] = "25",
                ["isActive"] = "true"
            },
            ("file", "doc.pdf", "application/pdf", PdfBytes()));
        Assert.Equal(HttpStatusCode.Created, pdf.StatusCode);

        using var web = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "WebPage",
                ["title"] = "Web içerik",
                ["url"] = "https://example.com/isg",
                ["durationSeconds"] = "30",
                ["isActive"] = "true"
            });
        Assert.Equal(HttpStatusCode.Created, web.StatusCode);

        using var list = await admin.GetAsync(ContentsUrl);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var listJson = await ReadJsonAsync(list);
        var items = listJson.RootElement.EnumerateArray().ToList();
        Assert.Equal(6, items.Count);
        Assert.Equal(new[] { "Text", "Slide", "Image", "Video", "Pdf", "WebPage" },
            items.Select(item => item.GetProperty("type").GetString()).ToArray());
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6 },
            items.Select(item => item.GetProperty("sortOrder").GetInt32()).ToArray());

        // Güncelleme: başlık/gövde/süre/aktiflik değişir, tür sabit kalır; yeni istemci kalıcılığı görür.
        using var update = await SendContentFormAsync(
            admin,
            HttpMethod.Put,
            $"{ContentsUrl}/{textId}",
            new Dictionary<string, string?>
            {
                ["type"] = "Text",
                ["title"] = "Güncel metin",
                ["body"] = "Güncel gövde",
                ["durationSeconds"] = "45",
                ["isActive"] = "false"
            });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        using var secondClient = await CreateClientAndWaitAsync();
        using var login = await SignageApiFactory.LoginAsync(
            secondClient, SignageApiFactory.AdminUsername, "admin-new-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var persisted = await secondClient.GetAsync(ContentsUrl);
        using var persistedJson = await ReadJsonAsync(persisted);
        var persistedText = persistedJson.RootElement.EnumerateArray()
            .Single(item => item.GetProperty("id").GetGuid() == textId);
        Assert.Equal("Güncel metin", persistedText.GetProperty("title").GetString());
        Assert.Equal("Güncel gövde", persistedText.GetProperty("body").GetString());
        Assert.Equal(45, persistedText.GetProperty("durationSeconds").GetInt32());
        Assert.False(persistedText.GetProperty("isActive").GetBoolean());
        Assert.Equal("Text", persistedText.GetProperty("type").GetString());

        // Silme: listeden kalkar (personel oturumu tekildir; ikinci giriş birinciyi devraldı).
        using var deleted = await DeleteContentAsync(secondClient, textId);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using var afterDelete = await secondClient.GetAsync(ContentsUrl);
        using var afterDeleteJson = await ReadJsonAsync(afterDelete);
        Assert.Equal(5, afterDeleteJson.RootElement.GetArrayLength());
    }

    [Fact]
    public async Task ContentManagement_RejectsEmptyAndOverLimitFields()
    {
        var admin = await CreateAdminClientAsync();

        using var emptyTitle = await CreateTextAsync(admin, "   ");
        Assert.Equal(HttpStatusCode.BadRequest, emptyTitle.StatusCode);
        Assert.Equal("Başlık zorunludur.", await ReadTitleAsync(emptyTitle));

        using var longTitle = await CreateTextAsync(admin, new string('a', 121));
        Assert.Equal(HttpStatusCode.BadRequest, longTitle.StatusCode);
        Assert.Contains("120", await ReadTitleAsync(longTitle));

        using var emptyBody = await CreateTextAsync(admin, "Başlık", body: "  ");
        Assert.Equal(HttpStatusCode.BadRequest, emptyBody.StatusCode);
        Assert.Equal("Metin gövdesi zorunludur.", await ReadTitleAsync(emptyBody));

        using var longBody = await CreateTextAsync(admin, "Başlık", body: new string('b', 2001));
        Assert.Equal(HttpStatusCode.BadRequest, longBody.StatusCode);
        Assert.Contains("2000", await ReadTitleAsync(longBody));

        using var shortDuration = await CreateTextAsync(admin, "Başlık", durationSeconds: 2);
        Assert.Equal(HttpStatusCode.BadRequest, shortDuration.StatusCode);
        Assert.Contains("3", await ReadTitleAsync(shortDuration));

        using var longDuration = await CreateTextAsync(admin, "Başlık", durationSeconds: 301);
        Assert.Equal(HttpStatusCode.BadRequest, longDuration.StatusCode);
        Assert.Contains("300", await ReadTitleAsync(longDuration));

        using var invalidType = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Audio",
                ["title"] = "Başlık",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            });
        Assert.Equal(HttpStatusCode.BadRequest, invalidType.StatusCode);
        Assert.Equal("Geçersiz içerik türü.", await ReadTitleAsync(invalidType));

        using var webNoUrl = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "WebPage",
                ["title"] = "Web",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            });
        Assert.Equal(HttpStatusCode.BadRequest, webNoUrl.StatusCode);
        Assert.Equal("Web sayfası adresi zorunludur.", await ReadTitleAsync(webNoUrl));

        using var missingFile = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Image",
                ["title"] = "Görsel",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            });
        Assert.Equal(HttpStatusCode.BadRequest, missingFile.StatusCode);
        Assert.Equal("Bu içerik türü için dosya seçmelisiniz.", await ReadTitleAsync(missingFile));

        using var fileOnText = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Text",
                ["title"] = "Metin",
                ["body"] = "Gövde",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            },
            ("file", "a.png", "image/png", PngBytes()));
        Assert.Equal(HttpStatusCode.BadRequest, fileOnText.StatusCode);
        Assert.Equal("Bu içerik türüne dosya eklenemez.", await ReadTitleAsync(fileOnText));
    }

    [Fact]
    public async Task ContentUpload_ValidatesTypeSizeAndMagicBytes()
    {
        var admin = await CreateAdminClientAsync();
        const string fieldsType = "Image";
        Dictionary<string, string?> ImageFields(string title = "Görsel") => new()
        {
            ["type"] = fieldsType,
            ["title"] = title,
            ["durationSeconds"] = "10",
            ["isActive"] = "true"
        };

        // 0 baytlık adlı dosya "boş" olarak reddedilir (yanlışlıkla "çok büyük" denmez).
        using var empty = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            ImageFields(),
            ("file", "empty.png", "image/png", []));
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal("Dosya boş görünüyor.", await ReadTitleAsync(empty));

        // Desteklenmeyen MIME (gif) reddedilir.
        using var gif = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            ImageFields(),
            ("file", "anim.gif", "image/gif", PngBytes()));
        Assert.Equal(HttpStatusCode.BadRequest, gif.StatusCode);
        Assert.Contains("desteklenmiyor", await ReadTitleAsync(gif));

        // MIME doğru ama içerik imzası başka tür: uyuşmazlık.
        using var mismatch = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            ImageFields(),
            ("file", "fake.png", "image/png", JpegBytes()));
        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);
        Assert.Equal("Dosyanın içeriği beyan edilen dosya türüyle uyuşmuyor.", await ReadTitleAsync(mismatch));

        // Boyut sınırı (override: görüntü 1 MB): 1 MB + 1 bayt reddedilir.
        using var oversize = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            ImageFields(),
            ("file", "big.png", "image/png", PngBytes(1024 * 1024 + 1)));
        Assert.Equal(HttpStatusCode.BadRequest, oversize.StatusCode);
        Assert.Contains("1 MB", await ReadTitleAsync(oversize));

        // Tam sınır kabul edilir.
        using var atLimit = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            ImageFields("Sınırda görsel"),
            ("file", "limit.png", "image/png", PngBytes(1024 * 1024)));
        Assert.Equal(HttpStatusCode.Created, atLimit.StatusCode);

        // JPEG, WebP, MP4, WebM, PDF kabul; yanlış tür eşleşmesi reddedilir.
        using var jpeg = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            ImageFields("JPEG"),
            ("file", "photo.jpg", "image/jpeg", JpegBytes()));
        Assert.Equal(HttpStatusCode.Created, jpeg.StatusCode);

        var webp = PngBytes();
        webp[0] = (byte)'R';
        webp[1] = (byte)'I';
        webp[2] = (byte)'F';
        webp[3] = (byte)'F';
        webp[8] = (byte)'W';
        webp[9] = (byte)'E';
        webp[10] = (byte)'B';
        webp[11] = (byte)'P';
        using var webpResponse = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            ImageFields("WebP"),
            ("file", "photo.webp", "image/webp", webp));
        Assert.Equal(HttpStatusCode.Created, webpResponse.StatusCode);

        using var video = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Video",
                ["title"] = "Video",
                ["durationSeconds"] = "20",
                ["isActive"] = "true"
            },
            ("file", "clip.mp4", "video/mp4", Mp4Bytes()));
        Assert.Equal(HttpStatusCode.Created, video.StatusCode);

        using var pdf = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Pdf",
                ["title"] = "PDF",
                ["durationSeconds"] = "20",
                ["isActive"] = "true"
            },
            ("file", "doc.pdf", "application/pdf", PdfBytes()));
        Assert.Equal(HttpStatusCode.Created, pdf.StatusCode);

        using var videoWithImageBytes = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Video",
                ["title"] = "Bozuk video",
                ["durationSeconds"] = "20",
                ["isActive"] = "true"
            },
            ("file", "clip.mp4", "video/mp4", PngBytes()));
        Assert.Equal(HttpStatusCode.BadRequest, videoWithImageBytes.StatusCode);
        Assert.Equal("Dosyanın içeriği beyan edilen dosya türüyle uyuşmuyor.", await ReadTitleAsync(videoWithImageBytes));

        using var slideWithVideo = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Slide",
                ["title"] = "Slayt",
                ["body"] = "Gövde",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            },
            ("file", "clip.mp4", "video/mp4", Mp4Bytes()));
        Assert.Equal(HttpStatusCode.BadRequest, slideWithVideo.StatusCode);
        Assert.Contains("desteklenmiyor", await ReadTitleAsync(slideWithVideo));
    }

    [Fact]
    public async Task ContentUpload_OversizeFormBody_ReturnsTurkishProblemDetails()
    {
        var admin = await CreateAdminClientAsync();

        // Form gövde limiti = en büyük içerik limiti (2 MB video) + 1 MB pay = 3 MB.
        // 3 MB + 1 KB gövdeli multipart, form sınırını aşar: InvalidDataException → Türkçe 413.
        var oversize = new byte[3 * 1024 * 1024 + 1024];
        Mp4Bytes().CopyTo(oversize, 0);

        using var response = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Video",
                ["title"] = "Çok büyük video",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            },
            ("file", "huge.mp4", "video/mp4", oversize));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("İçerik boyutu izin verilen sınırı aşıyor.", await ReadTitleAsync(response));
    }

    [Fact]
    public async Task ContentWebUrl_RejectsNonHttpSchemesAndAcceptsHttpHttps()
    {
        var admin = await CreateAdminClientAsync();

        foreach (var badUrl in new[]
                 {
                     "javascript:alert(1)",
                     "data:text/html;base64,PHNjcmlwdD4=",
                     "file:///etc/passwd",
                     "/relative/path",
                     "example.com",
                     "https://example.com/" + new string('a', 2048)
                 })
        {
            using var response = await SendContentFormAsync(
                admin,
                HttpMethod.Post,
                ContentsUrl,
                new Dictionary<string, string?>
                {
                    ["type"] = "WebPage",
                    ["title"] = "Web içerik",
                    ["url"] = badUrl,
                    ["durationSeconds"] = "10",
                    ["isActive"] = "true"
                });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var title = await ReadTitleAsync(response);
            Assert.True(
                title == "Adres http:// veya https:// ile başlayan geçerli bir adres olmalıdır."
                || title.Contains("2048", StringComparison.Ordinal),
                $"Beklenmeyen hata mesajı: {title}");
        }

        foreach (var goodUrl in new[] { "http://example.com", "https://example.com/isg?x=1" })
        {
            using var response = await SendContentFormAsync(
                admin,
                HttpMethod.Post,
                ContentsUrl,
                new Dictionary<string, string?>
                {
                    ["type"] = "WebPage",
                    ["title"] = "Web içerik",
                    ["url"] = goodUrl,
                    ["durationSeconds"] = "10",
                    ["isActive"] = "true"
                });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var json = await ReadJsonAsync(response);
            Assert.Equal(goodUrl, json.RootElement.GetProperty("url").GetString());
        }
    }

    [Fact]
    public async Task ContentOrderingDurationAndActiveState_AreValidatedAndRenumbered()
    {
        var admin = await CreateAdminClientAsync();

        var firstId = await CreateTextAndGetIdAsync(admin, "Birinci");
        var secondId = await CreateTextAndGetIdAsync(admin, "İkinci");
        var thirdId = await CreateTextAndGetIdAsync(admin, "Üçüncü");

        using var list = await admin.GetAsync(ContentsUrl);
        using var listJson = await ReadJsonAsync(list);
        Assert.Equal(new[] { firstId, secondId, thirdId },
            listJson.RootElement.EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).ToArray());

        // Geçersiz sıralamalar: eksik, tekrarlı, yabancı kimlik.
        using var missing = await PutAsync(admin, $"{ContentsUrl}/order", new { ids = new[] { thirdId, secondId } });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal("Sıralama isteği mevcut içeriklerle uyuşmuyor.", await ReadTitleAsync(missing));

        using var duplicate = await PutAsync(
            admin,
            $"{ContentsUrl}/order",
            new { ids = new[] { thirdId, thirdId, secondId } });
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);

        using var foreign = await PutAsync(
            admin,
            $"{ContentsUrl}/order",
            new { ids = new[] { thirdId, secondId, Guid.NewGuid() } });
        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);

        // Geçerli taşıma: üçüncü, birinci, ikinci → 1..3 yeniden numaralanır.
        using var reordered = await PutAsync(
            admin,
            $"{ContentsUrl}/order",
            new { ids = new[] { thirdId, firstId, secondId } });
        Assert.Equal(HttpStatusCode.OK, reordered.StatusCode);
        using var reorderedJson = await ReadJsonAsync(reordered);
        var reorderedItems = reorderedJson.RootElement.EnumerateArray().ToList();
        Assert.Equal(new[] { thirdId, firstId, secondId },
            reorderedItems.Select(item => item.GetProperty("id").GetGuid()).ToArray());
        Assert.Equal(new[] { 1, 2, 3 },
            reorderedItems.Select(item => item.GetProperty("sortOrder").GetInt32()).ToArray());

        using var listAfter = await admin.GetAsync(ContentsUrl);
        using var listAfterJson = await ReadJsonAsync(listAfter);
        Assert.Equal(new[] { thirdId, firstId, secondId },
            listAfterJson.RootElement.EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).ToArray());

        // Süre sınırları: 3 ve 300 kabul (varsayılan 10); varsayılan süre ile oluşturma.
        using var minDuration = await SendContentFormAsync(
            admin,
            HttpMethod.Put,
            $"{ContentsUrl}/{firstId}",
            new Dictionary<string, string?>
            {
                ["type"] = "Text",
                ["title"] = "Kısa",
                ["body"] = "Gövde",
                ["durationSeconds"] = "3",
                ["isActive"] = "true"
            });
        Assert.Equal(HttpStatusCode.OK, minDuration.StatusCode);

        using var maxDuration = await SendContentFormAsync(
            admin,
            HttpMethod.Put,
            $"{ContentsUrl}/{secondId}",
            new Dictionary<string, string?>
            {
                ["type"] = "Text",
                ["title"] = "Uzun",
                ["body"] = "Gövde",
                ["durationSeconds"] = "300",
                ["isActive"] = "false"
            });
        Assert.Equal(HttpStatusCode.OK, maxDuration.StatusCode);
        using var maxDurationJson = await ReadJsonAsync(maxDuration);
        Assert.False(maxDurationJson.RootElement.GetProperty("isActive").GetBoolean());

        // Süresiz oluşturma varsayılan 10 saniyedir.
        using var defaults = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Text",
                ["title"] = "Varsayılan süre",
                ["body"] = "Gövde"
            });
        Assert.Equal(HttpStatusCode.Created, defaults.StatusCode);
        using var defaultsJson = await ReadJsonAsync(defaults);
        Assert.Equal(10, defaultsJson.RootElement.GetProperty("durationSeconds").GetInt32());
        Assert.True(defaultsJson.RootElement.GetProperty("isActive").GetBoolean());
        Assert.Equal(4, defaultsJson.RootElement.GetProperty("sortOrder").GetInt32());
    }

    [Fact]
    public async Task ScreenPayload_ReturnsOnlyActiveContentsInOrder()
    {
        var admin = await CreateAdminClientAsync();

        using var first = await CreateTextAsync(admin, "Aktif birinci");
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var inactiveId = await CreateTextAndGetIdAsync(admin, "Pasif içerik", isActive: false);
        using var image = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Image",
                ["title"] = "Aktif görsel",
                ["durationSeconds"] = "20",
                ["isActive"] = "true"
            },
            ("file", "photo.png", "image/png", PngBytes()));
        Assert.Equal(HttpStatusCode.Created, image.StatusCode);
        var imageId = (await ReadJsonAsync(image)).RootElement.GetProperty("id").GetGuid();

        // Ekranı izleyen rol (Viewer) da ekran payload'unu okuyabilir.
        var (viewer, _) = await CreateActiveUserAsync(admin, "content-viewer", UserRole.Viewer);
        using var screen = await viewer.GetAsync("/api/signage/screen");
        Assert.Equal(HttpStatusCode.OK, screen.StatusCode);
        using var json = await ReadJsonAsync(screen);
        var contents = json.RootElement.GetProperty("contents").EnumerateArray().ToList();

        Assert.Equal(2, contents.Count);
        Assert.Equal("Aktif birinci", contents[0].GetProperty("title").GetString());
        Assert.Equal("Text", contents[0].GetProperty("type").GetString());
        Assert.Equal("Bilgilendirme metni", contents[0].GetProperty("body").GetString());
        Assert.Equal(10, contents[0].GetProperty("durationSeconds").GetInt32());
        Assert.Equal(JsonValueKind.Null, contents[0].GetProperty("mediaUrl").ValueKind);

        Assert.Equal(imageId, contents[1].GetProperty("id").GetGuid());
        Assert.Equal("Image", contents[1].GetProperty("type").GetString());
        Assert.Equal($"{ContentsUrl}/{imageId}/file", contents[1].GetProperty("mediaUrl").GetString());
        Assert.DoesNotContain(contents, item => item.GetProperty("id").GetGuid() == inactiveId);
    }

    [Fact]
    public async Task ScreenPayload_FallsBackToInfoTextWhenNoActiveContent()
    {
        var admin = await CreateAdminClientAsync();

        using var update = await PutAsync(admin, "/api/signage/settings", new
        {
            counterStartDate = "2026-12-10",
            infoText = "Aktif içerik yokken bu metin görünür."
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        using var emptyScreen = await admin.GetAsync("/api/signage/screen");
        Assert.Equal(HttpStatusCode.OK, emptyScreen.StatusCode);
        using var emptyJson = await ReadJsonAsync(emptyScreen);
        Assert.Equal(0, emptyJson.RootElement.GetProperty("contents").GetArrayLength());
        Assert.Equal("Aktif içerik yokken bu metin görünür.", emptyJson.RootElement.GetProperty("infoText").GetString());
        Assert.True(emptyJson.RootElement.GetProperty("counterConfigured").GetBoolean());

        await CreateTextAndGetIdAsync(admin, "Pasif içerik", isActive: false);

        using var inactiveScreen = await admin.GetAsync("/api/signage/screen");
        using var inactiveJson = await ReadJsonAsync(inactiveScreen);
        Assert.Equal(0, inactiveJson.RootElement.GetProperty("contents").GetArrayLength());
        Assert.Equal("Aktif içerik yokken bu metin görünür.", inactiveJson.RootElement.GetProperty("infoText").GetString());
    }

    [Fact]
    public async Task ContentDelete_RemovesContentFromListScreenAndStorage()
    {
        var admin = await CreateAdminClientAsync();

        using var created = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Image",
                ["title"] = "Silinecek görsel",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            },
            ("file", "photo.png", "image/png", PngBytes()));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await ReadJsonAsync(created)).RootElement.GetProperty("id").GetGuid();
        Assert.Single(StoredFiles());

        using var deleted = await DeleteContentAsync(admin, id);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        using var list = await admin.GetAsync(ContentsUrl);
        using var listJson = await ReadJsonAsync(list);
        Assert.Equal(0, listJson.RootElement.GetArrayLength());

        using var screen = await admin.GetAsync("/api/signage/screen");
        using var screenJson = await ReadJsonAsync(screen);
        Assert.Equal(0, screenJson.RootElement.GetProperty("contents").GetArrayLength());

        using var file = await admin.GetAsync($"{ContentsUrl}/{id}/file");
        Assert.Equal(HttpStatusCode.NotFound, file.StatusCode);
        Assert.Empty(StoredFiles());

        using var deleteAgain = await DeleteContentAsync(admin, id);
        Assert.Equal(HttpStatusCode.NotFound, deleteAgain.StatusCode);
    }

    [Fact]
    public async Task ContentEdit_KeepsTypeAndRemovesReplacedFile()
    {
        var admin = await CreateAdminClientAsync();

        var originalBytes = PngBytes(80);
        using var created = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Image",
                ["title"] = "Görsel",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            },
            ("file", "first.png", "image/png", originalBytes));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await ReadJsonAsync(created)).RootElement.GetProperty("id").GetGuid();
        var firstStored = Assert.Single(StoredFiles());

        // Tür değiştirme denemesi reddedilir.
        using var changeType = await SendContentFormAsync(
            admin,
            HttpMethod.Put,
            $"{ContentsUrl}/{id}",
            new Dictionary<string, string?>
            {
                ["type"] = "Text",
                ["title"] = "Görsel",
                ["body"] = "Gövde",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            });
        Assert.Equal(HttpStatusCode.BadRequest, changeType.StatusCode);
        Assert.Equal("İçerik türü sonradan değiştirilemez.", await ReadTitleAsync(changeType));

        // Dosya değişimi: eski dosya depodan silinir, yeni dosya servis edilir.
        var replacementBytes = JpegBytes(96);
        using var replaced = await SendContentFormAsync(
            admin,
            HttpMethod.Put,
            $"{ContentsUrl}/{id}",
            new Dictionary<string, string?>
            {
                ["type"] = "Image",
                ["title"] = "Yeni görsel",
                ["durationSeconds"] = "15",
                ["isActive"] = "true"
            },
            ("file", "second.jpg", "image/jpeg", replacementBytes));
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        using var replacedJson = await ReadJsonAsync(replaced);
        Assert.Equal("Image", replacedJson.RootElement.GetProperty("type").GetString());
        Assert.Equal("Yeni görsel", replacedJson.RootElement.GetProperty("title").GetString());
        Assert.Equal("image/jpeg", replacedJson.RootElement.GetProperty("mediaContentType").GetString());

        var secondStored = Assert.Single(StoredFiles());
        Assert.NotEqual(firstStored, secondStored);
        Assert.False(File.Exists(firstStored));

        using var file = await admin.GetAsync($"{ContentsUrl}/{id}/file");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("image/jpeg", file.Content.Headers.ContentType?.MediaType);
        Assert.Equal(replacementBytes, await file.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task ContentManagement_NonManagerRoles_AreDeniedWithGenericMessage()
    {
        var admin = await CreateAdminClientAsync();
        var existingId = await CreateTextAndGetIdAsync(admin, "Mevcut");

        foreach (var role in new[] { UserRole.Viewer, UserRole.Participant })
        {
            var (client, _) = await CreateActiveUserAsync(admin, $"content-denied-{role}", role);

            using var list = await client.GetAsync(ContentsUrl);
            Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(list));

            using var create = await CreateTextAsync(client, "Yasak");
            Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
            Assert.Equal("Bu işlem için yetkiniz yok.", await ReadTitleAsync(create));

            using var update = await SendContentFormAsync(
                client,
                HttpMethod.Put,
                $"{ContentsUrl}/{existingId}",
                new Dictionary<string, string?>
                {
                    ["type"] = "Text",
                    ["title"] = "Yasak",
                    ["body"] = "Gövde",
                    ["durationSeconds"] = "10",
                    ["isActive"] = "true"
                });
            Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);

            using var delete = await DeleteContentAsync(client, existingId);
            Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);

            using var reorder = await PutAsync(client, $"{ContentsUrl}/order", new { ids = new[] { existingId } });
            Assert.Equal(HttpStatusCode.Forbidden, reorder.StatusCode);
        }

        // SafetySpecialist yönetim yapabilir; Participant ekran için dosya okuyabilir (ViewContent).
        var (specialist, _) = await CreateActiveUserAsync(admin, "content-specialist", UserRole.SafetySpecialist);
        using var specialistCreate = await CreateTextAsync(specialist, "İSG içeriği");
        Assert.Equal(HttpStatusCode.Created, specialistCreate.StatusCode);
        using var specialistList = await specialist.GetAsync(ContentsUrl);
        Assert.Equal(HttpStatusCode.OK, specialistList.StatusCode);

        var (participant, _) = await CreateActiveUserAsync(admin, "content-participant", UserRole.Participant);
        using var image = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Image",
                ["title"] = "Görsel",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            },
            ("file", "photo.png", "image/png", PngBytes()));
        var imageId = (await ReadJsonAsync(image)).RootElement.GetProperty("id").GetGuid();
        using var participantFile = await participant.GetAsync($"{ContentsUrl}/{imageId}/file");
        Assert.Equal(HttpStatusCode.OK, participantFile.StatusCode);
    }

    [Fact]
    public async Task ContentManagement_AnonymousRequests_AreRejected()
    {
        var admin = await CreateAdminClientAsync();
        var existingId = await CreateTextAndGetIdAsync(admin, "Mevcut");

        using var image = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Image",
                ["title"] = "Görsel",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            },
            ("file", "photo.png", "image/png", PngBytes()));
        var imageId = (await ReadJsonAsync(image)).RootElement.GetProperty("id").GetGuid();

        var anonymous = await CreateClientAndWaitAsync();

        using var list = await anonymous.GetAsync(ContentsUrl);
        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);

        using var file = await anonymous.GetAsync($"{ContentsUrl}/{imageId}/file");
        Assert.Equal(HttpStatusCode.Unauthorized, file.StatusCode);

        using var create = await SendContentFormAsync(
            anonymous,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Text",
                ["title"] = "Anonim",
                ["body"] = "Gövde",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            },
            includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.Unauthorized, create.StatusCode);

        using var update = await SendContentFormAsync(
            anonymous,
            HttpMethod.Put,
            $"{ContentsUrl}/{existingId}",
            new Dictionary<string, string?>
            {
                ["type"] = "Text",
                ["title"] = "Anonim",
                ["body"] = "Gövde",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            },
            includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.Unauthorized, update.StatusCode);

        using var delete = await DeleteContentAsync(anonymous, existingId, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.Unauthorized, delete.StatusCode);

        using var reorder = await SignageApiFactory.SendJsonAsync(
            anonymous,
            HttpMethod.Put,
            $"{ContentsUrl}/order",
            new { ids = new[] { existingId } },
            antiforgeryToken: null);
        Assert.Equal(HttpStatusCode.Unauthorized, reorder.StatusCode);
    }

    [Fact]
    public async Task ViewerSession_CannotSendAnyContentMutation()
    {
        var admin = await CreateAdminClientAsync();
        var existingId = await CreateTextAndGetIdAsync(admin, "Mevcut");
        var (viewer, _) = await CreateActiveUserAsync(admin, "content-viewer-mutation", UserRole.Viewer);

        using var create = await CreateTextAsync(viewer, "Yasak");
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);

        using var update = await SendContentFormAsync(
            viewer,
            HttpMethod.Put,
            $"{ContentsUrl}/{existingId}",
            new Dictionary<string, string?>
            {
                ["type"] = "Text",
                ["title"] = "Yasak",
                ["body"] = "Gövde",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            });
        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);

        using var delete = await DeleteContentAsync(viewer, existingId);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);

        using var reorder = await PutAsync(viewer, $"{ContentsUrl}/order", new { ids = new[] { existingId } });
        Assert.Equal(HttpStatusCode.Forbidden, reorder.StatusCode);

        using var list = await admin.GetAsync(ContentsUrl);
        using var listJson = await ReadJsonAsync(list);
        Assert.Equal(1, listJson.RootElement.GetArrayLength());
        Assert.Equal("Mevcut", listJson.RootElement[0].GetProperty("title").GetString());
    }

    [Fact]
    public async Task ContentMutations_WithoutAntiforgeryToken_Return400()
    {
        var admin = await CreateAdminClientAsync();
        var existingId = await CreateTextAndGetIdAsync(admin, "Mevcut");

        using var create = await CreateTextAsync(admin, "Tokensız", includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, create.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(create));

        using var update = await SendContentFormAsync(
            admin,
            HttpMethod.Put,
            $"{ContentsUrl}/{existingId}",
            new Dictionary<string, string?>
            {
                ["type"] = "Text",
                ["title"] = "Tokensız",
                ["body"] = "Gövde",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            },
            includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, update.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(update));

        using var delete = await DeleteContentAsync(admin, existingId, includeAntiforgeryToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, delete.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(delete));

        using var reorder = await SignageApiFactory.SendJsonAsync(
            admin,
            HttpMethod.Put,
            $"{ContentsUrl}/order",
            new { ids = new[] { existingId } },
            antiforgeryToken: null);
        Assert.Equal(HttpStatusCode.BadRequest, reorder.StatusCode);
        Assert.Equal("İstek doğrulanamadı.", await ReadTitleAsync(reorder));

        // Token'la aynı istekler başarılıdır.
        using var tokenCreate = await CreateTextAsync(admin, "Tokenlı");
        Assert.Equal(HttpStatusCode.Created, tokenCreate.StatusCode);
    }

    [Fact]
    public async Task ContentFile_DownloadRequiresAuthenticationAndDoesNotLeakStoragePath()
    {
        var admin = await CreateAdminClientAsync();
        var bytes = PngBytes(128);
        using var created = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Image",
                ["title"] = "Görsel",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            },
            ("file", "photo.png", "image/png", bytes));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var createdBody = await created.Content.ReadAsStringAsync();
        var id = JsonDocument.Parse(createdBody).RootElement.GetProperty("id").GetGuid();

        using var list = await admin.GetAsync(ContentsUrl);
        var listBody = await list.Content.ReadAsStringAsync();
        Assert.DoesNotContain(Factory.StoragePath, listBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("media_file_name", listBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("mediaFileName", listBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("StoragePath", listBody, StringComparison.OrdinalIgnoreCase);

        using var file = await admin.GetAsync($"{ContentsUrl}/{id}/file");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("image/png", file.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", file.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("inline", file.Content.Headers.GetValues("Content-Disposition").Single());
        Assert.Equal(bytes, await file.Content.ReadAsByteArrayAsync());

        // Aralık (Range) desteği: video/PDF oynatıcıları için kısmi yanıt.
        using var rangeRequest = new HttpRequestMessage(HttpMethod.Get, $"{ContentsUrl}/{id}/file");
        rangeRequest.Headers.Range = new RangeHeaderValue(0, 9);
        using var range = await admin.SendAsync(rangeRequest);
        Assert.Equal(HttpStatusCode.PartialContent, range.StatusCode);
        Assert.Equal(bytes[..10], await range.Content.ReadAsByteArrayAsync());

        using var missing = await admin.GetAsync($"{ContentsUrl}/{Guid.NewGuid()}/file");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var missingJson = await ReadJsonAsync(missing);
        Assert.Equal("İçerik bulunamadı.", missingJson.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task ContentUpload_DoesNotUseClientFileNameAsPath()
    {
        var admin = await CreateAdminClientAsync();
        var bytes = PngBytes(64);

        using var created = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            new Dictionary<string, string?>
            {
                ["type"] = "Image",
                ["title"] = "Yol denemesi",
                ["durationSeconds"] = "10",
                ["isActive"] = "true"
            },
            ("file", "../../evil.png", "image/png", bytes));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await created.Content.ReadAsStringAsync();
        Assert.DoesNotContain("evil", body, StringComparison.OrdinalIgnoreCase);
        var id = JsonDocument.Parse(body).RootElement.GetProperty("id").GetGuid();

        // Depoda yalnız sunucunun ürettiği rastgele ad vardır; istemci adı ve path traversal yok.
        var stored = Assert.Single(StoredFiles());
        var storedName = Path.GetFileName(stored);
        Assert.DoesNotContain("evil", storedName, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(stored, Path.Combine(Factory.StoragePath, storedName));
        Assert.Equal("png", Path.GetExtension(storedName).TrimStart('.'));

        // Yol parametresiyle traversal denemesi içeriği yine yalnız kendi kaydından döner.
        using var traversal = await admin.GetAsync($"{ContentsUrl}/{id}/file?name=../../evil.png");
        Assert.Equal(HttpStatusCode.OK, traversal.StatusCode);
        Assert.Equal(bytes, await traversal.Content.ReadAsByteArrayAsync());

        using var invalidId = await admin.GetAsync($"{ContentsUrl}/../../etc/passwd/file");
        Assert.True(
            invalidId.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized,
            $"Beklenmeyen durum kodu: {invalidId.StatusCode}");
    }

    [Fact]
    public async Task ContentLimits_ConfigAboveSpecMaxima_AreClamped()
    {
        // İkinci factory, FirstAdminTests kalıbıyla host başlamadan tek DB/instance üzerinde kurulur.
        Factory.Dispose();
        Factory = new SignageApiFactory(ConnectionString)
        {
            SignageSettings = new Dictionary<string, string?>
            {
                ["Signage:Content:ImageMaxMb"] = "999",
                ["Signage:Content:VideoMaxMb"] = "999",
                ["Signage:Content:PdfMaxMb"] = "999"
            }
        };

        var admin = await CreateAdminClientAsync();

        var imageFields = new Dictionary<string, string?>
        {
            ["type"] = "Image",
            ["title"] = "Sınır görseli",
            ["durationSeconds"] = "10",
            ["isActive"] = "true"
        };

        // Azami üstü yapılandırma (999 MB) 5 MB'a kırpılır: 5 MB + 1 bayt reddedilir.
        using var oversize = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            imageFields,
            ("file", "big.png", "image/png", PngBytes(5 * 1024 * 1024 + 1)));
        Assert.Equal(HttpStatusCode.BadRequest, oversize.StatusCode);
        Assert.Contains("5 MB", await ReadTitleAsync(oversize));

        // Tam 5 MB kabul edilir.
        using var atLimit = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            imageFields,
            ("file", "limit.png", "image/png", PngBytes(5 * 1024 * 1024)));
        Assert.Equal(HttpStatusCode.Created, atLimit.StatusCode);
    }

    [Fact]
    public async Task ContentLimits_OverflowingConfig_IsClampedToSpecMaxima()
    {
        // B-10: long.MaxValue MB değeri OneMegabyte ile çarpılırken taşıp negatif limite dönüşmemeli.
        Factory.Dispose();
        Factory = new SignageApiFactory(ConnectionString)
        {
            SignageSettings = new Dictionary<string, string?>
            {
                ["Signage:Content:ImageMaxMb"] = "9223372036854775807",
                ["Signage:Content:VideoMaxMb"] = "9223372036854775807",
                ["Signage:Content:PdfMaxMb"] = "9223372036854775807"
            }
        };

        var admin = await CreateAdminClientAsync();

        var imageFields = new Dictionary<string, string?>
        {
            ["type"] = "Image",
            ["title"] = "Taşma sınırı görseli",
            ["durationSeconds"] = "10",
            ["isActive"] = "true"
        };

        // Taşan yapılandırma 5 MB olarak kırpılır: 5 MB + 1 bayt reddedilir.
        using var oversize = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            imageFields,
            ("file", "big.png", "image/png", PngBytes(5 * 1024 * 1024 + 1)));
        Assert.Equal(HttpStatusCode.BadRequest, oversize.StatusCode);
        Assert.Contains("5 MB", await ReadTitleAsync(oversize));

        // Tam 5 MB kabul edilir.
        using var atLimit = await SendContentFormAsync(
            admin,
            HttpMethod.Post,
            ContentsUrl,
            imageFields,
            ("file", "limit.png", "image/png", PngBytes(5 * 1024 * 1024)));
        Assert.Equal(HttpStatusCode.Created, atLimit.StatusCode);
    }

    [Fact]
    public async Task ContentLimits_InvalidConfig_PreventsStartup()
    {
        Factory.Dispose();
        Factory = new SignageApiFactory(ConnectionString)
        {
            SignageSettings = new Dictionary<string, string?>
            {
                ["Signage:Content:ImageMaxMb"] = "0"
            }
        };

        var exception = Assert.ThrowsAny<Exception>(() => Factory.CreateApiClient());
        var messages = Flatten(exception);
        Assert.Contains("Signage:Content", messages, StringComparison.Ordinal);
        Assert.Contains("pozitif", messages, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ContentCreate_ConcurrentRequests_GetUniqueSequentialOrders()
    {
        var admin = await CreateAdminClientAsync();
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);

        var responses = await Task.WhenAll(Enumerable.Range(1, 4).Select(index =>
            SendContentFormAsync(
                admin,
                HttpMethod.Post,
                ContentsUrl,
                new Dictionary<string, string?>
                {
                    ["type"] = "Text",
                    ["title"] = $"Eşzamanlı {index}",
                    ["body"] = "Gövde",
                    ["durationSeconds"] = "10",
                    ["isActive"] = "true"
                },
                antiforgeryToken: token)));

        foreach (var response in responses)
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        using var list = await admin.GetAsync(ContentsUrl);
        using var json = await ReadJsonAsync(list);
        var items = json.RootElement.EnumerateArray().ToList();
        Assert.Equal(4, items.Count);
        Assert.Equal([1, 2, 3, 4], items.Select(item => item.GetProperty("sortOrder").GetInt32()).ToArray());
        Assert.Equal(4, items.Select(item => item.GetProperty("id").GetGuid()).Distinct().Count());
    }

    [Fact]
    public async Task ContentReorder_ConcurrentRequests_EndWithSequentialOrders()
    {
        var admin = await CreateAdminClientAsync();
        var ids = new List<Guid>();
        for (var index = 1; index <= 4; index++)
        {
            ids.Add(await CreateTextAndGetIdAsync(admin, $"İçerik {index}"));
        }

        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(admin);
        var orders = new[]
        {
            new[] { ids[3], ids[0], ids[2], ids[1] },
            new[] { ids[1], ids[2], ids[0], ids[3] },
            new[] { ids[2], ids[3], ids[1], ids[0] }
        };

        var responses = await Task.WhenAll(orders.Select(order =>
            SignageApiFactory.SendJsonAsync(
                admin,
                HttpMethod.Put,
                $"{ContentsUrl}/order",
                new { ids = order },
                token)));

        foreach (var response in responses)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using var list = await admin.GetAsync(ContentsUrl);
        using var json = await ReadJsonAsync(list);
        var items = json.RootElement.EnumerateArray().ToList();
        Assert.Equal(4, items.Count);
        Assert.Equal([1, 2, 3, 4], items.Select(item => item.GetProperty("sortOrder").GetInt32()).ToArray());
        Assert.Equal(
            ids.OrderBy(id => id).ToArray(),
            items.Select(item => item.GetProperty("id").GetGuid()).OrderBy(id => id).ToArray());
    }

    private static string Flatten(Exception exception)
    {
        var messages = new List<string>();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            messages.Add(current.Message);
        }

        return string.Join(" | ", messages);
    }

    private static async Task<string> ReadTitleAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(body);
        return json.RootElement.GetProperty("title").GetString() ?? string.Empty;
    }
}
