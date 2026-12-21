# Spec 0017 — consent-log

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0017-plan.md`
- Self-critique: done

## Intent

Ses veya görüntü işlenecek akışlardan önce kullanıcıdan açık KVKK rızası alınması ve bunun değişmez bir kayda (`ConsentLog`) yazılması gerekiyor (brief vizyon + BR-6: "Ses veya görüntü işlenecek her akış öncesinde kullanıcıdan açık rıza alınır ve `ConsentLog` olarak kaydedilir; rıza olmadan medya işlenemez"). Bugün uygulamada ses/görüntü iletimi yok ve `ConsentLog` kaydı hiç tutulmuyor. Başarı: kimlik doğrulanmış personel kullanıcıları (`Yönetici`, `İSG Sorumlusu`, `Katılımcı`) **"Açık Rıza"** ekranında iki rıza türüne ait sürümlü Türkçe metni okur, Ses ve Görüntü rızasını ayrı ayrı verir ya da geri çeker; her ver/geri çek olayı ekle-yalnızca `ConsentLog`'a yazılır, kullanıcı güncel durumunu görür; `Yönetici` **"Rıza Kayıtları"** ekranında tüm personel kullanıcılarının güncel rıza durumlarını salt-okunur inceler. Bu spec'te bilinçli olarak yapılmayanlar: gerçek ses/görüntü iletimi (kamera/mikrofon/SFU), medya akışlarına rıza kapısı ekleme, rıza metni yönetimi, dışa aktarma, kayıt silme/anonimleştirme.

## Requirements

- **R-1 — Erişim ve roller:** Açık Rıza ekranı ve rıza verme/geri çekme işlemleri yalnız kimlik doğrulanmış `Yönetici`, `İSG Sorumlusu` ve `Katılımcı` rollerine açıktır; `Görüntüleyici` reddedilir (403), anonim istekler reddedilir (401). Rıza Kayıtları ekranı ve okuma ucu yalnız `Yönetici` içindir; diğer roller 403, anonim istekler 401 alır. Rol ana sayfasındaki **"Açık Rıza"** bağlantısı üç personel rolüne, **"Rıza Kayıtları"** bağlantısı yalnız `Yönetici`'ye görünür; yetkisiz rol doğrudan bağlantıyla gelirse "Yetkiniz yok" durumunu görür. Yeni rol veya yetki tanımı yapılmaz.
- **R-2 — Rıza türleri ve sürümlü metin:** Ayrı iki rıza türü vardır: **Ses** ve **Görüntü**; bağımsız verilir ve bağımsız geri çekilir, biri diğerini etkilemez. Her tür için uygulamada tanımlı, sürüm etiketli (başlangıçta `v1`) sabit Türkçe aydınlatma metni vardır; metin ve sürüm etiketi Açık Rıza ekranında, o tür için rıza verilmeden önce okunabilir biçimde gösterilir. Rıza metni düzenleme/yönetim ekranı yoktur.
- **R-3 — Rıza verme ve geri çekme:** Kullanıcı yalnız kendi rızasını yönetir ve her tür için güncel durumunu görür: **Verildi** (verildi ve geri çekilmedi), **Verilmedi** (hiç rıza verilmedi) veya **Geri çekildi** (verildikten sonra geri çekildi). Durum "Verildi" değilken o tür için **Rıza ver** düğmesi, "Verildi" iken **Geri çek** düğmesi sunulur. Rıza verme ve geri çekme birer mutasyondur ve CSRF korumalıdır. Durumu değiştirmeyen tekrar (zaten verilmiş bir tür için yeniden verme veya hiç verilmemiş ya da zaten geri çekilmiş bir tür için geri çekme) **no-op**'tur: yeni kayıt yazılmaz, güncel durum döner. Rıza veren türün durumu anında güncellenir ve kalıcıdır; yenileme veya sunucu yeniden başlatması sonrası korunur. Eşzamanlı isteklerde son durum yazılan son olayla tutarlıdır; yarış 500 veya tutarsız durum üretmez.
- **R-4 — `ConsentLog` ekle-yalnızca kaydı:** Durumu değiştiren her rıza verme (`granted`) ve geri çekme (`withdrawn`) olayı `ConsentLog`'a ayrı, değişmez bir kayıt olarak yazılır. Kayıt yalnız şu alanları taşır: kullanıcı kimliği, rıza türü (Ses/Görüntü), olay (verildi/geri çekildi), rıza metni sürümü ve UTC zaman. Kayıtlar ekle-yalnızca yapıdadır; hiçbir rol güncelleyemez veya silemez (veritabanı seviyesinde engellenir) ve güncelleme/silme ucu yoktur. Bir kullanıcının bir türdeki güncel durumu o kullanıcı ve tür için **en son olaydan** türetilir (zaman azalan; eşitlikte kayıt kimliği azalan); olayı olmayan tür "Verilmedi"dir.
- **R-5 — Veri minimizasyonu ve yan etkisizlik:** Rıza kayıtlarında ve API yanıtlarında yalnız R-4'teki alanlar ve türetilmiş güncel durum bulunur; IP adresi, tarayıcı/cihaz bilgisi, serbest metin veya ses/görüntü içeriği saklanmaz ve döndürülmez. Rıza verme/geri çekme işlemleri yalnız `ConsentLog`'a yazılır, `AuditLog`'a ayrıca yazılmaz; Açık Rıza ve Rıza Kayıtları ekranlarını görüntüleme hiçbir kayda yazmaz ve veri değiştirmez. Mevcut eğitim, sınav, signage, rapor ve denetim logu akışları değişmez; rıza durumu bu akışlara katılmaz ve giriş/kullanım için rıza ön koşul değildir.
- **R-6 — Yönetici Rıza Kayıtları görünümü:** `Yönetici`, rol ana sayfasındaki **"Rıza Kayıtları"** bağlantısıyla salt-okunur bir listeye girer. Liste tüm personel kullanıcılarını (`Yönetici`, `İSG Sorumlusu`, `Katılımcı`; `Görüntüleyici` cihaz hesapları hariç) her iki rıza türü için birer satır olarak gösterir; pasifleştirilmiş kullanıcılar da adıyla listelenir. Her satırda **kullanıcı** (görünen ad + kullanıcı adı; kullanıcı kaydı bulunamazsa yalnız kimlik), **tür** ("Ses"/"Görüntü"), **güncel durum** ("Verildi"/"Verilmedi"/"Geri çekildi") ve **son olay zamanı** (`Europe/Istanbul`, `dd.MM.yyyy HH:mm`; hiç olay yoksa "—") görünür. Sıralama kullanıcı adı A→Z, aynı kullanıcıda Ses → Görüntü'dür. Listede filtre, sayfalama ve dışa aktarma/indirme kontrolü yoktur; hiç personel kullanıcısı yoksa "Henüz rıza kaydı yok." gösterilir.
- **R-7 — Hata ve bozuk istekler:** Bilinmeyen rıza türü/olay değeri veya bozuk gövde Türkçe 400 ve ProblemDetails ile reddedilir; teknik ayrıntı sızmaz. Sunucu/ağ hataları ekranda Türkçe mesajla (`alert`) gösterilir, stack veya teknik ayrıntı sızmaz; başarısız işlemde kullanıcının gördüğü mevcut durum korunur. Yükleme durumu `status` ile "Yükleniyor..." olarak duyurulur; işlem başarısı Türkçe `status` ile duyurulur.

## User experience

- **Flow — Personel kullanıcısı (`Yönetici`, `İSG Sorumlusu`, `Katılımcı`):** Rol ana sayfası → **"Açık Rıza"** → yükleniyor → her tür için başlık, sürüm etiketli Türkçe metin ve güncel durum (Verildi/Verilmedi/Geri çekildi) → **Rıza ver** veya **Geri çek** → başarı geri bildirimi (`status`) ve güncel durumun yenilenmesi → sayfadan çıkış. Yetkisiz rol doğrudan bağlantıyla gelirse "Yetkiniz yok".
- **Flow — `Yönetici`:** Rol ana sayfası → **"Rıza Kayıtları"** → yükleniyor → kullanıcı/tür/durum/son olay zamanı tablosu → sayfadan çıkış.
- **States (Açık Rıza ekranı):** yükleniyor · form (tür başına Verildi, Verilmedi veya Geri çekildi) · işlem sürerken düğme devre dışı · başarı (Türkçe `status`) · hata (Türkçe `alert`, mevcut durum korunur) · yetkisiz erişim ("Yetkiniz yok").
- **States (Rıza Kayıtları ekranı):** yükleniyor · tablo (satırlarla) · hiç personel kullanıcısı yok ("Henüz rıza kaydı yok.") · hata (Türkçe `alert`) · yetkisiz erişim ("Yetkiniz yok").
- **Design reference:** none — the flow above is the design (mevcut yönetim formu ve tablo deseni).
- **Accessibility:** Düğmeler görünür etiketli ve klavyeyle kullanılabilirdir; rıza metni ve sürüm etiketi okunur biçimde görünür; durum güncellemeleri ve başarı `status`, hatalar `alert` ile duyurulur; tablo başlıklarıyla (`th`) yapılandırılır; uzun kullanıcı adı metinleri taşmadan sarılır ve 390 px genişlikte yatay sayfa taşması oluşmaz.

## Constraints & out of scope

- **Sensitive area: kvkk-audit** — rıza kayıtları kullanıcı kimliği ve açık rıza durumu içeren kişisel verilerdir; `ConsentLog`/`AuditLog` ekle-yalnızca kurallarına ve minimum veri ilkesine uyulur. Bu nedenle spec onayı, plan onayı, triyaj ve ship dahil tüm kapılar insandadır.
- Tüm zamanlar UTC saklanır, ekranda `Europe/Istanbul` ve `dd.MM.yyyy HH:mm` biçiminde gösterilir. Mevcut sıkı CSP, güvenli çıktı ve ProblemDetails kuralları geçerlidir.
- **Split:** tek kullanıcı yeteneği (açık rıza verme/geri çekme + yönetici rıza durumu listesi), 10 kabul kriteri — bölünmeye gerek yok.
- **OUT OF SCOPE:** gerçek ses/görüntü iletimi (kamera, mikrofon, medya sunucusu/SFU/TURN), medya veya eğitim/sınav akışlarına rıza ön koşulu ekleme, rıza metni düzenleme/yönetim ekranı veya çoklu dil, rıza geçmişinin kullanıcı/yönetici tarafından ayrıntılı listelenmesi (ayrı olay dökümü ekranı), filtre/sayfalama/arama, dışa aktarma (Excel/CSV/PDF), kayıt silme/anonimleştirme/saklama süresi yönetimi, uyarı/e-posta/bildirim, vekâleten (başkası adına) rıza, cihaz başına rıza, rıza işlemlerinin `AuditLog`'a yazılması.

## Acceptance criteria

- [ ] AC-1 — Açık Rıza ekranı ve rıza verme/geri çekme uçları `Yönetici`, `İSG Sorumlusu` ve `Katılımcı` için çalışır; `Görüntüleyici` 403, anonim istekler 401 alır; Rıza Kayıtları ekranı ve okuma ucu yalnız `Yönetici`'ye açıktır (diğer roller 403, anonim 401). Rol ana sayfasında "Açık Rıza" bağlantısı üç personel rolüne, "Rıza Kayıtları" yalnız `Yönetici`'ye görünür; yetkisiz doğrudan bağlantıda "Yetkiniz yok" gösterilir.
- [ ] AC-2 — İki rıza türü (Ses ve Görüntü) vardır; bağımsız verilir ve geri çekilir, biri diğerini etkilemez. Her türün sürüm etiketli sabit Türkçe aydınlatma metni Açık Rıza ekranında görünür; rıza metni düzenleme ekranı yoktur.
- [ ] AC-3 — Kullanıcı her tür için kendi güncel durumunu (Verildi / Verilmedi / Geri çekildi) görür ve yalnız kendi rızasını yönetir; "Verildi" değilken Rıza ver, "Verildi" iken Geri çek düğmesi sunulur; işlem sonrası durum güncellenir, kalıcıdır (yenileme ve sunucu yeniden başlatması sonrası korunur) ve eşzamanlı isteklerde tutarlı kalır.
- [ ] AC-4 — Durumu değiştiren her rıza verme ve geri çekme olayı `ConsentLog`'a ayrı bir ekle-yalnızca kayıt yazar (kullanıcı kimliği, tür, olay, metin sürümü, UTC zaman); kayıtlar güncellenemez/silinemez (veritabanı seviyesinde engellenir, güncelleme/silme ucu yoktur); güncel durum o kullanıcı ve tür için en son olaydan türetilir (olay yoksa Verilmedi).
- [ ] AC-5 — Durumu değiştirmeyen tekrar (zaten verilmiş tür için yeniden verme; hiç verilmemiş veya zaten geri çekilmiş tür için geri çekme) no-op'tur: yeni `ConsentLog` kaydı yazılmaz, güncel durum döner.
- [ ] AC-6 — Rıza verme ve geri çekme mutasyonları CSRF korumalıdır; bilinmeyen tür/olay veya bozuk gövde Türkçe 400 ProblemDetails döner ve teknik ayrıntı sızdırmaz. Sunucu/ağ hataları ekranda Türkçe `alert` ile gösterilir ve mevcut durum korunur; başarılı işlem Türkçe `status` ile duyurulur.
- [ ] AC-7 — `Yönetici` Rıza Kayıtları ekranında tüm personel kullanıcılarını (`Görüntüleyici` hariç; pasifleştirilmiş kullanıcılar adıyla, kaydı bulunamayanlar yalnız kimlikle) her tür için satır olarak görür: kullanıcı (görünen ad + kullanıcı adı), tür (Ses/Görüntü), güncel durum (Verildi/Verilmedi/Geri çekildi), son olay zamanı (`Europe/Istanbul`, `dd.MM.yyyy HH:mm`; olay yoksa "—"); sıralama kullanıcı adı A→Z, aynı kullanıcıda Ses → Görüntü; filtre, sayfalama ve dışa aktarma kontrolü yoktur.
- [ ] AC-8 — Veri minimizasyonu ve yan etkisizlik: kayıtlarda ve API yanıtlarında yalnız rıza alanları ve güncel durum bulunur (IP, tarayıcı, serbest metin, ses/görüntü içeriği yok); rıza işlemleri `AuditLog`'a yazmaz; ekran görüntüleme hiçbir kayda yazmaz ve veri değiştirmez; mevcut eğitim, sınav, signage, rapor ve denetim akışları değişmez, rıza bu akışlara ön koşul değildir.
- [ ] AC-9 — Boş, yükleme, hata ve yetki durumları: yükleme `status` ile "Yükleniyor..."; Rıza Kayıtları'nda hiç personel kullanıcısı yoksa "Henüz rıza kaydı yok."; yetkisiz erişimde "Yetkiniz yok"; sunucu hatasında Türkçe `alert`; işlem sürerken düğme devre dışı.
- [ ] AC-10 — Erişilebilirlik ve dar ekran: düğmeler etiketli ve klavyeyle kullanılabilir; rıza metni ve sürüm etiketi görünür; başarı/durum `status`, hata `alert` ile duyurulur; tablo başlık hücreleriyle (`th`) yapılandırılır; uzun kullanıcı adı metinleri sarmalanır ve 390 px genişlikte yatay sayfa taşması oluşmaz.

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
