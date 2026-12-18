# Domain

## Ubiquitous language

| Term | Meaning | Notes / not to be confused with |
|---|---|---|
| `Yönetici` | Sistemdeki tüm ayar, kullanıcı, rol ve loglara tam erişimi olan persona | `İSG Sorumlusu` ile karıştırılmamalı |
| `İSG Sorumlusu` | Bilgilendirici içerik ekleyen, eğitim/sınav hazırlayıp sunan, anlık soru soran ve kazasız gün sayacını yöneten persona | Eğitici akışının ana aktörü |
| `Görüntüleyici` | Dinlenme odalarındaki TV/ekranlara yayınlanan salt-okunur ekran/cihaz rolü | Soru görür ama **cevap veremez** |
| `Katılımcı` | Mobil veya web üzerinden eğitime katılan ve soruları yanıtlayan kullanıcı | Yönetim/signage ayarı yapamaz |
| `Signage Ekranı` | Yatay veya dikey yerleşimde içerik, kazasız gün sayacı, saat ve hava durumu gösteren bilgilendirme ekranı | Canlı eğitim sırasında eğitim/soru yayınına da geçebilir |
| `Anlık Uyarı` | `İSG Sorumlusu`/`Yönetici`'nin tüm signage ekranlarına gönderdiği, kısa süreli (Bilgi/Uyarı/Acil) belirgin uyarı kartı | Aynı anda tek aktiftir; yeni gönderim öncekini ezer |
| `Kazasız Gün Sayacı` | Son iş kazasından bu yana geçen gün sayısını gösteren sayaç | `Europe/Istanbul` takvim gününe göre hesaplanır |
| `Toolbox / Canlı Eğitim` | `İSG Sorumlusu`/`Yönetici` tarafından sabit ekipman kataloğundan seçimle başlatılan, `Katılımcı` rolündeki kullanıcıların mobil/web'den katıldığı ve eğitmenin canlı izlediği oturum; aynı anda tek aktif oturum, katılım/ayrılma UTC kaydı ve tam saniyeye aşağı yuvarlanmış toplam katılım süresi (spec 0009) | Pasif signage yayınından ve Quiz'den farklıdır; eğitim içeriği/slayt yayını, soru/sınav ve `ConsentLog` kapsam dışıdır |
| `Sınav (Quiz)` | Çoktan seçmeli sorulardan oluşan Kahoot tarzı değerlendirme; soru bankası `Yönetici`/`İSG Sorumlusu` tarafından tek tek veya Excel şablonuyla yönetilir (spec 0010) | Canlı sınav/tekli soru akışı, katılımcı yanıtları ve raporlama 0011+ kapsamındadır; signage ekranında soru gösterimi kapsam dışıdır |
| `Rıza Kaydı (ConsentLog)` | Ses veya görüntü işlenecek alanlarda katılımcıdan alınan açık KVKK onayının değişmez kaydı | Genel işlem logu (`AuditLog`) ile karıştırılmamalı |
| `Denetim Kaydı (AuditLog)` | ISO 27001 / KVKK uyumu için kritik sistem aksiyonlarının değişmez kaydı | `ConsentLog`'dan ayrıdır |

## Business rules
- **BR-1:** Sisteme ilk etapta yerel kullanıcı adı ve parola ile giriş yapılır (DC/AD senkronizasyonu kapsam dışıdır).
- **BR-2:** `Görüntüleyici` rolündeki ekranlar içerikleri ve sorulan soruları gösterir ancak hiçbir mutasyon veya soru yanıtı gönderemez.
- **BR-3:** `Signage Ekranı` yatay ve dikey yönlendirmeyi destekler; kenar alanında `Kazasız Gün Sayacı`, saat ve sunucu tarafında yapılandırılmış servisten önbelleklenen hava durumu detayları yer alır.
- **BR-4:** `İSG Sorumlusu` yüklediği içeriklerin (görüntü, video, slayt, PDF, metin, web sayfası) görüntülenme zamanını/hızını ayarlayabilir ve anlık uyarı gönderebilir. Anlık uyarı seviye (Bilgi/Uyarı/Acil), başlık, mesaj ve 10–300 saniye (varsayılan 30) görünme süresi taşır; aynı anda tek aktif uyarı vardır, yeni gönderim öncekini ezer, süre bitince veya gönderen kaldırınca ekranlardan kalkar (spec 0007).
- **BR-5:** Sınavlar hazır indirilebilir Excel şablonu üzerinden sisteme aktarılabilir; eğitim sonunda katılımcı bazlı katılım süresi ve soru-cevap raporu alınır.
- **BR-6:** Ses veya görüntü işlenecek her akış öncesinde kullanıcıdan açık rıza alınır ve `ConsentLog` olarak kaydedilir; rıza olmadan medya işlenemez.
- **BR-7:** Hava durumu verisi yalnızca sunucu üzerinden periyodik önbelleklenerek alınır; TV ekranları dış ağa çıkmaz. İstisna: kullanıcı tanımlı `Web sayfası` içeriği ekranda yalnız `http/https` adresle, izin bayrağı olmayan `sandbox` iframe ve sıkı CSP içinde gösterilir (spec 0006 R-3).
- **BR-8:** Canlı eğitim oturumunu yalnız `Yönetici` ve `İSG Sorumlusu` başlatır/bitirir ve canlı katılımcı listesini/özetini görür; konu (1–120), opsiyonel açıklama (≤500) ve sistemde tanımlı sabit ekipman kataloğundan en az bir ekipman zorunludur. Aynı anda en fazla bir aktif oturum vardır; aktif oturumun alanları değiştirilemez. `Katılımcı` rolündeki kullanıcı aktif oturuma bir kez katılır ve dilediğinde ayrılır; katılım/ayrılma anları UTC saklanır, toplam süre yalnız sunucudaki UTC olaylardan tam saniyeye aşağı yuvarlanarak hesaplanır. Oturum bitince açık katılımlar kapanır; katılımcı yalnız kendi kaydını, eğitmen canlı listede ayrılmamış katılımcıları ve özette tüm katılımcıları görür (spec 0009).
- **BR-9:** Soru bankasını yalnız `Yönetici` ve `İSG Sorumlusu` yönetir (listeleme, oluşturma, düzenleme, silme, şablon indirme, içe aktarma; diğer roller 403, anonim istekler 401, mutasyonlar CSRF korumalıdır). Soru metni 1–500 karakter, 2–6 dolu seçenek (her biri 1–200; sondaki boş seçenekler yok sayılır, baştaki/ortadaki boşluk reddedilir), dolu seçeneklerden biri doğru cevap (A–F) ve 5–120 saniye tam sayı süre (girilmezse 20) taşır; aynı metinli birden çok soru serbesttir. Excel içe aktarma yalnız `.xlsx` dosyalarını (MIME + `PK\x03\x04` imza, en fazla 5 MB, en fazla 500 soru satırı; başlıklar `Soru`, `A`–`F`, `Doğru Cevap`, `Süre (sn)`) kabul eder. İçe aktarma atomiktir: herhangi bir satır hatalıysa hiçbir soru eklenmez, hatalı satırlar numara ve Türkçe mesajla listelenir; tüm satırlar geçerliyse sorular tek işlemde eklenir. Soru bankası kalıcıdır; eşzamanlı yazma çakışmaları 500 yerine Türkçe kullanıcı hatasına (409) döner (spec 0010).

## Key domain invariants
- `ConsentLog` ve `AuditLog` kayıtları **append-only** (ekle-yalnızca) yapısındadır; hiçbir rol tarafından silinemez veya güncellenemez.
- `Görüntüleyici` oturumu hiçbir koşulda soru yanıtı gönderemez.
- `Kazasız Gün Sayacı` ve katılım süreleri sunucu tarafında UTC olarak saklanan olaylardan, fabrika yerel saat dilimi (`Europe/Istanbul`) baz alınarak tutarlı hesaplanır.

## Sensitive areas
- **`auth-rbac`:** Yerel kimlik doğrulama, parola saklama, oturum/token yönetimi ve rol/yetki sınırları (`Yönetici`, `İSG Sorumlusu`, `Görüntüleyici`, `Katılımcı`).
- **`kvkk-audit`:** KVKK kapsamındaki ses/görüntü açık rıza kayıtları (`ConsentLog`), kişisel veri içeren katılım/sınav raporları ve ISO 27001 denetim logları (`AuditLog`).
