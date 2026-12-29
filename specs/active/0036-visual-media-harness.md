# Spec 0036 — visual media harness

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0036-plan.md`
- Self-critique: done

## Intent

Görsel galeri harness'ı bugün canlı eğitim medya kanalı kapalıyken ekranları deterministik olarak yakalıyor; medya kanalı açıkken eğitmen, katılımcı ve signage ekranlarının görünümü (yerel önizleme, eğitmen medyası, floor önizlemeleri, "Sesi aç" denetimi) ve 390/1440 px taşma durumu otomatik görsel kanıtla doğrulanamıyor (spec 0035 VERIFY L-1 → B-45). Ekip, gerçek LiveKit sunucusu ve kamera/mikrofon cihazı olmadan bu durumları harness'ta deterministik olarak üretip ekran görüntüsü ve taşma ölçümü alabilmeli; başarı, açık medya UI durumlarının katalogdaki yeni senaryolarla tekrarlanabilir biçimde yakalanması ve mevcut senaryoların/ürün davranışının değişmemesidir. Bilinçli olarak yapılmayanlar: gerçek WebRTC medya taşıma testi, kayıt, pixel diff baseline'ları ve CI'da tarayıcı smoke adımı.

## Requirements

- **R-1 — Belirlenimci açık medya simülasyonu:** Görsel galeri harness'ı; gerçek LiveKit sunucusu, ağ erişimi, kamera/mikrofon cihazı veya tarayıcı izni olmadan medya kanalı açık durumlarını uygulamanın gerçek arayüzünde üretebilir. Simülasyon yalnız harness'ın deterministik çalışma modunda etkindir; normal uygulama çalışmasında gerçek medya adaptörü kullanılmaya devam eder.
- **R-2 — Eğitmen açık kanal senaryoları:** Kanal açık, kamera ve mikrofon açık (eğitmen kendi sessiz kamera önizlemesini görür, kamera/mikrofon durum metinleri açık); bekleyen çoklu söz istekleri; söz verilmiş katılımcılar ve floor video/ses önizlemeleri görünür. 1440×900 ve 390×844 düzenlerinde.
- **R-3 — Katılımcı açık kanal senaryoları:** Katılmış katılımcıda kanal açık ve eğitmenin görüntüsü/sesi görünür; tarayıcı sesi engellediğinde görüntü sessiz başlar ve "Sesi aç" denetimi görünür; söz durumları (bekliyor, söz verildi + kendi sessiz kamera önizlemesi, kesildi) gösterilir; katılımcı diğer katılımcıların medyasını görmez. 390×844 ve 1440×900 düzenlerinde.
- **R-4 — Signage açık kanal senaryosu:** Canlı eğitim yayınında sunumla birlikte eğitmenin canlı görüntüsü ve sesi gösterilir; ses engellendiğinde "Sesi aç" denetimi görünür; katılımcı medyası, adı, listesi veya söz durumu görünmez. 1920×1080 düzeninde.
- **R-5 — Katalog ve otomatik denetim:** Yeni senaryolar senaryo kataloğuna eklenir ve zorunlu senaryo listesine girer; harness testleri her senaryonun state/viewport/ölçüm sözleşmesini ve mock sunucunun bu durumları döndürdüğünü doğrular. Capture komutu yeni senaryolarda beklenen görünür Türkçe metni doğrular, taşma ölçümünü basar ve senaryo düşürülürse test kırmızıya döner.
- **R-6 — Determinizm ve geriye dönük uyumluluk:** Aynı senaryo ardışık koşularda aynı durumu üretir (rastgelelik, gerçek saat/cihaz bağımlılığı yok). Mevcut S-1…S-23 senaryoları, mevcut harness testleri, gerçek LiveKit duman betiği ve ürün davranışı değişmeden yeşil kalır.

## User experience

none — no user interface (geliştirme/QA aracı; ürün ekranlarının açık medya durumlarını yakalar).

## Constraints & out of scope

- **OUT OF SCOPE:** Gerçek LiveKit sunucusuna karşı medya taşıma dumanı (`scripts/visual/livekit-smoke.cjs` değişmez); kamera/mikrofon donanımı veya tarayıcı izni; ses/video kaydı; participant-participant medya; pixel diff görsel regresyon baseline'ları (B-42); CI'a tarayıcı smoke adımı eklemek (B-39); ürün API/veritabanı/oturum davranışı değişikliği; mevcut senaryoların görünüm veya beklenen metinlerinin değiştirilmesi.
- Harness dışındaki uygulama derlemesi/çalışması simülasyondan etkilenmez; simülasyon varsayılan kapalıdır.
- Yeni senaryolar mevcut harness sözleşmesini izler: ekran görüntüleri depo dışında geçici dizine yazılır, harness testleri ağ/browser gerektirmeden çalışır, `scripts/check` içinde kalır.
- Yeni dış paket veya servis eklenmez; harici ağ çağrısı yoktur.

## Acceptance criteria

- [ ] AC-1 — Harness açık medya durumlarını gerçek LiveKit, ağ veya cihaz olmadan üretir; simülasyon yalnız harness deterministik modunda etkindir ve normal uygulama gerçek medya adaptörünü kullanmaya devam eder (`scripts/check` yeşil).
- [ ] AC-2 — Katalogda eğitmen açık kanal senaryoları vardır: kanal açık + kamera/mikrofon açık + sessiz yerel kamera önizlemesi; çoklu bekleyen söz isteği; söz verilmiş katılımcı floor video/ses önizlemesi. Hem 1440×900 hem 390×844 varyantı capture'da beklenen metinle geçer.
- [ ] AC-3 — Katalogda katılımcı açık kanal senaryoları vardır: eğitmen görüntüsü/sesi, ses engellendiğinde "Sesi aç" denetimi, söz bekliyor ve söz verildi (yerel sessiz kamera önizlemesi) durumları. Hem 390×844 hem 1440×900 varyantı capture'da beklenen metinle geçer.
- [ ] AC-4 — Katalogda signage açık kanal senaryosu vardır: eğitmen canlı görüntüsü sunumla birlikte, ses engellendiğinde "Sesi aç" denetimi görünür, katılımcı medyası/adı/listesi/söz durumu yoktur; 1920×1080 capture'da beklenen metinle geçer.
- [ ] AC-5 — Eğitmen ve katılımcı açık kanal senaryolarının 390 px ve 1440 px koşularında taşma ölçümü rapor edilir ve `overflow:false` olur; her yeni senaryo capture çıktısında `TEXT` ve ölçülenlerde `MEASURE` ile geçer.
- [ ] AC-6 — Harness testleri yeni senaryoların katalog/state/viewport/ölçüm sözleşmesini ve zorunlu senaryo listesinde yer aldığını doğrular; bir senaryo katalogdan çıkarılırsa test kırmızıya döner.
- [ ] AC-7 — Aynı senaryonun iki ardışık capture koşusu aynı durumu üretir; mevcut 23 senaryo, mevcut harness testleri, gerçek LiveKit duman betiği ve ürün testleri değişmeden yeşil kalır; `docs/testing.md` görsel harness bölümü medya simülasyonu ve yeni senaryolarla güncellenir.

## Definition of Done

- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 3 (draft, approve, In progress) |
| Fix rounds | 0 |
| Review findings: real / noise / deferred | 0 / 0 / 0 (Review round 1 clean; VERIFY round 1 clean) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
