# Backlog — deferred findings

Findings triaged as **defer**: real, but fixed later by decision (`workflows/feature-development.md`,
step 7) — a human's, or `auto` by the Approvals rule (a Low/Info finding still reported after
fix-2 lands here with `Deferred by: auto`). Nothing lands here without that decision; noise is rejected in the triage record, not parked here.

- A criterion moved out at the ship gate (R-08, `→ moved to B-<n>`) lands here too, by the
  human's ship decision; the entry names the spec and criterion.
- One entry per finding, newest last. Delete the entry in the commit of the work that closes it.
- An entry that grows into new behavior becomes a spec (`specs/active/`), not a fix.

<!-- Format (labels stay English):
- **B-<n>** — <finding, one line> — Source: spec <NNNN>, review round <n> (<file:line>) — Severity: <…>
  — Recommendation: <the reviewer's action> — Deferred by: <name, or auto>, <YYYY-MM-DD>, <why>
  A decision deferred at bootstrap (its REPORT) uses Source: bootstrap <YYYY-MM-DD>.
-->

- **B-1** — Migration/seed hatası health uç noktasında görünmüyor; health yalnızca `SELECT 1` yaptığı için şema hazır değilken 200 döner, kimlik uçları 500 verebilir — Source: spec 0002, plan check round 1 (I-1) — Severity: Info — Recommendation: migration/seed durumunu health'e taşı veya operasyonel alarm ekle — Deferred by: human, 2026-12-14, kriter ihlali değil; operasyonel kör nokta.
- **B-2** — Giriş rate-limit partition'ı ters proxy arkasında yanlış olabilir; `UseForwardedHeaders` yok, tüm istemciler proxy IP'sinde tek kovaya düşebilir — Source: spec 0002, review round 1 (I-3, `backend/src/KurumsalSignage.Api/Program.cs:65`) — Severity: Info — Recommendation: dağıtım topolojisi netleşince güvenilir proxy listesiyle `ForwardedHeaders` ekle — Deferred by: human, 2026-12-14, dağıtım topolojisi kararı; kriter ihlali değil.
- **B-4** — Signage ekran canlılığı istemci taraflı dakikalık polling ile sağlanıyor; `docs/architecture.md` signage güncellemelerini SignalR Hub üzerinden tanımlıyor — Source: spec 0003, plan check round 1 (I-7, `docs/architecture.md:19`) — Severity: Info — Recommendation: canlı eğitim/soru yayını modülü SignalR hub'ını getirirken ekran yenilemesini de hub'a taşı; ara karar plan 0003 R-1'de kayıtlı — Deferred by: auto, 2026-12-15, plan check önerisi; kriter ihlali değil. — Not (2026-12-18): spec 0009 `/hubs/training` hub'ını ekledi; signage ekran yenilemesi o spec'in kapsamı dışında olduğundan polling'de kaldı.
- **B-10** — `Signage:Content` MB değerinin bayta çevrilmesi (`ReadConfiguredBytes`: `megabytes * OneMegabyte`) taşabilir; çok uç MB değeri (≥ ~8.8e12) taşan negatif limit üretip tüm yüklemeleri reddeder (fail-closed) — Source: spec 0008, review round 1 (L-1, `backend/src/KurumsalSignage.Api/Program.cs:198`) — Severity: Low — Recommendation: çarpmadan önce MB değerini `long.MaxValue / OneMegabyte` ile sınırla veya anahtar başına spec azamisi MB'de kes — Deferred by: auto, 2026-12-17, yönetici düzeyinde anlamsız config; fail-closed, AC ihlali yok.
- **B-11** — `join` ile `end` arasında TOCTOU yarışı: `JoinAsync` aktif oturumu okuyup katılımı ayrı yazdığı için bitmiş oturuma `left_at_utc` null açık katılım satırı girebilir; sonuç 0 sn'ye kırpılır, veri sızıntısı/500 yok — Source: spec 0009, review round 1 (L-1, `backend/src/KurumsalSignage.Application/Training/TrainingService.cs:249`) — Severity: Low — Recommendation: join/leave'i oturum satırı kilidiyle (`SELECT ... FOR UPDATE/FOR SHARE`) tek transaction'a al veya koşullu insert kullan — Deferred by: human, 2026-12-18, ms'lik pencere ve zararsız clamp'li sonuç; trade-off transaction tasarımı.
- **B-12** — Eğitim ekranlarında SignalR ilk bağlantı hatası veya otomatik yeniden bağlanma tükendiğinde yedek REST yenileme yok; ekran kullanıcı yenileyene kadar bayat kalabilir — Source: spec 0009, review round 1 (L-2, `frontend/src/shared/api/trainingHub.ts:23`) — Severity: Low — Recommendation: `onclose` sonrası sınırlı REST resync/yeniden başlatma döngüsü veya düşük frekanslı polling yedeği ekle — Deferred by: human, 2026-12-18, AC-8 yeniden bağlanmada tazelemeyi karşılıyor; kriter ötesi UX iyileştirmesi.
- **B-13** — SignalR hub grup üyeliği yalnız bağlantı anında rol kontrolüyle hesaplanır; oturumu iptal edilen veya rolü düşürülen kullanıcının açık hub bağlantısı olayları almaya devam edebilir (0007 deseni tüm hub'lar için geçerli) — Source: spec 0009, review round 1 (I-2, `backend/src/KurumsalSignage.Api/Realtime/TrainingHub.cs:19`) — Severity: Info — Recommendation: oturum iptalinde ilgili hub bağlantılarını/grup üyeliklerini düşüren platform geneli mekanizma ekle — Deferred by: human, 2026-12-18, mevcut platform deseni; bu spec'in kapsamı dışı.
