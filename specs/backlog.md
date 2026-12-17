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
- **B-4** — Signage ekran canlılığı istemci taraflı dakikalık polling ile sağlanıyor; `docs/architecture.md` signage güncellemelerini SignalR Hub üzerinden tanımlıyor — Source: spec 0003, plan check round 1 (I-7, `docs/architecture.md:19`) — Severity: Info — Recommendation: canlı eğitim/soru yayını modülü SignalR hub'ını getirirken ekran yenilemesini de hub'a taşı; ara karar plan 0003 R-1'de kayıtlı — Deferred by: auto, 2026-12-15, plan check önerisi; kriter ihlali değil.
- **B-7** — Signage içerik limitleri yapılandırmayla spec azami değerlerinin (5/100/20 MB) üstüne çıkarılabiliyor; limitleri spec azami değerleriyle sınırlayan options/rules parametresi tanımlanmadı — Source: spec 0006, plan check round 1 (I-1) — Severity: Info — Recommendation: limitleri spec azami değerleriyle sınırla (config yalnız düşürebilsin) ve varsayılanları unit test ile kanıtla — Deferred by: auto, 2026-12-17, plan check önerisi; AC-2 testi varsayılanları doğruluyor, build'i engellemez.
- **B-8** — Eşzamanlı içerik oluşturma veya sıralama sırasında benzersiz `sort_order` indeksi ihlali 500 döner; retry-on-conflict veya daha sıkı transaction izolasyonu yok — Source: spec 0006, review round 1 (L-3, `backend/src/KurumsalSignage.Application/Signage/SignageContentService.cs:80`) — Severity: Low — Recommendation: oluşturma/sıralamayı çakışma yeniden denemeli hale getirin (serializable izolasyon veya unique ihlalinde retry) — Deferred by: auto, 2026-12-17, tek yöneticilik gerçek dağıtımda nadir; veri bütünlüğü indeksle korunuyor, AC ihlali yok.
- **B-9** — Tek satırlık aktif uyarı upsert'inde eşzamanlı gönderme birincil anahtar ihlaliyle 500 dönebilir; çakışma yeniden denemesi yok — Source: spec 0007, plan check round 1 (I-1, `specs/plans/0007-plan.md`) — Severity: Info — Recommendation: PK ihlalinde tek retry veya satır kilidi (SELECT ... FOR UPDATE) — Deferred by: auto, 2026-12-17, B-8 emsali; tek yöneticili dağıtımda nadir, AC ihlali yok.
