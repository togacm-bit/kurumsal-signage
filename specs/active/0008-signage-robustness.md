# Spec 0008 — signage-robustness (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0008-plan.md`
- Self-critique: done
- Source: `specs/backlog.md` B-7, B-8, B-9
- Design: none — no UI change
- Supersedes: —

## Intent

Signage içerik ve uyarı yönetiminde ertelemeye bırakılmış üç sağlamlık açığını kapatmak istiyoruz: yapılandırmadaki içerik boyut limitleri spec azami değerlerini aşamasın; eşzamanlı içerik oluşturma/sıralama ve anlık uyarı gönderimi yarışlarında benzersizlik çakışması kullanıcıya 500 olarak dönmesin, tutarlı biçimde tamamlansın. Kullanıcıya görünen değişiklik yalnız çakışma anında genel 500 yerine anlamlı Türkçe yanıt ve teminat altına alınmış sıra bütünlüğüdür.

## Changed behavior

- [ ] CB-1 — Signage içerik boyut limitleri (`Signage:Content`: görüntü/slayt görseli, video, PDF) spec azami değerlerini (5 MB / 100 MB / 20 MB) hiçbir yapılandırmayla aşamaz: azami üstü bir değer azamiye indirgenir, daha küçük bir değer geçerli olur, boş bırakılan değer spec varsayılanını kullanır; geçersiz (pozitif olmayan/sayısal olmayan) yapılandırma mevcut davranıştaki gibi uygulamanın başlamasını engeller.
- [ ] CB-2 — İki veya daha fazla içerik oluşturma isteği eşzamanlı çakıştığında (aynı sıra numarasını deneme) benzersiz sıra ihlali 500 olarak dönmez; istekler başarılı olur ve oluşan içerikler benzersiz, ardışık sıra numaraları alır (mevcut liste 1..n kalır).
- [ ] CB-3 — Eşzamanlı sıralama (yeniden sıralama) istekleri çakıştığında 500 dönmez; geçerli istekler başarılı döner ve işlem sonunda sıra numaraları boşluksuz/tekrarsız 1..n olur (herhangi bir geçerli sıralama; bozuk/eksik sıra numarası oluşmaz).
- [ ] CB-4 — Anlık uyarı gönderimi eşzamanlı çakıştığında (tek satır üzerinde eşzamanlı yazma) 500 dönmez; istekler başarılı döner, tek aktif uyarı kuralı korunur ve ekranda gösterilen aktif uyarı kalıcı durumla tutarlıdır.
- [ ] CB-5 — Çakışma yeniden denemeleri tükendiğinde içerik oluşturma/sıralama ve uyarı gönderimi 500/genel hata yerine Türkçe anlamlı bir hata yanıtı ve uygun HTTP durum kodu döner ("İşlem yoğunluğu nedeniyle tamamlanamadı, lütfen tekrar deneyin.").

## Preserved behavior

- [ ] PB-1 — İçerik yönetimi davranışı değişmez: altı tür CRUD, alan sınırları (başlık 1–120, gövde 1–2000, URL 1–2048 http/https), dosya doğrulaması (MIME + magic-byte + boyut; görüntü/slayt 5 MB, video 100 MB, PDF 20 MB varsayılanları), süre 3–300/varsayılan 10, sıra 1..n ardışık, reorder geçersiz isteklerde 400 "Sıralama isteği mevcut içeriklerle uyuşmuyor.", yetki matrisi (Admin/SafetySpecialist yönetir; Viewer/Participant 403; anonim 401) ve antiforgery koruması mevcut testleriyle yeşil kalır.
- [ ] PB-2 — Anlık uyarı davranışı değişmez: gönderme/kaldırma, tek aktif uyarı ve yeni uyarının öncekini ezmesi, süre bitişi, `remainingSeconds` ve ekran geri sayımı, bayat payload koruması, SignalR yayını (`AlertChanged`), sunucu yeniden başlatma kalıcılığı, yetki/antiforgery ve ekran uyarı kartı/rotasyon duraklatma davranışı mevcut testleriyle yeşil kalır.
- [ ] PB-3 — Test ve dağıtım yapılandırmasıyla limitleri düşürme (integration testlerdeki `Signage:Content` küçük override'ları) ve varsayılan değerlerin (`SignageContentLimits.Default`) ayarlanması aynen çalışır; ekran/payload sözleşmeleri, veritabanı şeması ve migration'lar değişmez.

## Out of scope

- B-1 (health'te migration/seed görünürlüğü), B-2 (`ForwardedHeaders`), B-4 (ekran içerik/sayaç yenilemesini SignalR hub'ına taşıma) backlog'da kalır.
- Yeni UI/akış, yeni içerik türü, uyarı geçmişi/hedefleme, yeni rol/yetki, yeni yapılandırma anahtarı, veritabanı şeması değişikliği yoktur.
- Çakışma davranışı altında üçüncü taraf dağıtık kilit/servis kullanılmaz; tek on-prem sunucu ve mevcut PostgreSQL varsayımı geçerlidir.
- Sensitive area: none — `auth-rbac` ve `kvkk-audit` alanlarının uygulamasına dokunulmuyor; mevcut rol/yetki matrisi ve rıza/denetim kuralları değişmiyor.

## Definition of Done

- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (no UI change — no screenshots required)
- [ ] Spec moved to `specs/done/` (immutable there)
