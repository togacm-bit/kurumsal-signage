# Spec 0026 — Yakalanmayan 500 ProblemDetails başlığı (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0026-plan.md`
- Self-critique: done
- Source: B-22 (`specs/backlog.md` — Genel unhandled 500 ProblemDetails başlığı İngilizce)
- Design: —
- Supersedes: 0012/AC-8

## Intent
Beklenmeyen bir sunucu hatasında dönen 500 `ProblemDetails` yanıtının başlığı framework varsayılanıyla İngilizce ("An error occurred while processing your request.") kalıyor; istemcinin Türkçe fallback'i yalnız başlıksız yanıtlarda devreye girdiği için kullanıcı bu crash yolunda İngilizce metin görebiliyor. Başlık, platform genelinde tek bir Türkçe varsayılanla ("Beklenmeyen bir hata oluştu.") değiştirilir; istisna ayrıntısı yanıta yazılmaz.

## Changed behavior
- [ ] CB-1 — Yakalanmayan bir istisna sonucu oluşan 500 `ProblemDetails` yanıtının `title` alanı "Beklenmeyen bir hata oluştu." olur.
- [ ] CB-2 — Bu 500 yanıtının durum kodu 500 ve içerik türü `application/problem+json` kalır; istisna türü, mesajı veya yığın izi yanıt gövdesine yazılmaz.
- [ ] CB-3 — Uygulama genelindeki tüm uçlar ve exception handler fallback'i, yakalanmayan 500 yanıtlarında aynı Türkçe başlığı üretir (tek merkezi özelleştirme).

## Preserved behavior
- [ ] PB-1 — `/api/health` veritabanı erişilemezken dönen 503 `ProblemDetails` başlığı "Sistem geçici olarak kullanılamıyor" ve mevcut detayı değişmez.
- [ ] PB-2 — Endpoint'lerin açıkça belirlediği 4xx/409 iş hata başlıkları (ör. "Bu işlem için yetkiniz yok.", "İstek doğrulanamadı.") değişmez.
- [ ] PB-3 — Gövde sınırı 413 başlıkları (signage "İçerik boyutu izin verilen sınırı aşıyor.", quiz "Dosya boyutu izin verilen sınırı aşıyor.") değişmez.

## Out of scope
- İstemci tarafı hata çözümleme/fallback mantığı.
- 4xx varsayılan framework başlıklarının Türkçeleştirilmesi.
- Loglama/telemetri ve hata izleme değişiklikleri.
- Health kontrolünün davranışı ve 503 başlığı.

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-*
- [ ] Spec moved to `specs/done/` (immutable there)
