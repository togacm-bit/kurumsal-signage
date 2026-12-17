# Spec 0007 — signage-instant-alert

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0007-plan.md`
- Self-critique: done

## Intent

`İSG Sorumlusu` (ve `Yönetici`) tüm fabrika signage ekranlarına anlık bir uyarı gönderebilsin istiyoruz (BR-4): acil bir durum, hatırlatma veya duyuru, ekranda o an bekleyen içerik döngüsünün üzerinde belirgin biçimde, elle yenileme gerekmeden birkaç saniye içinde görünmeli; belirlenen süre dolunca ya da gönderen kaldırınca kaybolmalı ve ekran normal akışına dönmelidir. Başarı: yetkili kullanıcı seviye, başlık, mesaj ve görünme süresiyle uyarı gönderir, açık tüm ekranlar uyarıyı kısa sürede gösterir ve kaldırıldığında/süresi dolduğunda hiçbir kalıntı bırakmadan mevcut içerik/sayaç/saat/hava durumu akışına döner; yetkisiz roller ve anonim istekler reddedilir. **Kapsam dışı:** belirli ekran/cihaz hedefleme, zamanlanmış/otomatik uyarı, uyarı geçmişi/arşiv/raporlama, sesli uyarı, çoklu eşzamanlı uyarı kuyruğu, canlı eğitim/soru yayını ve içerik kütüphanesi yönetimi (0006).

## Requirements

- **R-1 — Uyarı içeriği ve alanları:** Uyarı; zorunlu **seviye** (Bilgi / Uyarı / Acil), zorunlu **başlık** (1–120 karakter), zorunlu **mesaj** (1–500 karakter) ve **ekranda kalma süresi** (10–300 saniye; varsayılan 30 saniye) içerir. Boş veya sınır dışı alanlar Türkçe hata mesajıyla reddedilir; kullanıcının girdiği değerler korunur.
- **R-2 — Tek aktif uyarı:** Aynı anda en fazla bir aktif uyarı bulunur. Yeni uyarı gönderildiğinde önceki aktif uyarının yerini alır (süresi kısaltılmış/kaldırılmış gibi). Uyarının göndereni `İSG Sorumlusu` veya `Yönetici`'dir.
- **R-3 — Anlık yayın:** Gönderilen uyarı, açık tüm signage ekranlarında elle yenileme veya ek etkileşim olmadan en geç **5 saniye** içinde görünür. Uyarı aktifken açılan veya yeniden yüklenen ekran da uyarıyı hemen gösterir. Kaldırılan veya süresi dolan uyarı ekranlardan en geç 5 saniye içinde kaybolur.
- **R-4 — Ekranda gösterim:** Uyarı aktifken ekranın orta alanında, normal içeriğin üzerinde belirgin bir uyarı kartı gösterilir: seviye etiketi (metin + ayırt edici renk), başlık ve mesaj. Kenar alandaki kazasız gün sayacı, saat ve hava durumu değişmeden görünmeye devam eder. Uyarı metni düz metin olarak gösterilir; HTML/komut olarak yorumlanmaz.
- **R-5 — İçerik döngüsü etkileşimi:** Uyarı görünürken normal içerik döngüsü (ve bilgi metni fallback'i) duraklar; uyarı sırasında geçen süre içeriklerin ekranda kalma sürelerine sayılmaz. Uyarı kalktığında ekran, uyarıdan önce gösterdiği içeriğe kalan süresiyle devam eder; aktif içerik yoksa bilgi metni fallback'i korunur.
- **R-6 — Süre bitişi ve erken kaldırma:** Uyarı, tanımlı ekranda kalma süresi dolunca kendiliğinden sona erer. Gönderen, aktif uyarıyı süresi dolmadan da kaldırabilir. Aktif uyarı yokken kaldırma istemi anlamlı Türkçe mesajla reddedilir ("Aktif uyarı yok.").
- **R-7 — Kalıcılık ve tazelik:** Aktif uyarı durumu sunucu tarafında tutulur; ekranların bağlantısı kopup dönse veya sunucu yeniden başlasa bile süresi dolmamış aktif uyarı ekranlarda gösterilmeye devam eder. Süresi dolmuş uyarı hiçbir koşulda (yeniden başlatma sonrası dahil) ekranda görünmez.
- **R-8 — Yetkilendirme:** Uyarı gönderme ve kaldırma yalnız `İSG Sorumlusu` ve `Yönetici` tarafından yapılabilir; `Görüntüleyici` ve `Katılımcı` reddedilir (403) ve yönetim arayüzüne erişemeyen roller "Yetkiniz yok" durumunu görür. Kimliksiz istekler reddedilir (401). Uyarı gösterimi tüm kimlikli ekran kullanıcıları için okunurdur; `Görüntüleyici` ekranı hiçbir mutasyon gönderemez. Değiştirme istekleri istek sahteciliğine (CSRF) karşı korunur.
- **R-9 — Yönetici arayüzü:** Yetkili kullanıcı rol ana sayfasından ulaştığı "Anlık uyarı" sayfasında aktif uyarıyı (seviye, başlık, mesaj, kalan süre) görür; yeni uyarı formunu doldurup gönderir veya aktif uyarıyı kaldırır. Gönderim ve kaldırma sonrası sonuç arayüzde geri bildirimle yansır.

## User experience

- **Flow (İSG Sorumlusu / Yönetici):** Rol ana sayfasından **"Anlık uyarı"** bağlantısıyla sayfaya girer → aktif uyarı varsa durumunu ve kalan süresini görür → seviye, başlık, mesaj ve ekranda kalma süresini doldurur → "Uyarı gönder"e basar → bekleme durumundan sonra başarı geri bildirimi ve aktif uyarı kartı görünür; isterse "Uyarıyı kaldır" ile sonlandırır. Hata olduğunda formda Türkçe hata mesajı gösterilir ve girilen değerler korunur.
- **Flow (Görüntüleyici / ekran):** Ekran mevcut 0003/0006 akışıyla açılır; aktif uyarı varsa orta alanda uyarı kartı görünür, kenar alan (sayaç, saat, hava durumu) aynen kalır. Kullanıcı etkileşimi gerekmez; ekran yalnız okur. Uyarı kalkınca ekran normal içerik döngüsüne veya bilgi metnine döner.
- **States:** yönetim sayfası yükleniyor; aktif uyarı yok; aktif uyarı var (kalan süre); form doğrulama hatası (değerler korunur); gönderiliyor/kaldırılıyor bekleme; gönderme başarısı; kaldırma başarısı; sunucu/ağ hatası (Türkçe mesaj); yetkisiz erişim ("Yetkiniz yok"). Ekran: aktif uyarı (Bilgi/Uyarı/Acil seviyeleri); aktif uyarı yok → mevcut içerik döngüsü veya bilgi metni; uyarı süresi doldu/kaldırıldı → önceki içerik kalan süreyle; ekran verisi alınamadı → mevcut açık hata durumu.
- **Design reference:** none — the flow above is the design.
- **Accessibility:** Yönetim sayfası klavye ile tam kullanılabilir, tüm alanlar etiketli, hata mesajları ekran okuyucuya duyurulur ve kontrast yeterlidir. Ekranda uyarı, ekran okuyuculara `alert` rolüyle duyurulur; seviye yalnız renkle değil metinle de belirtilir ve metin/arka plan kontrastı yeterlidir; uzun mesajlar düzeni bozmadan sarılır.

## Constraints & out of scope

- Tüm zaman damgaları UTC saklanır; görüntüleme süreleri saniye cinsindendir ve yerel saat diliminden bağımsızdır. Süre bitişi sunucu tarafındaki gerçek zamana göre belirlenir.
- Anlık yayın hedefi: ~10 açık ekranda uyarının görünmesi ve kalkması en geç 5 saniye; TV ekranları dış ağa çıkmaz. Mevcut sıkı CSP ve güvenli çıktı kuralları (düz metin, HTML yorumlamama) uyarı içeriği için de geçerlidir.
- Yeni rol veya yetki tanımlanmaz; mevcut rol matrisi kullanılır (`İSG Sorumlusu`, `Yönetici` yönetir; tüm kimlikli roller ekranı okur).
- **OUT OF SCOPE:** belirli ekran/cihaz/konuma hedefleme, zamanlanmış veya tekrarlayan uyarılar, uyarı geçmişi/arşivi/raporlama/denetim kaydı, sesli veya titreşimli uyarı, çoklu eşzamanlı uyarı kuyruğu/öncelik sırası, uyarıya katılımcı yanıtı, uyarı şablonları, canlı eğitim/soru yayını, içerik kütüphanesi ve hava durumu değişiklikleri.
- Sensitive area: none — `auth-rbac` ve `kvkk-audit` alanlarının uygulamasına dokunulmuyor; mevcut rol/yetki eşlemesi kullanılıyor, kişisel veri veya rıza/denetim kaydı işlenmiyor.

## Acceptance criteria

- [x] AC-1 — `İSG Sorumlusu` ve `Yönetici` seviye (Bilgi/Uyarı/Acil), başlık (1–120), mesaj (1–500) ve ekranda kalma süresi (10–300 saniye, varsayılan 30) ile uyarı gönderebilir; boş/sınır dışı alanlar Türkçe hata mesajıyla reddedilir ve girilen değerler korunur.
- [x] AC-2 — Gönderilen uyarı, açık tüm ekranlarda elle yenileme olmadan en geç 5 saniye içinde görünür; uyarı aktifken açılan veya yenilenen ekran da uyarıyı hemen gösterir.
- [x] AC-3 — Aktif uyarı ekranın orta alanında seviye etiketi (metin + renk), başlık ve düz metin mesajla belirgin bir kart olarak gösterilir; kenar alandaki sayaç, saat ve hava durumu değişmez; HTML gibi görünen girdiler düz metin olarak gösterilir.
- [x] AC-4 — Uyarı sırasında normal içerik döngüsü (veya bilgi metni) duraklar ve uyarıda geçen süre içerik sürelerine sayılmaz; uyarı kalkınca ekran önceki içeriğe kalan süresiyle veya aktif içerik yoksa bilgi metnine döner.
- [x] AC-5 — Uyarı, tanımlı süre dolunca kendiliğinden sona erer; gönderen süresi dolmadan kaldırabilir; kaldırma veya süre bitişi ekranlara en geç 5 saniye içinde yansır; aktif uyarı yokken kaldırma denemesi "Aktif uyarı yok." mesajıyla reddedilir.
- [x] AC-6 — Yeni uyarı gönderildiğinde önceki aktif uyarının yerini alır (ekranda yalnız yeni uyarı görünür ve süre yeni uyarının süresidir); aktif uyarı yokken ekran davranışı 0003/0006'daki gibi aynen korunur.
- [x] AC-7 — Aktif uyarı sunucu tarafında kalıcıdır: ekran yeniden bağlansa veya sunucu yeniden başlasa da süresi dolmamış uyarı görünmeye devam eder; süresi dolmuş uyarı hiçbir koşulda (yeniden başlatma sonrası dahil) gösterilmez.
- [x] AC-8 — `Görüntüleyici` ve `Katılımcı` uyarı gönderme/kaldırmada reddedilir (403) ve yönetim sayfasında "Yetkiniz yok" görür; kimliksiz istekler reddedilir (401); `Görüntüleyici` ekranı uyarıyı okur ama hiçbir mutasyon gönderemez; token'sız değiştirme istekleri reddedilir (400).
- [x] AC-9 — Yönetim arayüzü yükleniyor, aktif uyarı yok, aktif uyarı (kalan süre), form doğrulama hatası, gönderme/kaldırma bekleme, gönderme başarısı, kaldırma başarısı, sunucu/ağ hatası ve yetkisiz erişim durumlarını gösterir; hata mesajları Türkçedir, alanlar etiketlidir, hatalar ekran okuyucuya duyurulur ve akış klavye ile kullanılabilir.
- [x] AC-10 — Ekrandaki uyarı ekran okuyucuya `alert` rolüyle duyurulur, seviye metinle de belirtilir ve metin/arka plan kontrastı yeterlidir; uzun başlık/mesaj (sınır değerlerinde) düzeni bozmadan sarılır.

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
| Fix rounds | 1 |
| Review findings: real / noise / deferred | 3 / 5 / 0 (review 2/2/0 + VERIFY 1/3/0) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
