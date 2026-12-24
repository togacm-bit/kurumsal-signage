# Spec 0022 — signage-operations-pages-redesign

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0022-plan.md`
- Self-critique: done

## Intent

Spec 0020 kabuğu ve temel tasarım sistemini, spec 0021 `Signage içerikleri` sayfası için "saha yayın panosu" tasarım dilini (pano başlığı, ince çizgili çizelge, güvenlik sarısı yalnız işaret/rozet, Bahnschrift başlıklar, AA kontrast) getirdi. Bu spec aynı dili signage operasyonunun kalan üç yönetim sayfasına yayar: **Anlık uyarı**, **Hava durumu ayarları** ve **Kazasız gün sayacı**. `İSG Sorumlusu`/`Yönetici` uyarıyı gönderip aktif uyarıyı/kalan süreyi takip edebilir, hava durumu widget detaylarını seçebilir, sayaç başlangıcını/bilgi metnini ve kaza kayıtlarını yönetebilir — hepsi tutarlı, taranabilir ve erişilebilir pano düzeninde. Bilinçli olarak yapılmayanlar: eğitim/sınav/rapor/denetim/rıza/kullanıcı sayfaları (sonraki spec'ler), yeni özellik/API/veri/otomatik yenileme değişikliği, kabuk navigasyonu değişikliği, yeni ikon kütüphanesi veya dış font.

## Requirements

- **R-1 — Tutarlı pano dili:** Üç sayfa da `PageHeader` (başlık + açıklama, varsa birincil eylem), `.ks-panel` form/bölüm panelleri, `Notice` geri bildirimleri, `Button`/`FormField`/`StatusBadge` ve 0021'de genişletilen tokenları kullanır; sayfa içi satır içi renk/stil tekrarları kaldırılır. Güvenlik sarısı (`--ks-color-accent`) yine yalnız işaret/çizgi/rozet zemini olarak kullanılır, açık zeminde metin rengi olmaz; görüntüleme fontu `--ks-font-display` (Bahnschrift + yerel yedekler) başlıklarda kullanılır. Harici font/CDN/görsel veya yeni bağımlılık eklenmez, CSP değişmez.
- **R-2 — Anlık uyarı — aktif uyarı durumu:** Aktif uyarı kartı seviye etiketini (Bilgi/Öncelikli/Kritik), başlığı, mesajı (satır sonları korunur, uzun kelimeler taşmaz), kalan süreyi (saniyelik geri sayım) ve iptal eylemini gösterir; seviye yalnız renkle değil metin etiketi + kenar/işaretle de ayrılır ve AA kontrastlıdır. Aktif uyarı yokken mevcut "aktif uyarı yok" durumu, yüklenirken durum duyurusu, yükleme hatasında `alert` gösterilir. Geri sayım sıfırlandığında sunucudan yeniden tazeleme davranışı, iptal çağrısı ve iptal sırasında devre dışı buton aynen korunur.
- **R-3 — Anlık uyarı — gönderme formu:** Seviye, başlık, mesaj ve süre alanları etiketli `FormField`/stilli kontrollerle pano içi formda sunulur; mevcut `id`, etiket, zorunluluk, `min`/`max` ve tamsayı süre doğrulaması korunur. Gönderiliyor durumunda buton devre dışıdır; başarıda mevcut başarı mesajı gösterilir ve başlık/mesaj alanları temizlenir; doğrulama/sunucu hatasında `alert` gösterilir ve girilen değerler korunur.
- **R-4 — Hava durumu ayarları:** Beş detay seçeneği (Hissedilen sıcaklık, Nem, Rüzgâr hızı, Rüzgâr yönü, Yağış) etiketli, klavyeyle kullanılabilir onay kutuları olarak `fieldset`/`legend` içinde panelde sunulur; açıklama metni ve sabit sıra korunur. Yükleniyor, hata (+ "Tekrar dene" eylemi), yetkisiz ("Yetkiniz yok" h1 + mesaj) ve hazır durumları korunur; kaydetme sırasında buton devre dışıdır, başarıda durum duyurusu, hata `alert` gösterilir ve seçim korunur. Mevcut `id`'ler (`weather-detail-*`), etiketler ve gönderilen kanonik sıra değişmez.
- **R-5 — Kazasız gün sayacı:** İki pano bölümü bulunur: ayarlar (başlangıç tarihi + ekran bilgi metni, kaydet) ve kaza kayıtları (tarih + açıklama ile kaza ekleme, kayıt listesi). Mevcut etiketler, `id`'ler, `required`/tarih alanları, kaydetme/ekleme çağrıları, form sıfırlama ve liste tazeleme davranışı korunur; eklenti onayı/silme/geri alma eklenmez. Kaza listesi `caption` + `scope="col"` başlıklarıyla pano çizelgesi dilinde sunulur; boş durum mevcut "Henüz kaza kaydı yok." metniyle, yükleniyor durumu `status`, hata `alert` ile gösterilir; hata formlardaki değerleri korur.
- **R-6 — Paylaşılan pano parçaları:** 0021'deki `PageHeader`/`StatusBadge`/`.ks-panel`/çizelge sınıfları yeterli olmadığında ortak `shared/ui` düzeyinde genişletilir (ör. uyarı seviye rozeti/işareti, bölüm başlığı, pano form ızgarası, çizelge sarmalayıcısı); sayfaya özel satır içi stiller ve renkler kalmaz. Yeni token/sınıf çiftleri WCAG AA kontrastını korur ve `tokens.test.ts` kapsamına girer; yeni paylaşılan bileşenler davranışsal/erişilebilirlik testleriyle kanıtlanır.
- **R-7 — Duyarlı düzen:** Üç sayfa 1440 px'te rahat taranır; 390 px'te yatay taşma olmadan tek kolona iner — form alanları ve butonlar tam genişlik/okunur, kaza çizelgesi satırları `data-label`'lı dikey bloklara dönüşür, uyarı kartı ve onay kutuları taşmadan kullanılabilir kalır. 1920 px'te de içerik aşırı gerilmez.
- **R-8 — Erişilebilirlik:** Başlık hiyerarşisi (PageHeader h1 → bölüm h2, mevcut `aria-labelledby` id'leri korunur), tüm alanlar etiketli, hata `role="alert"` ve başarı/yükleniyor `role="status"` (mevcut tekillikleri bozulmadan), onay kutuları `fieldset`/`legend`, çizelge `caption`/`th scope="col"`, düğme erişilebilir adları ve klavye sırası korunur; görünür odak halkası ve AA kontrastı sağlanır.
- **R-9 — Davranış ve uyumluluk:** Üç sayfanın veri akışı, API çağrıları, doğrulama kuralları, Türkçe mesajlar, tüm durum geçişleri ve rota/yetki davranışları birebir korunur; mevcut test dosyaları yalnız gerekli yapısal seçici uyarlamaları dışında değişmeden (assert zayıflatılmadan/silinmeden) geçer, yeni testler eklenir, tüm süit ve `scripts/check` yeşildir. Yeni kişisel veri/rıza/denetim yazımı yoktur.

## User experience

- **Flow (Anlık uyarı):** Kabuktan "Anlık uyarı"ya girilir → pano başlığı → üstte **Aktif uyarı** paneli (yoksa "Şu anda aktif uyarı yok"; varsa seviye tonlu, geri sayımlı ve İptal düğmeli kart) → altta **Uyarı gönder** paneli (seviye, başlık, mesaj, süre; birincil Gönder) → başarı/hata bildirimi. Dar ekranda kart ve form tek kolona iner.
- **Flow (Hava durumu ayarları):** Kabuktan "Hava durumu ayarları"na girilir → pano başlığı ve açıklama → beş onay kutusu paneli → Kaydet → durum duyurusu; hata/retry ve yetkisiz durumları mevcut anlamıyla.
- **Flow (Kazasız gün sayacı):** Kabuktan "Kazasız gün sayacı"na girilir → ayarlar paneli (başlangıç tarihi, bilgi metni, Kaydet) → kaza kayıtları paneli (tarih + açıklama ile Ekle) ve altında kaza çizelgesi (boşsa yönlendirici metin).
- **States:** Anlık uyarı: yükleniyor / aktif yok / aktif (Info/Warning/Critical) / yükleme hatası / gönderiliyor / doğrulama veya sunucu hatası / başarı / iptal ediliyor. Hava durumu: yükleniyor / hazır / kaydediliyor / kaydetme hatası / yükleme hatası (+Tekrar dene) / yetkisiz. Kazasız gün sayacı: yükleniyor / ayarlar yüklü / kaza ekleme / boş liste / kaza listesi / hata (+form değerleri korunur).
- **Design reference:** none — 0021'in "saha yayın panosu" dili bu sayfalara uygulanır; harici görsel varlık yoktur.
- **Accessibility:** klavye sırası başlık → panel → eylem; görünür odak; tüm etiketler/roller korunur; seviye ve aktiflik renkten bağımsız metinle de belirtilir; 390 px'te taşmasız.

## Constraints & out of scope

- Hassas alan: **none** — yetki/rol/oturum, API ve veri erişimi değişmez; kişisel veri/rıza/denetim yazımı yoktur.
- Teknoloji sınırı: React 19 + TS + mevcut CSP; yeni paket/CDN/dış font/görsel yok; fontlar `--ks-font-display` yerel yedekleriyle. Hedef 390–1920 px, WCAG 2.1 AA, belirgin performans regresyonu yok.
- **OUT OF SCOPE:** Eğitim, sınav, raporlar, denetim, rıza, kullanıcı yönetimi, giriş/parola ve katılımcı/TV ekranları; kabuk navigasyonu/başlığı; yeni özellik/alan/API/DB davranışı; kaza silme/düzenleme veya onay modalı; uyarı otomatik yenileme aralığı değişikliği; sürükle-bırak; karanlık tema; ikon kütüphanesi; uluslararasılaştırma.

## Acceptance criteria

- [x] AC-1 — Üç sayfa da `PageHeader` ve ortak pano bileşen/tokenlarıyla düzenlenir; satır içi renk/stil tekrarları kalkar, güvenlik sarısı yalnız işaret/rozet olarak kullanılır, görüntüleme fontu uygulanır; harici font/görsel/CDN yoktur ve CSP/paket dosyaları değişmez.
- [x] AC-2 — Anlık uyarı sayfası yükleme / aktif yok / aktif (Bilgi, Öncelikli, Kritik — seviye metni + ton/kenar; başlık, satır sonlu mesaj, kalan süre sayacı, İptal) / yükleme hatası durumlarını doğru rollerle (`status`/`alert`) gösterir; geri sayım sonunda tazeleme ve iptal davranışı korunur.
- [x] AC-3 — Uyarı gönderme formu etiketli alanlarla (seviye, başlık, mesaj, süre) gelir; tamsayı süre doğrulaması, gönderiliyor/devre dışı, başarıda alan temizleme+duyuru ve hatada değer koruma davranışları mevcut `id`/etiket/mesajlarla korunur.
- [x] AC-4 — Hava durumu ayarları sayfası beş onay kutusunu `fieldset`/`legend` içinde, mevcut `id` ve etiketlerle, sabit sırayla gösterir; yükleniyor/hata+Tekrar dene/yetkisiz/hazır durumları, kaydetme (devre dışı buton, başarı durumu, hatada seçim korunur) davranışları korunur.
- [x] AC-5 — Kazasız gün sayacı sayfası ayarlar ve kaza kayıtları panolarını sunar; kaza ekleme/sıfırlama/liste tazeleme, ayar kaydetme, hata koruma ve boş/yükleniyor durumları korunur; kaza çizelgesi `caption` + `scope="col"` başlıklarıyla gösterilir.
- [x] AC-6 — Yeni/genişletilen ortak pano bileşen ve sınıfları `shared/ui` düzeyinde tanımlanır, davranışsal testlerle kanıtlanır; tüm yeni renk çiftleri AA kontrastından geçer ve token testlerine eklenir.
- [x] AC-7 — Üç sayfa 1440 px'te taranabilir, 390 px'te yatay taşmadan tek kolona iner (formlar, uyarı kartı, onay kutuları ve `data-label`'lı kaza çizelgesi satırları kullanılabilir); 1920 px'te düzgün kalır.
- [x] AC-8 — Başlık hiyerarşisi, `aria-labelledby` id'leri, form etiketleri, `fieldset`/`legend`, `alert`/`status` rolleri (tekillikleri korunarak), çizelge başlıkları, erişilebilir düğme adları, klavye sırası ve görünür odak korunur/güçlenir.
- [x] AC-9 — Üç sayfanın mevcut işlevsel davranışları, API çağrıları, doğrulama/mesajları ve rota/yetki davranışları değişmez; mevcut testler assert zayıflatmadan geçer, yeni token/bileşen/semantik testleri eklenir ve `scripts/check` tam profil yeşildir.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 |
| Fix rounds | 1 |
| Review findings: real / noise / deferred | 1 / 3 / 0 |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
