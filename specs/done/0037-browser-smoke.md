# Spec 0037 — tarayıcı smoke adımı (full profil)

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0037-plan.md`
- Self-critique: done

## Intent

Bileşen testleri jsdom'da koştuğu için gerçek yerleşim/taşma hesaplamıyor; 1440×900 pano, 390×844 mobil ve 1920×1080 signage düzenlerinin taşmadığı ve kritik akışların temel etkileşimlerinin gerçek tarayıcıda çalıştığı otomatik olarak doğrulanmıyor (spec 0032'nin dışında bıraktığı B-39). Full check profiline ince bir tarayıcı smoke adımı eklenerek her koşuda ~8 kritik akış üç viewport'ta gerçek headless tarayıcıda çalıştırılır; her koşu yatay taşma olmadığını, beklenen içeriğin görünür olduğunu ve akışın temel etkileşiminin sonuç ürettiğini kanıtlar. Başarı, yerleşim/taşma kırılması veya etkileşim kopmasının CI'da otomatik kırmızıya dönmesi ve yeni bir üçüncü taraf bağımlılık eklenmemesidir. Bilinçli olarak yapılmayanlar: piksel-diff görsel regresyon (B-42), erişilebilirlik taraması (B-40), gerçek backend/veritabanı ile uçtan uca akış ve Playwright gibi yeni bir tarayıcı kütüphanesi eklemek.

## Requirements

- **R-1 — Full check'te tarayıcı smoke adımı:** `./scripts/check` full profili derlenmiş uygulamayı (`frontend/dist`) yerel stub API ile gerçek, headless bir tarayıcıda açan yeni bir `browser-smoke` adımı koşar; `--fast` profili bu adımı koşmaz. Adım yeşil değilse check kırmızı olur; gereken tarayıcı ortamda bulunamazsa adım sessizce atlanmaz, check kırmızı olur. Adım dış ağa, gerçek backend'e veya veritabanına bağlanmaz.
- **R-2 — 3 viewport × 8 kritik akış matrisi:** Smoke kataloğu aşağıdaki 8 kritik akışı üç viewport'un her birinde (1440×900 pano, 390×844 mobil, 1920×1080 signage) — toplam 24 koşu — çalıştırır. Akışlar:
  1. **Giriş ve rol ana sayfası:** giriş formu kullanıcı adı/parola ile doldurulup gönderilir; rol ana sayfası açılır.
  2. **Eğitmen canlı eğitim sunumu:** aktif eğitim sunumunda "Sonraki" ile ilerlenir, "Önceki" ile geri dönülür; konum/içerik değişir.
  3. **Eğitmen yeni oturum başlatma:** yeni oturum formunda konu ve ekipman girilip oturum başlatılır; aktif eğitim görünümü açılır.
  4. **Katılımcı eğitime katıl/ayrıl:** "Eğitime katıl" ile katılım görünümü açılır, "Ayrıl" ile ayrıldı durumu görünür.
  5. **Katılımcı canlı sınav cevabı:** canlı sınava katılınır, açık soruda bir seçenek seçilip "Cevapla" ile gönderilir; cevabın alındığı durum görünür.
  6. **Katılımcı medyası "Sesi aç":** eğitmen medyası açık, tarayıcı sesi engellemiş durumda "Sesi aç" denetimi görünür; tıklanınca ses açılır ve denetim kalkar.
  7. **Signage canlı yayın görünümü:** aktif canlı yayın (eğitim/sınav/uyarı önceliği) ekranı görünür; ekran salt-okunurdur (etkileşim denetimi sunmaz).
  8. **Signage medyası "Sesi aç":** canlı eğitim medyası açık, sesi engellenmiş durumda eğitmen görüntüsü ve "Sesi aç" denetimi görünür; tıklanınca ses açılır ve denetim kalkar.
- **R-3 — Yatay taşma yok:** Her koşuda sayfanın yatay kaydırması yoktur (`scrollWidth <= innerWidth`, 1 px ölçüm toleransı) ve viewport'un sağ kenarını aşan görünür öğe yoktur. Taşma varsa koşu kırmızıya döner; hata koşuyu, viewport'u, ölçümü ve taşan öğeleri adlandırır.
- **R-4 — Görünürlük:** Her koşuda akışın beklenen işaretçi metni/denetimi görünür bir öğede bulunur (DOM'da değil; görünür boyut ve görünürlük) ve etkileşim hedefi görünür ve tıklanabilirdir. Eksik veya gizli işaretçi/hedef koşuyu kırmızıya döndürür; hata koşuyu ve aranan işaretçiyi adlandırır.
- **R-5 — Temel etkileşim:** Etkileşimli yedi akışta (1–6, 8) tıklama/yazma sonrası beklenen durum değişimi gerçek tarayıcıda görünür olur ve doğrulanır; değişim olmazsa ya da hedef bulunamazsa koşu kırmızıya döner. Etkileşimsiz akışta (7) ekranın etkileşim denetimi sunmadığı doğrulanır. Her koşu temiz sayfa durumundan başlar; bir önceki koşunun verisi/oturumu sızmaz. Smoke yalnız mutlu yol temel etkileşimlerini kanıtlar; hata/boş/yetkisiz durumlar mevcut bileşen testlerinin kapsamındadır.
- **R-6 — Katalog ve otomatik denetim:** Smoke kataloğu (8 akış × 3 viewport, her koşunun başlangıç durumu, URL'si, beklenen işaretçisi ve etkileşimi) tek yerde, veri olarak tutulur ve `visual-harness` testleriyle tarayıcısız doğrulanır; bir akış veya viewport katalogdan çıkarsa test kırmızıya döner. Taşma/görünürlük/etkileşim değerlendirme kuralları da tarayıcısız birim testleriyle kanıtlanır: başarısız ölçüm, eksik işaretçi veya gerçekleşmeyen etkileşim adımı kırmızı sonuç üretir.
- **R-7 — Determinizm ve geriye dönük uyumluluk:** Aynı koşu ardışık çalıştırmalarda aynı sonucu verir (sabit saat, sabit stub verisi, ağ yok, animasyon kapalı). Smoke adımı bitince başlattığı tarayıcı/sunucu süreçlerini ve geçici kullanıcı profilini bırakmaz (`./scripts/residue` temiz). Ürün kodu ve davranışı değişmez; `scripts/check --fast` adım listesi değişmez (yeni tarayıcı adımı fast'te koşmaz, `visual-harness` yalnız yeni tarayıcısız smoke birim testleri kadar uzar); mevcut `visual-harness` testleri, S-1…S-34 kataloğu ve `capture.js` çıktıları değişmeden yeşil kalır.
- **R-8 — Bağımlılık ve tarayıcı yoklaması:** Yeni npm/.NET paketi, üçüncü taraf tarayıcı kütüphanesi (Playwright, Puppeteer vb.) veya dış servis eklenmez; adım mevcut Edge CDP altyapısını ve kurulu sistem tarayıcısını kullanır (mevcut `--edge`/`EDGE_PATH` geçersiz kılması korunur). Tarayıcı gereksinimi, diğer adımlar gibi adımın ortam ihtiyacı olarak beyan edilir. CI ortamında tarayıcı bulunmuyorsa Playwright ekleme veya CI'a tarayıcı kurma kararı bu spec'in dışındadır ve ADR'ye bağlanır.

## User experience

none — no user interface (geliştirme/QA aracı; ürün ekranlarını gerçek tarayıcıda sınar, kullanıcıya yeni ekran ya da davranış eklemez).

## Constraints & out of scope

- **OUT OF SCOPE:** Piksel-diff görsel regresyon ve baseline saklama (B-42); `axe-core` erişilebilirlik taraması (B-40); gerçek backend/veritabanı/SignalR/LiveKit ile uçtan uca akış (smoke yalnız stub API ile çalışır); Playwright veya başka bir tarayıcı kütüphanesi/paketi ekleme; CI iş akışına tarayıcı kurulum adımı ekleme (tarayıcı yoksa ADR kararı); ekran görüntüsü ya da baseline saklama (smoke görüntü üretmez; SHIP galerisi `capture.js` ile kalır); ürün davranışı, ekran tasarımı veya API sözleşmesi değişikliği; mevcut S-1…S-34 senaryolarının veya `capture.js` davranışının değiştirilmesi; smoke kapsamını 8 akışın dışına genişletme.
- Smoke yalnız geçer/kırmızı yargısı ve hata mesajı üretir; ürettiği geçici çıktı repo dışında kalır ve sonunda silinir (Evidence policy).
- Adım full profilde tek adımdır; bu makinede hedef süre ≤ 120 sn, süre ölçülüp planın Build evidence satırına yazılır.
- CI ortamında tarayıcı ön kurulu varsayılır (Edge); ilk push'ta CI bu adımı koşarken tarayıcı yoksa adım kırmızı kalır ve çözüm ADR kararına bağlanır (R-13).
- Sensitive area: none — yalnız geliştirici/QA aracı betikleri ve dokümantasyon; kimlik doğrulama, yetki sınırları, veri akışları veya ürün davranışı değişmez (stub API mevcut harness'ın deterministik stub'ıdır).

## Acceptance criteria

- [x] AC-1 — `./scripts/check` full profili `browser-smoke` adımını içerir ve yeşil bitirir; `--fast` profili bu adımı koşmaz. Adımın kırmızısı check'i kırmızı yapar; gereken tarayıcı bulunamayan ortamda check adımı atlamaz, kırmızı olur (prerequisite davranışı ve adım sözleşmesi testiyle kanıtlanır).
- [x] AC-2 — Smoke kataloğu 8 kritik akışı 3 viewport'un her birinde (toplam 24 koşu) tanımlar; `visual-harness` testi her koşunun viewport, URL, başlangıç durumu, beklenen işaretçi ve etkileşimini ve zorunlu akış/viewport listesini doğrular; bir akış veya viewport katalogdan çıkarılırsa test kırmızıya döner.
- [x] AC-3 — 24 koşunun her biri yatay taşma olmadığını (`scrollWidth <= innerWidth`, 1 px toleransı) ve viewport sağ kenarını aşan görünür öğe olmadığını kanıtlar; taşma değerlendirmesi birim testiyle ve kırmızı bir ölçümle kanıtlanır (hata viewport'u, ölçümü ve taşan öğeleri adlandırır).
- [x] AC-4 — 24 koşunun her biri akışın beklenen işaretçi metnini/denetimini görünür bir öğede doğrular; eksik veya gizli işaretçi kırmızıya döner ve koşu ile aranan işaretçiyi adlandırır (birim testi ve kırmızı yol kanıtıyla).
- [x] AC-5 — Etkileşimli yedi akışta (giriş, sunum ilerletme, oturum başlatma, katıl/ayrıl, sınav cevabı, katılımcı "Sesi aç", signage "Sesi aç") tıklama/yazma sonrası beklenen durum değişimi gerçek tarayıcıda gerçekleşir ve doğrulanır; hedef bulunamazsa veya değişim olmazsa koşu kırmızıya döner. Etkileşimsiz signage canlı yayın akışı ekranın etkileşim denetimi sunmadığını doğrular; her koşu temiz durumdan başlar.
- [x] AC-6 — Smoke adımı gerçek headless tarayıcıda derlenmiş `frontend/dist`'i yerel stub API ile açar, dış ağa/gerçek backend'e çıkmaz, sabit saat/durumla iki ardışık koşuda aynı sonucu verir ve `./scripts/residue` iki profilde de temiz kalır (tarayıcı/sunucu süreci ve geçici profil kalmaz).
- [x] AC-7 — Yeni npm/.NET bağımlılığı veya dış servis eklenmez (`frontend/package.json`, `frontend/package-lock.json` ve backend proje dosyaları değişmez); adım kurulu sistem tarayıcısını kullanır, `--edge`/`EDGE_PATH` ile başka tarayıcı yolu verilebilir ve tarayıcı yokken adım anlaşılır Türkçe hata verir.
- [x] AC-8 — `scripts/check --fast` adım listesi değişmez (yeni tarayıcı adımı fast'te koşmaz); `visual-harness` fast adımı yeni tarayıcısız smoke birim testlerini `scripts/visual/*.test.js` seçicisiyle kapsar ve süre yalnız bu testlerin saniyesi kadar uzar (ölçülen fark raporlanır); mevcut `harness.test.js` testleri, S-1…S-34 senaryoları, `capture.js` davranışı ve ürün testleri değişmeden yeşil kalır; `docs/testing.md` (ve ilgili komut/doküman girişleri) tarayıcı smoke adımını, matrisini, tarayıcı gereksinimini ve CI/ADR sınırını anlatır.

## Definition of Done

- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 4 (taslak, onay, In progress, R-08 R-7/AC-8 netleştirmesi) |
| Fix rounds | 0 |
| Review findings: real / noise / deferred | 0 / 0 / 0 (Review round 1 clean; VERIFY round 1 clean) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
