# Spec 0011 — quiz-live-questions

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0011-plan.md`
- Self-critique: done

## Intent

`İSG Sorumlusu` ve `Yönetici`, eğitim sırasında veya bağımsız olarak soru bankasından seçtikleri soruları canlı sınav/tekli soru akışıyla `Katılımcı` rolündeki kullanıcılara sunmak ve yanıtları anlık izlemek ister; katılımcılar mobil/web üzerinden süreli sorulara tek cevap verir ve kendi sonucunu görür. Başarı: eğitmen sınavı başlatıp soruları sırayla açıp kapatabilir, katılımcılar süre dolmadan cevap verebilir, eğitmen canlı katılım ve yanıt dağılımını görür, sınav bitince herkes kendi sonucunu görür ve kayıtlar kalıcıdır. Kapsam dışı: soru bankası yönetimi ve Excel içe aktarma (0010), sınav raporu ve dışa aktarma (`Reporting`), signage ekranında soru gösterimi, ses/görüntü veya medya içeren sorular, kategoriler/zorluk, hız bonusu ve sıralama tablosu. Katılımcı yanıtları kişisel veri içerdiğinden iş `kvkk-audit` hassas alanındadır.

## Requirements

- **R-1 — Canlı sınav başlatma:** Yetkili kullanıcı (`Yönetici` veya `İSG Sorumlusu`) soru bankasından soru seçerek bağımsız bir canlı sınav başlatır; sınav eğitim oturumuna bağlı değildir ve tekli soru 1 soruluk sınavdır. Sınav için 1–50 benzersiz soru seçilir; seçim sırası soru sırasıdır ve boş seçim Türkçe hata ile reddedilir. Aynı anda en fazla bir aktif sınav vardır; aktif sınavın soru listesi başlatıldıktan sonra değiştirilemez. Sınavın ayrı bir adı/başlığı yoktur; sınav başlangıç zamanı ve soru listesiyle tanımlanır.
- **R-2 — Soru akışı ve süre:** Eğitmen soruları sırayla açar; soru açıldığında katılımcılar soru metnini, seçenekleri ve kalan süreyi görür. Süre soru bankasındaki değerdir (5–120 saniye), eğitmen tarafından değiştirilemez ve sunucudaki UTC zamana göre yönetilir. Soru, süre dolunca veya eğitmen erken bitirince kapanır; süre bitiminden sonra gelen cevap reddedilir. Sonraki soru eğitmen tarafından açılır; son sorudan sonra eğitmen sınavı bitirir ve açık soru kapanır. Başlatma anında soru metni, seçenekler, doğru cevap ve süre sınav için sabitlenir; soru bankasındaki sonraki düzenleme veya silmeler aktif sınavı etkilemez, yeni sınav güncel bankayı kullanır. Kalan süre sunucudaki UTC zamandan hesaplanır ve tam saniye olarak (yukarı yuvarlanmış kalan saniye) gösterilir; istemci saati kaysa da süre sunucudan gelen değere göre işler ve süre bitince soru tüm ekranlarda kapanır.
- **R-3 — Katılım ve cevap:** Sınavı yalnız `Yönetici` ve `İSG Sorumlusu` başlatır ve bitirir; yalnız oturum açmış `Katılımcı` rolündeki kullanıcılar katılır ve her soruya en fazla bir cevap verir. Cevap gönderildikten sonra değiştirilemez; kapalı soruya gelen cevap reddedilir. Cevap vermeyen veya yanlış cevap veren katılımcı o sorudan 0 puan alır. Anonim veya cihaz katılımı yoktur. Katılımcı sınav aktifken istediği an katılabilir (soru açıksa hemen cevaplayabilir); sınav başına bir kez katılır ve katıldıktan sonra ayrılamaz. Katılımından önce kapanmış sorulara cevap veremez ve bu sorulardan 0 puan alır, sonraki sorulardan devam eder.
- **R-4 — Canlı izleme, puanlama ve sonuç:** Hız bonusu yoktur; her doğru cevap 1 puandır. Soru açıkken eğitmen canlı olarak katılımcı sayısını, cevap veren katılımcı sayısını ve seçenek dağılımını görür; katılımcı yalnız kendi durumunu görür, seçenek dağılımı ve doğru cevap katılımcılara soru kapanınca gösterilir. Soru kapandığında katılımcı kendi cevabını ve doğru cevabı görür, sınav sonunda kendi doğru/toplam sayısını görür. Sınav özetinde eğitmen katılımcı listesini doğru/toplam sayılarıyla görür; katılımcı yalnız kendi doğru/toplam sayısını görür. Sıralama, rozet ve rapor dışa aktarma yoktur.
- **R-5 — Yetkilendirme ve istek doğrulama:** Sınav başlatma, soru açma/kapatma, sınavı bitirme ve canlı izleme yalnız `Yönetici` ve `İSG Sorumlusu` içindir; katılma ve cevap verme yalnız `Katılımcı` rolü içindir. Diğer roller reddedilir (403), anonim istekler reddedilir (401); değiştirme ve cevap istekleri istek sahteciliğine (CSRF) karşı korunur. `Görüntüleyici` hiçbir sınav mutasyonu veya cevabı gönderemez.
- **R-6 — Kalıcılık, tutarlılık ve yeniden bağlanma:** Sınav, sınavdaki sorular ve katılımcı cevapları sunucu tarafında kalıcıdır; sunucu yeniden başlatıldığında korunur. Aynı anda iki aktif sınav oluşamaz; eşzamanlı başlatma ve yazma çakışmaları 500 yerine Türkçe kullanıcı hatasına dönüşür. Katılımcı sayfa yenilediğinde veya gerçek zamanlı bağlantı koptuğunda aktif sınavı, açık soruyu, kalan süreyi ve kendi cevap durumunu sunucudan yeniden alır; cevap vermişse aynı soruya tekrar cevap gönderemez. Eğitmen sayfası yenilendiğinde veya bağlantısı koptuğunda aktif sınav, açık soru, kalan süre ve dağılım sunucudan geri yüklenir; sınav ayrı bir iptal işlemi olmadan yalnız "Sınavı bitir" ile biter. Sayfa açıldığında aktif sınav yoksa son biten sınavın özeti, o da yoksa boş durum gösterilir.
- **R-7 — Kişisel veri ve erişim:** Katılımcı cevapları kullanıcı kimliğiyle kalıcı olarak saklanır; sınav sonucu ve cevaplar yalnız yetkili kullanıcılar ve katılımcının kendisi tarafından görülebilir. Ses veya görüntü işlenmediğinden ayrı açık rıza kaydı gerekmez; silme/anonimleştirme ve raporlama bu spec'in kapsamında değildir.

## User experience

- **Flow — `İSG Sorumlusu` / `Yönetici`:** Rol ana sayfasından **"Canlı Sınav"** bağlantısıyla yönetim ekranına girer → yükleniyor → aktif sınav yoksa "Şu anda aktif sınav yok" ve (varsa) son biten sınav özeti görür → "Yeni sınav" ile soru bankasından soru(lar) seçer ve "Sınavı başlat"a basar → aktif sınav ekranında açık soruyu, kalan süreyi, katılımcı/cevap sayılarını ve seçenek dağılımını görür → "Soruyu bitir" ile erken kapatabilir, "Sonraki soru" ile ilerler, son sorudan sonra "Sınavı bitir" ile özet ekranını açar.
- **Flow — `Katılımcı`:** Rol ana sayfasından **"Canlı Sınava Katıl"** bağlantısıyla katılım ekranına girer → aktif sınav yoksa "Şu anda aktif sınav yok" → aktif sınav varsa "Sınava katıl" → beklerken eğitmenin soru açmasını görür → açık soruda soru metni, seçenekler ve kalan süre ile bir seçenek seçip "Cevapla" → cevap sonrası "Cevabınız alındı" ve bekleme → soru kapanınca kendi cevabı ve doğru cevap → sonraki soru → sınav bitince kendi doğru/toplam sonucu.
- **States (yönetim):** yükleniyor; aktif sınav yok; yeni sınav soru seçimi ve boş seçim doğrulaması; başlatılıyor; aktif sınav sorusu açık; soru kapatıldı/doğru cevap görünür; sonraki soru yok (son soru); sınavı bitiriliyor; sınav özeti; sunucu/ağ hatası (Türkçe); yetkisiz erişim ("Yetkiniz yok").
- **States (katılımcı):** yükleniyor; aktif sınav yok; sınava katılma; bekliyor (soru henüz açılmadı); soru açık (seçenek seçili/seçilmemiş, süre dolmak üzere); cevaplanıyor; cevap alındı bekleme; süre doldu/cevap reddedildi; soru kapandı (kendi cevabı ve doğru cevap); sınav sonucu; sunucu/ağ hatası (Türkçe); yetkisiz erişim ("Yetkiniz yok").
- **Design reference:** none — the flow above is the design.
- **Accessibility:** Yönetim ekranı masaüstünde, katılımcı ekranı mobil ve web'de klavyeyle tam kullanılabilir; tüm alanlar ve seçenek grubu `fieldset`/`legend` ile etiketlidir; hatalar ve durum değişiklikleri ekran okuyucuya `alert`/`status` ile duyurulur; uzun soru metinleri ve seçenekler taşmadan sarılır; kontrast yeterlidir; dar ekranlarda yatay sayfa taşması oluşmaz.

## Constraints & out of scope

- Tüm zaman damgaları UTC saklanır; süreler saniye cinsinden tam sayıdır; soru süresi soru bankasındaki değerdir.
- **Split:** 0010 `quiz-question-bank` (shipped) + 0011 `quiz-live-questions` (bu spec) — karar kullanıcı tarafından onaylandı, 2026-12-18. Soru bankası yönetimi 0010'da kaldı; bu spec canlı akışa odaklanır.
- **Sensitive area:** `kvkk-audit` — katılımcı yanıtları kişisel veri içerir; tüm kapılar (spec onayı, plan onayı, triyaj, ship) insandadır.
- **OUT OF SCOPE:** soru bankası CRUD/Excel içe aktarma (0010), sınav raporu ve dışa aktarma (`Reporting`), kalıcı geçmiş sınav listesi/detay ekranı, signage ekranında soru gösterimi, ses/görüntü veya medya içeren sorular, kategoriler/etiketler/zorluk, hız bonusu, canlı sıralama/rozet, anonim/cihaz katılımı, sınav silme/anonimleştirme.
- Eşzamanlı yük hedefi ~60 katılımcı ve ~10 eğitmen; mevcut sıkı CSP, güvenli çıktı ve ProblemDetails kuralları geçerlidir.

## Acceptance criteria

- [x] AC-1 — `Yönetici`/`İSG Sorumlusu` soru bankasından 1–50 benzersiz soruyu seçim sırasıyla seçip canlı sınav başlatabilir; boş seçim ve sınır dışı/tekrarlı seçim Türkçe hata ile reddedilir; sınav eğitim oturumundan bağımsızdır ve tekli soru 1 soruluk sınavdır; aynı anda en fazla bir aktif sınav vardır ve eşzamanlı ikinci başlatma Türkçe kullanıcı hatası döner.
- [x] AC-2 — Eğitmen soruları sırayla açar; açık soruda katılımcı soru metnini, seçenekleri ve sunucudan gelen tam saniye kalan süreyi görür (istemci saati kaysa da); süre soru bankasındaki değerdir ve değiştirilemez; soru süre dolunca veya eğitmen erken bitirince kapanır, süre bitiminden sonra gelen cevap reddedilir; sonraki soru eğitmenle açılır ve sınav bitirilince açık soru kapanır.
- [x] AC-3 — Yalnız oturum açmış `Katılımcı` sınav aktifken istediği an katılır ve sınav başına bir kez katılır, ayrılamaz; katılımcı her soruya en fazla bir cevap verir ve cevabını değiştiremez; kapalı soruya veya katılımından önce kapanmış soruya gelen cevap reddedilir; cevap vermeyen veya yanlış cevap veren 0 puan alır.
- [x] AC-4 — Hız bonusu yoktur, her doğru cevap 1 puandır; eğitmen canlıda katılımcı sayısı, cevap veren sayısı ve seçenek dağılımını görür; katılımcı soru açıkken yalnız kendi durumunu görür, başkalarının dağılımını ve doğru cevabı görmez; soru kapanınca katılımcı kendi cevabını ve doğru cevabı, sınav sonunda kendi doğru/toplam sayısını görür; eğitmen sınav özetinde katılımcı listesini doğru/toplam sayılarıyla görür.
- [x] AC-5 — Sınavı başlatma, soru açma/kapatma, bitirme ve canlı izleme yalnız `Yönetici`/`İSG Sorumlusu` içindir; katılma ve cevap verme yalnız `Katılımcı` içindir; diğer roller 403, anonim istekler 401 döner; `Görüntüleyici` hiçbir mutasyon veya cevap gönderemez; token'sız mutasyonlar 400 döner; yönetim ekranına erişemeyen roller "Yetkiniz yok" görür.
- [x] AC-6 — Sınav, sorular ve cevaplar kalıcıdır; sunucu yeniden başlatılmasında korunur; eşzamanlı başlatma/yazma çakışmaları 500 yerine Türkçe kullanıcı hatası döner; aktif sınavdaki soru içerikleri başlatma anındaki haliyle sabit kalır.
- [x] AC-7 — Sayfa yenileme veya gerçek zamanlı bağlantı kopması sonrasında eğitmen ve katılımcı aktif sınavı, açık soruyu, kalan süreyi ve cevap durumunu sunucudan yeniden alır; eğitmen dağılımı da geri yüklenir; cevap vermiş katılımcı aynı soruya tekrar cevap gönderemez; sınav yalnız bitirme ile biter, aktif sınav yoksa son biten sınav özeti veya boş durum görünür.
- [x] AC-8 — Yönetim ekranı yükleniyor, aktif sınav yok, soru seçimi/doğrulama, başlatılıyor, açık soru, kapanmış soru/doğru cevap, sınav özeti, sunucu/ağ hatası ve "Yetkiniz yok" durumlarını Türkçe, etiketli, klavyeyle kullanılabilir ve `alert`/`status` duyurularıyla gösterir.
- [x] AC-9 — Katılımcı ekranı yükleniyor, aktif sınav yok, katılma, bekleme, açık soru, cevaplanıyor, cevap alındı, süre doldu/red, soru kapandı, sınav sonucu, hata ve "Yetkiniz yok" durumlarını Türkçe, etiketli, klavyeyle kullanılabilir ve `alert`/`status` duyurularıyla gösterir; uzun soru/seçenekler taşmadan sarılır, dar ekranda yatay taşma yoktur.
- [x] AC-10 — Cevaplar kullanıcı kimliğiyle kalıcı saklanır; katılımcı yalnız kendi cevap ve sonucunu görebilir, başka katılımcının cevabını göremez; yetkili kullanıcılar dağılım ve özeti görür; bu verilere yetkisiz veya anonim erişim reddedilir.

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
| Review findings: real / noise / deferred | 0 / 5 / 3 |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
