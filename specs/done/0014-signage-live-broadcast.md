# Spec 0014 — signage-live-broadcast

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0014-plan.md`
- Self-critique: done

## Intent

Fabrikadaki dinlenme odası ekranlarını (`Görüntüleyici` cihazları) izleyen çalışanlar, canlı bir toolbox/İSG eğitimi sürerken oturumun konusunu ekranda görebilsin ve canlı sınavda sorulan soruyu cevap veremeden takip edebilsin istiyoruz (brief, Personalar: Görüntüleyici "eğitimler yayınlanır; sorulan sorular bu ekranda da görüntülenir ancak cevap verilemez"; BR-2; domain: Signage Ekranı canlı eğitim sırasında eğitim/soru yayınına da geçebilir). Başarı: eğitim veya sınav başladığında signage ekranı elle yenileme gerekmeden normal içerik döngüsü yerine ilgili canlı yayın görünümüne geçer; açık sınav sorusunda soru, seçenekler, sıra ve kalan süre görünür, soru kapanınca doğru cevap işaretlenir; eğitimde konu, açıklama, ekipmanlar ve başlangıç zamanı görünür; yayın bitince ekran kaldığı içerikten kalan süresiyle normal akışa döner ve anlık uyarı her zaman en üstte kalır. Ekran hiçbir mutasyon veya soru yanıtı göndermez; katılımcı kimliği veya kişisel veri yayınlanmaz. Görüntü/ses akışı ve açık rıza, eğitim slayt/içerik yayını, katılımcı listesi/sayısı, cevap dağılımı ve signage'dan etkileşim bilinçli olarak kapsam dışıdır.

## Requirements

- **R-1 — Canlı yayın görünümü ve öncelik:** Signage ekranının orta alanı normalde içerik döngüsünü veya bilgi metnini gösterir (0006). Canlı yayın varken aynı orta alan canlı yayın görünümünü gösterir. Görünürlük önceliği yüksekten düşüğe: **anlık uyarı** (0007, değişmez) → **aktif canlı sınav** → **aktif canlı eğitim** → **normal içerik döngüsü / bilgi metni**. Aynı anda en fazla bir aktif eğitim oturumu ve en fazla bir aktif canlı sınav olabilir (0009, 0011); ikisi birlikte aktifken sınav öndedir. Kenar alan (Kazasız Gün Sayacı, saat, hava durumu) ve yatay/dikey yerleşim hiçbir öncelik durumunda değişmez.
- **R-2 — Canlı sınav sorusu:** Aktif bir canlı sınav varken orta alan **"Canlı Sınav"** başlığıyla birlikte şunları gösterir: soru sırası (ör. `Soru 2 / 10`), soru metni, dolu tüm seçenekler kaynak sırasıyla ve harf etiketiyle (A, B, C…), saniye cinsinden kalan süre (ör. `42 sn`; saniye başına azalan geri sayım). Ekran soruya cevap verme veya başka etkileşim sunmaz; açık soruda doğru cevap gösterilmez. Soru kapandığında (kalan süre 0 olduğunda veya eğitmen erken kapattığında) kalan süre kaldırılır ve doğru cevap seçeneği hem metin işaretiyle (**"Doğru cevap"**) hem de renkten bağımsız biçimsel farkla (ör. kalın çerçeve) belirtilir. Sonraki soru açıldığında yeni soru gösterilir; sınav bitince canlı sınav görünümü kalkar. Katılımcı cevabı, cevap dağılımı, katılımcı sayısı veya katılımcı adı gösterilmez.
- **R-3 — Canlı eğitim:** Aktif bir toolbox/canlı eğitim oturumu varken ve görünür öncelikte canlı sınav yokken orta alan **"Canlı Eğitim"** başlığıyla birlikte şunları gösterir: oturumun konusu, doluysa açıklaması (boşsa açıklama satırı gösterilmez), ekipmanların katalog adları katalog sırasıyla virgülle ayrılmış olarak ve oturumun başlangıç zamanı (`Europe/Istanbul`, `dd.MM.yyyy HH:mm`). Katılımcı adı, sayısı, listesi veya katılım süresi gösterilmez. Oturum bitince eğitim görünümü kalkar. Eğitim içeriği, slayt, video veya sunum akışı yayınlanmaz.
- **R-4 — Gerçek zamanlı geçiş ve tazelik:** Eğitim/sınav başlaması, soru açılması, sorunun kapanması (süre dolması veya erken kapatma), sonraki soruya geçiş, sınavın/eğitimin bitmesi ve anlık uyarı değişimleri ekran elle yenilenmeden birkaç saniye içinde yansır. Kalan süre saniye başına ekranda azalır; süre dolduğunda soru en geç birkaç saniye içinde kapalı/doğru cevaplı görünür. Sayfa yenileme veya doğrudan bağlantı güncel yayın durumunu sunucudan yeniden yükler. Yayın güncelleme kanalı kurulamazsa veya koparsa ekran hata göstermeden normal çalışmaya devam eder ve güncel durum en geç mevcut 60 saniyelik ekran yenilemesiyle tazelenir. Sunucu/ağ hataları ekranda mevcut Türkçe hata davranışıyla gösterilir (0003); teknik ayrıntı veya stack sızmaz.
- **R-5 — Yetki ve salt-okunurluk:** Canlı yayın görünümü yalnız kimlik doğrulanmış signage ekranında görünür; anonim istekler reddedilir (401) ve ekran davranışı mevcut yetki kurallarıyla aynıdır. Yayın görünümü salt-okunurdur: `Görüntüleyici` ekranından hiçbir mutasyon, soru yanıtı veya katılım işlemi yapılamaz (BR-2 korunur). Yayın bilgisinin gösterilmesi hiçbir eğitim, katılım, sınav veya içerik verisini değiştirmez; denetim kaydı (`AuditLog`) veya rıza kaydı (`ConsentLog`) yazılmaz. Yayın görünümü kişisel veri içermez. Yeni rol veya yetki tanımı yapılmaz; mevcut rollerin yetkileri ve mevcut yayın verisine erişim kapsamı değişmez.
- **R-6 — Metin ve yerleşim dayanıklılığı:** Uzun soru metni (en fazla 500 karakter), seçenekler (en fazla 200 karakter), konu (en fazla 120 karakter), açıklama (en fazla 500 karakter) ve çoklu ekipman listesi taşmadan sarılır; yatay ve dikey yerleşimde ve dar ekranda (390 px) yatay sayfa taşması oluşmaz; kenar alan okunabilir kalır.

## User experience

- **Flow — `Görüntüleyici`:** Görüntüleyici cihazı giriş yapar → signage ekranı açılır (kenar alan + orta alan) → orta alanda normal içerik döngüsü/bilgi metni → canlı eğitim başlar → orta alan "Canlı Eğitim" görünümüne geçer → canlı sınav başlar (ilk soru açık) → orta alan "Canlı Sınav" görünümüne geçer (soru, seçenekler, sıra, kalan süre) → süre dolar veya eğitmen kapatır → kapalı soru ve işaretli doğru cevap → eğitmen sonraki soruyu açar → yeni soru → sınav biter → (eğitim sürüyorsa) "Canlı Eğitim", yoksa normal içerik kaldığı yerden → oturum biter → normal akış.
- **States (signage ekranı):** mevcut durumlar (yükleniyor, yükleme hatası, yetkisiz erişim, boş içerik/bilgi metni, anlık uyarı) korunur; ek olarak: canlı eğitim · aktif sınav açık soru · aktif sınav kapalı soru (doğru cevap) · aktif sınav + aktif eğitim birlikte (sınav görünür) · anlık uyarı + canlı yayın birlikte (uyarı görünür, yayın gizli).
- **Design reference:** none — the flow above is the design.
- **Accessibility:** Canlı yayın bölgesi başlıkla (`h2`/bölge etiketi) tanımlanır; doğru cevap yalnız renkle değil "Doğru cevap" metni ve biçimsel farkla belirtilir; kalan süre ve soru sırası metin olarak okunur; yükleme/hata durumları mevcut ekran standardıyla (`status`/`alert`) duyurulur; uzun metinler taşmadan sarılır; ekran etkileşim gerektirmez (salt-okunur); canlı yayın ve kenar alan metinleri okunabilir kontrasta sahiptir.

## Constraints & out of scope

- Tüm zaman damgaları UTC saklanır, ekranda `Europe/Istanbul` gösterilir; soru süresi ve kalan süre 0011'deki sunucu UTC kuralına göre değerlendirilir.
- Gerçek zamanlı güncellemeler mevcut SignalR yayın altyapısıyla yapılır; yayın yokluğunda mevcut 60 saniyelik ekran yenilemesi yedek olarak korunur; yeni dış bağımlılık yoktur. Mevcut sıkı CSP, güvenli çıktı ve ProblemDetails kuralları geçerlidir.
- **Split:** tek kullanıcı yeteneği (signage ekranında canlı yayın görünümü), 9 kabul kriteri — bölünmeye gerek yok.
- **Sensitive area: none** — mevcut rol/yetki eşlemesi ve mevcut yayın verisine erişim kapsamı değişmez; yayın görünümü kişisel veri göstermez; `AuditLog`/`ConsentLog` yazılmaz.
- **OUT OF SCOPE:** görüntü/ses iletimi ve açık rıza (`ConsentLog`), eğitim slayt/içerik/sunum yayını, katılımcı adı/listesi/sayısı ve katılım süresi, cevap dağılımı/istatistik, sıralama/rozet/puan tablosu, signage'dan soru yanıtlama veya herhangi bir etkileşim, eğitmenin signage yayın içeriğini seçmesi/kontrol etmesi, geçmiş yayın kaydı/raporu, signage ekranında ayar/yönetim arayüzü, yeni rol veya yetki, 0003/0004/0006/0007/0009/0011'in mevcut davranışlarını değiştirmek.

## Acceptance criteria

- [x] AC-1 — Aktif canlı sınavda açık soru varken signage ekranının orta alanında "Canlı Sınav" başlığı, `Soru X / Y` sırası, soru metni, tüm dolu seçenekler harf etiketiyle ve saniye cinsinden kalan süre görünür; açık soruda doğru cevap gösterilmez; ekran cevap veya mutasyon gönderebilecek bir etkileşim sunmaz.
- [x] AC-2 — Kalan süre saniye başına azalır; süre 0 olduğunda veya eğitmen soruyu kapatınca soru kapalı görünür (kalan süre kaldırılır, doğru cevap "Doğru cevap" metin işaretiyle ve renkten bağımsız biçimsel farkla belirtilir); sonraki soru açılınca yeni soru gösterilir; sınav bitince canlı sınav görünümü kalkar.
- [x] AC-3 — Aktif canlı eğitim varken ve görünür öncelikte sınav yokken orta alan "Canlı Eğitim" başlığı, konu, doluysa açıklama (boşsa satır yok), ekipmanların katalog sırasıyla virgülle ayrılmış adları ve `Europe/Istanbul` `dd.MM.yyyy HH:mm` başlangıç zamanını gösterir; katılımcı adı/sayısı/listesi/süresi görünmez; oturum bitince görünüm kalkar.
- [x] AC-4 — Görünürlük önceliği: anlık uyarı görünürken ekran yalnız uyarıyı gösterir; uyarı kalkınca aktif canlı yayın veya normal içerik geri gelir; aynı anda aktif sınav ve aktif eğitim varsa sınav görünür, sınav bitince eğitim görünür.
- [x] AC-5 — Canlı yayın veya anlık uyarı görünürken içerik döngüsü duraklar; ikisi de yokken ekran kaldığı içerikten kalan süresiyle devam eder; yayın yokken mevcut signage davranışı (0003/0004/0006/0007) değişmez.
- [x] AC-6 — Eğitim/sınav başlama, soru açma/kapama, sonraki soru, bitirme ve uyarı değişimleri elle yenileme olmadan birkaç saniye içinde ekrana yansır; sayfa yenileme veya doğrudan bağlantı güncel durumu sunucudan yükler; yayın kanalı kopukken ekran hata göstermeden çalışmaya devam eder ve durum en geç 60 saniyelik ekran yenilemesiyle tazelenir.
- [x] AC-7 — Canlı yayın sırasında kenar alan (Kazasız Gün Sayacı, saat, hava durumu) ve yatay/dikey yerleşim değişmeden kalır; uzun soru/seçenek/konu/açıklama/ekipman metinleri taşmadan sarılır; 390 px genişlikte yatay sayfa taşması olmaz.
- [x] AC-8 — Erişilebilirlik ve hata durumları: canlı yayın bölgesi başlıkla işaretlidir, doğru cevap yalnız renkle değil "Doğru cevap" metniyle belirtilir, kalan süre ve soru sırası metin olarak okunur; yükleme/hata/yetkisiz durumları mevcut Türkçe signage davranışıyla gösterilir, teknik ayrıntı sızmaz.
- [x] AC-9 — Salt-okunurluk ve veri: yayın görünümü katılımcı adı, sayısı, cevabı/dağılımı veya başka kişisel veri göstermez; yayın işlemleri eğitim/sınav/içerik verisini değiştirmez ve `AuditLog`/`ConsentLog` kaydı yazmaz; `Görüntüleyici` signage'dan soru yanıtı veya mutasyon gönderemez; anonim istekler 401 ile reddedilir.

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
| Fix rounds | 1 (`fix-1` — eea7e0d) |
| Review findings: real / noise / deferred | 1 / 3 / 2 (Review 1 tur + VERIFY 1 tur; real: L-1 sr-only etiket; defer: B-23, B-24) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
