# Spec 0027 — Health uç noktasının başlatma (migration/seed) hazır olma durumu (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0027-plan.md`
- Self-critique: done
- Source: B-1 (`specs/backlog.md` — Migration/seed hatası health uç noktasında görünmüyor)
- Design: —
- Supersedes: —

## Intent
Uygulama açıldıktan hemen sonra `/api/health` yalnızca veritabanına `SELECT 1` yaptığı için migration ve ilk yönetici seed'i henüz tamamlanmamış — ya da hata alıp yeniden deniyor — olsa bile 200 "healthy" dönüyor; bu sırada kimlik uçları 500 verebiliyor ve operasyonel bir kör nokta oluşuyor. Health uç noktası, veritabanı bağlantısı kurulabilir olsa bile başlatma tamamlanana kadar 503 "hazır değil" dönerek sistemin gerçekten kullanılabilir olduğunu yansıtır.

## Changed behavior
- [ ] CB-1 — Veritabanı erişilebilir olsa bile veritabanı migration'ı ve ilk yönetici seed'i tamamlanmadıysa `GET /api/health` 503 `ProblemDetails` (`application/problem+json`) döner; `title` "Sistem henüz hazır değil.", `detail` "Veri deposu başlatma işlemi tamamlanmadı." olur.
- [ ] CB-2 — Başlatma sırasında migration veya seed hata alıp yeniden deneniyorsa health 503 "hazır değil" durumunda kalır; migration ve seed başarıyla tamamlandığında readiness açılır ve `GET /api/health` 200 `{"status":"healthy","timestampUtc":...}` döner.
- [ ] CB-3 — "Hazır değil" yanıtında ve genel olarak health yanıtlarında migration/seed istisnasının türü, mesajı veya yığın izi bulunmaz; başlatma hatası uygulamayı çökertmez, initializer hata loglayıp yeniden denemeye devam eder.

## Preserved behavior
- [ ] PB-1 — Veritabanı erişilemezken health öncelikle mevcut erişilemezlik yanıtını döner: 503 `ProblemDetails` başlık "Sistem geçici olarak kullanılamıyor", detay "Veri deposuna şu anda erişilemiyor."; gövdede Npgsql/Exception/stack izi yoktur.
- [ ] PB-2 — Başlatma tamamlandıktan sonra health 200 yanıtının sözleşmesi (`status: "healthy"`, ISO-8601 UTC `timestampUtc`) ve frontend `HealthIndicator`/`HealthStatusPage` görünümü ("Sistem Hazır", "Son kontrol" İstanbul saati; hata mesajı) değişmez.
- [ ] PB-3 — Mevcut migration ve seed davranışı (EF migration uygulama, bootstrap admin oluşturma, hata durumunda 5 saniyelik aralıkla yeniden deneme) ve diğer uç noktaların çalışma biçimi değişmez; yalnız health yanıtı readiness durumunu yansıtır.

## Out of scope
- Ayrı liveness/readiness uç noktaları, dış izleme veya alarm entegrasyonu.
- Başlatma hatasının nedenini (hangi migration/seed hatası) health yanıtında raporlamak.
- Hazır değilken diğer API uçlarının yanıtlarını değiştirmek (örn. 503'e çevirmek).
- Frontend'e yeni bir "hazırlanıyor" durumu veya metin değişikliği eklemek.

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-*
- [ ] Spec moved to `specs/done/` (immutable there)
