# Spec 0028 — Eğitim ekranlarında SignalR kesintisinde REST yedek yenileme (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0028-plan.md`
- Self-critique: done
- Source: B-12 (`specs/backlog.md` — Eğitim ekranlarında SignalR kesintisinde yedek REST yenileme yok)
- Design: —
- Supersedes: —

## Intent
Canlı eğitim yöneticisi ve katılımcı ekranları veriyi `/hubs/training` SignalR bağlantısı üzerinden canlı tutuyor; ancak hub'a ilk bağlantı başarısız olursa ya da otomatik yeniden bağlanma denemeleri tükenirse ekran kullanıcı sayfayı yenileyene kadar bayat kalıyor. Bağlantı yokken ekranlar REST üzerinden düşük frekanslı yedek yenileme yaparak ve hub bağlantısını periyodik olarak yeniden deneyerek güncelliği korur; hub geri geldiğinde canlı olaylar yeniden esas kaynak olur.

## Changed behavior
- [ ] CB-1 — Eğitim yöneticisi ekranında (`TrainingAdminPage`) `/hubs/training` bağlantısı kurulamazsa veya otomatik yeniden bağlanma tükendikten sonra kapanırsa ekran, kullanıcı işlemi olmadan REST üzerinden 30 saniyede bir güncel eğitim durumunu (aktif oturum, katılımcılar, sunum konumu) tazeler; kesinti sırasında oluşan değişiklikler en geç bir yenileme aralığında görünür.
- [ ] CB-2 — Eğitim katılımcı ekranında (`TrainingParticipantPage`) aynı SignalR kesinti durumunda katılım durumu REST üzerinden 30 saniyede bir tazelenir; aktif oturum, katılım ve bitmiş oturum özeti güncel kalır.
- [ ] CB-3 — SignalR bağlantısı kesildiğinde istemci hub'a yaklaşık 30 saniyede bir yeniden bağlanmayı dener; yeniden bağlanma başarılı olduğunda (manuel deneme veya otomatik reconnect) yedek REST yenileme durur, güncel durum hemen REST'ten çekilir ve canlı hub olayları yeniden esas kaynak olur.

## Preserved behavior
- [ ] PB-1 — Hub normal bağlandığında ek REST polling çalışmaz; mevcut `SessionChanged`/`ParticipantsChanged` olay akışı ve otomatik yeniden bağlanma sonrası `onReconnected` REST tazelemesi değişmez.
- [ ] PB-2 — Eğitim yöneticisi ve katılımcı ekranlarının mevcut durumları ve aksiyonları değişmez: oturum başlatma/bitirme, sunum ileri/geri, katılma/ayrılma, katılımcı listesi, bitmiş oturum özeti, yükleniyor/boş/hata mesajları.
- [ ] PB-3 — Signage ekranı (mevcut 60 saniyelik polling yedeği), quiz canlı ekranları ve backend `/hubs/training`/REST API sözleşmeleri değişmez.

## Out of scope
- SignalR sunucu tarafı hub, grup üyeliği veya sözleşme değişiklikleri.
- Quiz canlı ekranları için aynı yedek yenileme mekanizmasının eklenmesi.
- Kullanıcıya "yeniden bağlanıyor" gibi yeni bir görsel durum/metin eklenmesi.
- Sayfa gizliyken polling'in duraklatılması gibi arka plan optimizasyonları.

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-*
- [ ] Spec moved to `specs/done/` (immutable there)
