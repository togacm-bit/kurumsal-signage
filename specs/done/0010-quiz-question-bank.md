# Spec 0010 — quiz-question-bank

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0010-plan.md`
- Self-critique: done

## Intent

`İSG Sorumlusu` ve `Yönetici` çoktan seçmeli sınav sorularını tek tek oluşturup düzenleyebilsin, silebilsin ve hazır Excel şablonuyla toplu olarak içe aktarabilsin; soru bankası kalıcı ve doğrulanmış olsun, ileride eğitim içinde yapılacak canlı sınav/soru akışı (ayrı spec 0011) bu bankayı kullanabilsin. Başarı: yetkili kullanıcı soru oluşturur/düzenler/siler, hatalı girişler Türkçe mesajla reddedilir ve değerler korunur, geçerli Excel dosyası tüm soruları eklerken tek bir hatalı satır bile tüm içe aktarmayı durdurup satır bazlı hata verir. **Kapsam dışı:** canlı sınav/soru başlatma, katılımcı cevap akışı ve canlı sonuç (0011), signage ekranında soru gösterimi, sınav raporu/dışa aktarma, soru kategorileri/etiketler/zorluk, medya içeren sorular.

## Requirements

- **R-1 — Soru oluşturma:** Yetkili kullanıcı (`Yönetici` veya `İSG Sorumlusu`) çoktan seçmeli soru oluşturur: **soru metni** (zorunlu, 1–500 karakter), **2–6 dolu seçenek** (her seçenek 1–200 karakter; boş bırakılan seçenekler seçenek sayılmaz), **tek doğru cevap** (dolu seçeneklerden biri) ve **süre** (5–120 saniye, tam sayı; girilmezse 20). Boş/sınır dışı alanlar Türkçe hata mesajıyla reddedilir ve girilen değerler korunur. Aynı metinli birden çok soru oluşturulabilir.
- **R-2 — Listeleme, düzenleme, silme:** Yetkili kullanıcı soruları listede görür (soru metni, seçenek sayısı, doğru cevap, süre). Soruyu düzenleyebilir (aynı doğrulama kuralları; doğru cevap değiştirilebilir) ve silmeden önce onay vererek kalıcı olarak silebilir. Olmayan bir soru için düzenleme/silme Türkçe hata mesajıyla reddedilir.
- **R-3 — Excel şablonu ve toplu içe aktarma:** Yetkili kullanıcı hazır `.xlsx` şablonunu indirebilir; şablon sütunları `Soru`, `A`, `B`, `C`, `D`, `E`, `F`, `Doğru Cevap`, `Süre (sn)` başlıklarını taşır (E/F ve Süre opsiyonel; Süre boşsa 20). Yalnız `.xlsx` dosyaları kabul edilir (beyan edilen tür + dosya imzası + en fazla 5 MB + en fazla 500 soru satırı); boş dosya, yanlış tür veya sınıf dışı dosya Türkçe mesajla reddedilir. Geçerli dosyadaki her satır R-1 sınırları ve doğru cevap harfiyle doğrulanır. İçe aktarma **atomiktir**: herhangi bir satır hatalıysa hatalı satırların tamamı satır numarası ve Türkçe mesajla listelenir, hiçbir soru eklenmez ve mevcut liste değişmez; tüm satırlar geçerliyse sorular eklenir ve eklenen soru sayısı bildirilir.
- **R-4 — Yetkilendirme:** Soru bankası uçları (listeleme, oluşturma, düzenleme, silme, şablon indirme, içe aktarma) yalnız `Yönetici` ve `İSG Sorumlusu` içindir; diğer roller reddedilir (403), anonim istekler reddedilir (401); değiştirme ve içe aktarma istekleri istek sahteciliğine (CSRF) karşı korunur. Yönetim ekranına erişemeyen roller "Yetkiniz yok" görür; `Görüntüleyici` ve `Katılımcı` hiçbir mutasyon veya içe aktarma gönderemez.
- **R-5 — Kalıcılık ve tutarlılık:** Sorular sunucu tarafında kalıcıdır; sunucu yeniden başlatıldığında liste ve düzenlemeler korunur. Eşzamanlı yazma çakışmaları 500 yerine Türkçe kullanıcı hatasına dönüşür.

## User experience

- **Flow (`İSG Sorumlusu` / `Yönetici`):** Rol ana sayfasından **"Soru Bankası"** bağlantısıyla yönetim ekranına girer → liste boşsa "Henüz soru yok" görür → "Yeni soru" formunda soru metni, seçenek alanları (başlangıçta A–D; "Seçenek ekle" ile E–F'ye kadar), doğru cevap seçimi (radio) ve süreyi doldurup "Kaydet"e basar → soru listede görünür. Listede "Düzenle" formu doldurulmuş açar; "Sil" satır içi onay ister (Evet/Vazgeç) ve siler. "Excel şablonu indir" şablonu indirir; "Excel'den içe aktar" ile dosya seçip "İçe aktar"a basar → başarıda eklenen sayı gösterilir ve liste tazelenir; hata varsa satır numaralı Türkçe hata listesi gösterilir ve form/liste değişmez.
- **States:** yükleniyor; boş liste ("Henüz soru yok"); soru listesi; yeni soru formu; düzenleme formu; form doğrulama hatası (değerler korunur); kaydediliyor bekleme; silme onayı; siliniyor bekleme; Excel içe aktarma yükleniyor ("İçe aktarılıyor..."); içe aktarma başarısı; içe aktarma satır hataları; sunucu/ağ hatası (Türkçe mesaj); yetkisiz erişim ("Yetkiniz yok").
- **Design reference:** none — the flow above is the design.
- **Accessibility:** Yönetim ekranı klavyeyle tam kullanılabilir, tüm alanlar etiketlidir, seçenekler ve doğru cevap grubu `fieldset`/`legend` ile etiketlidir, hata mesajları ekran okuyucuya `alert` rolüyle duyurulur, başarı/durum değişiklikleri `status` ile bildirilir ve kontrast yeterlidir. Uzun soru metinleri ve hata listeleri taşmadan sarılır; ekran masaüstünde rahat okunur.

## Constraints & out of scope

- Tüm zaman damgaları UTC saklanır; süreler saniye cinsinden tam sayıdır. Soru bankası kullanıcı tarafından yönetilir; sorular medya içermez.
- **Split:** proposed `0010 quiz-question-bank` + `0011 quiz-live-questions`; kept as the first of the split — karar kullanıcı tarafından onaylandı, 2026-12-18. Canlı sınav/tekli soru başlatma, katılımcı cevap akışı, süre yönetimi, canlı sonuç ve SignalR yayını 0011'in kapsamındadır; bu spec soru bankasının kalıcı ve sorgulanabilir olmasını sağlar.
- **OUT OF SCOPE:** canlı sınav/soru oturumu, katılımcı yanıtları ve raporları (0011+), signage ekranında soru gösterimi, sınav sonuç raporu/dışa aktarma, kategoriler/etiketler/zorluk seviyesi, medya/görsel işitsel sorular, arama/filtre/sayfalama, içe aktarma önizlemesi veya geri alma, aynı metinli soruların engellenmesi.
- Bu spec kişisel veri içeren soru içeriğiyle çalışmadığı için `kvkk-audit` hassas alanı kapsamında değildir; katılımcı yanıtları ve sınav raporları 0011'de kvkk-audit kapsamında ele alınacaktır. Eşzamanlı yük hedefi ~10 yönetici kullanıcı; mevcut sıkı CSP, güvenli çıktı ve ProblemDetails kuralları geçerlidir.

## Acceptance criteria

- [x] AC-1 — `Yönetici` ve `İSG Sorumlusu` çoktan seçmeli soru oluşturabilir (soru metni 1–500, 2–6 dolu seçenek her biri 1–200, tek doğru cevap, süre 5–120 tam sayı, varsayılan 20); boş/sınır dışı alanlar Türkçe hata mesajıyla reddedilir ve değerler korunur; aynı metinli birden çok soru kabul edilir.
- [x] AC-2 — Yetkili kullanıcı soruları listede görür (soru metni, seçenek sayısı, doğru cevap, süre); soruyu düzenleyebilir (aynı doğrulama, doğru cevap değiştirilebilir) ve onaylı silme ile kalıcı olarak silebilir; olmayan soru Türkçe hata döner; boş liste "Henüz soru yok" gösterir.
- [x] AC-3 — Hazır `.xlsx` şablonu indirilebilir; sütun başlıkları `Soru`, `A`–`F`, `Doğru Cevap`, `Süre (sn)` olur ve şablon yeni soru eklemeden doldurulabilir.
- [x] AC-4 — Geçerli Excel dosyasındaki tüm satırlar soru olarak eklenir (en fazla 500 satır; boş süre 20) ve eklenen sayı bildirilir; içe aktarma atomiktir: herhangi bir satır hatalıysa hiçbir soru eklenmez, mevcut liste değişmez ve hatalı satırlar satır numarası + Türkçe mesajla listelenir.
- [x] AC-5 — Yanlış dosya türü, MIME/imza uyuşmazlığı, boş dosya, 5 MB üzeri dosya veya soru satırı içermeyen dosya Türkçe mesajla reddedilir; hiçbir soru eklenmez.
- [x] AC-6 — Soru bankası uçları yalnız `Yönetici`/`İSG Sorumlusu` içindir (diğerleri 403, anonim 401, yönetim ekranında "Yetkiniz yok"); `Görüntüleyici` ve `Katılımcı` hiçbir mutasyon veya içe aktarma gönderemez; token'sız mutasyonlar 400 döner.
- [x] AC-7 — Sorular sunucu tarafında kalıcıdır; sunucu yeniden başlatmasında ve eşzamanlı yazma çakışmalarında kaybolmaz; çakışma 500 değil Türkçe kullanıcı hatasına döner.
- [x] AC-8 — Yönetim ekranı yükleniyor, boş liste, soru listesi, yeni/düzenle formu, doğrulama hatası (değerler korunur), kaydediliyor, silme onayı/siliniyor, Excel içe aktarma yükleniyor/başarı/satır hataları, sunucu hatası ve yetkisiz erişim durumlarını gösterir; metinler Türkçe, alanlar etiketlidir, hatalar `alert` ile duyurulur ve akış klavyeyle kullanılabilir.
- [x] AC-9 — Yönetim ekranı masaüstünde taşmadan okunur; uzun soru metinleri ve hata listeleri okunabilir sarılır, durum değişiklikleri ekran okuyucuya duyurulur ve dar ekranlarda yatay sayfa taşması oluşmaz.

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
| Review findings: real / noise / deferred | 0 / 3 / 2 |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
