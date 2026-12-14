# Spec 0001 — walking-skeleton

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0001-plan.md`
- Self-critique: done

## Intent
Kurumsal Dijital Signage ve İSG Eğitim Uygulaması için çalışan en küçük uçtan uca iskeleti (walking skeleton) kurmak istiyoruz. Bu çalışma, sonraki iş özelliklerinin (kimlik doğrulama, signage yayını, canlı eğitim/sınav, KVKK/denetim logları) güvenle üzerine inşa edileceği temel uygulama yapısını ve otomatik doğrulama hattını (`scripts/check`) ayağa kaldırır. Başarı; geliştiricinin uygulamayı derleyip test edebilmesi, veritabanı bağlantısı dahil sistem sağlık durumunun arayüzde görülebilmesi ve doğrulama komutunun temiz çalışmasıdır. Kimlik doğrulama, rol yetkilendirmesi, signage içerik yönetimi, canlı eğitim/sınav ve KVKK onay akışları bu aşamada bilinçli olarak kapsam dışındadır.

## Requirements
- Sistem, başlangıçta uygulamanın ve bağlı veri deposunun erişilebilir olup olmadığını belirten bir sistem sağlık durumu (System Health) sunar.
- Kullanıcı, ana uygulama sayfasını açtığında uygulamanın adını ve canlı sistem sağlık durumunu (sağlıklı / erişilemiyor) görür.
- Sistem sağlık kontrolü sırasında veri deposu erişilemez durumda ise sistem bunu gizlemez; kullanıcıya sistemin sağlıksız olduğunu açıkça bildirir.
- Tüm modül sınırları (`docs/architecture.md`) mimari olarak ayrılmış temel proje iskeleti üzerinde kurulur ve her değişiklikte otomatik derleme, birim/bileşen testleri ve entegrasyon doğrulaması çalışır.

## User experience
- Flow: Kullanıcı uygulama adresini açar → sistem yüklenirken kısa bir yükleniyor göstergesi görünür → arka uçtan sağlık durumu alınır → sistem sağlıklıysa "Sistem Hazır" durumu, veri deposu veya sunucu erişilemezse Türkçe hata/uyarı durumu gösterilir.
- States:
  - `loading`: Sağlık bilgisi beklenirken yükleniyor durumu gösterilir.
  - `healthy`: Sunucu ve veri deposu erişilebilir olduğunda "Sistem Hazır" durumu ve temel sürüm/zaman bilgisi gösterilir.
  - `error`: Sunucu erişilemez veya veri deposu bağlantısı başarısız olduğunda kullanıcı dostu Türkçe hata mesajı gösterilir (teknik stack trace gösterilmez).
- Design reference: none — the flow above is the design
- Accessibility: Ana başlık ve durum metni anlamlı HTML öğeleriyle (`main`, `h1`, `role="status"` / `role="alert"`) sunulur; yüksek kontrastlı okunabilir metin kullanılır.

## Constraints & out of scope
- Bu spec hiçbir hassas alana (`auth-rbac`, `kvkk-audit`) dokunmaz.
- Kapsam dışı (OUT OF SCOPE): Kullanıcı girişi / RBAC, signage medya yükleme ve TV ekranı düzeni, canlı eğitim / SignalR oturumları, sınav / Excel içe aktarım, hava durumu entegrasyonu, `ConsentLog` ve `AuditLog`.
- Performans hedefi: Sağlık kontrolü yanıtı yerel ortamda < 500 ms içinde döner.

## Acceptance criteria
- [x] AC-1 — Ana sayfa açıldığında ilk yükleme sırasında kullanıcıya yükleniyor (`loading`) durumu gösterilir.
- [x] AC-2 — Sunucu ve veri deposu erişilebilir olduğunda ana sayfada "Sistem Hazır" (`healthy`) durumu ve uygulama başlığı görüntülenir.
- [x] AC-3 — Veri deposu erişilemez olduğunda sistem sağlıksız durumunu raporlar ve ana sayfada teknik detay sızdırmadan Türkçe hata mesajı (`error`) gösterilir.
- [x] AC-4 — Sunucu erişilemez (ağ/bağlantı hatası) olduğunda ana sayfada Türkçe bağlantı hatası mesajı (`error`) gösterilir.
- [x] AC-5 — Mimari sınır kuralı (`Domain` katmanının dış çerçevelere/ORM'ye bağımlı olmaması) otomatik bir testle doğrulanır.
- [x] AC-6 — `scripts/check` (`--fast` ve tam profil) tüm derleme, birim, bileşen ve entegrasyon adımlarını başarıyla geçirir; `scripts/residue` her iki profilde temizdir.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 1 |
| Review findings: real / noise / deferred | 2 / 0 / 0 |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
