# Spec 0013 — training-reporting

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0013-plan.md`
- Self-critique: done

## Intent

`Yönetici` ve `İSG Sorumlusu`, toolbox/canlı eğitim oturumları bittikten sonra kimlerin katıldığını ve ne kadar süre katıldığını kalıcı olarak incelemek ve kurumsal İSG kayıtlarında kullanmak ister: hangi eğitimin ne zaman, hangi ekipmanlarla yapıldığını, her katılımcının katılım/ayrılma ve süre kaydını görmek ve oturum raporunu Excel olarak dışa aktarmak. Başarı: yetkili kullanıcı rol ana sayfasından **"Eğitim Raporları"**na girip bitmiş eğitim oturumlarını listeleyebilir, bir oturumun detayında özeti ve katılımcı bazlı süreleri görebilir, raporu Türkçe başlıklı bir `.xlsx` dosyası olarak indirebilir. Kapsam dışı: canlı eğitim oturumunun kendisi (0009), sınav raporları (0012 — ayrı kalır), eğitim içerik/slayt yayını, sıralama/rozet, anonimleştirme/silme ve signage ekranında rapor. Katılım kayıtları ad soyad gibi kişisel veriler içerdiğinden iş `kvkk-audit` hassas alanındadır.

## Requirements

- **R-1 — Rapor listesi:** Yetkili kullanıcı (`Yönetici` veya `İSG Sorumlusu`) rol ana sayfasındaki **"Eğitim Raporları"** bağlantısından rapor listesine girer. Liste yalnız **bitmiş** toolbox/canlı eğitim oturumlarını **en yeniden eskiye** (bitiş zamanı desc, başlangıç desc, oturum kimliği asc), en fazla son 100 oturum olarak gösterir; her satırda oturumun **başlığı**, başlangıç ve bitiş zamanı (`Europe/Istanbul`, `dd.MM.yyyy HH:mm`), katılımcı sayısı ve **toplam katılım süresi** bulunur. Aktif oturum listede yer almaz; oturum bittiği anda raporu listede görünür. Sayfalama, arama ve filtre yoktur.
- **R-2 — Oturum detayı:** Listeden bir oturum seçildiğinde iki bölüm görünür: (a) **Özet** — başlık, açıklama (doluysa; boşsa ekranda satır yok), ekipmanların katalog adları virgülle ayrılmış olarak, başlangıç/bitiş zamanı, katılımcı sayısı ve toplam katılım süresi; (b) **Katılımcı tablosu** — her katılımcı için katılım anındaki ad soyad anlık görüntüsü, katılım zamanı, ayrılma zamanı ve katılım süresi. Ayrılmamış katılımcının katılımı oturum bitiş anıyla kapanmış sayılır; ekranda Ayrılma Zamanı sütununda **"Oturum sonu"** yazılır ve süresi oturum bitişi − katılım anıdır. Ayrılan katılımcıda ayrılma zamanı ve süresi ayrılma − katılım anıdır. Tüm süreler (0009 kuralıyla) tam saniyeye aşağı yuvarlanmış tam sayı saniyedir ve **`X dk Y sn`** biçiminde gösterilir (ör. `12 dk 5 sn`, `0 dk 0 sn`; saate çevrilmez, dakika sınırsız). Toplam katılım süresi katılımcı sürelerinin toplamıdır; katılımcı yoksa `0 dk 0 sn`. Katılımcı tablosu Türkçe alfabeye göre ada göre A→Z sıralanır; eşitlikte önce katılan, sonra kullanıcı kimliği gelir. Katılımcı yoksa boş durum gösterilir. Negatif süre üretilmez.
- **R-3 — Excel dışa aktarma:** Kullanıcı oturum detayından o oturumun raporunu `.xlsx` dosyası olarak indirebilir. Dosya iki sayfa içerir: **Özet** (Başlık, Açıklama, Ekipmanlar, Başlangıç, Bitiş, Katılımcı Sayısı, Toplam Katılım Süresi; boş açıklama `—`) ve **Katılımcılar** (`Ad Soyad`, `Katılım Zamanı`, `Ayrılma Zamanı`, `Katılım Süresi`). Ayrılmamış katılımcının Ayrılma Zamanı hücresinde oturum bitiş zamanı yazılır. Zaman değerleri `Europe/Istanbul` saat diliminde `dd.MM.yyyy HH:mm`, süreler `X dk Y sn` metnidir. Katılımcı Sayısı sayısal hücre; serbest metin hücreleri (başlık, açıklama, ekipmanlar, ad soyad) ve zaman/süre metinleri metin olarak yazılır ve `=`, `+`, `-`, `@` ile başlayan değerler Excel'de formül olarak çalıştırılmaz. Katılımcısı olmayan bitmiş oturum da indirilebilir; Katılımcılar sayfasında yalnız başlık satırı bulunur. Dosya adında oturumun başlangıç tarih-saati yer alır (`egitim-raporu-yyyyMMdd-HHmm.xlsx`). Dışa aktarma başarısız olursa kullanıcıya Türkçe hata gösterilir; yarım veya bozuk dosya indirilmez.
- **R-4 — Yetkilendirme:** Rapor listeleme, oturum detayı görüntüleme ve Excel indirme yalnız `Yönetici` ve `İSG Sorumlusu` içindir; diğer roller (`Katılımcı`, `Görüntüleyici` dahil) reddedilir (403), anonim istekler reddedilir (401). `Katılımcı` rapor ekranına erişemez ve rapor listesini, başka katılımcıların kayıtlarını göremez; kendi kaydını canlı eğitim ekranında görmeye devam eder (0009). Rapor okuma amaçlıdır; hiçbir rapor işlemi oturum, katılım veya ekipman verisini değiştirmez.
- **R-5 — Kişisel veri ve denetim kaydı:** Raporlar katılımcı adı ve süre gibi kişisel veriler içerir. Oturum detayının görüntülenmesi ve Excel indirme işlemleri denetim kaydına (`AuditLog` / `audit_logs`, ekle-yalnızca) yazılır: aktör kullanıcı kimliği, işlem türü (`training_report_view` veya `training_report_export`), hedef türü `TrainingSession`, oturum kimliği ve UTC zaman. Denetim kaydına katılımcı adı, süre, ekipman veya diğer kişisel içerik yazılmaz; rapor listesinin görüntülenmesi loglanmaz; başarısız/reddedilen istekler (401/403/404/400) loglanmaz. Aynı detayın her yeniden yüklenmesi ayrı bir görüntüleme kaydıdır. Audit yazımı başarısız olursa sonuç dönmez (fail-closed). Silme, anonimleştirme ve saklama süresi yönetimi bu spec'in kapsamında değildir.
- **R-6 — Hata ve kenar durumları:** Var olmayan veya hâlâ aktif olan oturumun rapor detayı ve indirme isteği Türkçe **"Eğitim bulunamadı."** hatası (404) verir. GUID olmayan veya boş oturum kimliği Türkçe **"Geçersiz istek."** hatası (400) verir; bozuk veya eksik istekler Türkçe 400 döner. Sunucu/ağ hataları ekranda Türkçe mesajla gösterilir; stack veya teknik ayrıntı sızmaz. Bitmiş eğitim oturumu yoksa liste boş durumunu, detayda katılımcı yoksa katılımcı bölümü boş durumunu gösterir; özet yine görünür. Raporlar sunucu yeniden başlatmasından sonra da kalıcıdır; sayfa yenileme veya doğrudan bağlantı listeyi/detayı sunucudan yeniden yükler.

## User experience

- **Flow — `Yönetici` / `İSG Sorumlusu`:** Rol ana sayfasından **"Eğitim Raporları"** bağlantısıyla rapor listesine girer → yükleniyor → bitmiş eğitim oturumları en yeniden eskiye listelenir (yoksa "Henüz bitmiş eğitim yok") → bir oturum seçer → oturum detayında özet ve katılımcı tablosunu görür → "Excel indir"e basar → dosya indirilir veya Türkçe hata görür. Sayfa yenileme veya doğrudan bağlantı aynı listeyi/detayı sunucudan yeniden yükler.
- **States (rapor listesi):** yükleniyor; bitmiş eğitim yok ("Henüz bitmiş eğitim yok"); oturum listesi (başlık, başlangıç, bitiş, katılımcı sayısı, toplam katılım süresi); sunucu/ağ hatası (Türkçe); yetkisiz erişim ("Yetkiniz yok").
- **States (oturum detayı):** yükleniyor; özet + katılımcı tablosu; katılımcı yok (katılımcı bölümünde boş durum, özet görünür); indiriliyor; indirme hatası (Türkçe); eğitim bulunamadı/sunucu hatası (Türkçe); yetkisiz erişim ("Yetkiniz yok").
- **Design reference:** none — the flow above is the design.
- **Accessibility:** Rapor listesi ve detay masaüstünde klavyeyle tam kullanılabilir; bağlantılar/butonlar erişilebilir ad taşır; tablolar başlık hücreleriyle (`th`) yapılandırılır; yükleniyor/durum değişiklikleri ekran okuyucuya `status`, hatalar `alert` ile duyurulur; uzun başlık, açıklama ve ekipman metinleri taşmadan sarılır; dar ekranlarda yatay sayfa taşması oluşmaz.

## Constraints & out of scope

- Tüm zaman damgaları UTC saklanır; ekranda ve Excel'de `Europe/Istanbul` saat dilimiyle gösterilir; süreler 0009'daki gibi tam saniyeye aşağı yuvarlanmış tam sayı saniyedir.
- **Sensitive area:** `kvkk-audit` — raporlar katılımcı adı ve katılım kayıtları (kişisel veri) içerir; tüm kapılar (spec onayı, plan onayı, triyaj, ship) insandadır.
- **OUT OF SCOPE:** canlı eğitim oturumu akışı (0009), sınav raporları (0012 — değiştirilmez), eğitim içerik/slayt yayını, ortak "tüm raporlar" ekranı, toplu/çoklu oturum dışa aktarma, sayfalama/arama/filtre, sıralama/rozet, PDF/CSV veya e-posta ile rapor gönderme, zamanlanmış/otomatik rapor, anonimleştirme/silme/saklama süresi yönetimi, signage ekranında rapor gösterimi.
- Mevcut `audit_logs` tablosu ve append-only trigger'ı (0012) aynen kullanılır; yeni migration beklenmez. Eşzamanlı yük hedefi ~60 katılımcı ve ~10 eğitmen; mevcut sıkı CSP, güvenli çıktı ve ProblemDetails kuralları geçerlidir.

## Acceptance criteria

- [x] AC-1 — `Yönetici`/`İSG Sorumlusu` rol ana sayfasındaki "Eğitim Raporları" bağlantısıyla bitmiş eğitim oturumlarının listesine ulaşır; liste en yeniden eskiye en fazla son 100 bitmiş oturumu gösterir ve her satırda başlık, başlangıç/bitiş zamanı (`Europe/Istanbul`), katılımcı sayısı ve toplam katılım süresi (`X dk Y sn`) bulunur; aktif oturum listede yer almaz, oturum bittiği anda listede görünür; bitmiş oturum yoksa boş durum gösterilir.
- [x] AC-2 — Oturum detayı özeti (başlık, doluysa açıklama, ekipmanların katalog adları virgülle ayrılmış olarak, başlangıç/bitiş, katılımcı sayısı, toplam katılım süresi) gösterir; katılımcı yoksa katılımcı bölümü boş durum gösterirken özet görünür ve toplam süre `0 dk 0 sn`dir; boş açıklama ekranda satır olarak gösterilmez.
- [x] AC-3 — Katılımcı tablosu her katılımcı için katılım anındaki ad soyad anlık görüntüsünü, katılım zamanını, ayrılma zamanını ("Oturum sonu" ya da ayrılma zamanı) ve `X dk Y sn` biçiminde tam saniyeye aşağı yuvarlanmış katılım süresini gösterir; ayrılmamış katılımcının süresi oturum bitişi − katılım anıdır; Türk alfabesine göre ada göre A→Z sıralanır, eşitlikte önce katılan, sonra kullanıcı kimliği gelir.
- [x] AC-4 — Oturum detayından o oturumun `.xlsx` raporu indirilebilir; dosyada `Özet` ve `Katılımcılar` sayfaları, Türkçe başlıklar, `Europe/Istanbul` `dd.MM.yyyy HH:mm` zamanları, `X dk Y sn` süreleri, boş açıklamada `—`, ayrılmamış katılımcıda oturum bitiş zamanı ve dosya adında `egitim-raporu-yyyyMMdd-HHmm.xlsx` biçimi bulunur; katılımcısı olmayan oturumda Katılımcılar sayfası yalnız başlık satırıdır.
- [x] AC-5 — Excel dışa aktarmada `=`, `+`, `-`, `@` ile başlayan serbest metin hücreleri (başlık, açıklama, ekipmanlar, ad soyad) ve zaman/süre metin hücreleri Excel'de formül olarak çalıştırılmaz, metin olarak korunur; yalnız Katılımcı Sayısı sayısal hücredir; dışa aktarma başarısız olursa ekranda Türkçe hata gösterilir ve yarım/bozuk dosya indirilmez.
- [x] AC-6 — Rapor listeleme, detay görüntüleme ve indirme yalnız `Yönetici`/`İSG Sorumlusu` içindir; `Katılımcı` ve `Görüntüleyici` dahil diğer roller 403, anonim istekler 401 alır; `Katılımcı` başka katılımcıların kayıtlarını göremez; rapor ekranına erişemeyen roller "Yetkiniz yok" görür; rapor işlemleri oturum/katılım verisini değiştirmez.
- [x] AC-7 — Oturum detayının her görüntülenmesi (`training_report_view`) ve her Excel indirme (`training_report_export`) `audit_logs`'a (aktör, işlem, `TrainingSession`, oturum kimliği, UTC zaman) yazılır; denetim kaydında katılımcı adı/süre/ekipman gibi kişisel içerik bulunmaz; liste loglanmaz; başarısız istekler loglanmaz; tablo append-only (UPDATE/DELETE reddi) davranışını korur; audit yazılamazsa sonuç dönmez.
- [x] AC-8 — Var olmayan veya aktif oturum için detay ve indirme Türkçe 404 ("Eğitim bulunamadı."), GUID olmayan veya boş kimlik için Türkçe 400 ("Geçersiz istek.") döner; bozuk/eksik istekler Türkçe 400 döner; sunucu/ağ hataları ekranda Türkçe gösterilir, teknik ayrıntı sızmaz.
- [x] AC-9 — Rapor listesi ve detay ekranları yükleniyor, boş, hata, indiriliyor, indirme hatası, eğitim bulunamadı ve "Yetkiniz yok" durumlarını Türkçe, etiketli, klavyeyle kullanılabilir ve `alert`/`status` duyurularıyla gösterir; uzun başlık/açıklama/ekipman metinleri taşmadan sarılır, dar ekranda yatay taşma yoktur.
- [x] AC-10 — Rapor verisi salt-okunurdur: görüntüleme ve indirme oturumu, katılımları veya ekipmanları değiştirmez; raporlar sunucu yeniden başlatmasından sonra da kalıcıdır; sayfa yenileme veya doğrudan bağlantı listeyi/detayı sunucudan yeniden yükler.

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
| Fix rounds | 1 (`fix-1` — b5023e6) |
| Review findings: real / noise / deferred | 2 / 6 / 1 (Review 3 tur + VERIFY 2 tur; real: H-1 ekran, M-1 kayıt; defer: B-22) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
