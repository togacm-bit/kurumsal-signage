# Architecture

## System overview
Kurumsal Dijital Signage ve İSG Eğitim Uygulaması, **Modüler Monolit (Clean Architecture katmanlı)** yapıda tasarlanmıştır. Backend tarafında **.NET 10 (ASP.NET Core Web API + SignalR)** ve **PostgreSQL 17 (EF Core 10)**, frontend tarafında ise **React 19 + TypeScript + Vite + Tailwind CSS** kullanılır. İlk etapta tek on-prem fabrika sunucusunda ~10 signage ekranı ve ~60 eşzamanlı eğitim kullanıcısına düşük operasyonel karmaşıklıkla hizmet vermek üzere bu stil seçilmiştir.

## Modules / components and ownership

| Module | Single responsibility | Owns |
|---|---|---|
| `Identity` | Yerel kullanıcı kimlik doğrulama, oturum ve rol/yetki (RBAC) yönetimi (`IAuthProvider` arayüzü arkasında) | Kullanıcılar, roller, oturum/token kayıtları |
| `Signage` | Dijital bilgilendirme içerikleri (görüntü, video, slayt, PDF, metin, web), ekran yönü (yatay/dikey), kazasız gün sayacı ve hava durumu | Medya metadata'sı, playlist/zamanlama, ekran ayarları, kazasız gün sayacı |
| `Training` | Canlı toolbox/İSG eğitim oturumları, ekipman seçimi, gerçek zamanlı slayt/içerik senkronizasyonu ve katılım süresi takibi | Eğitim oturumları, oturum-ekipman eşleşmesi, katılım kayıtları |
| `Quiz` | Soru bankası yönetimi: çoktan seçmeli sorular, Excel şablon indirme ve atomik içe aktarma (spec 0010); canlı sınav/tekli soru akışı: soru anlık görüntüsüyle bağımsız oturum, sunucu UTC süreli soru yaşam döngüsü, tek katılım/tek cevap, canlı dağılım/özet (spec 0011); sıralama/rozet kapsam dışı | Sorular (`quiz_questions`, `quiz_question_options`); canlı sınavlar, sınav soruları/seçenekleri, katılımlar ve cevaplar (`quiz_live_*`) |
| `Reporting` | Bitmiş canlı sınav raporları: sınav listesi, katılımcı/soru bazlı detay ve tek sınav `.xlsx` dışa aktarma (spec 0012); eğitim katılım süresi raporu sonraya açık | Salt-okunur rapor projeksiyonları ve dışa aktarım |
| `Audit` | KVKK açık rıza kayıtları ve ISO 27001 denetim logları; rapor görüntüleme/indirme denetim kayıtları (`audit_logs`, DB trigger'ı ile append-only) (spec 0012) | `ConsentLog` (ileride), `AuditLog` (`audit_logs`) |
| `Frontend` | Rol bazlı tek SPA: Masaüstü Yönetim/Eğitmen paneli, Yatay/Dikey TV Görüntüleyici, Mobil Responsive Katılımcı arayüzü | UI durumu, SignalR istemci senkronizasyonu |

## Communication rules
- İstemci ↔ Sunucu: CRUD ve raporlama işlemleri **REST API (JSON / ProblemDetails)** üzerinden; canlı eğitim akışı, anlık uyarılar, signage güncellemeleri ve soru-cevap oturumları **SignalR Hub** üzerinden yürütülür.
- Backend modülleri arası iletişim yalnızca `Application` katmanındaki açık servis/arayüz sözleşmeleri veya domain olayları üzerinden yapılır; bir modül başka bir modülün veritabanı tablolarına doğrudan erişemez. İstisna: `Reporting`, başka modüllerin tablolarını yalnız salt-okunur rapor projeksiyonu olarak (`AsNoTracking`, yazma yok) okuyabilir; yazma sahipliği ilgili modülde kalır (spec 0012).
- Dış hava durumu servisine yalnızca `Infrastructure` içindeki sunucu tarafı zamanlanmış/önbellekli (cache) istemci erişir; `Görüntüleyici` (TV) istemcileri dış internete çıkmaz. İstisna: kullanıcı tanımlı `Web sayfası` içeriği, TV tarafından yalnız `http/https` adresle kısıtlı `sandbox` iframe içinde yüklenir (spec 0006 R-3). Signage ekranındaki içerik/sayaç yenilemesi bugün 60 saniyelik istemci polling'i ile yapılır; SignalR ile canlı yayına taşınması B-4'te ertelenmiştir. Anlık uyarı yönetimi ve yayını ise `/hubs/signage` SignalR hub'ı (`AlertChanged` olayı) üzerinden çalışır (spec 0007); hub yalnız uyarı durumunu yayınlar, içerik yenilemesine karışmaz. Canlı eğitim oturumları `/hubs/training` SignalR hub'ı üzerinden çalışır (spec 0009): `SessionChanged` olayı tüm kimlikli bağlantılara, `ParticipantsChanged` olayı yalnız bağlanırken rolü `Admin`/`SafetySpecialist` olan bağlantıların eklediği `training-trainers` grubuna yayınlanır. Canlı sınav akışı (spec 0011) `/api/quiz/live/*` REST uçlarıyla yürütülür (başlatma, soru kapatma, sonraki soru, bitirme, katılma, cevap, eğitmen/katılımcı güncel durum) ve `/hubs/quiz` SignalR hub'ı üzerinden yayınlanır: `PublicStateChanged` tüm kimlikli bağlantılara (doğru cevap yalnız soru kapandıktan sonra), `TrainerStateChanged` bağlanırken rolü `Admin`/`SafetySpecialist` olan bağlantıların `quiz-trainers` grubuna (canlı dağılım ve tüm katılımcı özeti), `ParticipantStateChanged` yalnız ilgili kullanıcının `quiz-user-{userId}` grubuna (kendi cevap/sonuç durumu) gider; hub bağlantısı bir istemci isteğiyle gruba katılmaz, sunucu taraflı rol/kimlikle eklenir. Bitmiş sınav raporları (spec 0012) `/api/quiz/reports/*` salt-okunur GET uçlarıyla sunulur (`GET /sessions`, `GET /sessions/{sessionId}`, `GET /sessions/{sessionId}/export`); rota kimliği `Guid.TryParse` ile doğrulanır (bozuk kimlik Türkçe 400), detay görüntüleme ve Excel indirme `audit_logs` tablosuna ekle-yalnızca yazılır, liste loglanmaz. Eğitim/quiz içerik yayını ve signage ekranının canlı yenilemeye taşınması (B-4) hâlâ açıktır; soru bankası yönetimi (spec 0010) `/api/quiz/questions` REST uçlarıyla devrededir, signage ekranında soru gösterimi, sıralama/rozet ve eğitim katılım raporu açıktır.
- Kimlik oturumu `HttpOnly` çerez + sunucu tarafı `user_sessions` kaydıyla taşınır ve her istekte doğrulanır (ADR-0001). Personel oturumu 8 saat; görüntüleyici cihaz oturumu süresiz ve Yönetici tarafından iptal edilebilir.

## Forbidden dependencies (make them testable)
- `Domain` katmanı `Application`, `Infrastructure`, `Api` katmanlarına veya herhangi bir ORM/framework paketine (EF Core, ASP.NET Core vb.) **bağımlı olamaz**.
- `Application` katmanı `Infrastructure` veya `Api` katmanlarına **bağımlı olamaz** (yalnızca `Domain` ve arayüzlere bağımlıdır).
- `Frontend` içinde `src/features/<A>` modülü başka bir `src/features/<B>` modülünün iç dosyalarını doğrudan import edemez; yalnızca `src/shared/` veya modülün açık `index.ts` arayüzü kullanılabilir.
- `Görüntüleyici` (`Viewer`) rolü ve uçları hiçbir zaman sınav yanıtı gönderme veya yönetim mutasyonu içeremez (sunucu tarafı rol/politika zorunludur).

## Deliberately out of scope
- İlk etapta Active Directory / Domain Controller senkronizasyonu ve kurumsal SSO (yerel kullanıcılarla başlanır; `IAuthProvider` ileride genişletilebilir).
- Çoklu fabrika / multi-tenant mimari.
- Harici bulut medya/SFU/TURN sunucusu kurulumu.
