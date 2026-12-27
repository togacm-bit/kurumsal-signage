# Spec 0033 — Feature sayfalarındaki inline stil sabitlerinin tasarım tokenlarına taşınması (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0033-plan.md`
- Self-critique: done
- Source: B-41 (`specs/backlog.md` — feature sayfalarında inline stil sabitleri (`color: '#991b1b'`, `fontWeight: 600` vb.) `tokens.css` değişkenleri yerine tekrar ediyor; görsel sonuç aynı ama bakım ve tema değişimi zor)
- Design: —
- Supersedes: —

## Intent
Feature sayfalarının bir kısmı renk, yazı ağırlığı ve yazı tipi sabitlerini (`#991b1b`, `#166534`, `#111827`, `fontWeight: 600/700`, `'system-ui, sans-serif'` vb.) hâlâ doğrudan TSX içinde tekrar ediyor; bu değerler tasarımın tek kaynağı olan `frontend/src/shared/ui/tokens.css` üzerinden gelmiyor. Renk ve tipografi sabitleri tokenlara taşınır; değerler birebir korunarak hiçbir ekranın görünümü, yerleşimi veya davranışı değiştirilmez, yalnız tema değişikliği tek yerden yapılabilir hâle gelir.

## Changed behavior
none — no observable behavior change

## Preserved behavior
- [ ] PB-1 — Tüm ekranların (personel sayfaları, giriş/parola/hata sayfaları, `/screen`, katılımcı eğitim/sınav sayfaları, kayıt/denetim/rıza/kullanıcı sayfaları) görünümü birebir aynı kalır: renkler, yazı ağırlıkları, yazı tipi, yerleşim, hedef boyutları, taşma/sarma davranışı ve duyarlı düzen değişmez. Taşınan renk ve ağırlık tokenlarının değerleri bugünkü sabitlerle aynıdır (ör. hata metni `#991b1b`, başarı metni `#166534`, gövde metni `#111827`, uyarı seviyeleri `#dbeafe/#1e3a8a/#1d4ed8`, `#fef3c7/#78350f/#b45309`, `#fee2e2/#7f1d1d/#b91c1c`; ağırlıklar `400/600/700`); before/after SHIP galerisi görsel fark olmadığını gösterir.
- [ ] PB-2 — Renk, yazı ağırlığı ve yazı tipi artık tek kaynaktan (`tokens.css`) gelir: feature `.tsx` dosyalarında (testler hariç) sabit hex/rgb renk değeri, sayısal `fontWeight` sabiti ve sabit `fontFamily` değeri kalmaz; yeni tokenlar `tokens.css` içinde tanımlanır ve mevcut tokenların değerleri değişmez. Yeni renk çiftleri WCAG AA kontrast testlerine eklenir; `tokens.css` harici kaynak içermez. Signage ekranındaki görsel olarak gizli metin stili `tokens.css`'teki mevcut `.ks-visually-hidden` sınıfını kullanır.
- [ ] PB-3 — Mevcut davranış, Türkçe metinler, roller, test id'leri, klavye/ekran okuyucu semantiği ve canlı bölge duyuruları değişmez; feature sayfalarının davranış testleri ve paylaşılan bileşen testleri zayıflatılmadan, silinmeden veya atlanmadan geçer.
- [ ] PB-4 — Backend/REST/SignalR sözleşmeleri, kimlik/yetki/yönlendirme, veri akışları, CSRF/CSP politikası ve paket bağımlılıkları değişmez; yeni paket, CDN, dış font veya görsel eklenmez; yalnız frontend stil kaynağı ve test kapsamı değişir.

## Sensitive area
- **Sensitive area: none** — yalnız frontend stil sabitlerinin tokenlara taşınması; yetki, kimlik, veri veya denetim davranışına dokunulmaz.

## Out of scope
- Yerleşim/geometri inline stilleri (`overflowWrap`, `overflowX`, `width`, `minWidth`, `minHeight`, `maxWidth`, `display`, `flex`, `grid`, `position`, `padding`/`margin`/`gap`, `fontSize`, `borderRadius` gibi) token eşdeğeri olsa bile yerinde kalır; yalnız tema taşıyan renk, yazı ağırlığı ve yazı tipi sabitleri taşınır.
- `shared/components/PresentationContent.tsx`, `shared/ui` bileşenleri, sağ üst kabuk ve mevcut tasarım tokenlarının değerleri/teması.
- Soru bankasındaki testlerin pinlediği taşma koruma inline stilleri (`overflowWrap`/`overflowX`), `LiveMessage.test.tsx` içindeki keyfi prop geçiş testi.
- Yeni görsel tasarım, karanlık tema, spacing/radius/font-size ölçeği değişimi, yeni bileşen veya layout yenilemesi; görsel regresyon baseline'ı (B-42).
- Yeni `axe-core` veya tarayıcı smoke adımı (B-39/B-40).

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [ ] Spec moved to `specs/done/` (immutable there)
