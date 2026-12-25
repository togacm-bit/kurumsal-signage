# Spec 0025 — Quiz import 413 başlığı (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0025-plan.md`
- Self-critique: done
- Source: B-14 (`specs/backlog.md` — Quiz import ucunda gövde sınırı aşımı signage başlığını devralıyor)
- Design: —
- Supersedes: —

## Intent
Quiz Excel içe aktarma ucunda gövde boyutu sınırı aşıldığında kullanıcı, signage içerikleri için yazılmış "İçerik boyutu izin verilen sınırı aşıyor." başlığını görüyor; burada bir dosya yüklendiği için "Dosya boyutu izin verilen sınırı aşıyor." başlığı daha anlaşılır. Değişiklik yalnız quiz import ucunun 413 ProblemDetails başlığını netleştirir; başka hata metinlerine dokunmaz.

## Changed behavior
- [ ] CB-1 — `POST /api/quiz/questions/import` isteğinde multipart gövde sınırı aşıldığında 413 `ProblemDetails` yanıtının `title` alanı "Dosya boyutu izin verilen sınırı aşıyor." olur.
- [ ] CB-2 — Quiz import ucunda Kestrel/istek gövdesi sınırı aşımı 413 (`BadHttpRequestException`) olarak yüzeye çıktığında da aynı "Dosya boyutu izin verilen sınırı aşıyor." başlığı döner.
- [ ] CB-3 — Quiz import 413 yanıtında soru bankasına hiçbir soru eklenmez ve mevcut kayıtlar değişmez.

## Preserved behavior
- [ ] PB-1 — Signage içerik uçlarında (`/api/signage/contents`) gövde sınırı aşımı 413 başlığı "İçerik boyutu izin verilen sınırı aşıyor." olarak kalır.
- [ ] PB-2 — Quiz import ucunda 413 dışındaki hata yanıtları (yetki, antiforgery, geçersiz dosya/format) ve başarılı import davranışı mevcut davranışlarını korur.
- [ ] PB-3 — 413 yanıtlarının durum kodu (413) ve `application/problem+json` içerik türü her iki uçta değişmez.

## Out of scope
- Genel (unhandled) 500 ProblemDetails başlığının Türkçeleştirilmesi (B-22).
- Signage 413 başlığının metni.
- Gövde boyutu sınır değerleri, import iş kuralları ve diğer hata başlıkları.

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-*
- [ ] Spec moved to `specs/done/` (immutable there)
