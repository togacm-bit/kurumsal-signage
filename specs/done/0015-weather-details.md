# Spec 0015 — weather-details

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0015-plan.md`
- Self-critique: done

## Intent

`İSG Sorumlusu` (ve `Yönetici`), signage ekranının kenar alanındaki hava durumu widget'ında hangi hava durumu detaylarının gösterileceğini seçebilsin istiyoruz (brief, Akış B: "Hava durumu detaylarında hangi bilgilerin gösterileceği sorumlu tarafından seçilir"). 0004'ten bu yana ekran yalnız kısa Türkçe açıklama ve tam sayı sıcaklığı gösteriyor; "hava durumu yönetim arayüzü" bilinçli olarak kapsam dışı bırakılmıştı. Başarı: yetkili kullanıcı yeni ayar ekranında Hissedilen sıcaklık, Nem, Rüzgâr hızı, Rüzgâr yönü ve Yağış detaylarından istediklerini seçip kaydeder; seçim kalıcıdır ve açık ekranlar en geç mevcut dakikalık yenileme döngüsünde seçilen detayları gösterir (kaybolur veya eklenir); açıklama ve sıcaklık her zaman görünür kalır, veri yoksa/bayatsa widget yine gizlidir. Saatlik/günlük tahmin, hava kalitesi/UV, konum değiştirme, manuel yenileme, cihaz başına seçim ve ayar denetim kaydı kapsam dışıdır.

## Requirements

- **R-1 — Temel görünüm korunur:** Sunucu önbelleğinde geçerli hava durumu verisi varken widget "Hava durumu" bölgesi olarak kısa Türkçe açıklama ve tam sayı sıcaklığı (°C) her zaman gösterir (0004 R-1, R-6 korunur). Açıklama ve sıcaklık seçime bağlı değildir. Veri yoksa, veri 2 saatten bayatsa veya hava durumu yapılandırması yok/geçersizse widget tümüyle gizlidir ve yer kaplamaz (0004 R-5, AC-4/AC-5 korunur).
- **R-2 — Seçilebilir detaylar:** Yetkili kullanıcı (`Yönetici` veya `İSG Sorumlusu`) aşağıdaki beş detaydan istediklerini bağımsız olarak seçebilir: **Hissedilen sıcaklık** (°C), **Nem** (%), **Rüzgâr hızı** (km/sa), **Rüzgâr yönü** (8 yönlü Türk pusulası kısaltması), **Yağış** (mm). Hiçbiri seçili olmayabilir; bu durumda widget yalnız temel açıklama ve sıcaklığı gösterir. Bilinmeyen detay adı Türkçe hata ile reddedilir ve hiçbir değişiklik kaydedilmez; yinelenen detay adları tekilleştirilir; boş liste geçerlidir. Varsayılan seçim hiçbir detayın seçili olmamasıdır (mevcut kurulumların görünümü değişmez).
- **R-3 — Kalıcılık ve etki süresi:** Seçim veritabanında kalıcıdır ve sunucu yeniden başlatmasından sonra korunur. Kaydedilen seçim sonraki ekran yanıtlarına hemen yansır; açık kalan ekran en geç mevcut 60 saniyelik yenileme döngüsünde güncel görünümü alır, elle yenileme gerektirmez. Ayar globaldir (tüm ekranlar için tek seçim); hava durumu yapılandırması devre dışıyken de ayar okunup kaydedilebilir ve veri geldiğinde uygulanır.
- **R-4 — Gösterim biçimi ve sıra:** Seçilen detaylar widget içinde sabit sırayla gösterilir: **Hissedilen sıcaklık → Nem → Rüzgâr hızı → Rüzgâr yönü → Yağış**. Her detay Türkçe etiketli ve biçimlidir: `Hissedilen: 15°C`, `Nem: %48`, `Rüzgâr: 12 km/sa`, `Rüzgâr yönü: KB`, `Yağış: 0,5 mm`. Hissedilen sıcaklık temel sıcaklıkla aynı yuvarlama kuralıyla (en yakın tam sayı, yarımda yukarı) tam sayı °C'dir; nem ve rüzgâr hızı en yakın tam sayıya yuvarlanır; yağış virgül ondalık ayraçlı bir ondalık basamakla gösterilir (ör. `0,5 mm`, `2,0 mm`). Rüzgâr yönü sağlayıcının derece değerinden 8 yönlü Türk pusulası kısaltmasına çevrilir (`K`, `KD`, `D`, `GD`, `G`, `GB`, `B`, `KB`): derece en yakın 45°'lik sektöre yuvarlanır (22,5° sınırı bir üst yöne gider; 360° `K`'dir). Seçilmeyen detay hiç gösterilmez.
- **R-5 — Eksik detay verisi:** Dış sağlayıcı yanıtında seçili bir detayın değeri yoksa veya geçersizse (sayı değil, sonlu değil) yalnız o detay gizlenir; temel açıklama/sıcaklık ve geçerli diğer seçili detaylar gösterilir ve çekim başarısız sayılmaz. Temel alanlardan (açıklama kodu veya sıcaklık) biri eksik/geçersizse mevcut 0004 kuralı sürer: yanıt geçersiz sayılır, son başarılı önbellek korunur ve sonraki periyotta yeniden denenir. Veri bayatladığında/yok olduğunda widget tümüyle gizlenir.
- **R-6 — Ayarların yetkisi ve hata davranışı:** Ayar okuma ve kaydetme yalnız `Yönetici` ve `İSG Sorumlusu` içindir (mevcut signage ayar yetkisi; diğer roller 403, anonim istekler 401). Kaydetme mutasyonu CSRF korumalıdır. Geçersiz istekler (bilinmeyen detay adı, bozuk gövde) Türkçe 400 ve ProblemDetails ile reddedilir; stack veya teknik ayrıntı sızmaz. Ayar işlemleri oturum, sınav, eğitim veya içerik verisini değiştirmez; yeni bir dış servis çağrısı yapılmaz ve `AuditLog`/`ConsentLog` yazılmaz.
- **R-7 — Ayar ekranı:** `Yönetici` ve `İSG Sorumlusu` rol ana sayfasındaki **"Hava durumu ayarları"** bağlantısıyla ayar ekranına girer; ekranda beş detay için etiketli onay kutusu mevcut kayıtlı seçimi gösterir; **Kaydet** ile seçim kaydedilir ve kullanıcıya Türkçe başarı geri bildirimi verilir. Kaydetme veya yükleme başarısız olursa Türkçe hata (`alert`) gösterilir ve kullanıcının seçimi/ekranı kaybolmaz. Bu ekrana erişemeyen roller "Yetkiniz yok" durumunu görür; rol ana sayfasında bağlantı yalnız yetkili rollere görünür.
- **R-8 — Ekran yanıtı ve izolasyon:** Seçilen detaylar tüm kimlik doğrulanmış rollerin signage ekranı yanıtında yer alır (0003 R-5 kararı korunur). `Görüntüleyici`/tarayıcı istemcisi dış hava durumu servisine istek göndermez; veriyi yalnız kendi sunucusunun ekran yanıtından alır (BR-7 korunur). Hava durumu verisi sunucu tarafında zaten tek çekimde alınan detaylardan oluşur; detay seçimi yalnız gösterimi etkiler.

## User experience

- **Flow — `İSG Sorumlusu` / `Yönetici`:** Rol ana sayfası → **"Hava durumu ayarları"** → yükleniyor → beş detay onay kutusuyla form (kayıtlı seçim işaretli) → değişiklik yap → **Kaydet** → kaydediliyor → başarı mesajı → Görüntüleyici ekranında en geç 60 sn içinde seçilen detaylar görünür/kaybolur → sayfadan çıkış. Yetkisiz rol doğrudan bağlantıyla gelirse "Yetkiniz yok".
- **Flow — `Görüntüleyici`:** Mevcut akış aynıdır (kenar alan + sayaç/saat/hava durumu); hava durumu widget'ında temel satır (`Parçalı bulutlu · 13°C`) ve altında seçili detay satırları görünür.
- **States (ayar ekranı):** yükleniyor · form (hiçbiri seçili değil, bazıları seçili, hepsi seçili) · kaydediliyor · kaydetme başarısı (Türkçe `status`) · kaydetme hatası (Türkçe `alert`, seçim korunur) · yükleme hatası (Türkçe `alert`, yeniden dene) · yetkisiz erişim ("Yetkiniz yok").
- **States (signage ekranı):** hava durumu + hiç detay yok · hava durumu + seçili detaylar · seçili detayın verisi yok (o detay yok) · hava durumu yok/bayat/yapılandırma yok (widget gizli) · mevcut ekran durumları (yükleniyor, hata, yetkisiz, içerik döngüsü, canlı yayın, anlık uyarı) değişmez.
- **Design reference:** none — the flow above is the design (mevcut kenar alan, `WeatherWidget` düzeni ve mevcut yönetim formu deseni).
- **Accessibility:** Ayar ekranında her onay kutusu görünür etiketle ilişkilidir (`label`), klavyeyle odaklanıp değiştirilebilir; Kaydet butonu erişilebilir ad taşır; başarı/`status`, hata/`alert` ile duyurulur; yükleme durumu okunur. Signage widget'ı "Hava durumu" grubunda yatay ve dikey yerleşimde okunabilir kalır; dar ekranda taşma olmaz.

## Constraints & out of scope

- **Sensitive area: none** — mevcut yönetim yetkisi (`Yönetici`/`İSG Sorumlusu`) kullanılır, rol/yetki matrisi değişmez; kişisel veri işlenmez; `AuditLog`/`ConsentLog` yazılmaz.
- Hava durumu verisi yalnız sunucu tarafından yapılandırılmış dış servisten alınır (0004 R-2/R-3); TV istemcisi dış ağa çıkmaz (BR-7). Mevcut 2 saatlik tazelik ve 30 dakikalık yenileme kuralları değişmez; yeni dış çağrı/konum/API anahtarı yoktur.
- Ayar tek global kayıttır; tüm signage ekranları aynı seçimi gösterir. Kalıcılık veritabanındadır; varsayılan (kayıt yokken) boş seçimdir.
- **Split:** tek kullanıcı yeteneği (hava durumu detay seçimi), 10 kabul kriteri — bölünmeye gerek yok.
- **OUT OF SCOPE:** saatlik/günlük tahmin, hava kalitesi/UV/basınç gibi beş listede olmayan metrikler, çoklu konum veya konum değiştirme, otomatik konum, sağlayıcı değiştirme, manuel yenileme, cihaz/ekran başına farklı seçim, saat dilimi/biçim ayarı, ayar geçmişi veya denetim kaydı, hava durumu widget'ının yerleşim/şablon seçimi, 0004'ün temel görünümünü değiştirmek.

## Acceptance criteria

- [x] AC-1 — Temel görünüm korunur: geçerli veri varken widget kısa Türkçe açıklama ve tam sayı sıcaklığı (°C) gösterir; hiçbir detay seçili değilken yalnız bu görünür; veri yok/bayat/yapılandırma yokken widget gizli kalır ve yer kaplamaz.
- [x] AC-2 — `Yönetici` veya `İSG Sorumlusu` beş detayı (Hissedilen sıcaklık, Nem, Rüzgâr hızı, Rüzgâr yönü, Yağış) bağımsız olarak seçip kaydedebilir; seçim kalıcıdır ve sunucu yeniden başlatmasından sonra korunur.
- [x] AC-3 — Ekran seçilen detayları sabit sırayla (Hissedilen → Nem → Rüzgâr hızı → Rüzgâr yönü → Yağış) ve etiketli biçimde gösterir (`Hissedilen: 15°C`, `Nem: %48`, `Rüzgâr: 12 km/sa`, `Rüzgâr yönü: KB`, `Yağış: 0,5 mm`); yuvarlama ve 8 yönlü pusula kuralları uygulanır (tam sayı; yağış bir ondalık virgülle; derece en yakın 45° sektörü, 22,5° sınırı yukarı); seçilmeyen detay görünmez.
- [x] AC-4 — Kaydedilen seçim sonraki ekran yanıtlarına hemen yansır; açık ekran en geç 60 saniyelik yenileme döngüsünde güncel görünümü alır ve elle yenileme gerektirmez.
- [x] AC-5 — Seçili bir detayın sağlayıcı verisi yok/geçersizse yalnız o detay gizlenir, temel açıklama/sıcaklık ve diğer geçerli seçili detaylar gösterilir ve çekim başarısız sayılmaz; temel alanlardan biri eksik/geçersizse mevcut kural (son başarılı önbellek korunur, sonraki periyotta yeniden denenir) sürer.
- [x] AC-6 — Bilinmeyen detay adı Türkçe 400 ile reddedilir ve hiçbir değişiklik kaydedilmez; yinelenen detay adları tekilleştirilir; boş liste geçerlidir ve detaysız görünümü seçer.
- [x] AC-7 — Ayar okuma/kaydetme yalnız `Yönetici` ve `İSG Sorumlusu` içindir; `Görüntüleyici`/`Katılımcı` 403, anonim istekler 401 alır; kaydetme CSRF korumalıdır; hata yanıtları Türkçe ve teknik ayrıntı sızdırmaz.
- [x] AC-8 — Ayar ekranına rol ana sayfasındaki "Hava durumu ayarları" bağlantısıyla ulaşılır; beş etiketli onay kutusu kayıtlı seçimi gösterir; kaydetme başarısında Türkçe geri bildirim (`status`), hatada Türkçe mesaj (`alert`) gösterilir ve kullanıcının seçimi korunur; yükleme/yükleme hatası/yetkisiz ("Yetkiniz yok") durumları gösterilir.
- [x] AC-9 — Ayar ekranı klavyeyle kullanılabilir ve onay kutuları etiketlidir; signage widget'ı seçili detaylarla birlikte yatay ve dikey yerleşimde kenar alanda okunabilir kalır; dar ekranda yatay taşma oluşmaz.
- [x] AC-10 — Seçilen detaylar tüm kimlik doğrulanmış rollerin ekran yanıtında yer alır; `Görüntüleyici` istemcisi dış hava durumu servisine istek göndermez; ayar işlemleri oturum/sınav/eğitim/içerik verisini değiştirmez, yeni dış çağrı yapılmaz ve `AuditLog`/`ConsentLog` yazılmaz.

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
| Fix rounds | 1 (`fix-1` — 488469f, docs-only plan map düzeltmesi) |
| Review findings: real / noise / deferred | 1 / 5 / 2 (Review 1 tur + VERIFY 1 tur; real: L-1 plan map ölü test adı; defer: B-25, B-26) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
