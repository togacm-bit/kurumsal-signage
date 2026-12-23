# Spec 0020 — app-shell-design-system

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0020-plan.md`
- Self-critique: done

## Intent

`Yönetici` ve `İSG Sorumlusu` bugün 13+ yönetim/eğitmen sayfası arasında yalnız ana sayfadaki düz bir bağlantı listesiyle geziyor; her sayfa kendi satır içi stilleriyle ham ve tutarsız görünüyor. Bu ilk küçük kapsamlı UI adımı, personel için ortak bir **uygulama kabuğu** (kalıcı navigasyon, aktif sayfa vurgusu, kullanıcı/rol göstergesi, çıkış ve mobil menü) ve üzerine oturacak **temel tasarım sistemi** (renk/tipografi/boşluk tokenları ile tutarlı buton, form alanı, kart ve bildirim bileşenleri) getirir. Başarı: personel girişten sonra hangi sayfada olduğunu ve nereye gidebileceğini her ekranda görür, masaüstünde ve telefonda (390 px) rahat gezinir, ekran okuyucu/klavye ile tam kullanılabilir; tüm mevcut sayfa davranışları, yetki sınırları ve testler korunur. Bilinçli olarak yapılmayanlar: sayfaların içerik düzeni/layout yenilemesi, signage TV ekranı, katılımcı mobil ekranları, yeni özellik/veri/API değişikliği, karanlık tema.

## Requirements

- **R-1 — Kabuk kapsamı:** `Yönetici` ve `İSG Sorumlusu` rollerinin kimliği doğrulanmış yönetim/eğitmen sayfaları ortak uygulama kabuğu içinde gösterilir (`/`, `/safety-counter`, `/signage/content`, `/signage/alert`, `/signage/weather`, `/training`, `/training/reports`, `/training/reports/:sessionId`, `/quiz/questions`, `/quiz/live`, `/quiz/reports`, `/quiz/reports/:sessionId`, `/admin/users`, `/admin/audit`, `/consent`, `/admin/consent`). `/screen` (TV tam ekran), `/login`, `/change-password`, `/no-permission`, `/session-expired` ve `Katılımcı` sayfaları (`/training/join`, `/quiz/live/join`) kabuk dışında, bugünkü halleriyle kalır. Mevcut rota/yetki guard'ları ve yönlendirmeler değişmez.
- **R-2 — Navigasyon ve aktif rota:** Kabuk, erişilebilir tüm personel sayfalarına gruplu bağlantılar sunar: **Ana sayfa**; **Signage** (Signage içerikleri, Anlık uyarı, Hava durumu ayarları); **İSG** (Kazasız gün sayacı, Açık Rıza); **Eğitim ve Sınav** (Canlı Eğitim, Eğitim Raporları, Soru Bankası, Canlı Sınav, Sınav Raporları); **Yönetim** (yalnız Yönetici: Kullanıcı yönetimi, Denetim Kayıtları, Rıza Kayıtları). Bağlantı kümesi role göre süzülür: `Yönetici` tüm sayfaları, `İSG Sorumlusu` yalnız `Yönetici`'ye özel olmayanları (Kullanıcı yönetimi, Denetim Kayıtları, Rıza Kayıtları görünmez) görür; hiçbir rol yetkisiz sayfaya bağlantı görmez. O anki sayfa `aria-current="page"` ile işaretlenir; detay rotaları (`/training/reports/:sessionId`, `/quiz/reports/:sessionId`) ilgili rapor bağlantısı altında etkin sayılır, ana sayfa yalnız `/` için etkindir. Etiketler sayfa başlıklarıyla tutarlı Türkçe metinlerdir.
- **R-3 — Kullanıcı alanı ve çıkış:** Kabuk her personel sayfasında oturum açmış kullanıcının görünen adını ve rol etiketini (`Yönetici` / `İSG Sorumlusu`) gösterir; çıkış eylemi yalnız kabukta bulunur (ana sayfadaki mükerrer çıkış butonu kaldırılır), her kabuklu sayfadan erişilebilirdir ve bugünkü davranışla oturumu sonlandırıp `/login`'e döner. Uzun görünen adlar dar ekranlarda taşmadan sarılır/kısaltılır ve menü/çıkışı örtmez.
- **R-4 — Ana sayfa paneli:** Ana sayfa kabuk içinde bugünkü karşılama metnini, sistem sağlık göstergesini ve role göre erişilebilir sayfa bağlantılarının tamamını (kısayol kartları/biçiminde) sunar; bağlantı kümesi role göre bugünküyle aynı kalır ve ek olarak kabuk navigasyonundaki Kazasız gün sayacı bağlantısı erişilebilir olur. Yeni veri çağrısı, yeni yetki veya yeni işlem eklenmez.
- **R-5 — Duyarlı kabuk:** 1024 px ve üzeri genişlikte navigasyon kalıcı olarak (kenar çubuğu veya üst çubuk) görünür; 1024 px altında navigasyon bir menü düğmesi (`aria-expanded`, `aria-controls`, erişilebilir ad) ile açılıp kapanan bölmeye dönüşür. Menü klavyeyle açılır/kapanır, `Escape` kapatır, bir bağlantı seçildiğinde kapanır; açıkken sayfa içeriğini kalıcı olarak örtmez/klavyeyi tuzağa düşürmez. 390 px genişlikte yatay sayfa taşması olmaz; 1920 px TV/ekran genişliğinde de kullanılabilir kalır. `/screen` tam ekran görünümü etkilenmez.
- **R-6 — Tasarım tokenları:** Renk (yüzey/arka plan, metin, ikincil metin, kenarlık, birincil eylem, odak, başarı/uyarı/tehlike/bilgi), tipografi (sistem font yığını, başlık/gövde/küçük ölçek), boşluk, köşe yarıçapı ve odak halkası tek bir kaynaktan (paylaşılan stil dosyası/tanımları) gelir; kabuk, ana sayfa, giriş ve parola değiştirme ekranları bu tokenları kullanır. Metin kontrastı WCAG AA (normal metin ≥ 4.5:1, büyük metin ≥ 3:1), etkileşimli öğe/kenarlık ve odak göstergesi ≥ 3:1'dir. Açık tema yeterlidir; karanlık tema kapsam dışıdır.
- **R-7 — Paylaşılan temel bileşenler:** En az buton (birincil/ikincil/tehlike, devre dışı, odak görünür durumları), form alanı (etiket, giriş/textarea, zorunlu/geçersiz durum, hata mesajının alanla ilişkisi), kart (başlık + içerik) ve bildirim (hata/başarı/bilgi; `role="alert"`/`role="status"` semantiği) için ortak bileşenler bulunur ve kabuk, ana sayfa, giriş ve parola değiştirme ekranlarında kullanılır. Bileşenler mevcut davranış ve erişilebilirlik sözleşmelerini korur (etiketsiz alan yok, hata duyurulur, devre dışı buton tıklanamaz); sayfaların kendi form/doğrulama mantığına dokunulmaz.
- **R-8 — Erişilebilirlik:** Her kabuklu sayfada tek bir `main` dönüm noktası (mevcut sayfa `<main>`'i korunur, iç içe `main` oluşturulmaz), adlandırılmış `nav` dönüm noktası, `header` banner ve sayfanın ilk odaklanabilir öğesi olarak "İçeriğe geç" bağlantısı bulunur; bu bağlantı odağı sayfa içeriğine taşır. Tüm navigasyon/çıkış/menü öğeleri klavyeyle kullanılabilir ve görünür odak halkasına sahiptir; aktif öğe `aria-current="page"` taşır; metinler Türkçedir.
- **R-9 — Uyumluluk ve veri sınırı:** Backend/API/veritabanı/oturum/yetki kuralları ve CSRF/CSP değişmez; yeni dış font, CDN, görsel veya çalışma zamanı bağımlılığı eklenmez (mevcut CSP `self` kaynaklarıyla uyumlu stil dosyası/istemci kodu kullanılır). Yeni kişisel veri işlenmez, `ConsentLog`/`AuditLog`'a yazılmaz. Mevcut sayfaların başlıkları, form alanları, doğrulama/hata davranışları, test id'leri ve erişilebilirlik semantiği korunur; mevcut testler yalnız kabuk yapısına uyum için gerekirse güncellenir, hiçbir assert zayıflatılmaz/silinmez/atlanmaz.

## User experience

- **Flow (personel):** Kullanıcı `/login`'de giriş yapar (gerekiyorsa ilk parola değişimi) → ana sayfa ortak kabuk içinde açılır: üstte/kenarda gruplu navigasyon, aktif ana sayfa işareti, sağda ad-soyad + rol ve "Çıkış yap" → herhangi bir sayfaya geçer, kabuk sabit kalır ve o sayfa aktif işaretlenir → dar ekranda menü düğmesinden navigasyonu açar, sayfa seçince veya `Escape` ile kapatır → "Çıkış yap" ile `/login`'e döner.
- **States (kabuk):** masaüstü kalıcı navigasyon (etkin / etkin değil); mobil menü kapalı / açık; uzun görünen ad; oturum süresi dolduğunda mevcut `/session-expired` davranışı; yetkisiz rotada mevcut `/no-permission` davranışı; sayfa içi yükleme/hata/boş durumları değişmeden kalır (sayfaların kendi durumları). Giriş / parola değiştirme: mevcut yükleniyor, hata (alert), başarı davranışları korunur, yeni token/bileşenlerle aynı görsel dil.
- **Design reference:** none — the flow above is the design; yön: sakin açık yüzeyler, yüksek kontrastlı koyu metin, tek birincil aksan rengi, net kenarlıklar ve bol odak halkası; harici varlık yok.
- **Accessibility:** klavye odak sırası skip link → header/nav → içerik; görünür odak; `nav` adlandırılmış; menü düğmesi `aria-expanded`/`aria-controls`; aktif bağlantı `aria-current="page"`; form etiketleri ve hata ilişkileri; renk kontrastı AA; ekran okuyucuya yeni gürültü eklenmez.

## Constraints & out of scope

- Hassas alan: **none** — rol/yetki sınırları ve yetkilendirme mantığı değişmez; yalnız mevcut rol bilgisiyle menü görünürlüğü yapılır, sunucu tarafı yetki zaten zorlanır; kişisel veri/rıza/denetim akışına dokunulmaz.
- Teknoloji sınırı: React 19 + TypeScript + mevcut CSP; yeni paket/CDN/dış font/görsel eklenmez; stiller mevcut `style-src 'self' 'unsafe-inline'` politikasıyla uyumludur.
- Hedef: 390–1920 px; WCAG 2.1 AA kontrast; rota değişiminde otomatik odak taşıma ve `document.title` değişikliği bu tur kapsam dışıdır (yalnız skip link odağı içeriğe taşır); ilk yüklemede belirgin performans regresyonu yok (mevcut frontend build boyutunda makul artış).
- **OUT OF SCOPE:** sayfa içi içerik düzeni/komponent dönüşümü (tablolar, form düzenleri, rapor ekranları — yalnız kabuk dışı global temel tipografi/renk devralınır), signage TV ekranı (`/screen`), katılımcı ekranları (`/training/join`, `/quiz/live/join`), karanlık tema/tema anahtarı, bildirim merkezi, arama, yeni sayfalar/özellikler, API/veri modeli/raporlama/denetim/rıza değişiklikleri, uluslararasılaştırma, PWA/offline, ikon kütüphanesi veya dış tasarım varlıkları.

## Acceptance criteria

- [ ] AC-1 — `Yönetici` ve `İSG Sorumlusu` rollerinin listelenen tüm yönetim/eğitmen sayfaları ortak kabuk içinde (header + navigasyon + kullanıcı alanı) render edilir; `/screen`, `/login`, `/change-password`, `/no-permission`, `/session-expired` ve `Katılımcı` sayfaları kabuk dışında mevcut davranışlarıyla kalır; rota guard'ları ve yönlendirmeler değişmez.
- [ ] AC-2 — Kabuk navigasyonu erişilebilir tüm personel sayfalarına gruplu bağlantılar gösterir; `Yönetici` yönetim bağlantılarını görür, `İSG Sorumlusu` yalnız `Yönetici`'ye özel olanları (Kullanıcı yönetimi, Denetim Kayıtları, Rıza Kayıtları) görmez; yetkisiz sayfaya bağlantı yoktur; aktif rota (detay rotaları üst rapor bağlantısı altında) `aria-current="page"` ile işaretlenir.
- [ ] AC-3 — Kabuk her sayfada kullanıcının görünen adını ve rol etiketini gösterir; "Çıkış yap" her kabuklu sayfadan erişilebilirdir, oturumu sonlandırır ve `/login`'e yönlendirir; uzun adlar dar ekranda taşmadan görünür.
- [ ] AC-4 — Ana sayfa kabuk içinde karşılama metnini, sistem sağlık durumunu ve role göre erişilebilir sayfa bağlantılarının tamamını (Kazasız gün sayacı dahil) gösterir; her bağlantı ilgili sayfaya götürür; yeni veri/yetki/işlem eklenmez.
- [ ] AC-5 — 1024 px ve üzerinde navigasyon kalıcı; 1024 px altında menü düğmesi (`aria-expanded`, `aria-controls`, erişilebilir ad) ile açılıp kapanır, `Escape` kapatır, bağlantı seçimi kapatır, klavye kullanılabilir; 390 px'te yatay taşma yoktur; `/screen` görünümü değişmez.
- [ ] AC-6 — Renk/tipografi/boşluk/yarıçap/odak tokenları tek kaynaktan gelir ve kabuk, ana sayfa, giriş, parola değiştirme ekranlarında kullanılır; metin kontrastı AA, etkileşim/odak kontrastı ≥ 3:1'dir; harici font/CDN/görsel yoktur ve CSP değişmez.
- [ ] AC-7 — Paylaşılan buton, form alanı, kart ve bildirim bileşenleri tüm gerekli durumları (birincil/ikincil/tehlike, devre dışı, odak görünür; etiketli alan, geçersiz alan + hata ilişkisi; başlıklı kart; `alert`/`status` bildirimi) davranışsal olarak destekler ve kabuk, ana sayfa, giriş, parola değiştirme ekranlarında kullanılır.
- [ ] AC-8 — Kabuklu her sayfada tek `main`, adlandırılmış `nav` ve `header` vardır; "İçeriğe geç" ilk odaklanabilir öğedir ve odağı sayfa içeriğine taşır; tüm gezinme/çıkış/menü öğeleri görünür odak ve Türkçe etiketlerle klavyeyle kullanılabilir.
- [ ] AC-9 — Mevcut giriş/parola değiştirme/oturum süresi/yetkisiz erişim davranışları, sayfa form doğrulama ve hata/başarı durumları, test id'leri ve API çağrıları değişmez; backend/API/DB/CSRF/CSP değişmez, yeni bağımlılık eklenmez, `ConsentLog`/`AuditLog`'a yazılmaz; tüm mevcut testler (gerekli yapısal uyarlamalarla, assert zayıflatmadan) ve `scripts/check` yeşildir.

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
