# Spec 0004 — weather

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0004-plan.md`
- Self-critique: done

## Intent

Fabrikadaki dinlenme odası ekranlarında, `Görüntüleyici` deneyiminin kenar alanında hava durumu widget'ının gerçek veriyle görünmesi isteniyor. `docs/architecture.md` ve BR-7 gereği TV/ekran istemcileri dış internete çıkmaz; hava durumu verisini sunucu kendi tarafında periyodik olarak dış servisten alır ve önbelleğe alarak ekranlara kendi API'sinden sunar. Başarı: yapılandırılmış bir kurulumda ekran, son başarılı hava verisini (kısa Türkçe açıklama ve tam sayı °C) kenar alanda gösterir; veri yoksa, bayatsa veya servis yapılandırılmamışsa widget görünmez ve yer kaplamaz. **Kapsam dışı:** saatlik/günlük tahmin, çoklu konum, hava durumu yönetim arayüzü, manuel yenileme, geçmiş/denetim kaydı, TV istemcisinin dış servise doğrudan erişimi.

## Requirements

- **R-1 — Hava durumu görünümü:** Sunucunun önbelleğinde geçerli hava durumu verisi varken ekran kenar alanında kısa Türkçe açıklama ve tam sayı sıcaklık (°C) gösteren hava durumu widget'ı görünür. Veri yoksa widget gösterilmez ve yer kaplamaz (0003 R-8/AC-11 korunur).
- **R-2 — Sunucu taraflı periyodik önbellek:** Hava durumu verisi yalnızca sunucu tarafından yapılandırılmış dış hava durumu servisinden alınır ve önbelleklenir. Sunucu açılışta hemen, ardından her yenileme periyodunda (varsayılan 30 dakika) çeker; ekran yanıtı dış servisi beklemez, önbellekteki değeri döner.
- **R-3 — İstemci izolasyonu:** `Görüntüleyici`/tarayıcı istemcisi dış hava durumu servisine hiçbir istek göndermez; hava durumu verisini yalnızca kendi sunucusundan (ekran yanıtı) alır (BR-7).
- **R-4 — Yapılandırma:** Konum (enlem/boylam), servis adresi ve yenileme periyodu yapılandırılabilir. Yapılandırma eksik veya geçersizse (boş servis adresi, aralık dışı enlem/boylam, 1 dakikadan kısa veya 2 saatten uzun periyot) hava durumu devre dışıdır: uygulama çalışmaya devam eder, durum loglanır ve widget gizli kalır. Repoda fabrikaya özel konum değeri tutulmaz.
- **R-5 — Hata ve bayatlama:** Dış servis çağrısı başarısız olur veya geçersiz/eksik yanıt dönerse son başarılı önbellek korunur (üzerine yazılmaz) ve sonraki periyotta yeniden denenir. Son başarılı veri 2 saatten yaşlı hale gelince geçersiz sayılır ve widget gizlenir. Hiç başarılı veri yoksa widget gizlidir.
- **R-6 — Gösterim biçimi:** Sağlayıcının hava koşulu kodu kısa Türkçe açıklamaya (ör. Açık, Parçalı bulutlu, Yağmurlu) eşlenir; sıcaklık en yakın tam sayı °C'ye yuvarlanır (yarım değerler yukarı). Tanınmayan koşul kodu için genel bir Türkçe açıklama kullanılır ve veri geçerli sayılır.
- **R-7 — Yetki:** Hava durumu ekran yanıtının parçasıdır; tüm kimlik doğrulamış roller kendi ekranlarında görür (0003 R-5 kararı). Hava durumu için yeni mutasyon veya yönetim ucu yoktur; yetki matrisi değişmez.
- **R-8 — Ekran canlılığı:** Açık kalan ekran, mevcut dakikalık yenileme döngüsüyle güncellenen hava durumunu kendiliğinden alır; yeniden yükleme gerekmez.

## User experience

- **Flow (Görüntüleyici):** Cihaz mevcut `Görüntüleyici` hesabıyla giriş yapar → signage ekranına düşer → kenar alanda sayaç, saat ve (veri varsa) hava durumu widget'ı görünür. Çıkış dışında etkileşim gerektirmez.
- **States:** hava durumu var (widget görünür: açıklama + °C); hava durumu yok — yapılandırma yok/geçersiz, ilk çekim başarısız veya veri 2 saatten bayat (widget gizli, yer kaplamaz). Ekranın diğer durumları (yükleme, "sayaç yapılandırılmadı", "veri alınamadı", yetkisiz erişim) 0003'teki gibi kalır.
- **Design reference:** none — the flow above is the design (mevcut kenar alan ve `WeatherWidget` düzeni).
- **Accessibility:** TV ekranı birincil hedef; widget "Hava durumu" erişilebilir adıyla duyurulur, yatay ve dikey yerleşimde okunabilir kalır; klavye yolu gerekmez.

## Constraints & out of scope

- **Sensitive area: none** — `auth-rbac` rol/yetki sınırları değişmiyor; `kvkk-audit` kapsamında kişi verisi işlenmiyor.
- Dış servis yalnızca sunucu tarafından çağrılır (HTTPS); çağrının zaman aşımı vardır (varsayılan 10 sn) ve ekran yanıtını bloklamaz; TV istemcisi dış ağa çıkmaz (BR-7).
- Varsayılan dış sağlayıcı API anahtarı gerektirmeyen Open-Meteo'dur; konum ve servis adresi yapılandırmayla verilir.
- Varsayılan yenileme periyodu 30 dakika, geçerlilik sınırı 2 saattir; tüm yaş/ zaman hesapları sunucu zamanı (UTC) üzerinden yapılır.
- Kalıcı hava durumu geçmişi saklanmaz; sunucu yeniden başlarsa ilk başarılı çekime kadar veri yoktur ve widget gizlidir.
- **OUT OF SCOPE:** saatlik/günlük tahmin, hava kalitesi/UV/nem/rüzgar detayları, çoklu konum, hava durumu yönetim arayüzü, manuel yenileme, geçmiş/denetim kaydı, TV istemcisinin dış servise doğrudan erişimi, otomatik konum bulma.
- Split: tek yetenek; bölünmedi (9 kabul kriteri).

## Acceptance criteria

- [x] AC-1 — Yapılandırma geçerli ve sunucu önbelleğinde 2 saatten yeni başarılı veri varken ekranın kenar alanında hava durumu widget'ı görünür; widget kısa Türkçe açıklamayı ve tam sayı sıcaklığı (°C) gösterir.
- [x] AC-2 — Sunucu açılışta ve ardından her yenileme periyodunda (varsayılan 30 dk) dış servisten hava durumu çeker ve önbelleğe alır; ekran yanıtı önbellekteki veriyi döner, dış servisi bekletmez.
- [x] AC-3 — Dış hava durumu çağrısı yalnızca sunucu tarafında yapılır; `Görüntüleyici` istemcisi hiçbir dış hava durumu adresine istek göndermez ve veriyi yalnızca kendi API yanıtından alır.
- [x] AC-4 — Yapılandırma yoksa veya geçersizse (boş servis adresi, aralık dışı enlem/boylam, 1 dakikadan kısa veya 2 saatten uzun periyot) uygulama hata vermeden çalışır, hava durumu devre dışıdır ve widget gösterilmez (yer kaplamaz); durum loglanır.
- [x] AC-5 — Dış servis ilk çekimde başarısız olur veya geçersiz/eksik yanıt dönerse widget gösterilmez ve yer kaplamaz (0003 AC-11 korunur).
- [x] AC-6 — Başarılı bir veriden sonra dış servis hata verirse veya geçersiz yanıt dönerse son başarılı veri korunur ve sonraki periyotta yeniden denenir; veri 2 saatten yeni olduğu sürece widget görünür, 2 saate ulaştığında geçersiz sayılır ve widget gizlenir.
- [x] AC-7 — Sağlayıcının koşul kodu kısa Türkçe açıklamaya eşlenir ve sıcaklık en yakın tam sayı °C'ye yuvarlanır (yarım değerler yukarı); bilinmeyen koşul kodu için genel bir Türkçe açıklama kullanılır ve veri gösterilmeye devam eder.
- [x] AC-8 — Hava durumu tüm kimlik doğrulamış rollerin ekran yanıtında yer alır; hava durumu için yeni mutasyon veya yönetim ucu yoktur ve yetki matrisi değişmez (`Görüntüleyici` yine hiçbir mutasyon gönderemez).
- [x] AC-9 — Açık kalan ekran, mevcut periyodik yenileme döngüsüyle güncellenen hava durumunu kendiliğinden alır; widget yatay ve dikey yerleşimde kenar alanda okunabilir kalır ve ship galerisinde hava durumu var/veri yok durumları ekran görüntüleriyle kanıtlanır.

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
| Fix rounds | 1 (fix-3; plan-check düzeltmeleri hariç) |
| Review findings: real / noise / deferred | 1 / 2 / 2 |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
