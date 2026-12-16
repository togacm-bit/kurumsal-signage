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
- **B-3** — Health göstergesi "Son kontrol" zamanını ham UTC gösteriyor; spec 0002 constraint "Tüm zamanlar UTC saklanır, `Europe/Istanbul` yerel saatinde gösterilir" ihlal ediliyor — Source: spec 0002, VERIFY round 1 (L-2, `frontend/src/features/health/HealthIndicator.tsx:49`) — Severity: Low — Recommendation: `Intl.DateTimeFormat('tr-TR', { timeZone: 'Europe/Istanbul' })` ile biçimlendir ve test ekle — Deferred by: human, 2026-12-15, walking-skeleton'dan taşınan davranış; kriter ihlali değil, UI biçimlendirme işi.
- **B-4** — Signage ekran canlılığı istemci taraflı dakikalık polling ile sağlanıyor; `docs/architecture.md` signage güncellemelerini SignalR Hub üzerinden tanımlıyor — Source: spec 0003, plan check round 1 (I-7, `docs/architecture.md:19`) — Severity: Info — Recommendation: canlı eğitim/soru yayını modülü SignalR hub'ını getirirken ekran yenilemesini de hub'a taşı; ara karar plan 0003 R-1'de kayıtlı — Deferred by: auto, 2026-12-15, plan check önerisi; kriter ihlali değil.
- **B-5** — `WeatherCache._snapshot` publish/read volatile/bellek bariyeri olmadan yapılıyor; planın "thread-safe" taahhüdü zayıf bellek modelli ortamlarda (ör. ARM64) garanti edilmiyor — Source: spec 0004, review round 1 (L-1, `backend/src/KurumsalSignage.Infrastructure/Weather/WeatherCache.cs:15`) — Severity: Low — Recommendation: alanı `volatile` yap veya `Volatile.Read`/`Volatile.Write` kullan — Deferred by: auto, 2026-12-16, Low/Info fix turu limiti (2); tek satırlık follow-up.
- **B-6** — 10 sn HTTP zaman aşımı yapılandırması testle doğrulanmıyor; `Program.cs` named client `Timeout = TimeSpan.FromSeconds(10)` yalnız kod okumasıyla kanıtlı — Source: spec 0004, VERIFY round 1 (L-1, `backend/src/KurumsalSignage.Api/Program.cs:34`) — Severity: Low — Recommendation: entegrasyon testinde `IHttpClientFactory.CreateClient("weather").Timeout` için assertion ekle — Deferred by: auto, 2026-12-16, Low/Info fix turu limiti (2); düşük maliyetli follow-up.
