# Spec 0019 — signage-live-refresh

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0019-plan.md`
- Self-critique: done

## Intent

Fabrika içindeki signage ekranları (`Görüntüleyici`) bugün içerik, ayar, kazasız gün sayacı ve hava durumu değişikliklerini yalnız 60 saniyelik istemci polling'i ile alıyor; bu, yönetici bir içeriği düzenlediğinde veya bir ayarı değiştirdiğinde TV'lerde dakikaya varan gecikme demek. `docs/architecture.md` signage güncellemelerini SignalR Hub üzerinden tanımlıyor ve anlık uyarı ile canlı eğitim/sınav yayını bugün gerçek zamanlı çalışıyor (0007, 0014, 0018) — eksik kalan tek parça ekranın diğer verilerinin (içerik listesi, ayarlar, sayaç, hava durumu) canlı yenilenmesi (backlog B-4). Başarı: açık bir ekran, sunucudaki ekran-visible bir değişikliği en geç 5 saniye içinde kendiliğinden gösterir; gerçek zamanlı bağlantı yokken ekran bugünkü 60 saniyelik yedek yenilemeyle çalışmaya devam eder. Bilinçli olarak yapılmayanlar: ekranın görsel/veri sözleşmesini değiştirmek, yeni içerik/ayar ekranı eklemek, polling'i tamamen kaldırmak, yeni bir taşıma katmanı kurmak.

## Requirements

- **R-1 — İçerik değişikliklerinin canlı yansıması:** Ekranın gösterdiği içerik listesini etkileyen her yönetici değişikliği (içerik oluşturma, düzenleme, silme, aktif/pasif yapma, sıralamayı değiştirme) sunucuda kaydedildikten sonra açık signage ekranlarında en geç 5 saniye içinde kendiliğinden görünür; ekran 60 saniyelik yenilemeyi beklemez ve kullanıcı müdahalesi gerekmez.
- **R-2 — Ayar ve sayaç değişikliklerinin canlı yansıması:** Ekran yönü/ayarları, hava durumu detay seçimi ve kazasız gün sayacını etkileyen değişiklikler (kaza ekleme dahil) açık ekranlarda en geç 5 saniye içinde görünür. Kazasız gün sayacının gece yarısı kendiliğinden artması bu spec kapsamında ayrı bir zamanlanmış olay gerektirmez; ekran bunu en geç yedek 60 saniyelik yenilemeyle alır.
- **R-3 — Hava durumu güncellemeleri:** Sunucu tarafı hava durumu yenilemesi tamamlandığında (periyodik yenileme yeni bir okuma aldığında) açık ekranlardaki hava durumu widget'ı en geç 5 saniye içinde güncel veriyi gösterir. Veri yok, veri bayat, ayar yok veya sağlayıcı hatası durumlarındaki mevcut görünürlük kuralları (0004, 0015) değişmez.
- **R-4 — Mevcut gerçek zamanlı davranışlarla uyum:** Anlık uyarı gönderme/iptali (0007) ve canlı eğitim/sınav yayını (0014, 0018) mevcut gerçek zamanlı davranışlarını ve öncelik sırasını korur. Yeni canlı yenileme bu akışlarla çakışmaz, ekranı geçici tutarsız durumda bırakmaz ve ekran her sonuçta en güncel sunucu durumuna yakınsar.
- **R-5 — Yedeklilik ve bağlantı kesintisi:** Gerçek zamanlı kanal başlatılamazsa veya bağlantı sonradan koparsa ekran hata göstermeden bugünkü davranışıyla çalışmaya devam eder; mevcut 60 saniyelik yedek yenileme ve hata dayanıklılığı (bozuk içerik atlama, otomatik yeniden deneme) korunur. Bağlantı yeniden kurulduğunda ekran 60 saniyeyi beklemeden güncel veriyi yeniden yükler. Sunucu yeniden başlatıldığında da ekran aynı şekilde toparlanır.
- **R-6 — Olay içeriği ve erişim:** Yeni canlı yenileme sinyali ekran verisi (içerik başlığı/gövdesi/adresi, uyarı metni, hava durumu, kaza bilgisi) veya kişisel veri taşımaz; yalnız "ekran verisi değişti" anlamına gelen içeriksiz bir bildirimdir ve ekran verisi her zaman mevcut yetkili ekran ucundan yüklenir (mevcut `AlertChanged` uyarı yükü davranışı değişmez). Sinyal tüm kimliği doğrulanmış bağlantılara yayılır (yalnız signage ekranı dinler; yeni grup/rol mekanizması eklenmez). Gerçek zamanlı kanal yalnız kimliği doğrulanmış bağlantılara açıktır; anonim bağlantı reddedilir; mevcut rol/CSRF/erişim sınırları ve ekran ucu yanıtının içeriği değişmez.
- **R-7 — Oynatma ve mevcut ekran davranışının korunması:** Canlı yenileme ekranın oynatma döngüsünü, o anki içerik konumunu keyfi biçimde sıfırlamaz; tüm içerik türleri (metin, slayt, görüntü, video, PDF, web), yön (yatay/dikey), saat/tarih, uyarı önceliği, canlı yayın görünümü, erişilebilirlik ve hata durumları değişmeden çalışır. Hızlı ardışık değişikliklerde ekran en geç 5 saniye içinde son duruma yakınsar; saniyede çok sayıda değişiklik ekranın kararlılığını bozmaz.
- **R-8 — Kapsam ve veri:** Bu akış yeni kişisel veri toplamaz, `ConsentLog`/`AuditLog`'a yazmaz, yeni bir ekran uç noktası veya ekran yanıt alanı eklemez; mevcut rapor, denetim, içerik ve ayar davranışlarını değiştirmez. Hedef yük ~10 eşzamanlı signage ekranı ve ~60 eşzamanlı eğitim kullanıcısıdır; canlı yenileme bu yükte ekran ucu üzerinde gözle görülür ek yük oluşturmaz.

## User experience

- **Flow (Signage ekranı):** TV'de signage ekranı açılır → yönetici/İSG sorumlusu içerik kütüphanesinde bir içeriği ekler/düzenler/siler/sıralar, ekran ayarını veya hava durumu detaylarını değiştirir ya da kaza kaydı girer → ekran birkaç saniye içinde kendiliğinden yeni içeriği/ayarı/sayacı gösterir; hiçbir düğmeye basılmaz. Hava durumu sunucuda yenilendiğinde widget güncel değeri gösterir. Anlık uyarı ve canlı eğitim/sınav yayını bugünkü gibi öncelikle çalışır.
- **Flow (bağlantı sorunlu):** Gerçek zamanlı kanal kurulamaz veya koparsa ekran görünür bir hata vermez; içerik döngüsü ve mevcut 60 saniyelik yenileme yedek olarak çalışmaya devam eder; bağlantı döndüğünde ekran beklemeden güncel duruma geçer.
- **States (Signage ekranı):** yükleniyor; içerik döngüsü (tüm türler, yatay/dikey); gösterilecek aktif içerik yok (bilgilendirme metni); aktif anlık uyarı; canlı sınav yayını; canlı eğitim yayını (sunumlu/sunumsuz); hava durumu widget'ı (temel / seçili detaylar / veri yok / bayat / ayar yok); kazasız gün sayacı (yapılandırılmış / yapılandırılmamış); içerik dosyası yüklenemediğinde atlama; ekran verisi yüklenemediğinde mevcut hata/tekrar deneme durumu; gerçek zamanlı bağlantı yokken sessiz yedek çalışma. Bu spec yeni bir ekran durumu veya görünür mesaj eklemez.
- **Design reference:** none — the flow above is the design.
- **Accessibility:** Ekranın mevcut erişilebilirlik davranışı (anlamlı başlıklar, kontrast, uyarı zamanlayıcısı, klavye gerektirmeyen TV görünümü) değişmez; canlı yenileme odak değiştirmez ve kullanıcıya ekran okuyucu duyurusu gerektiren yeni bir anlamlı durum eklemez.

## Constraints & out of scope

- Mevcut SignalR altyapısı ve mevcut kimlik oturumu kullanılır; yeni bir hub/taşıma katmanı, dış servis veya yeni istemci bağımlılığı eklenmez. Hedef gecikme: sunucuda kayıt tamamlandıktan sonra ekranda görünme en geç 5 saniye; yedek yenileme 60 saniye.
- Ekranın veri yükü hâlâ mevcut yetkili ekran ucundan gelir; canlı kanal yalnız değişim sinyali taşır.
- **OUT OF SCOPE:** ekran tasarımı/yerleşimi ve yeni ekran durumları; 60 saniyelik yedek yenilemeyi kaldırmak; yeni uç nokta/yanıt alanı/veritabanı şeması; yeni içerik türü veya ayar; gece yarısı kazasız gün sayacı için yeni zamanlanmış iş; istemci çevrimdışı kuyruk/geçmiş saklama; mobil uygulama; çoklu fabrika; uyarı yükünün (`AlertChanged`) değiştirilmesi; canlı eğitim/sınav akışının (0011/0014/0018) yeniden tasarımı; raporlama/denetim davranışı.

## Acceptance criteria

- [ ] AC-1 — Açık bir signage ekranı, içerik kütüphanesindeki bir değişikliği (oluşturma, düzenleme, silme, aktif/pasif yapma, sıralama) sunucuda kaydedildikten sonra en geç 5 saniye içinde kendiliğinden gösterir; 60 saniyelik yenilemeyi beklemez, kullanıcı müdahalesi gerektirmez.
- [ ] AC-2 — Ekran yönü/ayarları, hava durumu detay seçimi ve kazasız gün sayacını etkileyen değişiklikler (kaza ekleme) açık ekranda en geç 5 saniye içinde görünür; gece yarısı gün dönümü en geç mevcut 60 saniyelik yedek yenilemeyle yansır.
- [ ] AC-3 — Sunucu hava durumunu başarıyla yenilediğinde açık ekrandaki widget en geç 5 saniye içinde güncel değeri gösterir; veri yok, bayat, ayar yok ve sağlayıcı hatası durumlarının mevcut görünüm kuralları değişmez.
- [ ] AC-4 — Anlık uyarı gönderme/iptali ve canlı eğitim/sınav yayını değişimleri mevcut gerçek zamanlı davranışlarını ve öncelik sırasını korur; canlı yenileme ile birlikte ekran her sonuçta tutarlı son sunucu durumuna yakınsar.
- [ ] AC-5 — Gerçek zamanlı kanal başlatılamadığında veya bağlantı koptuğunda ekran görünür hata vermeden çalışmaya devam eder ve mevcut 60 saniyelik yedek yenileme ile güncellenir; bağlantı yeniden kurulduğunda ekran beklemeden güncel veriyi yükler (sunucu yeniden başlatması dahil).
- [ ] AC-6 — Yeni canlı yenileme sinyali ekran verisi (içerik/uyarı/hava durumu/kaza) veya kişisel veri taşımaz; ekran verisi yetkili ekran ucundan yüklenir; anonim gerçek zamanlı bağlantı reddedilir; mevcut rol/CSRF sınırları ve ekran ucu yanıtı değişmez; mevcut `AlertChanged` yükü değişmez.
- [ ] AC-7 — Hızlı ardışık değişikliklerde ekran en geç 5 saniye içinde son duruma yakınsar; oynatma/rotasyon konumu, tüm içerik türleri, yatay/dikey yön, bozuk içerik atlama, saat/tarih ve uyarı önceliği regresyonsuz çalışır.
- [ ] AC-8 — Bu akış yeni kişisel veri toplamaz, `ConsentLog`/`AuditLog`'a yazmaz, yeni uç nokta/yanıt alanı/veritabanı şeması eklemez ve mevcut içerik, ayar, rapor, denetim ve erişilebilirlik davranışlarını değiştirmez.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise / deferred | |
| Regressions introduced | |
| Bugs escaped to production | |
