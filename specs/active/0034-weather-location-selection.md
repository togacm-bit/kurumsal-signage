# Spec 0034 — Hava durumu konumunun yönetim ekranından seçilmesi (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0034-plan.md`
- Self-critique: done
- Source: kullanıcı isteği (oturum, 2026-12-28 — görüntüleyici ekranında hava durumu görünmüyor; yönetim ekranından şehir arama ile konum seçimi)
- Design: —
- Supersedes: 0004/R-4 (konum yalnız yapılandırmadan), 0015/R-6, 0015/R-7 (ayar ekranı ve kaydetmede dış çağrı sınırı)

## Intent
Görüntüleyici ekranındaki hava durumu widget'ı bugün yalnız deploy ortamındaki `Weather__Latitude`/`Weather__Longitude` değişkenleriyle çalışıyor; koordinat verilmediği için ekranda görünmüyor. `Yönetici`/`İSG Sorumlusu`, mevcut **Hava durumu ayarları** ekranından şehir adıyla arama yapıp açık hava servisinin (Open-Meteo geocoding, sunucu tarafında) döndürdüğü sonuçlardan konumu seçebilir ve kaydedebilir; kayıtlı konum tüm signage ekranlarının hava durumu çekiminde kullanılır. Kayıtlı konum yoksa ortam değişkeni konumu (varsa) kullanılmaya devam eder; ikisi de yoksa hava durumu kapalı kalır ve widget gizli kalır.

## Changed behavior
- [ ] CB-1 — **Konum arama:** Yetkili kullanıcı (`Yönetici`/`İSG Sorumlusu`) ayar ekranında en az 2, en fazla 80 karakterlik şehir adıyla arama başlatabilir; arama sunucu tarafında yapılandırılmış dış geocoding servisine (HTTPS, zaman aşımı 10 sn, API anahtarı yok; TV/istemci dış servise çıkmaz) gider ve en fazla 5 sonuç (şehir/ad, varsa bölge, ülke, enlem, boylam) döndürür. Sonuçlar ekranda seçilebilir liste hâlinde gösterilir; boş/kısa/uzun sorgu Türkçe doğrulama mesajıyla reddedilir; sonuç yoksa Türkçe "sonuç bulunamadı" durumu gösterilir; dış servis hatası/timeout'unda Türkçe hata (`alert`) gösterilir ve kayıtlı konum/detay seçimi değişmez.
- [ ] CB-2 — **Konum kaydetme ve temizleme:** Seçilen konum **Kaydet** ile kalıcı olarak saklanır (ad, enlem, boylam; enlem -90..90, boylam -180..180); sayfa yenilendiğinde kayıtlı konum seçili olarak görünür. **Konumu temizle** seçili konumu formdan kaldırır ve **Kaydet** ile kayıtlı konum silinir. Konum ve detay seçimleri aynı formdan kaydedilir/birlikte döner; detayları değiştirmeden konum kaydetmek ve konumu değiştirmeden detay kaydetmek diğerini bozmaz. Başarıda Türkçe başarı bildirimi, hatada Türkçe `alert` ve kullanıcının seçimi korunur; yetkisiz roller 403 (anonim 401), mutasyon CSRF korumalıdır, geçersiz gövde/aralık dışı değer Türkçe 400 ile reddedilir ve hiçbir değişiklik kaydedilmez.
- [ ] CB-3 — **Çekim ve önbellek:** Kayıtlı konum varsa hava durumu yalnız bu konum için çekilir ve önbelleklenir (ortam değişkeni konumu varsa bile kayıtlı konum önceliklidir). Konum değişince eski konumun önbelleği temizlenir/gösterilmez, yeni konum için sunucu hemen bir yenileme dener; başarıda `ScreenChanged` yayınlanır; yenileme başarısızsa widget gizli kalır, hata loglanır ve periyodik döngü yeniden dener (kayıtlı konum ve detay ayarı geri alınmaz). Kayıtlı konum yoksa `Weather:Latitude`/`Weather:Longitude` ortam değerleri (varsa) kullanılır; ikisi de yoksa hava durumu kapalıdır ve widget gizli kalır.
- [ ] CB-4 — **Görüntüleyici ekranı ve ayar ekranı durumu:** Geçerli hava verisi olduğunda görüntüleyici ekranındaki mevcut widget (Türkçe açıklama + tam sayı °C + seçili detaylar, sabit sıra) seçilen konumun verisiyle görünür; veri yok/bayat (2 saat) veya konum/servis yapılandırması yoksa widget gizli kalır ve yer kaplamaz. Ayar ekranı mevcut kayıtlı konumu gösterir; kayıtlı konum yokken yönetim ekranı konum seçmeye yönlendirir. Ekranın `/api/signage/screen` yanıt sözleşmesi (`weather` alanı) ve tüm rollerin erişimi değişmez.

## Preserved behavior
- [ ] PB-1 — Mevcut hava durumu davranışı korunur: seçilebilir beş detayın seçimi/kanonik sırası/biçimi (0015), kısa Türkçe koşul açıklaması ve yuvarlama (0004), 2 saatlik tazelik sınırı, 30 dakikalık yenileme periyodu, periyodik çekimde başarısızlıkta son başarılı önbelleğin korunması ve açılışta hemen çekim davranışı (yeni konum kaynağıyla çalışacak şekilde uyarlanır).
- [ ] PB-2 — Güvenlik ve izolasyon korunur: TV/tarayıcı istemcisi dış hava servisine hiçbir istek göndermez (tüm dış çağrılar yalnız sunucu tarafında); dış adresler yalnız HTTPS yapılandırmadan gelir; timeoutsuz çağrı yoktur; yetki matrisi değişmez (`Yönetici`/`İSG Sorumlusu`), mevcut oturum/CSRF/CSP davranışı değişmez, API anahtarı eklenmez, yeni paket/CDN/görsel yoktur, `AuditLog`/`ConsentLog` yazılmaz.
- [ ] PB-3 — Mevcut ayar ekranı ve signage akışları bozulmaz: detay onay kutuları, yükleme/kaydetme/hata/başarı/yetkisiz durumları ve diğer signage içerik/uyarı/sayaç/rapor akışları değişmez; mevcut testler yeni davranış/sözleşme için güncellenenler dışında zayıflatılmadan, silinmeden veya atlanmadan geçer.
- [ ] PB-4 — Kurulum uyumluluğu: veritabanı göçü mevcut `signage_settings` satırını ve detay seçimini korur (yeni konum alanları boş gelir); ortam değişkeniyle konum veren mevcut kurulumlar kayıtlı konum yokken eskisi gibi çalışmaya devam eder; repoda fabrikaya özel konum değeri tutulmaz.

## Sensitive area
- **Sensitive area: none** — mevcut yönetim yetkisi (`Yönetici`/`İSG Sorumlusu`) kullanılır, rol/yetki matrisi değişmez; kullanıcıdan kişisel veri toplanmaz, yalnız şehir adı arama sorgusu dış geocoding servisine gider; `AuditLog`/`ConsentLog` yazılmaz.

## User experience
- **Flow (yönetici/İSG sorumlusu):** Hava durumu ayarları sayfası açılır → mevcut detay onay kutuları ve yeni **Konum** bölümü görünür (kayıtlı konum veya "Konum seçilmedi") → şehir adı yazılıp **Ara**'ya basılır → sonuçlar listeden seçilir (seçili sonuç işaretlenir) → **Kaydet** → başarı bildirimi; görüntüleyici ekranı bir sonraki yenileme/`ScreenChanged` ile seçilen konumun havasını gösterir. **Konumu temizle** seçili konumu formdan kaldırır ve **Kaydet** ile kayıtlı konum silinir; kaydetme sonrası ortam değişkeni konumu varsa o kullanılır, yoksa hava durumu gizlenir.
- **States:** ayar yükleme; arama boş/kısa sorgu doğrulaması; aranıyor; sonuç bulunamadı; sonuç listesi + seçim; arama hatası (`alert`, seçim/kayıt korunur); kaydediliyor; kaydetme başarısı; kaydetme hatası (`alert`, seçim korunur); yetkisiz "Yetkiniz yok"; görüntüleyici ekranında hava durumu var (yalnız temel / detaylarla) ve yok (widget gizli).
- **Design reference:** none — mevcut pano form dili (`PageHeader`, `.ks-panel`, `FormField`/`.ks-fieldset`, `Button`, `Notice`) genişletilir; yeni görsel tasarım yok.
- **Accessibility:** şehir arama alanı etiketli, sonuç grubu erişilebilir adlı (`fieldset`/`legend` veya radio grubu), seçim klavyeyle yapılabilir, hata/başarı mesajları mevcut kalıcı canlı bölgelerle duyurulur, yükleme durumu polite bildirilir, odak halkası ve 390 px/1440 px düzeni korunur.

## Out of scope
- Birden çok konum profili, cihaz/ekran başına farklı konum, otomatik konum bulma/IP konumu, hava durumu widget'ının yerleşim/şablon seçimi.
- Saatlik/günlük tahmin, hava kalitesi/UV/basınç gibi yeni metrikler, sağlayıcı değiştirme, API anahtarı gerektiren servis, harita/otomatik tamamlama arayüzü, manuel yenileme butonu (arama dışında).
- Kayıtlı konum için denetim kaydı/geçmiş veya `AuditLog`/`ConsentLog` yazımı; kişi/tesis adı gibi serbest konum etiketi.
- Hava durumu dışındaki signage/uyarı/eğitim/sınav akışları, B-39/B-40/B-42/B-43 görsel/erişilebilirlik altyapı işleri.

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [ ] Spec moved to `specs/done/` (immutable there)
