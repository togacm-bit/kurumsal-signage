# Spec 0030 — Kalıcı canlı bölgeler (persistent live regions) (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0030-plan.md`
- Self-critique: done
- Source: B-15 (`specs/backlog.md` — `role="status"`/`role="alert"` canlı bölgeleri içerikle birlikte DOM'a giriyor)
- Design: —
- Supersedes: —

## Intent
Hata, başarı ve durum mesajları şu anda canlı bölge (`role="status"`/`role="alert"`) öğeleriyle birlikte içerikle DOM'a giriyor; bazı ekran okuyucular içerikle birlikte mount olan canlı bölgeyi duyurmuyor. Platform genelinde uygulama başlangıcında boş olarak DOM'a giren tek bir kalıcı canlı bölge çifti (polite durum + assertive uyarı) tutulur; tüm ekranlar görünür mesajlarını içeriği değişen bu kalıcı bölgelere yazar, böylece duyurular güvenilir biçimde yapılır ve görünür mesajların tasarımı/yerleşimi değişmez.

## Changed behavior
- [ ] CB-1 — Uygulama DOM'unda ilk render'dan itibaren boş bir kalıcı durum bölgesi (`role="status"`, polite) ve boş bir kalıcı uyarı bölgesi (`role="alert"`, assertive) bulunur; ekranlardaki hata/başarı/bilgi/yükleme/durum mesajları yeni canlı bölge düğümü mount etmeden bu aynı kalıcı düğümlerin içeriği güncellenerek duyurulur.
- [ ] CB-2 — Görünür mesaj öğeleri (`Notice`, `FormField` hata metni, sayfa içi hata/başarı/durum satırları, içe aktarma satır hataları, canlı eğitim/sınav/signage durum bildirimleri) metin, stil, sınıf ve yerleşimlerini korur; canlı bölge rolü artık görünür öğelerde değil kalıcı bölgelerdedir, böylece mesaj ekran okuyucuya bir kez duyurulur.
- [ ] CB-3 — Hata/uyarı mesajları assertive kalıcı bölgeye, başarı/bilgi/yükleme/durum mesajları polite kalıcı bölgeye yazılır; aynı anda birden çok mesaj görünürken bölge tüm aktif mesaj metinlerini içerir, mesaj kalkınca ilgili metin bölgeden çıkar ve mesaj yeniden göründüğünde tekrar duyurulur.

## Preserved behavior
- [ ] PB-1 — Görünür mesajların metinleri, sınıfları (`ks-notice`, `ks-notice--error`, `ks-import-errors` vb.), satır içi stilleri, `FormField` `aria-describedby`/`aria-invalid` ilişkileri ve sayfa düzeni değişmez.
- [ ] PB-2 — Tüm ekranların mevcut durum ve akışları (yükleme, boş liste, doğrulama/oturum/sunucu hataları, başarı durumları, klavye kullanımı, Excel içe aktarma satır hataları, canlı eğitim/sınav/signage bildirimleri, sağlık göstergesi) değişmez; mevcut testler canlı bölge sorguları kalıcı bölgeyi hedefleyecek şekilde güncellenir ve tüm davranış assert'leri korunur.
- [ ] PB-3 — Backend/REST/SignalR sözleşmeleri, kimlik/yönlendirme davranışı ve görsel tasarım tokenları/CSS düzeni değişmez; yalnız ekran okuyucuya ayrılmış görsel olarak gizli kalıcı bölgeler eklenir.

## Sensitive area
- Sensitive area: none — yalnız istemci tarafı erişilebilirlik/DOM duyuru deseni değişir; auth-rbac ve kvkk-audit akışlarına dokunulmaz.

## Out of scope
- `role="status"`/`role="alert"` dışındaki ARIA landmark, başlık hiyerarşisi ve klavye davranışlarının yeniden düzenlenmesi.
- Yeni görsel bildirim bileşeni, animasyon veya mesaj kapatma butonu eklenmesi.
- Backend, SignalR veya sunucu taraflı hata metinlerinin değiştirilmesi.
- Gerçek ekran okuyucu matrisiyle otomatik test (kalıcı bölge DOM sözleşmesi ve içerik güncelleme davranışı testle kanıtlanır).

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-*
- [ ] Spec moved to `specs/done/` (immutable there)
