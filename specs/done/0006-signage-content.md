# Spec 0006 — signage-content

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0006-plan.md`
- Self-critique: done

## Intent

Fabrika ekranlarında gösterilecek bilgilendirici içerikleri **İSG Sorumlusu**'nun kendisi yönetebilsin istiyoruz (BR-4): metin, görüntü, video, slayt, PDF ve web sayfası içerikleri eklenebilmeli, düzenlenebilmeli ve silinebilmeli; görüntülenme sırası ve süresi ayarlanabilmeli ve içerikler signage ekranının orta alanında sırayla oynatılabilmeli. Başarı: yetkili kullanıcı içerikleri yönetim arayüzünden ekleyip düzenleyebilir, ekran aktif içerikleri tanımlı sırayla/süreyle gösterir, yetkisiz roller ve güvenlik kurallarına uymayan dosya/URL'ler reddedilir; kenar alandaki sayaç, saat ve hava durumu değişmeden kalır. **Kapsam dışı:** anlık uyarı gönderme/gösterme (ayrı spec 0007), canlı eğitim/soru yayını, Excel, raporlama, cihaz eşleme, harici bulut depolama/transkodlama, PowerPoint içe aktarma, çok sayfalı sunum.

## Requirements

- **R-1 — İçerik türleri ve alanları:** `İSG Sorumlusu` ve `Yönetici` altı türden içerik oluşturabilir: **Metin** (başlık + gövde), **Görüntü** (başlık + dosya), **Video** (başlık + dosya), **Slayt** (başlık + gövde + opsiyonel görsel), **PDF** (başlık + dosya), **Web sayfası** (başlık + URL). Başlık zorunlu ve 1–120 karakter, metin/slayt gövdesi 1–2000 karakterdir. Slayt V1'de tek karttır; çok sayfalı sunum desteklenmez.
- **R-2 — Yükleme doğrulaması:** Görüntü yalnız JPEG/PNG/WebP ve en fazla 5 MB; video yalnız MP4/WebM ve en fazla 100 MB; PDF yalnız PDF ve en fazla 20 MB kabul edilir. Slayt görseli görüntü kurallarına tabidir. Dosyanın gerçek içeriği (magic byte) beyan edilen türle uyuşmazsa reddedilir. Boş/geçersiz alanlar ve sınır aşımları kullanıcıya Türkçe hata mesajıyla bildirilir.
- **R-3 — Web sayfası URL:** Yalnız mutlak `http://` veya `https://` adresleri (en fazla 2048 karakter) kabul edilir; `javascript:`, `data:`, `file:` gibi diğer şemalar ve göreli adresler reddedilir. Ekranda yalnız belirtilen adres, sandbox'lı kısıtlı bir çerçeve ve sıkı CSP ile gösterilir (docs/security.md).
- **R-4 — İçerik yönetimi:** İçerikler listelenebilir, oluşturulabilir, düzenlenebilir (başlık, metin, URL veya dosya değişimi) ve silinebilir. Değişiklikler kalıcıdır. Silinen içerik listeden kalkar, ekrandaki döngüden çıkar ve dosyasına erişilemez.
- **R-5 — Sıra, süre ve durum:** Her içerik için benzersiz bir sıra numarası, ekranda kalma süresi (3–300 saniye; varsayılan 10 saniye) ve aktif/pasif durumu ayarlanır. Sıra, içeriği yukarı/aşağı taşıyarak değiştirilebilir; taşıma sonrası sıra numaraları yeniden ardışık numaralanır.
- **R-6 — Ekranda oynatma:** Signage ekranının orta alanında yalnız **aktif** içerikler sıra numarasına göre döngüde gösterilir; her içerik kendi süresi kadar ekranda kalır ve son içerikten sonra ilkine dönülür. Görüntü orantılı sığdırılır ve başlığını erişilebilir alt metin olarak kullanır; video sessiz otomatik oynatılır; metin/slayt başlık ve gövdeyi gösterir; PDF gömülü görüntüleyiciyle, web sayfası kısıtlı sandbox çerçevesiyle gösterilir. Görüntü/video yüklenemezse o içerik atlanır ve sıradaki içeriğe geçilir. Aktif içerik yoksa mevcut bilgi metni (0003 R-7) gösterilir; sayaç, saat ve hava durumu davranışı değişmez.
- **R-7 — Yetkilendirme:** İçerik oluşturma, düzenleme, silme, sıralama, süre ve aktiflik değişiklikleri yalnız `İSG Sorumlusu` ve `Yönetici` tarafından yapılabilir; `Görüntüleyici` ve `Katılımcı` reddedilir. Yönetim arayüzüne erişemeyen roller "Yetkiniz yok" durumunu görür. Kimliksiz istekler reddedilir; `Görüntüleyici` ekranı yalnız okur ve hiçbir mutasyon gönderemez.
- **R-8 — Ekran güncellemesi:** İçerik, sıra, süre veya aktiflik değişiklikleri ekrana en geç bir sonraki dakikalık yenilemede yansır (mevcut 60 saniyelik yenileme; SignalR ile canlı yayın bu spec kapsamında değil, B-4). Veri alınamadığında ekran mevcut açık hata durumunu korur.
- **R-9 — Dosya güvenliği:** Yüklenen dosyalar web kökü dışında, rastgele `Guid` adıyla ve orijinal dosya adından bağımsız olarak saklanır; orijinal ad hiçbir zaman dosya yolu olarak kullanılmaz. API yanıtları sunucu dosya yolu veya depolama detayı döndürmez; yüklenen medyaya anonim veya yetkisiz erişim reddedilir.

## User experience

- **Flow (İSG Sorumlusu / Yönetici):** Rol ana sayfasından veya gezinmeden **"Signage içerikleri"** sayfasına girer → içerik listesini görür → "Yeni içerik" formunda tür seçer, başlık ve türe özgü alanları doldurur (gerekirse dosya seçer) → kaydeder → içerik listede sıra, başlık, tür, süre ve aktif/pasif bilgisiyle görünür. Satırda düzenle, sil ve yukarı/aşağı taşı kontrolleri bulunur; süre ve aktiflik aynı satırdan değiştirilebilir. Hata olduğunda formda Türkçe hata mesajı gösterilir ve kullanıcının girdiği değerler korunur.
- **Flow (Görüntüleyici):** Ekran mevcut 0003 akışıyla açılır; orta alanda aktif içerikler sırayla döner, aktif içerik yoksa bilgi metni görünür. Ek etkileşim gerekmez; ekran yalnız okur.
- **States:** liste yükleniyor; boş liste ("Henüz içerik yok"); dolu liste; kaydetme/yükleme sırasında bekleme; form doğrulama hatası; kaydetme başarısı; sunucu/ağ hatası (Türkçe mesaj); yetkisiz erişim (`Görüntüleyici`/`Katılımcı` için "Yetkiniz yok"); ekranda aktif içerik yok (bilgi metni); ekran verisi alınamadı (mevcut hata durumu).
- **Design reference:** none — the flow above is the design.
- **Accessibility:** Yönetim sayfası klavye ile tam kullanılabilir, tüm alanlar etiketli, hata mesajları ekran okuyucuya duyurulur ve kontrast yeterlidir. TV ekranında klavye yolu gerekmez; görsel içerikler başlık metnini alt metin olarak taşır, metinler yeterli boyut ve kontrastta gösterilir.

## Constraints & out of scope

- Tüm zaman damgaları UTC saklanır; ekranda gösterim süreleri saniye cinsindendir ve yerel saat diliminden bağımsızdır.
- Dosya yüklemelerinde MIME, magic-byte ve azami boyut sunucuda zorunlu tutulur (docs/conventions.md, docs/security.md); harici web sayfası içerikleri yalnız `http/https`, sandbox'lı kısıtlı çerçeve ve sıkı CSP ile gösterilir.
- **OUT OF SCOPE:** anlık uyarı gönderme/gösterme (ayrı spec 0007), canlı eğitim/soru yayını, SignalR ile canlı güncelleme (B-4), Excel içe/dışa aktarma, raporlama, cihaz/ekran eşleme ve çoklu ekran hedefleme, tarih aralığına göre zamanlama, harici bulut depolama/CDN, video transkodlama veya optimizasyon, PowerPoint/Office içe aktarma, çok sayfalı slayt sunumu, içerik sürümleme/onay akışı, denetim kaydı.
- Split: BR-4 iki yetenek içeriyor; 0006 signage-content (içerik kütüphanesi + ekranda oynatma) ve 0007 signage-instant-alert (anlık uyarı) olarak bölündü. Bu spec 0006 ilk dilimdir.
- Sensitive area: none — `auth-rbac` ve `kvkk-audit` alanlarına dokunulmuyor; içeriklerde kişisel veri veya rıza/denetim kaydı işlenmiyor.

## Acceptance criteria

- [x] AC-1 — `İSG Sorumlusu` ve `Yönetici` altı türden (metin, görüntü, video, slayt, PDF, web sayfası) içerik oluşturabilir, düzenleyebilir ve silebilir; içerikler listelenir ve kalıcıdır. Başlık 1–120, metin/slayt gövdesi 1–2000 karakter sınırındadır; boş veya sınır dışı alanlar Türkçe hata mesajıyla reddedilir.
- [x] AC-2 — Görüntü, video, PDF ve slayt görseli yüklemelerinde tür, boyut ve içerik-imza doğrulaması uygulanır (JPEG/PNG/WebP ≤5 MB, MP4/WebM ≤100 MB, PDF ≤20 MB); uyumsuz veya aşırı büyük dosya reddedilir ve Türkçe hata mesajı gösterilir.
- [x] AC-3 — Web sayfası içeriği yalnız mutlak `http/https` URL (≤2048 karakter) kabul eder; `javascript:`, `data:`, `file:` ve göreli adresler reddedilir; ekranda sandbox'lı kısıtlı çerçeve ve sıkı CSP ile gösterilir.
- [x] AC-4 — Her içerik için benzersiz sıra, ekranda kalma süresi (3–300 saniye, varsayılan 10 saniye) ve aktif/pasif durum ayarlanabilir; sıra taşıma sonrası ardışık olarak yeniden numaralanır.
- [x] AC-5 — Signage ekranının orta alanı yalnız aktif içerikleri sıra numarasına göre döngüde ve her birinin ayarlı süresi kadar gösterir; görüntü, video (sessiz otomatik), metin, slayt, PDF ve web sayfası türleri doğru biçimde görüntülenir; görüntü/video yüklenemezse içerik atlanır.
- [x] AC-6 — Aktif içerik yokken ekran mevcut bilgi metnini gösterir; kazasız gün sayacı, saat ve hava durumu davranışı değişmez.
- [x] AC-7 — Silinen veya pasif yapılan içerik ekrandaki döngüden çıkar; silinen içeriğin dosyasına erişilemez; içerik/sıra/süre/aktiflik değişiklikleri en geç bir sonraki dakikalık yenilemede ekrana yansır.
- [x] AC-8 — `Görüntüleyici` ve `Katılımcı` içerik yönetimi işlemlerinde reddedilir (403) ve yönetim sayfasında "Yetkiniz yok" durumunu görür; kimliksiz istekler reddedilir (401); `Görüntüleyici` ekranı hiçbir mutasyon gönderemez.
- [x] AC-9 — Yüklenen dosyalara anonim veya yetkisiz erişim reddedilir; API yanıtlarında sunucu dosya yolu veya depolama detayı yer almaz; yüklenen dosya orijinal adıyla yola yazılmaz ve path traversal engellenir.
- [x] AC-10 — Yönetim arayüzü yükleniyor, boş liste ("Henüz içerik yok"), dolu liste, form doğrulama hatası, kaydetme başarısı, sunucu/ağ hatası ve yetkisiz erişim durumlarını gösterir; hata mesajları Türkçedir, alanlar etiketlidir ve akış klavye ile kullanılabilir.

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
| Review findings: real / noise / deferred | 2 / 10 / 1 (review 2/5/1 + VERIFY 0/5/0) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
