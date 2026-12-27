# Spec 0032 — Görsel galeri harness'ının repoya alınması (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0032-plan.md`
- Self-critique: done
- Source: B-38 (`specs/backlog.md` — görsel galeri harness'ı repoda kalıcı değil; headless Edge CDP + deterministik mock API scriptleri geçici dizinde, her UI spec VERIFY'ında yeniden yazılıyor; `scripts/visual/` altına senaryo listesiyle al ve B-28/B-31'i kapat)
- Design: —
- Supersedes: —

## Intent
Bu proje görsel ağırlıklı bir uygulama; SHIP galerisi ve UI durum doğrulaması için headless Edge/CDP + deterministik stub API düzeneği kullanılıyor ama scriptler geçici dizinde yaşıyor ve her UI spec'te yeniden yazılıyor. Düzen repo içinde `scripts/visual/` altında kalıcı, tekrarlanabilir bir araca dönüştürülür: derlenmiş `frontend/dist`'i stub API ile sunar, senaryo kataloğundaki her durumu headless Edge'de açar, ekran görüntüsünü ve taşma ölçümünü repo dışı geçici çıktı dizinine yazar. Görüntüler repoya girmez (Evidence policy); B-28/B-31'de eksik kalan eğitim/signage durumları aynı katalogla yakalanabilir hale gelir.

## Changed behavior
- [ ] CB-1 — `scripts/visual/` altında çalıştırılabilir bir harness bulunur: deterministik stub API + statik `frontend/dist` sunucusu (kimlik, eğitim, sınav, signage uçlarını sabit veriyle yanıtlar; senaryo başına durabilecek durum kontrol ucu vardır) ve headless Edge/CDP yakalama betiği. Tek komutla tüm senaryolar veya ada göre seçilen senaryolar çalıştırılır (`node scripts/visual/capture.js [--out <dizin>] [--only <senaryo,...>]`); Edge yolu ortam değişkeni/argümanla verilebilir (varsayılan Windows Edge yolu), Edge bulunamazsa net bir Türkçe hata mesajıyla çıkar.
- [ ] CB-2 — Tüm çıktılar (PNG'ler ve konsol özeti) yalnız çağrıda verilen repo dışı çıktı dizinine yazılır; varsayılan çıktı dizini sistem geçici dizinidir ve repoya hiçbir görüntü/çıktı yazılamaz (çıktı yolu repo içindeyse betik reddeder). Her senaryo için PNG + durum satırı (`TEXT` ekran metni özeti) üretilir; `measure` işaretli senaryolarda yatay taşma (`scrollWidth > innerWidth`) ve taşan öğeler raporlanır.
- [ ] CB-3 — Senaryo kataloğu (tek yerde, veri olarak) B-28 ve B-31'de eksik kalan durumları adlandırılmış senaryolarla kapsar: eğitmen ekranı ilk/son içerik, ilerletme hatası, bitmiş özet; katılımcı ekranı yükleniyor, katılmadı, sunumsuz katıldı, ayrıldı, oturum sona erdi; signage ekranı metin/görüntü/web sayfası içerikleri, sunumsuz eğitim yayını, sınav/uyarı önceliği. Yeni bir UI spec'i kendi durumunu kataloğa senaryo ekleyerek aynı aracı kullanır; harness `docs/testing.md`'deki UI kanıt akışına (agent yakalar, insan SHIP'te bakar) atıfla belgelenir.

## Preserved behavior
- [ ] PB-1 — Uygulama kodu, API/SignalR sözleşmeleri, tasarım tokenları ve mevcut testler değişmez; harness yalnız derlenmiş `frontend/dist` çıktısını stub API ile servis eder; `scripts/check` profillerine yalnız harness'ın Edge gerektirmeyen unit/CLI testleri için yeni bir `[fast]` adım (`visual-harness`) eklenir, mevcut adımlar ve CI iş akışı tanımı değişmez; Edge gerektiren görüntü yakalama (`capture.js`) check dışında, VERIFY/SHIP sırasında çalıştırılan bir araçtır.
- [ ] PB-2 — Stub API yalnız statik dosyaları ve stub uçlarını sunar; gerçek backend'e, veritabanına veya dış ağa bağlanmaz. Betik bitince başlattığı sunucu ve Edge süreçlerini kapatır; geçici kullanıcı profili/çıktı dizini silinebilir durumdadır.
- [ ] PB-3 — Evidence policy korunur: repoda `evidence/` veya ekran görüntüsü dosyası oluşmaz, harness görüntüleri repo dışında kalır; mevcut test/check akışı ve görsel tasarım değişmez.

## Sensitive area
- Sensitive area: none — yalnız geliştirici/QA aracı betikleri ve dokümantasyon; ürün kodu, kimlik doğrulama ve veri akışları değişmez.

## Out of scope
- Piksel-diff görsel regresyon ve baseline saklama (B-42, ADR gerektirir).
- CI/full profiline tarayıcı smoke adımı ekleme ve viewport assert'leri (B-39).
- `axe-core` erişilebilirlik taraması (B-40).
- Gerçek backend/SignalR veya gerçek veritabanı ile çalışma; dış ağdaki video/PDF/web sayfası içeriklerinin gerçekten yüklenmesi.
- Ürün davranışı, görsel tasarım veya yeni ekran durumu ekleme; `frontend/dist`'i harness içinde build etme (build mevcut `npm --prefix frontend run build` ile yapılır).

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: agent-captured screenshots, judged at SHIP)
- [ ] Spec moved to `specs/done/` (immutable there)
