# Spec 0005 — backlog-cleanup (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0005-plan.md`
- Self-critique: done
- Source: `specs/backlog.md` B-3, B-5, B-6
- Design: none — mevcut "Son kontrol" satırının yalnız tarih/saat biçimi değişir; düzen aynı.
- Supersedes: —

## Intent

Backlog'da bekleyen üç düşük/Info bulguyu kapatmak istiyoruz: health göstergesinin saat dilimi constraint ihlali (B-3), hava durumu önbelleğinin bellek görünürlüğü (B-5) ve hava durumu HTTP zaman aşımının testle güvenceye alınması (B-6). Kullanıcıya görünen tek değişiklik health "Son kontrol" zamanının `Europe/Istanbul` yerel saatinde `tr-TR` biçiminde gösterilmesidir; diğer ikisi iç sağlamlık ve test güvencesidir.

## Changed behavior

- [ ] CB-1 — Health göstergesi "Son kontrol" zamanını ham UTC yerine `Europe/Istanbul` yerel saatinde `tr-TR` kısa tarih + saat biçiminde gösterir (ör. `2026-12-14T08:30:00Z` → `14.12.2026 11:30`); etiket `Son kontrol: ` olur, `(UTC)` ibaresi kalkar. Zaman damgası yoksa veya geçersizse satır gösterilmez.
- [ ] CB-2 — Hava durumu önbelleği (`WeatherCache`) anlık görüntüsünü bellek bariyeriyle (`volatile`) yayınlar ve okur; eşzamanlı güncelleme/okuma altında her okuma ya `null` ya da tutarlı (açıklama + sıcaklık birlikte doğru) bir okuma döner.
- [ ] CB-3 — Hava durumu HTTP istemcisinin zaman aşımı 10 saniyedir ve bu DI yapılandırması otomatik testle doğrulanır (`IHttpClientFactory.CreateClient("weather").Timeout == TimeSpan.FromSeconds(10)`).

## Preserved behavior

- [ ] PB-1 — Health göstergesinin yükleme (`Yükleniyor...`), başarılı (`Sistem Hazır`), 503 ve ağ hatası durumları ile Türkçe mesajları ve ana sayfa başlığı aynen korunur; zaman damgası yoksa mevcut gibi satır gösterilmez.
- [ ] PB-2 — Hava durumu davranışı değişmez: periyodik çekim, 2 saat tazelik sınırı, hata sonrası son başarılı önbelleğin korunması/retry, tüm rollerin ekran payload'ında görme ve `Görüntüleyici` mutasyon reddi mevcut testlerle yeşil kalır.

## Out of scope

- B-1 (migration/seed health görünürlüğü), B-2 (forwarded headers / deploy topolojisi) ve B-4 (SignalR'a taşıma — canlı eğitim modülüyle) backlog'da kalır.
- Health API sözleşmesi/yanıt alanları, ekran tasarımı ve diğer UI metinleri değişmez; testler zayıflatılmaz.

## Definition of Done

- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [ ] Spec moved to `specs/done/` (immutable there)
