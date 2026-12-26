# Spec 0029 — Oturum iptalinde açık SignalR bağlantılarının kapatılması (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0029-plan.md`
- Self-critique: done
- Source: B-13 (`specs/backlog.md` — SignalR hub grup üyeliği yalnız bağlantı anında rol kontrolüyle hesaplanır; iptal edilen oturum/rol düşürülen kullanıcının açık hub bağlantısı olay almaya devam edebilir)
- Design: —
- Supersedes: —

## Intent
SignalR hub bağlantıları kimlik ve rol bilgisini yalnız bağlantı anında alıyor; bir kullanıcının oturumu iptal edildiğinde (çıkış, yönetici oturum iptali, rol değişikliği, pasifleştirme, parola sıfırlama, personel için yeni girişin önceki oturumu kapatması) açık bağlantıları olay almaya devam ediyor ve eski rolünün gruplarında kalabiliyor. Platform genelindeki bir bağlantı takip mekanizması, iptal edilen oturumlara/kullanıcılara ait açık hub bağlantılarını sunucu tarafından kapatır; geçerli oturumların bağlantıları ve hub olay sözleşmeleri değişmez.

## Changed behavior
- [ ] CB-1 — Bir oturum iptal edildiğinde (kullanıcı çıkışı veya yöneticinin oturum iptali) o oturuma ait açık SignalR bağlantıları tüm hub'larda (`/hubs/signage`, `/hubs/training`, `/hubs/quiz`) sunucu tarafından kapatılır; bağlantı kapatıldıktan sonra ilgili oturum olay almaz ve aynı oturum çereziyle hub'a yeniden bağlanma reddedilir (401).
- [ ] CB-2 — Kullanıcının tüm oturumları iptal edildiğinde (rol değişikliği, pasifleştirme, parola sıfırlama, personel için yeni girişin önceki oturumu kapatması) kullanıcının açık tüm hub bağlantıları kapatılır. Kullanıcının yalnız diğer oturumlarının iptal edildiği parola değişikliğinde, diğer oturumların bağlantıları kapatılır; mevcut oturumun açık bağlantıları açık kalır.
- [ ] CB-3 — Kapatma, bağlantı anında hesaplanan rol/grup bilgisini geçersiz kılar: rolü değiştirilen kullanıcının açık eğitmen/sınav eğitmeni grubu bağlantıları iptalden sonra eski grubun olaylarını almaz (ör. `ParticipantsChanged`, `TrainerStateChanged`) ve tüm hub'lar aynı platform mekanizmasını kullanır.

## Preserved behavior
- [ ] PB-1 — Geçerli oturumlu kullanıcıların açık hub bağlantıları ve mevcut olay/grup davranışları değişmez: signage `AlertChanged`/`ScreenChanged`, eğitim `SessionChanged`/`ParticipantsChanged`, canlı sınav `PublicStateChanged`/`TrainerStateChanged`/`ParticipantStateChanged` akışları ve rol grubu üyelikleri.
- [ ] PB-2 — Oturum, rol, pasifleştirme, parola sıfırlama ve parola değiştirme REST akışları ile yanıtları değişmez; iptal edilmeyen oturumların (parola değişikliğinde mevcut oturum, görüntüleyici/katılımcı çoklu oturumlarının iptal edilmeyenleri) REST erişimi ve açık hub bağlantıları etkilenmez.
- [ ] PB-3 — İstemci tarafı ve hub sözleşmeleri değişmez (yeni olay/metot/olay adı yok); sunucunun kapattığı bağlantı sonrası istemcilerin mevcut davranışı (otomatik yeniden bağlanma denemesi, signage polling ve eğitim ekranlarının yedek REST yenilemesi) çalışmaya devam eder.

## Sensitive area
- **Sensitive area: auth-rbac** (`docs/domain.md`) — oturum iptali ve rol değişikliği yetki akışlarına dokunur; spec onayı, plan onayı, triyaj ve ship dahil tüm kapılar insandadır.

## Out of scope
- Doğal süre bitimiyle (`ExpireTimeSpan`) sona eren oturumlar için periyodik doğrulama veya süre dolunca bağlantı kapatma (yalnız açık iptal akışları).
- Eğitim/sınav bitişinde katılımcı oturumlarının iptali veya oturum süresi politikalarının değiştirilmesi.
- SignalR dışındaki bağlantılar ve hub'lara istemciye özel "oturum kapandı" olayı/metni gönderme (kapatma standart bağlantı kapanışıdır).
- İptal edilen oturumun açık REST isteklerinin yarıda kesilmesi (REST yetkisi zaten her istekte doğrulanır).

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-*
- [ ] Spec moved to `specs/done/` (immutable there)
