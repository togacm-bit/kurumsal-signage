# Spec 0009 — toolbox-live-training

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0009-plan.md`
- Self-critique: done

## Intent

`İSG Sorumlusu` (ve `Yönetici`) günün toolbox konusunu ve ekipmanları seçerek canlı bir eğitim oturumu başlatabilsin; `Katılımcı` rolündeki kullanıcılar mobil/web'den oturuma katılıp canlı takip edebilsin ve eğitmen kimlerin ne kadar süre katıldığını canlı ve kapanışta görebilsin. Başarı: eğitmenin başlattığı oturum katılımcı ekranlarında birkaç saniye içinde görünür, katılım/ayrılma anları gerçek zamanlı izlenir, oturum bitişinde her katılımcının toplam katılım süresi tutarlı biçimde özetlenir. **Kapsam dışı:** eğitim sırasında soru sorma/sınav (Quiz modülü), eğitim slayt/içerik yayını ve signage ekranında eğitim gösterimi, rapor dosyası/dışa aktarma, ses/görüntü akışı ve açık rıza kayıtları.

## Requirements

- **R-1 — Oturum başlatma:** Yetkili kullanıcı (Yönetici veya İSG Sorumlusu) **konu** (zorunlu, 1–120 karakter), **açıklama** (opsiyonel, en fazla 500 karakter) ve sistemde tanımlı sabit **ekipman kataloğundan** en az bir ekipman seçerek oturum başlatır. Aynı anda en fazla bir aktif eğitim oturumu bulunur; aktif oturum varken yeni başlatma Türkçe hata mesajıyla reddedilir. Boş/sınır dışı alanlar Türkçe mesajla reddedilir, girilen değerler korunur.
- **R-2 — Aktif oturumun görünürlüğü:** Oturum başlatıldığında açık katılımcı ekranlarında konu, açıklama ve seçilen ekipmanlar en geç **5 saniye** içinde görünür; oturum aktifken ekranı açan veya yenileyen kullanıcı da aktif oturumu görür. Oturum aktifken konu/açıklama/ekipman değiştirilemez.
- **R-3 — Katılım ve ayrılma:** `Katılımcı` rolündeki kullanıcı aktif oturuma **bir kez** katılabilir; katılma ve ayrılma anları sunucu tarafında UTC olarak kaydedilir. Zaten katılmış kullanıcı tekrar katılamaz ("Bu oturuma zaten katıldınız."), ayrıldıktan sonra yeniden katılamaz. Aktif oturum yokken veya oturum sona erdikten sonra katılım/ayrılma Türkçe mesajla reddedilir ("Aktif eğitim yok."). Katılımcı dilediği zaman "Ayrıl" diyerek katılımını kapatabilir.
- **R-4 — Canlı katılımcı izleme:** Eğitmenin oturum ekranı, katılan katılımcıların listesini (görünen ad + katılım saati) en geç 5 saniye içinde canlı günceller: kimse yokken "Henüz katılımcı yok" görünür; bir katılımcı katıldığında, ayrıldığında veya oturum bittiğinde liste ek etkileşim olmadan güncellenir.
- **R-5 — Oturum bitirme ve özet:** Eğitmen "Eğitimi bitir" ile aktif oturumu sonlandırır: açık katılımlar bitiş anıyla kapanır, oturum bitmiş olur, açık katılımcı ekranları en geç 5 saniye içinde "Eğitim sona erdi" durumuna geçer ve yeni katılım reddedilir. Bitmiş oturum için eğitmen özeti görüntülenir: her katılımcı için görünen ad, katılım ve ayrılma zamanları ile **toplam katılım süresi (saniye)**; katılımcı kendi toplam katılım süresini görür. Katılım süresi yalnız sunucudaki UTC olay zamanlarından hesaplanır ve tam saniyeye aşağı yuvarlanır.
- **R-6 — Kalıcılık ve yeniden bağlanma:** Aktif oturum ve katılımlar sunucu tarafında kalıcıdır; sunucu yeniden başlasa veya istemci bağlantısı kopup dönse de oturum durumu ve katılımcı listesi kaybolmaz, hayalet katılımcı oluşmaz; istemciler yeniden bağlanınca güncel durumu sunucudan tazeler.
- **R-7 — Yetkilendirme:** Oturum başlatma, bitirme, canlı katılımcı listesi ve özet yalnız `Yönetici` ve `İSG Sorumlusu` içindir; diğer roller reddedilir (403) ve yönetim ekranına erişemeyen roller "Yetkiniz yok" görür. Katılma/ayrılma yalnız `Katılımcı` rolündedir; diğer roller reddedilir (403). Kimliksiz istekler reddedilir (401); `Görüntüleyici` hiçbir mutasyon veya katılım gönderemez. Değiştirme istekleri istek sahteciliğine (CSRF) karşı korunur.
- **R-8 — Kullanıcı deneyimi:** Eğitmen yönetim ekranı masaüstünde, katılımcı ekranı mobil cihazlarda düzgün okunacak biçimde (responsive) çalışır; tüm durumlar Türkçe metinlerle ve ekran okuyucuya duyurulan hatalarla gösterilir.
- **R-9 — Kişisel veri:** Katılım kayıtları yalnız oturum süresince ve sonuç özeti için işlenir; eğitmen ve katılımcı yalnız kendi görmesi gereken bilgiyi görür (katılımcı diğer katılımcıların kayıtlarını görmez). Ses/görüntü işlenmez, açık rıza kaydı (ConsentLog) gerektiren bir veri akışı yoktur.

## User experience

- **Flow (İSG Sorumlusu / Yönetici):** Rol ana sayfasından **"Canlı Eğitim"** bağlantısıyla yönetim ekranına girer → aktif oturum yoksa konu, açıklama ve ekipman seçimi formunu doldurup "Eğitimi başlat"a basar → aktif oturum panelinde konu, ekipmanlar ve katılımcı sayısı/listesi canlı görünür → "Eğitimi bitir"e basar → bitmiş oturum özetinde katılımcılar ve toplam katılım süreleri görünür. Hata olduğunda formda Türkçe hata mesajı gösterilir ve girilen değerler korunur.
- **Flow (Katılımcı):** Mobil/web üzerinden rol ana sayfasından **"Canlı Eğitim"** sayfasına girer → aktif eğitim varsa konu, açıklama ve ekipmanları görür → "Eğitime katıl"a basar → katılım onayı durumunu ve isterse "Ayrıl" düğmesini görür → eğitmen oturumu bitirdiğinde "Eğitim sona erdi" durumunu ve kendi toplam katılım süresini görür.
- **States:** Eğitmen ekranı: yükleniyor; aktif oturum yok (başlatma formu); form doğrulama hatası (değerler korunur); başlatılıyor bekleme; aktif oturum — katılımcı yok ("Henüz katılımcı yok"); aktif oturum — katılımcı listesi; bitiriliyor bekleme; bitmiş oturum özeti; sunucu/ağ hatası (Türkçe mesaj); yetkisiz erişim ("Yetkiniz yok"). Katılımcı ekranı: yükleniyor; aktif eğitim yok; aktif oturum (katılabilir); katıldı (onay durumu + Ayrıl); oturum sona erdi (kendi katılım süresi); sunucu/ağ hatası (Türkçe mesaj).
- **Design reference:** none — the flow above is the design.
- **Accessibility:** Eğitmen ve katılımcı ekranları klavye ile tam kullanılabilir, tüm alanlar etiketlidir, ekipman seçimi klavyeyle yapılabilir, hata mesajları ekran okuyucuya `alert` rolüyle duyurulur, başarı/durum değişiklikleri `status` ile bildirilir ve kontrast yeterlidir. Katılımcı ekranı dar ekranlarda (mobil) taşmadan okunur.

## Constraints & out of scope

- Tüm zaman damgaları UTC saklanır; süreler saniye cinsinden tam sayıdır. Oturum otomatik zaman aşımına uğramaz; yalnız eğitmen bitirir. Sistemde tanımlı ekipman kataloğu sabittir, kullanıcı tarafından yönetilmez.
- Eşzamanlı yük hedefi ~60 online katılımcı ve eğitmen ekranları; gerçek zamanlı güncellemeler mevcut SignalR altyapısıyla yapılır. Mevcut sıkı CSP, güvenli çıktı ve ProblemDetails kuralları geçerlidir.
- **OUT OF SCOPE:** eğitim sırasında soru sorma, anlık soru, sınav/Kahoot (ayrı spec), eğitim içeriği/slayt yayını ve signage ekranında eğitim gösterimi (ayrı spec), katılım/sınav raporu üretimi, dışa aktarma ve arşiv/geçmiş listesi (Reporting; yalnız aktif oturum ve son bitmiş oturumun özeti), ses/görüntü akışı ve `ConsentLog`, ekipman kataloğu yönetimi, aynı anda birden çok oturum, oturum sırasında konu/ekipman düzenleme, katılımcı sohbeti/geri bildirimi, otomatik bitiş veya hatırlatma bildirimleri, oturum iptal/geri alma, ekran/cihaz hedefleme.
- **Sensitive area: kvkk-audit** — oturum katılım kayıtları (kullanıcı kimliği/görünen adı + katılım zaman aralıkları) kişisel veri içeren katılım kayıtlarıdır; `ConsentLog`/`AuditLog` değişmezlik kurallarına ve minimum veri ilkesine uyulur. Bu nedenle plan onayı ve triage kapıları dahil tüm kapılar insan onayında kalır.

## Acceptance criteria

- [x] AC-1 — `Yönetici` ve `İSG Sorumlusu`; konu (1–120), opsiyonel açıklama (≤500) ve sabit katalogdan en az bir ekipmanla oturum başlatabilir; boş/sınır dışı alanlar Türkçe hata mesajıyla reddedilir ve değerler korunur; aktif oturum varken yeni başlatma "Zaten aktif bir eğitim oturumu var." mesajıyla reddedilir.
- [x] AC-2 — Başlatılan oturum, açık katılımcı ekranlarında konu, açıklama ve ekipmanlarla en geç 5 saniye içinde görünür; oturum aktifken ekranı açan/yenileyen kullanıcı da görür; oturum aktifken konu/ekipman değiştirilemez.
- [x] AC-3 — `Katılımcı` rolündeki kullanıcı aktif oturuma bir kez katılabilir ve dilediğinde ayrılabilir; katılım/ayrılma UTC zamanıyla kaydedilir; ikinci katılım "Bu oturuma zaten katıldınız.", aktif oturum yokken/sona erdikten sonra katılım veya ayrılma "Aktif eğitim yok." mesajıyla reddedilir.
- [x] AC-4 — Eğitmenin oturum ekranı katılımcı listesini (görünen ad + katılım saati) en geç 5 saniye içinde canlı günceller; kimse yokken "Henüz katılımcı yok" görünür; katılma/ayrılma/biter bitmez liste güncellenir.
- [x] AC-5 — Eğitmen "Eğitimi bitir" dediğinde açık katılımlar kapanır, oturum biter, katılımcı ekranları en geç 5 saniye içinde "Eğitim sona erdi" durumuna geçer ve yeni katılım reddedilir; eğitmen özetinde her katılımcının görünen adı, katılım/ayrılma zamanı ve toplam katılım süresi (tam saniye, aşağı yuvarlanmış) tutarlı biçimde görünür.
- [x] AC-6 — Katılımcı ekranı mobil uyumlu biçimde aktif oturumu, katılım onayı durumunu, "Ayrıl" seçeneğini ve oturum bittiğinde kendi toplam katılım süresini gösterir; başka katılımcıların kayıtları görünmez.
- [x] AC-7 — Oturum yönetimi uçları yalnız `Yönetici`/`İSG Sorumlusu` içindir (diğerleri 403, anonim 401, yönetim ekranında "Yetkiniz yok"); katılma/ayrılma yalnız `Katılımcı` rolündedir (diğerleri 403); `Görüntüleyici` hiçbir mutasyon/katılım gönderemez; token'sız mutasyonlar 400 döner.
- [x] AC-8 — Aktif oturum ve katılımlar sunucu yeniden başlatmasında ve istemci yeniden bağlanmasında kaybolmaz; istemci yeniden bağlanınca güncel oturum ve canlı katılımcı listesini sunucudan tazeler; hayalet katılımcı oluşmaz.
- [x] AC-9 — Eğitmen ekranı yükleniyor, aktif oturum yok (form), doğrulama hatası (değerler korunur), başlatılıyor, aktif oturum (boş/dolu katılımcı listesi), bitiriliyor, bitmiş özet, sunucu hatası ve yetkisiz erişim durumlarını gösterir; metinler Türkçedir, alanlar etiketlidir, hatalar `alert` ile duyurulur ve akış klavyeyle kullanılabilir.
- [x] AC-10 — Katılımcı ekranı yükleniyor, aktif eğitim yok, aktif oturum (katıl), katıldı (onay + ayrıl), oturum sona erdi (kendi süresi), sunucu hatası durumlarını mobil uyumlu, etiketli ve klavye/ekran okuyucu erişilebilir biçimde gösterir.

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
| Fix rounds | 2 |
| Review findings: real / noise / deferred | 2 / 4 / 3 |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
