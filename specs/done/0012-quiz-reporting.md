# Spec 0012 — quiz-reporting

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0012-plan.md`
- Self-critique: done

## Intent

`Yönetici` ve `İSG Sorumlusu`, bitmiş canlı sınavların sonucunu kalıcı olarak incelemek ve kurumsal İSG kayıtlarında kullanmak ister: hangi sınavın ne zaman, kaç soruyla ve kaç katılımcıyla yapıldığını, her katılımcının doğru/toplam sayısını ve soru bazında yanıt dağılımını görmek ve sınav raporunu Excel dosyası olarak dışa aktarmak. Başarı: yetkili kullanıcı rol ana sayfasından rapor ekranına girip geçmiş bitmiş sınavları son 100 kayıt içinde en yeniden eskiye listeleyebilir, bir sınavın detayında sınav özetini, katılımcı sonuçlarını ve soru bazlı dağılımı görebilir, raporu Türkçe başlıklı bir Excel dosyası olarak indirebilir; katılımcı yalnız kendi sonucunu canlı sınav bitişinde görmeye devam eder, başka katılımcıların verilerine erişemez. Kapsam dışı: canlı sınav akışının kendisi (0011), soru bankası yönetimi (0010), eğitim (toolbox) katılım raporu, sıralama/rozet/puan tablosu, anonimleştirme/silme ve signage ekranında rapor gösterimi. Katılımcı yanıtları kişisel veri içerdiğinden iş `kvkk-audit` hassas alanındadır.

## Requirements

- **R-1 — Rapor listesi:** Yetkili kullanıcı (`Yönetici` veya `İSG Sorumlusu`) rol ana sayfasındaki **"Sınav Raporları"** bağlantısından rapor listesine girer. Liste yalnız **bitmiş** canlı sınavları **en yeniden eskiye**, en fazla son 100 sınav olarak gösterir; her satırda sınavın başlangıç ve bitiş zamanı (fabrika saat dilimi `Europe/Istanbul`, `dd.MM.yyyy HH:mm`), soru sayısı, katılımcı sayısı ve ortalama doğru sayısı bulunur. Aktif sınav raporda listelenmez; sınav bittiği anda raporu listede görünür. Sınavın ayrı bir adı/başlığı yoktur. Sayfalama, arama ve filtre yoktur.
- **R-2 — Sınav detayı:** Listeden bir sınav seçildiğinde üç bölüm görünür: (a) **sınav özeti** — başlangıç/bitiş zamanı, soru sayısı, katılımcı sayısı, ortalama doğru sayısı; (b) **katılımcı tablosu** — her katılımcı için katılım anındaki ad soyad anlık görüntüsü, doğru cevap sayısı, toplam soru sayısı ve katılım zamanı; (c) **soru bazlı dağılım** — soru sırası, soru metni, doğru cevap harfi, her seçeneğe verilen cevap sayısı ve doğru cevap veren katılımcı sayısı. Cevap vermeyen veya katılımından önce kapanmış soruya rastlayan katılımcı o sorudan 0 puan almış sayılır. Katılımcı tablosu Türkçe alfabeye göre ada göre A→Z sıralanır; eşitlikte önce katılan üstte gelir. Puan sıralaması veya rozet yoktur.
- **R-3 — Excel dışa aktarma:** Kullanıcı sınav detayından o sınavın raporunu `.xlsx` dosyası olarak indirebilir. Dosya üç bölüm/sayfa içerir: sınav özeti, katılımcı sonuçları ve soru bazlı dağılım; başlıklar Türkçe ve anlaşılırdır. Zaman değerleri `Europe/Istanbul` saat diliminde `dd.MM.yyyy HH:mm` olarak yazılır. Ortalama doğru sayısı virgüllü iki ondalıkla (`tr-TR`, ör. `2,50`) gösterilir; katılımcı yoksa `—` yazılır. Katılımcısı olmayan bitmiş sınav da indirilebilir; katılımcı sonuçları bölümünde yalnız başlık satırı bulunur. Dosya adında sınavın başlangıç tarih-saati yer alır. Serbest metin hücreleri (ad soyad, soru metni, seçenek metinleri) metin olarak yazılır ve `=`, `+`, `-`, `@` ile başlayan değerler Excel'de formül olarak çalıştırılmaz. Dışa aktarma başarısız olursa kullanıcıya Türkçe hata gösterilir; yarım veya bozuk dosya indirilmez.
- **R-4 — Yetkilendirme:** Rapor listeleme, sınav detayı görüntüleme ve Excel indirme yalnız `Yönetici` ve `İSG Sorumlusu` içindir; diğer roller (`Katılımcı`, `Görüntüleyici` dahil) reddedilir (403), anonim istekler reddedilir (401). `Katılımcı` rapor ekranına erişemez ve rapor listesini, başka katılımcıların sonuçlarını veya dağılımı göremez; kendi doğru/toplam sonucunu yalnız canlı sınav bitişinde görmeye devam eder (0011). Rapor okuma amaçlıdır; hiçbir rapor işlemi sınav, soru veya cevap verisini değiştirmez.
- **R-5 — Kişisel veri ve denetim kaydı:** Raporlar katılımcı cevapları ve ad soyad gibi kişisel veriler içerir. Sınav detayının görüntülenmesi ve Excel indirme işlemleri denetim kaydına (`AuditLog`, değişmez/ekle-yalnızca) yazılır: aktör kullanıcı kimliği, işlem türü (görüntüleme veya indirme), sınav kimliği ve UTC zaman. Denetim kaydına cevap içeriği, seçilen seçenek veya doğru cevap yazılmaz; rapor listesinin görüntülenmesi loglanmaz. Aynı detayın her yeniden yüklenmesi ayrı bir görüntüleme kaydıdır. Rapor verileri yalnız yetkili kullanıcılar için erişilebilirdir; silme, anonimleştirme ve saklama süresi yönetimi bu spec'in kapsamında değildir.
- **R-6 — Hata ve kenar durumları:** Var olmayan sınav kimliği için rapor detayı ve indirme Türkçe "Sınav bulunamadı." hatası (404) verir. Aktif sınav rapor listesinde ve detayında yer almaz; aktif sınav için rapor isteği Türkçe hata (404) döner. Bozuk veya eksik istekler Türkçe hata (400) döner. Sunucu/ağ hataları ekranda Türkçe mesajla gösterilir; stack veya teknik ayrıntı sızmaz. Bitmiş sınav yoksa liste boş durumunu, detayda katılımcı yoksa katılımcı sonuçlarında boş durumu gösterir; soru bazlı dağılım yine görünür.

## User experience

- **Flow — `Yönetici` / `İSG Sorumlusu`:** Rol ana sayfasından **"Sınav Raporları"** bağlantısıyla rapor listesine girer → yükleniyor → bitmiş sınavlar en yeniden eskiye listelenir (yoksa "Henüz bitmiş sınav yok") → bir sınav seçer → sınav detayında özet, katılımcı tablosu ve soru bazlı dağılımı görür → "Excel indir"e basar → dosya indirilir veya Türkçe hata görür. Sayfa yenileme veya doğrudan bağlantı aynı listeyi/detayı sunucudan yeniden yükler.
- **States (rapor listesi):** yükleniyor; bitmiş sınav yok ("Henüz bitmiş sınav yok"); sınav listesi; sunucu/ağ hatası (Türkçe); yetkisiz erişim ("Yetkiniz yok").
- **States (sınav detayı):** yükleniyor; sınav özeti + katılımcı tablosu + soru bazlı dağılım; katılımcı yok (katılımcı bölümünde boş durum, dağılım görünür); indiriliyor; indirme hatası (Türkçe); sınav bulunamadı/sunucu hatası (Türkçe); yetkisiz erişim ("Yetkiniz yok").
- **Design reference:** none — the flow above is the design.
- **Accessibility:** Rapor listesi ve detay masaüstünde klavyeyle tam kullanılabilir; bağlantılar/butonlar erişilebilir ad taşır; tablolar başlık hücreleriyle (`th`) yapılandırılır; yükleniyor/durum değişiklikleri ekran okuyucuya `status`, hatalar `alert` ile duyurulur; uzun soru ve seçenek metinleri taşmadan sarılır; dar ekranlarda yatay sayfa taşması oluşmaz.

## Constraints & out of scope

- Tüm zaman damgaları UTC saklanır; ekranda ve Excel'de `Europe/Istanbul` saat dilimiyle gösterilir; süreler saniye cinsinden tam sayıdır.
- **Sensitive area:** `kvkk-audit` — raporlar katılımcı yanıtları ve ad soyad içerir; tüm kapılar (spec onayı, plan onayı, triyaj, ship) insandadır.
- **OUT OF SCOPE:** canlı sınav akışı (0011), soru bankası yönetimi/Excel içe aktarma (0010), eğitim (toolbox) katılım süresi raporu, toplu/çoklu sınav dışa aktarma, sayfalama/arama/filtre, sıralama/rozet/puan tablosu, PDF/CSV veya e-posta ile rapor gönderme, zamanlanmış/otomatik rapor, anonimleştirme/silme/saklama süresi yönetimi, signage ekranında rapor gösterimi.
- Eşzamanlı yük hedefi ~60 katılımcı ve ~10 eğitmen; mevcut sıkı CSP, güvenli çıktı ve ProblemDetails kuralları geçerlidir.

## Acceptance criteria

- [x] AC-1 — `Yönetici`/`İSG Sorumlusu` rol ana sayfasındaki "Sınav Raporları" bağlantısıyla bitmiş sınavların listesine ulaşır; liste en yeniden eskiye en fazla son 100 bitmiş sınavı gösterir ve her satırda başlangıç/bitiş zamanı (`Europe/Istanbul`), soru sayısı, katılımcı sayısı ve ortalama doğru sayısı bulunur; aktif sınav listede yer almaz, sınav bittiği anda listede görünür; bitmiş sınav yoksa boş durum gösterilir.
- [x] AC-2 — Sınav detayı sınav özetini (başlangıç/bitiş, soru ve katılımcı sayısı, ortalama doğru) ve soru bazlı dağılımı (soru sırası, metin, doğru cevap harfi, seçenek başına cevap sayısı, doğru cevap veren sayısı) gösterir; kapanmış/cevaplanmamış sorular 0 olarak yansır; katılımcı yoksa katılımcı bölümü boş durum gösterirken dağılım görünür.
- [x] AC-3 — Katılımcı tablosu her katılımcı için katılım anındaki ad soyad anlık görüntüsünü, doğru sayısını, toplam soru sayısını ve katılım zamanını gösterir; Türkçe alfabeye göre ada göre A→Z sıralanır, eşitlikte önce katılan üstte gelir; cevap vermeyen veya katılımından önce kapanmış soruya rastlayan katılımcıdan 0 puan alınmış sayılır.
- [x] AC-4 — Sınav detayından o sınavın `.xlsx` raporu indirilebilir; dosyada Türkçe başlıklı özet, katılımcı sonuçları ve soru bazlı dağılım bölümleri, `Europe/Istanbul` `dd.MM.yyyy HH:mm` zamanları, virgüllü iki ondalık ortalaması (katılımcı yoksa `—`) ve dosya adında sınav başlangıç tarih-saati bulunur; katılımcısı olmayan sınav da başlık satırıyla indirilebilir.
- [x] AC-5 — Excel dışa aktarmada `=`, `+`, `-`, `@` ile başlayan serbest metin hücreleri (ad soyad, soru metni, seçenek metinleri) Excel'de formül olarak çalıştırılmaz, metin olarak korunur; dışa aktarma başarısız olursa ekranda Türkçe hata gösterilir ve yarım/bozuk dosya indirilmez.
- [x] AC-6 — Rapor listeleme, detay görüntüleme ve indirme yalnız `Yönetici`/`İSG Sorumlusu` içindir; `Katılımcı` ve `Görüntüleyici` dahil diğer roller 403, anonim istekler 401 alır; `Katılımcı` başka katılımcıların sonuçlarını veya dağılımı göremez; rapor ekranına erişemeyen roller "Yetkiniz yok" görür.
- [x] AC-7 — Sınav detayının her görüntülenmesi ve her Excel indirme işlemi denetim kaydına (aktör, işlem türü, sınav kimliği, UTC zaman) yazılır; denetim kaydında cevap içeriği/seçilen seçenek/doğru cevap bulunmaz; liste görüntüleme loglanmaz; denetim kaydı ekle-yalnızca yapıdadır.
- [x] AC-8 — Var olmayan sınav kimliği için detay ve indirme Türkçe 404 ("Sınav bulunamadı."), aktif sınav için rapor isteği Türkçe 404 döner; bozuk/eksik istekler Türkçe 400 döner; sunucu/ağ hataları ekranda Türkçe gösterilir, teknik ayrıntı sızmaz.
- [x] AC-9 — Rapor listesi ve detay ekranları yükleniyor, boş, hata, indiriliyor, indirme hatası ve "Yetkiniz yok" durumlarını Türkçe, etiketli, klavyeyle kullanılabilir ve `alert`/`status` duyurularıyla gösterir; uzun soru/seçenek metinleri taşmadan sarılır, dar ekranda yatay taşma yoktur.
- [x] AC-10 — Rapor verisi salt-okunurdur: görüntüleme ve indirme sınavı, soruları veya cevapları değiştirmez; raporlar sunucu yeniden başlatmasından sonra da kalıcıdır; sayfa yenileme veya doğrudan bağlantı listeyi/detayı sunucudan yeniden yükler.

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
| Review findings: real / noise / deferred | 2 / 5 / 2 |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
