# Conventions

## Language
- Chat language (interviews, sessions): Turkish (`tr`)
- Document language (docs/, specs, plans, ADRs, review and verify reports): Turkish (`tr`)
- Always English (protocol, not prose): ANEW core files, template headings and field labels,
  `Status:` values (Draft / Approved / In progress / Shipped), `Approved by / on:`, `Source:`.
- Code identifiers, branch names, commit messages: English
- Agent messages (handoff summaries, refusals, `Next:` lines): chat language; command names, file
  paths and protocol fields verbatim.

## Language & framework versions
- Backend: **.NET 10.0 LTS** (ASP.NET Core Web API + SignalR)
- Database & ORM: **PostgreSQL 17** (on-prem) + **EF Core 10** (Npgsql)
- Frontend: **Node.js 24 LTS**, **React 19**, **TypeScript 5.x**, **Vite**, **Tailwind CSS**

## Naming
- C#: `PascalCase` (tipler, metotlar, property'ler), özel alanlar `_camelCase`, arayüzler `I...`.
- TypeScript / React: bileşenler `PascalCase.tsx`, hook'lar `use...ts`, değişkenler/fonksiyonlar `camelCase`.
- PostgreSQL: `snake_case` tablo ve sütun adları.
- Kullanıcıya dönük tüm UI metinleri ve doğrulama/hata mesajları **Türkçe** yazılır.

## Error handling
- API hataları standart **RFC 9457 `ProblemDetails`** formatında döner.
- Beklenmeyen sistem hatalarında istemciye yalnızca korelasyon kimliği (`traceId`) ve genel Türkçe mesaj döndürülür; stack trace veya iç sistem detayı sızdırılmaz.
- İş kuralı hataları istisna (exception) fırlatarak akış yönetmek yerine `Result` / tipli domain hatası olarak modellenir.

## Data rules
- **Kimlikler:** Tüm varlıklarda zaman sıralı `Guid.CreateVersion7()`.
- **Zaman:** Veritabanı ve API sözleşmelerinde tüm tarih/saatler **UTC** (`DateTimeOffset` / ISO-8601); istemci arayüzünde fabrika saat dilimi (`Europe/Istanbul`) ile gösterilir.
- **Dosya & Excel:** Yüklenen içeriklerde hem MIME hem magic-byte ve boyut sınırı kontrol edilir; Excel içe aktarımında şablon sürümü ve başlıklar doğrulanır.

## Known traps
- Windows ortamında PowerShell yürütme ilkesi `npm.ps1`'i engelleyebilir — komutlarda `npm.cmd` kullanın — from bootstrap
- SignalR bağlantısı fabrika ağında kesilip yeniden bağlandığında istemci aktif slayt/soru durumunu sunucudan yeniden çekmelidir (`state resync`) — from bootstrap
- 7/24 açık kalan signage ekranlarında video/slayt geçişlerinde medya nesneleri ve zamanlayıcılar temizlenmezse tarayıcı belleği şişer — from bootstrap
- Kullanıcı adı normalizasyonunda kültüre duyarlı `ToLower()` kullanmayın: Türkçe `I` harfi `ı` üretirken PostgreSQL `lower()` `i` üretir. `ToLowerInvariant` kullanın (veritabanında `username` üzerinde unique index ve `username = lower(username)` check constraint vardır).
- Dış servis URL'lerinde ve sayısal config ayrıştırmada kültürden bağımsız olun: `CultureInfo.InvariantCulture` kullanın; `tr-TR` ondalık ayırıcı olarak virgül üretir.
- Minimal API'de `multipart/form-data` gövdeleri özel bir antiforgery filtresiyle doğrulanıyorsa uç `.DisableAntiforgery()` ile built-in doğrulamayı kapatmalı, form okumayı handler içinde yapmalıdır (filtreler gövde ayrıştırılmadan önce çalışsın; plan 0006).
- `index.html` CSP'si inline style'ları korumak için `style-src 'self' 'unsafe-inline'` içerir; Vite dev sunucusu inline script enjekte ettiği için `script-src 'self'` ile uyumsuzdur — CSP altında doğrulama üretim build'i (`vite build` + `vite preview`) ile yapılır.
- Signage anlık uyarılarında kalan süre sunucudan `remainingSeconds` olarak gelir; ekran yerel `setTimeout` kullanır (istemci saati sunucudan kaysa da süre doğru biter). Bayat screen payload'ı, fetch sırasında hub olayı geldiyse veya `sentAtUtc` kimliği son gizlenen uyarıyla aynıysa yok sayılır; `expiresAtUtc` uyarılar arası sıralama için kullanılmaz (erken kaldırma daha kısa süreli yeni uyarı üretebilir; plan 0007).
- Vite dev/preview proxy'sinde SignalR için `/hubs` girdisi `ws: true` ile tanımlı olmalıdır; yalnız `/api` proxy'si hub bağlantısını taşımaz (`frontend/vite.config.ts`).
- PostgreSQL eşzamanlı yazma çakışmaları (`23505` unique/PK, `40001` serialization, `40P01` deadlock) `DbUpdateException`/`PostgresException.SqlState` olarak gelir; EF `ChangeTracker` `Clear()` edilmeden yeniden deneme yapılmamalıdır. Signage repository'leri bu durumda tracker'ı temizleyip `SignageConflictException` fırlatır; servisler en fazla 5 deneme (ilk + 4 retry) yapar, tükenirse `operation_conflict` → HTTP 409 + Türkçe mesaj (spec 0008).
- SignalR grup yayınında eğitmen grubu (`training-trainers`) istemciden gelen bir gruba katılma isteğiyle değil, bağlantı kurulurken sunucu tarafında rol kontrolüyle (`TrainingHub.OnConnectedAsync` — `ManageTraining`) eklenir; `ParticipantsChanged` yalnız bu gruba, `SessionChanged` tüm bağlantılara gider (spec 0009).
- Canlı eğitim katılım süresi istemci saatinden değil sunucudaki UTC `joinedAtUtc`/`leftAtUtc` farkından tam saniyeye aşağı yuvarlanarak (`Math.Floor`) hesaplanır; oturum bitişinde açık katılımlar bitiş anıyla kapatılır (spec 0009).
- Tek aktif eğitim oturumu (`ux_training_sessions_single_active` koşullu benzersiz indeks, `ended_at_utc IS NULL`, **`NULLS NOT DISTINCT`** — `AreNullsDistinct(false)`; varsayılan `NULLS DISTINCT` PostgreSQL'de birden çok NULL satıra izin verir, B-16) ve oturum başına tek katılım (`ux_training_participations_session_user`) çakışmalarında canlı eğitim repository'si 0008'deki `PostgresConflict`/`SignageConflictException` desenini kullanır; servis en fazla 5 denemede çakışmayı kullanıcı hatasına çevirir (500 yok) (spec 0009).
- Quiz Excel içe aktarmada `.xlsx` doğrulaması üç katmanlıdır: beyan edilen MIME (`application/vnd.openxmlformats-officedocument.spreadsheetml.sheet`), dosya imzası (`PK\x03\x04`) ve `DocumentFormat.OpenXml` ile okuma. Okuyucu `OpenSettings.MaxCharactersInPart` (5_000_000 karakter) üst kapağıyla yapılandırılır; zip/XML şişirme saldırısı ve bozuk paket/OpenXml istisnaları `InvalidWorkbook` → Türkçe 400 mesajına çevrilir, stack sızmaz (spec 0010).
- Toplu Excel içe aktarmada tüm satırlar veritabanına dokunmadan önce doğrulanır; herhangi bir satır hatalıysa `QuizImportRowError` listesi 400 `ProblemDetails` `errors` uzantısıyla döner ve hiçbir kayıt yazılmaz. Tüm satırlar geçerliyse sorular tek `SaveChangesAsync` ile atomik eklenir; çakışmalarda 0008'deki `ChangeTracker.Clear()` + `SignageConflictException` retry deseni kullanılır (spec 0010).
- Soru bankası yazma işlemleri (oluşturma, güncelleme, silme, içe aktarma) eşzamanlı çakışmalarda (`23505`/`40001`/`40P01`) 500 yerine 5 denemelik retry sonrası `operation_conflict` → 409 Türkçe mesaja döner; form kuralı olarak sondaki boş seçenekler yok sayılır, baştaki/ortadaki boş seçenek ve dolu olmayan doğru cevap reddedilir, süre boşsa 20 kullanılır (spec 0010).
- Canlı sınavda soru süresi arka plan worker'ı olmadan istek anında değerlendirilir: soru açık ancak `now < openedAtUtc + duration` ise açıktır; süre dolmuşsa sonraki soru/bitirme isteğinde deadline anında kapatılır. Cevap gönderimi sunucu UTC saatine göre kontrol edilir (`ClosedAtUtc is null && now < DeadlineUtc`); kalan saniye `Math.Ceiling` ile yukarı yuvarlanır, istemci yalnız sunucudan gelen değerle geri sayar ve bitince durumu yeniler (spec 0011).
- Canlı sınav olayları `/hubs/quiz` üzerinden rol/kimlik bazlı izole edilir (istemci grup katılım isteği yok): `PublicStateChanged` herkese açık, `TrainerStateChanged` yalnız `ManageQuiz` rolüyle sunucu tarafından eklenen `quiz-trainers` grubuna, `ParticipantStateChanged` yalnız `quiz-user-{userId}` grubuna gider. Doğru cevap yalnız soru kapandıktan sonra, dağılım ve tüm katılımcı özeti yalnız eğitmen görünümünde, katılımcıya yalnız kendi cevap/sonuç durumu döner (spec 0011).
- Tek aktif canlı sınav (`ux_quiz_live_sessions_single_active`, `ended_at_utc IS NULL`, **`NULLS NOT DISTINCT`** — `AreNullsDistinct(false)`, B-16 dersi), oturum başına tek katılım (`ux_quiz_live_participations_session_user`) ve soru başına tek cevap (`ux_quiz_live_answers_question_user`) benzersiz indeksleri çakışmada `ChangeTracker.Clear()` + `SignageConflictException` retry deseniyle (5 deneme → `operation_conflict` 409) kullanıcı hatasına döner (spec 0011).
- Canlı sınav başlatılırken sorular bankadan kopyalanıp oturumun kendi satırlarına (metin, seçenekler, doğru cevap, süre) anlık görüntü olarak yazılır; sonraki banka düzenleme/silmeleri aktif sınavı ve geçmiş cevapları etkilemez (spec 0011).
- Denetim kaydı (`audit_logs`) yalnız eklemedir; `AddAuditLogs` migration'ı `BEFORE UPDATE OR DELETE` trigger'ıyla (`audit_logs_block_mutation`, `RAISE EXCEPTION 'audit_logs is append-only'`) veritabanında da korur. Yeni bir denetim tablosu eklerken trigger'ı migration'da tanımla ve ham SQL ile UPDATE/DELETE reddini test et; audit yazımı başarısız olursa işlemi sessizce geçme, isteği başarısız et (fail-closed) (spec 0012).
- Rapor katılımcı sıralamasında `CultureInfo("tr-TR")` karşılaştırıcısı ICU verisine bağlıdır; deterministik Türk alfabesi karşılaştırıcısı (`QuizReportRules.CompareTurkishNames`: `AaBbCcÇç…Iıİi…Şş…Zz`, harf duyarsız, alfabe dışı karakterler ordinal; eşitlikte `JoinedAtUtc`, sonra kullanıcı kimliği) kullanılır (spec 0012).
- Excel dışa aktarmada serbest metin hücreleri daima `InlineString` (`t="inlineStr"`) yazılır; `=`, `+`, `-`, `@` ile başlayan değerler formül olarak yorumlanmaz ve aynen korunur. Tarihler `Europe/Istanbul` `dd.MM.yyyy HH:mm` metni, ortalama `InvariantCulture` ile hesaplanıp `.`→`,` değiştirilmiş iki ondalık metindir (`—` katılımcı yoksa); test OpenXml ile `CellFormula` olmadığını doğrular (spec 0012).
- Minimal API rota kısıtı `{id:guid}` bozuk (GUID-olmayan) kimlikte uca hiç eşleşmez ve boş gövdeli framework 404'ü döner (Türkçe 400 değil). Bozuk kimliğin Türkçe 400'e dönmesi gereken uçlarda parametreyi `string` alıp `Guid.TryParse` ile kontrol et; `Guid.Empty`'i de servis/`TryParse` yolunda reddet (spec 0012).
- Eğitim raporunda "ayrılmadı" bayrağı yoktur: `TrainingService.EndAsync` açık katılımları `LeftAtUtc = EndedAtUtc` ile kapatır. Bu yüzden `LeftAtUtc is null || LeftAtUtc == EndedAtUtc` görünümde `null` ("Oturum sonu") kabul edilir, Excel'e oturum bitiş zamanı yazılır; erken ayrılan (`LeftAtUtc < EndedAtUtc`) kendi ayrılma zamanıyla gösterilir. Süre her durumda domain'in `TrainingParticipation.DurationSeconds(endedAtUtc)` metoduyla (floor, negatif 0) hesaplanır; biçim `X dk Y sn` (dakika sınırsız, saat yok) ve istemci/Excel aynı kuralı izler (spec 0013).
- Eğitim raporu 0012 Reporting/Audit desenlerini yeniden kullanır: Türk alfabesi karşılaştırıcısı, `Europe/Istanbul` biçimleyici, `ExcelContentType` ve `InlineString` hücre kuralı `QuizReportRules`/`OpenXmlQuizReportWorkbook` üzerinden; audit yazımı mevcut `IAuditLogRepository` ve `audit_logs` trigger'ı ile (yeni migration yok). Kopyalamak yerine bu yardımcıları çağır; iki rapor arasında biçim sapması oluşturma (spec 0013).
- Eğitim sunum içeriği (`SessionChanged` gibi `Clients.All` giden SignalR olaylarında) taşınmaz; olay yalnız içeriksiz değişim sinyali (`presentationPosition`/`presentationTotal`) verir, içerik yalnız yetkili REST uçlarından (`sessions/current`, `participation/current`, `/api/signage/screen`, sunum medya ucu) alınır. Katılımcı rolü `/api/signage/screen` yanıtında sunum içeriğini görmez (spec 0018, plan A-1/A-2).
- `aria-label` generic rol taşıyan öğelerde (`<p>`, `<span>`, `<div>`) yasaktır (`aria-prohibited-attr`); bazı tarayıcı/AT'ler etiketi yok sayıp metni erişilebilir addan düşürür. Etiketi görsel olarak gizli (`sr-only`) metin olarak veya gerçek bir landmark/rol üzerinde verin (spec 0014).
- EF `xmin` satır-sürüm jetonu (`IsRowVersion`) bir varlığa eklendiğinde o varlığın **tüm** yazma yollarını kapsar: `TrainingSession`'a eklendiğinde katılım/ayrılma/bitiş gibi mevcut `SaveChangesAsync` çağrıları da artık `DbUpdateConcurrencyException` atabilir; repository bu istisnayı `SignageConflictException`'a eşlemeli ve mevcut retry döngüleri (ör. `MaxWriteAttempts`) bunu yutabilmelidir (spec 0018; `TrainingSessionRepository.cs:77-81`).

- `training_sessions` benzersiz aktif oturum indeksi (`ux_training_sessions_single_active`, `NULLS NOT DISTINCT`) `AddTrainingActiveSessionNullsNotDistinct` migration'ında kurulmadan önce kirlenmiş veritabanındaki birden çok aktif satırı (`ended_at_utc IS NULL`) temizler: en eski `started_at_utc`'li (eşitlikte en küçük `id`) satır korunur, diğerleri `ended_at_utc = NOW()` ile kapatılır; satır silinmez (B-17). Bu kural yalnız o migration'ı henüz uygulamamış veritabanlarını etkiler.

- Signage ekranı yenileme sinyali (`/hubs/signage` `ScreenChanged`) içeriksizdir: ekran verisi/uyarı/hava durumu/kişisel veri taşımaz; yalnız tüm kimliği doğrulanmış bağlantılara yayılır ve ekran verisi yetkili `/api/signage/screen` ucundan yüklenir. Yayın hatası mutasyon sonucunu bozmaz (loglanır, yutulur); 60 saniyelik polling yedek olarak kalır. Ekranın aynı anda uçuşan yenilemelerinde en son istek kazanır (latest-request-wins) guard'ı, geç dönen eski yanıtın yeni durumu ezmesini engeller (spec 0019).

- Staff sayfaları (`Yönetici`/`İSG Sorumlusu`) ortak `AppShell` içinde render edilir; `/screen`, giriş/parola/hata sayfaları ve katılımcı sayfaları kabuk dışındadır (`AppShell` yalnız staff rolleri için kabuk üretir; diğer rollerde çocukları olduğu gibi döner). Yeni ortak UI bileşenleri `shared/ui` altında, tasarım tokenları `shared/ui/tokens.css` içinde tutulur; eski `shared/components` yalnız `PresentationContent` için kalır. Sayfa içi düzen/markup dönüşümü ayrı spec işidir (spec 0020).

- Sayfa içi tasarım dili "saha yayın panosu" pilotu (spec 0021, `Signage içerikleri`): başlık bandı `PageHeader`, durum rozeti `StatusBadge`, çizelge `.ks-schedule`, pano `.ks-panel`; görüntüleme fontu `--ks-font-display` (Bahnschrift + yerel yedekler), güvenlik sarısı `--ks-color-accent` yalnız işaret/çizgi/rozet zemini olarak kullanılır, açık zeminde metin rengi olmaz (`--ks-color-accent-ink` kullanılır). Sonraki sayfa yenilemeleri bu dili tekrar kullanır.

- Operasyon sayfaları da (Anlık uyarı, Hava durumu ayarları, Kazasız gün sayacı — spec 0022) aynı pano dilini kullanır: `PageHeader` + `.ks-board-page`, uyarı seviyesi `StatusBadge` tonlarıyla (info→info, warning→warning, critical→danger; metin + ton), aktif uyarı kartı `.ks-alert-card[data-level]`, onay kutuları `fieldset`/`legend` + `.ks-checkbox-list`, kaza listesi `.ks-schedule` (caption + `data-label`). Sayfa düzeyi form hataları tek `role="alert"` `Notice` öğesidir; FormField `error` prop'u ile ikinci alert basılmaz.

- Eğitim/sınav yönetim panoları (Canlı Eğitim, Soru Bankası, Canlı Sınav — spec 0023) aynı dili kullanır: seçim/sıralı listeler `.ks-choice-list`, canlı sınav dağılımı `.ks-answer-list` + `.ks-answer-row[data-correct='true']` (doğru cevap yalnız renkle değil "Doğru cevap" metni + kenarla), meta satırı `.ks-meta-row`, Excel satır hataları `.ks-import-errors`; üç özet/liste çizelgesi `.ks-schedule` `caption` + `scope="col"` + `data-label`. Soru bankasında mevcut testlerin pinlediği 4 taşma koruma inline stili (`overflowWrap`/`overflowX`) bilinçli korunur; sayfa testlerinde aynı anda tek `role="status"` beklenir (yükleme, başarı `Notice`, içerik sayacı).

## Enforced by tooling
- TypeScript strict mode (`tsc --noEmit`), ESLint, `dotnet format --verify-no-changes` ve `dotnet build` uyarıları (hazırlandıkça `scripts/check.conf` içine bağlanacaktır).
