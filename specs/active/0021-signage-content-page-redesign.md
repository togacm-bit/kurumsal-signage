# Spec 0021 — signage-content-page-redesign

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0021-plan.md`
- Self-critique: done

## Intent

Spec 0020 ile personel için ortak kabuk ve temel tasarım sistemi geldi; sayfaların iç düzeni ise hâlâ satır içi stilli ham tablolar/formlardan oluşuyor. Bu spec, sayfa bazlı yenilemenin **pilot sayfası** olarak `Signage içerikleri` yönetim ekranını (`SignageContentAdminPage`) "saha yayın panosu" kimliğiyle yeniden düzenler: `İSG Sorumlusu`/`Yönetici` içerik kütüphanesini bir bakışta okuyabilir, sırasını ve yayın durumunu görebilir, içerik ekleme/düzenleme panelini rahatça kullanabilir. Başarı: sayfa 0020 token/bileşenlerinin ötesine geçen, endüstriyel iş güvenliği tabela/wayfinding diline ait, ayırt edilebilir ama sakin bir görsel kimlik kazanır; tüm mevcut davranış, erişilebilirlik ve testler korunur. Bilinçli olarak yapılmayanlar: diğer sayfaların yeniden tasarımı (sonraki spec'ler), yeni özellik/API/veri değişikliği, kabuk navigasyonu değişikliği, yeni ikon kütüphanesi veya dış font.

## Requirements

- **R-1 — Yön ve kimlik:** Sayfa "saha yayın panosu" yönünü izler: açık soğuk nötr zemin, koyu petrol/grafit metin, **güvenlik sarısı** yalnız dikkat/aktif yayın işareti ve vurgu çizgisi olarak (metin rengi olarak açık zeminde kullanılmaz), ince ayırıcı çizgiler, ölçülü köşe yarıçapı ve gölge. Başlıklar için endüstriyel tabela/wayfinding karakterli **Bahnschrift** (yoksa `DIN Alternate`, `Roboto Condensed`, `system-ui` yedekleri) gövde için sistem arayüz fontu kullanılır; dış font/CDN yoktur. Sayfa kabukla aynı yatay ritimde çalışır, kabuk navigasyonu/başlığı değişmez.
- **R-2 — Sayfa başlığı ve ana eylem:** Sayfanın üstünde başlık, tek satır açıklama ve birincil eylem ("Yeni içerik") belirgin bir pano başlığı bandında yer alır; eylem klavyeyle ilk ulaşılan işlemdir ve form açıldığında form başlığı/odak düzeni korunur. Mevcut sayfa başlığı ve alt metinleri (Türkçe) değişmez.
- **R-3 — Yayın çizelgesi (içerik listesi):** İçerik listesi bir "yayın çizelgesi" olarak sunulur: sıra (gerçek `sortOrder`), başlık, tür, süre, durum (Aktif/Pasif) ve eylemler açıkça okunur; aktif içerikler güvenlik sarısı dikey işaret/rozetle diğerlerinden renkten bağımsız biçimde de ayrılır ("Aktif"/"Pasif" metinleri korunur). Satırlar arasında güçlü başlık hiyerarşisi, ince çizgiler; sağlıklı bir tablo semantiği (sütun başlıkları, satır/sütun ilişkisi) korunur. 1440 px'te tek bakışta taranabilir; 390 px'te yatay taşma olmadan satırlar dikey kart benzeri bloklara dönüşür ve tüm bilgiler/eylemler erişilebilir kalır.
- **R-4 — Satır eylemleri:** Düzenle, Sil, Yukarı taşı, Aşağı taşı eylemleri aynı erişilebilir adlarla (`<eylem>: <başlık>`) kalır, sıra sınırlarında devre dışıdır, klavyeyle ulaşılabilir ve görünür odak gösterir; yıkıcı "Sil" görsel olarak ikincil/tehlike tonuyla ayrılır ama ek onay penceresi eklemez (mevcut tek tık davranışı değişmez).
- **R-5 — Ekleme/düzenleme paneli:** Form, sayfa akışını kesmeyen bir pano/panel olarak açılır (sayfa içinde, odak çalınmaz); alanlar `FormField` deseniyle etiketli, tür seçimi/başlık/gövde/adres/dosya/süre/aktif alanları mevcut `id` ve etiketleriyle yer alır; dosya alanı tür değişince sıfırlanır, düzenlemede tür kilitlidir ve mevcut dosya ipucu görünür. Kaydet/İptal butonları birincil/ikincil hiyerarşide, kaydetme sırasında devre dışıdır. 1440 px'te panel/liste birlikte rahat okunur, 390 px'te tek kolona iner.
- **R-6 — Geri bildirim ve durumlar:** Yükleme, boş liste, yükleme hatası, doğrulama hatası, kaydediliyor ve başarı mesajı mevcut Türkçe metin ve rollerle (`status`/`alert`) gösterilir; `Notice` bileşeni ve token renkleriyle görsel olarak tutarlıdır. Boş durum kullanıcıyı "Yeni içerik" eylemine yönlendirir; hata durumunda girilen form değerleri korunur.
- **R-7 — Tasarım tokenları ve bileşenler:** 0020 token seti genişletilir (görüntüleme fontu, pano yüzeyi, güvenlik sarısı aksanı, çizgi/kenarlık tonu) ve `shared/ui` temel bileşenleri bu sayfada kullanılır; yeni ortak bileşenler (ör. durum rozeti, bölüm başlığı, sayfa başlığı bandı) `shared/ui`'ye eklenir ve testle kanıtlanır. Tüm metin/yüzey ve etkileşim/odak çiftleri WCAG AA'yı korur; token dosyasında harici kaynak yoktur.
- **R-8 — Davranış ve uyumluluk:** Mevcut veri akışı, API çağrıları, doğrulama kuralları ve mesajları, tüm içerik türleri (metin/slayt/görüntü/video/PDF/web), sıralama, düzenleme, silme ve multipart yükleme davranışları birebir korunur; rota/guard/yetki değişmez, yeni bağımlılık/CSP değişikliği yoktur, mevcut testler (gerekli yapısal seçici uyarlamaları dışında) değişmeden geçer, hiçbir assert zayıflatılmaz/silinmez/atlanmaz.
- **R-9 — Erişilebilirlik:** Klavye sırası mantıklıdır (başlık → yeni içerik → liste/form), tüm etkileşimler görünür odaklıdır, tablo başlıkları `scope="col"` ile ilişkilidir, ikon/renk tek başına anlam taşımaz (metin etiketleri korunur), form hataları `alert`, başarı `status` ile duyurulur, 390 px'te odak sırası ve okunabilirlik bozulmaz.

## User experience

- **Flow (İSG Sorumlusu / Yönetici):** Kabuktaki "Signage içerikleri" bağlantısına girer → pano başlığında sayfa adı, kısa açıklama ve "Yeni içerik"i görür → yayın çizelgesinde içerikleri sıra/tür/süre/durum ile tarar; aktif olanlar sarı işaret ve "Aktif" etiketiyle öne çıkar → "Yeni içerik"e basar, panel açılır, tür seçimine göre değişen alanları doldurur (dosya seçimi dahil) → Kaydet → başarı bildirimi ve güncel çizelge → satırda Düzenle/Sil/Yukarı/Aşağı ile yönetir. Dar ekranda (390 px) çizelge satırları dikey bloklara dönüşür, eylemler taşmadan kullanılabilir.
- **States:** yükleniyor (durum duyurusu); boş liste (yönlendirici boş durum + "Yeni içerik"); yükleme hatası (`alert`, mevcut Türkçe mesaj); liste dolu (aktif/pasif satırlar, ilk/son satırda taşıma düğmesi devre dışı); form kapalı / yeni içerik / düzenleme (tür kilitli, dosya ipucu) / kaydediliyor (devre dışı buton) / doğrulama veya sunucu hatası (`alert`, değerler korunur) / başarı (`status`); tüm içerik türlerinin tür etiketi; dar ekran blok görünümü.
- **Design reference:** none — yön yukarıdaki R-1/R-3 tasarım brifingidir: "saha yayın panosu" (endüstriyel iş güvenliği tabelası + yayın çizelgesi); harici görsel varlık yoktur.
- **Accessibility:** başlık hiyerarşisi (h1 → panel/çizelge h2), tablo `caption`/`th scope="col"`, düğme erişilebilir adları mevcut kalıp, durum/uyarı rolleri, görünür odak halkası, AA kontrast, 390 px'te yatay taşma yok.

## Constraints & out of scope

- Hassas alan: **none** — yetki/rol/oturum ve veri erişimi değişmez; yeni kişisel veri/rıza/denetim yazımı yok.
- Teknoloji sınırı: React 19 + TS + mevcut CSP (`self`, inline style serbest); yeni paket/CDN/dış font/görsel yok; fontlar sistemde bulunan yedeklerle (`Bahnschrift` → DIN/Roboto Condensed → system-ui). Token dosyası harici kaynak içermez.
- Hedef: 390–1920 px; WCAG 2.1 AA; ilk yüklemede belirgin performans regresyonu yok.
- **OUT OF SCOPE:** diğer sayfaların (anlık uyarı, hava durumu ayarları, kazasız gün sayacı, eğitim, sınav, raporlar, denetim, rıza, kullanıcılar) yeniden tasarımı — sonraki spec'lerde bu pilotun dili uygulanır; kabuk navigasyonu/başlığı; yeni özellik/alan/API/DB/rapor davranışı; ek onay modalı veya geri alma; sürükle-bırak sıralama; toplu işlem; içerik önizleme/thumbnail; karanlık tema; ikon kütüphanesi; uluslararasılaştırma.

## Acceptance criteria

- [ ] AC-1 — Sayfa "saha yayın panosu" kimliğiyle düzenlenir: başlık bandı (h1 + açıklama + birincil "Yeni içerik"), ince çizgili yayın çizelgesi, güvenlik sarısı yalnız aktif/vurgu işareti (açık zeminde metin olarak değil) ve görüntüleme fontu (Bahnschrift + yedekler) uygulanır; harici font/görsel/CDN kullanılmaz, CSP değişmez.
- [ ] AC-2 — İçerik listesi tüm sütunlarıyla (sıra, başlık, tür, süre, durum, eylemler) tablo semantiği ve sütun başlıkları korunarak gösterilir; aktif/pasif ayrımı "Aktif"/"Pasif" metnine ek olarak biçimsel işaretle (renkten bağımsız) yapılır; 1440 px'te taranabilir, 390 px'te yatay taşmasız dikey satır bloklarına dönüşür.
- [ ] AC-3 — Satır eylemleri (Düzenle, Sil, Yukarı taşı, Aşağı taşı) erişilebilir adlarıyla, sınırda devre dışı, görünür odak ve tehlike/ikincil hiyerarşisiyle çalışır; tek tık davranışları ve API çağrıları değişmez.
- [ ] AC-4 — Ekleme/düzenleme paneli tüm alanları (`id` ve etiketleri korunarak) `FormField`/`Button` deseniyle sunar; tür değişimine göre alan görünürlüğü, dosya sıfırlama, düzenlemede tür kilidi ve dosya ipucu, kaydetme sırasında devre dışı buton davranışları birebir korunur.
- [ ] AC-5 — Yükleme, boş liste, yükleme hatası, form doğrulama/sunucu hatası, kaydediliyor ve başarı durumları mevcut Türkçe metin ve `status`/`alert` rolleriyle gösterilir; boş durum "Yeni içerik"e yönlendirir; hata form değerlerini korur.
- [ ] AC-6 — Token seti genişletilir (görüntüleme fontu, pano yüzeyi, güvenlik sarısı aksanı, ayırıcı tonları) ve tüm metin/yüzey ile etkileşim/odak çiftleri WCAG AA'yı korur; token dosyasında `url(`/`@import`/harici kayıt yoktur ve genişletilmiş setin kontrast testleri geçer.
- [ ] AC-7 — Yeni ortak UI parçaları (ör. sayfa başlığı bandı, durum rozeti, içerik çizelgesi satır/bölüm stilleri) `shared/ui` düzeyinde tanımlanır ve davranışsal/erişilebilirlik testleriyle kanıtlanır; sayfa yalnız bu token/bileşenleri kullanır (satır içi renk/stil tekrarları temizlenir).
- [ ] AC-8 — Klavye sırası ve erişilebilirlik korunur/güçlenir: h1 → panel/çizelge başlıkları, `scope="col"` tablo başlıkları, `aria-label`'lı eylem düğmeleri, görünür odak, `alert`/`status` duyuruları; 390 px'te tüm öğeler taşmadan ve odak sırası bozulmadan kullanılabilir.
- [ ] AC-9 — Mevcut işlevsel davranışlar (listeleme, oluşturma, multipart yükleme, düzenleme, silme, sıralama, tüm içerik türleri, doğrulama ve mesajlar) ve rota/guard/API sözleşmeleri değişmez; mevcut `SignageContentAdminPage.test.tsx` testleri (gerekli yapısal seçici uyarlamaları dışında) assert zayıflatmadan geçer, tüm süit ve `scripts/check` yeşildir.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise / deferred | |
| Regressions introduced | |
| Bugs escaped to production | |
