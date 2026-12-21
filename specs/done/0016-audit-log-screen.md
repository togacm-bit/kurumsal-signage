# Spec 0016 — audit-log-screen

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0016-plan.md`
- Self-critique: done

## Intent

`Yönetici`, sistemdeki kritik eylemlerin değişmez denetim kayıtlarını (`audit_logs`) inceleyebilsin istiyoruz (brief, Akış D: "Başta belirtilen standartlar doğrultusunda loglama yapılır ve yapılan aksiyonlar dahilinde raporlara düzenlenebilir"). Bugün 0012/0013 rapor görüntüleme ve dışa aktarma işlemleri `audit_logs` tablosuna yazılıyor; ancak bu kayıtları görmek için bir ekran veya okuma ucu yok. Başarı: `Yönetici` rol ana sayfasındaki **"Denetim Kayıtları"** bağlantısıyla ekrana girer, kayıtları en yeniden eskiye sayfalı olarak görür, işlem türü, hedef türü ve tarih aralığı filtrelerini uygular ve her kayıtta zamanı, aktörü, işlemi ve hedefi Türkçe okunur biçimde görür. Ekran ve API salt-okunurdur; tablonun append-only yapısı ve mevcut log yazımı değişmez. Log yazımına yeni olay türleri eklemek, log görüntülemeyi loglamak, dışa aktarma, silme/anonimleştirme/saklama yönetimi ve istatistik/raporlama bilinçli olarak kapsam dışıdır.

## Requirements

- **R-1 — Erişim ve yetki:** Denetim kaydı ekranı ve okuma ucu yalnızca `Yönetici` rolü içindir. `İSG Sorumlusu`, `Görüntüleyici` ve `Katılımcı` reddedilir (403); anonim istekler reddedilir (401). Rol ana sayfasındaki **"Denetim Kayıtları"** bağlantısı yalnızca `Yönetici`'ye görünür; diğer roller doğrudan bağlantıyla gelirse "Yetkiniz yok" durumunu görür. Yeni rol veya yetki tanımı yapılmaz.
- **R-2 — Kayıt listesi ve sayfalama:** Denetim kayıtları **en yeniden eskiye** sıralanır (oluşma zamanı azalan; eşitlikte kayıt kimliği azalan). Sayfa başına **50 kayıt** gösterilir; geçerli sayfa numarası 1'den başlar (verilmezse 1). Yanıt sayfa kayıtlarını ve **toplam kayıt sayısını** içerir; ekranda mevcut aralık ve toplam (ör. `1–50 / 123`) ile ileri/geri sayfalama gösterilir. Toplam sayfayı aşan geçerli sayfa numarasında kayıt listesi boştur, toplam yine döner. Sayfa numarası sayı değilse veya 1'den küçükse Türkçe 400 döner.
- **R-3 — Kayıt alanları ve Türkçe gösterim:** Her satırda şunlar görünür: **zaman** (`Europe/Istanbul`, `dd.MM.yyyy HH:mm`), **aktör** (kullanıcı adı ve görünen adı; ilgili kullanıcı kaydı bulunamazsa yalnız kullanıcı kimliği), **işlem** (Türkçe etiket ve ham işlem kodu: `quiz_report_view` → "Sınav raporu görüntüleme", `quiz_report_export` → "Sınav raporu dışa aktarma", `training_report_view` → "Eğitim raporu görüntüleme", `training_report_export` → "Eğitim raporu dışa aktarma"), **hedef türü** (`QuizLiveSession` → "Canlı Sınav", `TrainingSession` → "Eğitim Oturumu") ve **hedef kimliği**. Bilinmeyen işlem veya hedef türü kodu olduğu gibi (ham koduyla) gösterilir. Kayıtlarda bulunmayan türetilmiş kişisel içerik (katılımcı adı, cevap, ekipman vb.) gösterilmez; aktif/pasif kullanıcı her durumda bulunur ve adıyla gösterilir.
- **R-4 — Filtreler:** Filtreler birlikte (VE ile) uygulanır: **işlem türü** (bilinen dört işlem veya "Tümü"), **hedef türü** (bilinen iki tür veya "Tümü") ve **tarih aralığı** — başlangıç günü ve bitiş günü (her ikisi opsiyonel, `YYYY-MM-DD`). Tarih sınırları `Europe/Istanbul` takvim gününe göredir: başlangıç günü 00:00 dahil, bitiş günü sonu dahildir. Başlangıç günü bitiş gününden sonra olamaz. Filtre değişikliği yeni uygulandığında sayfa 1'e döner. Filtre değerleri ve sayfa numarası ekran adresinde korunur; sayfa yenileme veya doğrudan bağlantı aynı filtre ve sayfayı sunucudan yeniden yükler.
- **R-5 — Hata ve bozuk istekler:** Geçersiz filtre veya sayfa parametresi (bilinmeyen işlem/hedef türü değeri, `YYYY-MM-DD` olmayan tarih, başlangıç > bitiş, sayı olmayan/1'den küçük sayfa, bozuk sorgu) Türkçe 400 ve ProblemDetails ile reddedilir; teknik ayrıntı sızmaz. Sunucu/ağ hataları ekranda Türkçe mesajla (`alert`) gösterilir; stack veya teknik ayrıntı sızmaz.
- **R-6 — Salt-okunurluk ve denetim izi:** Ekran ve API yalnızca okuma yapar; güncelleme veya silme ucu yoktur. Denetim kaydı görüntüleme ve filtreleme `audit_logs` tablosuna yeni kayıt yazmaz ve hiçbir veriyi değiştirmez; mevcut append-only trigger davranışı ve mevcut rapor işlemlerinin log yazımı değişmez. Ekranda dışa aktarma/indirme kontrolü yoktur.
- **R-7 — Boş durumlar:** Hiç denetim kaydı yoksa "Henüz denetim kaydı yok."; aktif filtreye uyan kayıt yoksa "Filtreye uyan kayıt yok."; geçerli ama aralık dışı sayfa boşsa "Bu sayfada kayıt yok." mesajı gösterilir. Sayfa yüklenirken `status` ile "Yükleniyor...", yetkisiz erişimde "Yetkiniz yok" görünür.

## User experience

- **Flow — `Yönetici`:** Rol ana sayfası → **"Denetim Kayıtları"** → yükleniyor → filtre formu (işlem türü, hedef türü, başlangıç günü, bitiş günü, Uygula, Temizle) ve tablo (en yeni 50 kayıt) → filtre seç/tarih gir → **Uygula** → sayfa 1'de filtrelenmiş tablo → **Sonraki** / **Önceki** ile sayfalar → **Temizle** filtreleri sıfırlar ve sayfa 1'e döner → sayfadan çıkış.
- **States (ekran):** yükleniyor · tablo (kayıtlarla) · hiç kayıt yok · filtreye uyan kayıt yok · aralık dışı boş sayfa · yükleme/sunucu hatası (Türkçe `alert`) · yetkisiz erişim ("Yetkiniz yok").
- **Design reference:** none — the flow above is the design (mevcut rapor listeleri ve yönetim sayfası deseni).
- **Accessibility:** Filtre formundaki tüm alanlar görünür etiketlidir ve klavyeyle kullanılabilir; tablo başlık hücreleriyle (`th`) yapılandırılır; yükleme durumu `status`, hatalar `alert` ile duyurulur; uzun aktör/işlem/hedef kimliği metinleri taşmadan sarılır; dar ekranda (390 px) yatay sayfa taşması oluşmaz.

## Constraints & out of scope

- **Sensitive area: kvkk-audit** — denetim kayıtları aktör kullanıcı kimlikleri ve ISO 27001 denetim izi taşır; tüm kapılar (spec onayı, plan onayı, triyaj, ship) insandadır.
- Veritabanı şeması ve `audit_logs` append-only trigger'ı değişmez; yeni migration beklenmez. Aktör bilgisi mevcut `users` tablosuyla eşlenir; kullanıcı silme yoktur (pasif kullanıcı adıyla görünür).
- Tüm zamanlar UTC saklanır, ekranda `Europe/Istanbul` gösterilir; tarih filtresi `Europe/Istanbul` takvim gününe göre UTC aralığına çevrilir. Mevcut sıkı CSP, güvenli çıktı ve ProblemDetails kuralları geçerlidir.
- **Split:** tek kullanıcı yeteneği (denetim kaydı görüntüleme ekranı), 10 kabul kriteri — bölünmeye gerek yok.
- **OUT OF SCOPE:** log yazımına yeni olay türleri eklemek veya mevcut rapor loglarını değiştirmek, log görüntülemeyi `audit_logs`'a yazmak, Excel/CSV/PDF dışa aktarma, kayıt silme/düzenleme/anonimleştirme, saklama süresi yönetimi, canlı akış/yenileme, istatistik/grafik/özet rapor, uyarı/e-posta, kullanıcı adı geçmişi veya historical görünen ad saklama (yalnız güncel kullanıcı kaydı eşlenir).

## Acceptance criteria

- [x] AC-1 — Denetim kaydı ekranına ve okuma ucuna yalnız `Yönetici` erişir; rol ana sayfasında "Denetim Kayıtları" bağlantısı yalnız `Yönetici`'ye görünür; `İSG Sorumlusu`, `Görüntüleyici`, `Katılımcı` 403 ve doğrudan bağlantıda "Yetkiniz yok", anonim istekler 401 alır.
- [x] AC-2 — Kayıtlar en yeniden eskiye (zaman azalan, eşitlikte kayıt kimliği azalan) ve sayfa başına 50 kayıt döner/gösterilir; yanıt toplam kayıt sayısını içerir; ekranda aralık ve toplam (ör. `1–50 / 123`) doğru gösterilir ve ileri/geri sayfalama çalışır.
- [x] AC-3 — Her kayıt satırında `Europe/Istanbul` `dd.MM.yyyy HH:mm` zamanı, aktörün kullanıcı adı ve görünen adı (kullanıcı bulunamazsa yalnız kimlik), işlem Türkçe etiketi ve ham kodu, hedef türü Türkçe etiketi ve hedef kimliği görünür; bilinmeyen işlem veya hedef türü kodu ham koduyla gösterilir; kayıtta olmayan türetilmiş kişisel içerik gösterilmez.
- [x] AC-4 — İşlem türü, hedef türü ve tarih aralığı filtreleri birlikte (VE ile) uygulanır; tarih sınırları `Europe/Istanbul` takvim gününe göre başlangıç 00:00 dahil, bitiş günü sonu dahildir; filtre uygulanınca sayfa 1'e dönülür; filtreler ve sayfa adreste korunur ve sayfa yenileme veya doğrudan bağlantı aynı görünümü sunucudan yeniden yükler.
- [x] AC-5 — Geçersiz filtre/sayfa isteği (bilinmeyen işlem veya hedef türü, geçersiz tarih, başlangıç > bitiş, sayı olmayan veya 1'den küçük sayfa, bozuk sorgu) Türkçe 400 ProblemDetails döner ve teknik ayrıntı sızdırmaz; geçerli ama aralık dışı sayfa boş kayıt listesi ve doğru toplamla döner.
- [x] AC-6 — Boş ve hata durumları: hiç kayıt yoksa "Henüz denetim kaydı yok.", filtreye uyan kayıt yoksa "Filtreye uyan kayıt yok.", aralık dışı sayfada "Bu sayfada kayıt yok."; yükleme `status` ile "Yükleniyor...", sunucu/ağ hatası Türkçe `alert` ile gösterilir ve teknik ayrıntı sızmaz.
- [x] AC-7 — Ekran ve API salt-okunurdur: güncelleme/silme ucu yoktur; görüntüleme ve filtreleme `audit_logs`'a yeni kayıt yazmaz ve hiçbir veriyi değiştirmez; append-only trigger davranışı ve mevcut rapor log yazımı değişmez; ekranda dışa aktarma/indirme kontrolü yoktur.
- [x] AC-8 — Aktör eşlemesi: kaydın aktör kullanıcısı güncel kullanıcı tablosunda bulunuyorsa kullanıcı adı ve görünen adı gösterilir; kayıt pasifleştirilmiş kullanıcıyı da gösterir; kullanıcı kaydı bulunamazsa yalnız kullanıcı kimliği gösterilir ve sayfa hata vermez.
- [x] AC-9 — Filtre formu alanları etiketli ve klavyeyle kullanılabilirdir; tablo başlık hücreleriyle (`th`) yapılandırılır; başarı/hata/boş durumlar `status`/`alert` ile duyurulur; uzun aktör/işlem/hedef kimliği metinleri taşmadan sarılır ve 390 px genişlikte yatay sayfa taşması olmaz.
- [x] AC-10 — API yanıtı yalnız denetim kaydı alanlarını (kimlik, aktör kimliği ve eşlenen kullanıcı adı/görünen adı, işlem, hedef türü, hedef kimliği, UTC zaman) ve sayfalama bilgisini (sayfa, toplam) içerir; başka kişisel içerik döndürmez.

## Definition of Done

- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)

| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 0 |
| Review findings: real / noise / deferred | 0 / 5 / 1 (Review 1 tur + VERIFY 1 tur; real yok; defer: B-27) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
