# Spec 0038 — tarayıcı smoke Edge başlatma keşfinin birim testleri (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0038-plan.md`
- Self-critique: done
- Source: B-50 (`specs/backlog.md` — Tarayıcı smoke Edge başlatma keşfinin birim test kapsamı sınırlı: `readDevToolsEndpoint` geçersiz ikinci satır/port 0-negatif vakaları ve `waitForDevTools` erken çıkış/zaman aşımı davranışı birim testiyle kanıtlanmıyor)
- Design: —
- Supersedes: —

## Intent
Spec 0037'nin tarayıcı smoke adımı gerçek Edge'yi `DevToolsActivePort` dosyasından CDP uç noktasını okuyarak başlatıyor; bu keşif ve bekleme yardımcılarının bazı hata dalları (geçersiz dosya içeriği, Edge'in erken çıkışı, uç noktanın hiç gelmemesi) yalnız üretim koşusunda dolaylı kanıtlı. Bu dallar tarayıcısız birim testleriyle kanıtlanır; smoke adımının çalışma anındaki davranışı, check sözleşmesi ve ürün davranışı değişmez.

## Changed behavior
- [ ] CB-1 — `readDevToolsEndpoint` geçersiz içerikleri güvenle reddeder (`null` döner): dosya yok, eksik/tek satır, sayısal olmayan ya da 0/negatif port, `/` ile başlamayan WebSocket yolu. Geçerli dosyayı `{ port, wsPath }` olarak okumaya devam eder. Bu vakaların hepsi kendi adını taşıyan bir birim testinde adlandırılmış assert'lerle kanıtlanır (mevcut CLI testindeki dağınık assert'ler bu teste taşınır).
- [ ] CB-2 — `waitForDevTools` davranışı tarayıcısız birim testiyle kanıtlanır: uç nokta dosyası belirdiyse sonucu döndürür; Edge erken çıktığında (`isExited` doğru) yoklama sınırını beklemeden `null` döner; uç nokta hiç gelmezse yoklama sınırına ulaşınca `null` döner. Yardımcı, okuyucu ve bekleme işlevleri enjekte edilebilir biçimde dışa açılır; varsayılan değerler üretim davranışını birebir korur ve testler gerçek süre beklemez.
- [ ] CB-3 — Yeni testler `smoke.test.js` içinde kendi adlı test vakalarında yaşar; `node --test "scripts/visual/*.test.js"` yeşildir ve test sayısı artar (mevcut testlerin kapsamı azalmaz).

## Preserved behavior
- [ ] PB-1 — Tarayıcı smoke adımının çalışma anındaki davranışı değişmez: Edge başlatma bayrakları (Linux `--no-sandbox`/`--disable-dev-shm-usage`, `KS_EDGE_NO_SANDBOX=1`), 60 sn bekleme, erken çıkışta hata, hata mesajındaki dbus eleme; 8 akış × 3 viewport kataloğu, yargı kuralları, stub geçişleri ve `check.conf` sözleşmesi (`browser-smoke` full-only, `requires browser-smoke`) aynı kalır.
- [ ] PB-2 — Mevcut `smoke.test.js` ve `harness.test.js` testlerinin kapsamı azalmaz, silinmez veya zayıflatılmaz (`readDevToolsEndpoint` assert'leri kendi adlı teste taşınır, diğer testler aynı kalır); `capture.js`, `scenarios.js`, `mock-server.js`, `smoke-catalog.js`, `smoke-rules.js`, `docs/` ve ürün kodu değişmez.
- [ ] PB-3 — `scripts/check --fast` adım listesi ve `visual-harness` seçicisi değişmez; yeni bağımlılık eklenmez (`frontend/package*.json`, backend projeleri değişmez).

## Out of scope
- Tarayıcı smoke davranışı değişikliği, yeni akış/viewport/senaryo veya `browser-smoke`/`requires` sözleşmesi değişikliği.
- `smoke.js` içindeki `readDevToolsEndpoint` ve `waitForDevTools` dışındaki yardımcıların test için yeniden düzenlenmesi veya CLI arayüzü değişikliği.
- Gerçek tarayıcı başlatmayı gerektiren birim testleri (gerçek Edge koşuları `browser-smoke` adımında kalır); HTTP sunucusu/mock geçiş testlerinin kapsamını genişletmek.
- Spec 0037 dosyasına dokunma (immutable) veya 0037'nin kabul kriterlerini değiştirme.
- Sensitive area: none — yalnız `scripts/visual/` testleri ve smoke runner iç yardımcı exportu; ürün kodu, kimlik doğrulama ve veri akışı değişmez.

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-*
- [ ] Spec moved to `specs/done/` (immutable there)
