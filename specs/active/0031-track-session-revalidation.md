# Spec 0031 — Bağlantı kaydında oturum geçerliliğinin yeniden doğrulanması (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0031-plan.md`
- Self-critique: done
- Source: B-37 (`specs/backlog.md` — oturum iptali ile uçuşta olan yeni SignalR bağlantısının kaydı (`Track`) arasındaki yarışta iptal edilmiş/rolü düşürülmüş bağlantı kapanmadan kalabilir)
- Design: —
- Supersedes: —

## Intent
SignalR bağlantısının çerez doğrulaması yapıldığı an ile bağlantının `OnConnectedAsync` içinde sunucu kaydına (`Track`) girdiği an arasında bir oturum iptali (çıkış, yönetici oturum iptali, rol değişikliği, pasifleştirme, parola sıfırlama, personel için yeni giriş) commit edilirse, iptal eden akış bu bağlantıyı henüz kayıtta görmediği için bağlantı açık kalabiliyor. Bağlantı kaydından hemen sonra oturumun güncel geçerliliği (oturum revoke/süre dolmamış, kullanıcı aktif, rol eşleşiyor) yeniden doğrulanır ve geçersizse bağlantı hemen kapatılır; geçerli oturumların akışı değişmez.

## Changed behavior
- [ ] CB-1 — Bir SignalR hub bağlantısı `OnConnectedAsync` içinde kayda alındıktan hemen sonra bağlantının oturumu güncel duruma göre yeniden doğrulanır; oturum bulunamıyor, revoke edilmiş veya süresi dolmuşsa ya da kullanıcı pasifse bağlantı istemciye hiçbir hub olayı/metodu gönderilmeden sunucu tarafından kapatılır (`Abort`) ve kayıttan çıkarılır. Böylece çerez doğrulaması ile kayıt (`Track`) arasında commit edilen bir iptal, bağlantının açık kalmasına yol açmaz.
- [ ] CB-2 — Yeniden doğrulama rol değişikliği yarışını da kapatır: bağlantının oturumundaki rol kullanıcının güncel rolüyle uyuşmuyorsa bağlantı kapatılır; oturumu geçerli, kullanıcısı aktif ve rolü eşleşen bağlantılar açık kalır.
- [ ] CB-3 — Doğrulama başarısız olan bağlantı için hub grup üyeliği kurulmaz ve hiçbir olay yayınlanmaz (kapanan bağlantı eski rolünün grubuna eklenmez); mekanizma tüm hub'larda (`/hubs/signage`, `/hubs/training`, `/hubs/quiz`) aynı şekilde uygulanır.

## Preserved behavior
- [ ] PB-1 — Geçerli oturumlu kullanıcıların açık hub bağlantıları, mevcut olay/grup davranışları (`AlertChanged`/`ScreenChanged`, `SessionChanged`/`ParticipantsChanged`, `PublicStateChanged`/`TrainerStateChanged`/`ParticipantStateChanged`, rol grubu üyelikleri) ve istemcilerin reconnect/polling davranışı değişmez.
- [ ] PB-2 — Mevcut oturum iptali davranışı değişmez: yedi iptal yolu (çıkış, yönetici oturum iptali, rol değişikliği, pasifleştirme, parola sıfırlama, personel yeniden girişi, parola değişikliğinde diğer oturumlar) açık bağlantıları kapatmaya devam eder (`SessionRevocationHubTests`), iptal edilen çerezle yeniden bağlanma 401 döner, parola değişikliğinde mevcut oturumun bağlantısı açık kalır.
- [ ] PB-3 — REST yanıtları, hub olay/metot sözleşmeleri, çerez/kimlik doğrulama akışı ve istemci kodu değişmez; ek doğrulama yalnız bağlantı kurulurken okuma yapar ve mevcut hata yanıtlarını değiştirmez.

## Sensitive area
- **Sensitive area: auth-rbac** (`docs/domain.md`) — oturum ve rol yetki doğrulamasına dokunur; spec onayı, plan onayı, triyaj ve ship dahil tüm kapılar insandadır.

## Out of scope
- Doğal süre bitimiyle sona eren oturumlar için periyodik doğrulama veya bağlantı yaşam döngüsü boyunca periyodik kontrol.
- İptal edilen oturumların açık REST isteklerinin yarıda kesilmesi (REST yetkisi her istekte zaten doğrulanır).
- Yeni bir hub olayı, metodu veya istemciye özel "oturum kapandı" mesajı gönderme (kapatma standart bağlantı kapanışıdır).

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-*
- [ ] Spec moved to `specs/done/` (immutable there)
