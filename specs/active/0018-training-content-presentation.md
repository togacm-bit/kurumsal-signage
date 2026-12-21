# Spec 0018 — training-content-presentation

- Status: Approved
- Mode: lite
- Plan: `specs/plans/0018-plan.md`
- Self-critique: done

## Intent

`İSG Sorumlusu` (ve `Yönetici`), canlı toolbox/İSG eğitimi sürerken mevcut içerik kütüphanesindeki slayt, görüntü, video, PDF, metin veya web sayfalarını eğitmen olarak adım adım sunabilsin; oturuma katılan `Katılımcı` ve dinlenme odalarındaki signage ekranları (`Görüntüleyici`) aynı anda aynı içeriği senkron izlesin. Başarı: eğitmen oturumu başlatırken seçtiği sıralı içerik listesini "İleri / Geri" ile yönetir, değişiklik birkaç saniye içinde katılımcı ve signage ekranlarında görünür, yeni içerik yükleme biçimi icat edilmez — mevcut kütüphane kullanılır. Brief Akış A'daki "içerikleri sisteme yükler, görüntülenme zamanını/hızını düzenler, eğitimde sunar" ile vizyondaki "eğitimlerin canlı olarak sunulacağı" beklentisi karşılanır; `docs/architecture.md`'de Training için yazılı olan "gerçek zamanlı slayt/içerik senkronizasyonu" bu spec ile koda kavuşur. Bilinçli olarak yapılmayanlar: yeni içerik türü/yükleme ekranı, eğitmenin canlı ses/görüntü (kamera/mikrofon) yayını, katılımcıya sunum yetkisi, oturum sırasında içerik listesini düzenleme.

## Requirements

- **R-1 — Oturum başlatırken sunum listesi seçimi:** Yetkili kullanıcı (Yönetici veya İSG Sorumlusu) eğitim oturumunu başlatırken içerik kütüphanesindeki **aktif** içeriklerden 0–50 benzersiz içeriği seçtiği sırayla sunum listesi olarak belirler. Liste boş bırakılabilir; boşken oturum bugünkü (0009) davranışıyla çalışır. Pasif, var olmayan veya yinelenen içerik seçimi ve 50'den fazla içerik Türkçe hata mesajıyla reddedilir, girilen diğer değerler korunur.
- **R-2 — Anlık görüntü ve değişmezlik:** Sunum listesi ve her içeriğin oturum başlatıldığı andaki hali (tür, başlık, gövde/adres ve medya dosyası) oturumun anlık görüntüsüdür. Kütüphanedeki sonraki düzenleme, pasifleştirme veya silme aktif oturumdaki sunumu etkilemez; medya dosyası dahil içerik oturum sonuna kadar gösterilebilir kalır. Aktif oturumun başlığı, açıklaması, ekipmanları ve sunum listesi/sırası değiştirilemez; sunum yalnız eğitmenin ilerleme komutuyla değişir. Sunum durumu (hangi içerikte olunduğu) sunucuda kalıcıdır; sunucu yeniden başlasa veya istemci bağlantısı kopup dönse kaybolmaz.
- **R-3 — Eğitmen sunum kontrolü:** Aktif oturumda sunum listesi doluysa ilk içerik (1 / N) otomatik olarak sunulmaya başlar. Eğitmen "Sonraki" ile bir sonraki içeriğe, "Önceki" ile bir öncekine geçer; sıra listenin başlangıçtaki seçim sırasıdır. İlk içerikte "Önceki" ve son içerikte "Sonraki" mevcut içeriği değiştirmez (sınırda komut etkisizdir). Eğitmen sunum panelinde o anki içeriği, türünü ve "X / N" konumunu görür. İlerletme komutları sıralı işlenir; eşzamanlı çakışmada 500 yerine Türkçe kullanıcı hatası (409) döner ve istemci güncel konumu tazeler. Sunum listesi boşsa eğitmen paneli bugünkü (0009) aktif oturum görünümündedir.
- **R-4 — Katılımcı görünürlüğü:** Sunum yalnız o aktif oturuma **katılmış** `Katılımcı` tarafından görülür. Katılmış katılımcı, kendi ekranında oturum bilgilerinin yanında o anki sunulan içeriği (başlık + türe özgü içerik) ve "X / N" konumunu görür; içeriği değiştiremez. Oturuma henüz katılmamış veya ayrılmış katılımcı sunum içeriğini göremez; katılmamış kullanıcı bugünkü katılım ekranını görür. Katılımcı ekranındaki sunum, eğitmenin ilerleme komutundan en geç **5 saniye** içinde güncellenir; yenileyen/yeniden bağlanan katılımcı güncel içeriği görür.
- **R-5 — Signage yayını:** Aktif canlı eğitimde sunum listesi doluysa signage ekranı (Görüntüleyici ve ekranı açan her kimlikli kullanıcı) eğitim yayını görünümünde o anki içeriği başlığıyla ve "X / N" konumuyla gösterir; eğitmenin ilerleme komutu en geç **5 saniye** içinde ekrana yansır. Sunum listesi boşsa veya oturumda sunum yoksa 0014'teki eğitim yayını görünümü (konu, açıklama, ekipmanlar, başlangıç zamanı) değişmeden kalır. 0014'teki öncelik sırası değişmez: anlık uyarı → aktif canlı sınav → aktif canlı eğitim → normal içerik döngüsü. Signage yayın görünümü salt-okunurdur: cevap/ilerleme kontrolü, katılımcı adı/sayısı/cevabı veya başka kişisel veri içermez; web sayfası içeriği 0006 R-3 güvenlik kurallarıyla (yalnız http/https, sandbox iframe, sıkı CSP) gösterilir. Oturum bitince signage kaldığı içerikten normal akışına döner.
- **R-6 — Yetkilendirme:** Sunum listesi seçimi ve ilerleme komutları yalnız `Yönetici` ve `İSG Sorumlusu` içindir; diğer roller reddedilir (403), kimliksiz istekler reddedilir (401), `Görüntüleyici` ve `Katılımcı` hiçbir sunum mutasyonu gönderemez. Değiştirme istekleri istek sahteciliğine (CSRF) karşı korunur. Sunum içeriğinin görünürlüğü mevcut oturum/rol sınırlarını aşmaz: katılmayan kullanıcı ve anonim istekler sunum içeriğine erişemez.
- **R-7 — Kullanıcı deneyimi ve erişilebilirlik:** Eğitmen formu ve sunum paneli masaüstünde, katılımcı ekranı mobilde düzgün okunacak biçimde (responsive) çalışır. Tüm durumlar Türkçe metinlerle gösterilir; İleri/Geri düğmeleri klavyeyle kullanılabilir, etiketlidir ve sınırda devre dışıdır; hatalar ekran okuyucuya `alert` ile duyurulur, içerik değişimi ve durum bilgisi `status` ile bildirilir. Metin/slayt, görüntü, video, PDF ve web sayfası içerikleri signage ekranındaki (0006) sunum biçimleriyle tutarlı gösterilir; video oynatılmaya çalışılır, tarayıcı otomatik oynatmayı engellerse oynatıcı kontrolleriyle gösterilir.
- **R-8 — Kişisel veri ve günlük:** Bu akış sunum içeriği (kişisel veri içermeyen kurumsal içerik) gösterir; yeni kişisel veri toplamaz, `ConsentLog`/`AuditLog`'a yazmaz, mevcut eğitim raporu ve katılım kayıtlarının davranışını değiştirmez. Katılımcı yalnız kendi görmesi gerekeni görür.

## User experience

- **Flow (İSG Sorumlusu / Yönetici):** Rol ana sayfasından **"Canlı Eğitim"** ekranına girer → aktif oturum yoksa bugünkü formda konu, açıklama ve ekipmanları girer, ek olarak içerik kütüphanesinden istediği aktif içerikleri tıkladığı sırayla seçer (seçim listesi sıralı ve kaldırılabilir görünür; boş bırakılabilir) → "Eğitimi başlat"a basar → aktif oturum panelinde sunum kartı görünür: o anki içerik önizlemesi, "X / N" ve "Önceki" / "Sonraki" düğmeleri → ilerledikçe içerik değişir → "Eğitimi bitir"e basar → bitmiş oturum özeti bugünkü gibi görünür.
- **Flow (Katılımcı):** Canlı Eğitim sayfasında aktif oturumu görür → "Eğitime katıl"a basar → katıldıktan sonra oturum bilgileriyle birlikte o anki sunulan içerik ve "X / N" görünür → eğitmen ilerledikçe kendi müdahalesi olmadan içerik değişir → ayrılırsa veya oturum biterse sunum kaybolur ve bugünkü durum ("Ayrıldınız" / "Eğitim sona erdi") görünür.
- **Flow (Signage / Görüntüleyici):** Eğitim yayını sırasında orta alanda o anki içerik başlık + içerik + "X / N" ile görünür; içeriği değiştirmek için hiçbir kontrol yoktur; oturum bitince normal içerik döngüsüne dönülür.
- **States:** Eğitmen ekranı: yükleniyor; aktif oturum yok (içerik seçimi boş / seçili / seçim hatası); başlatılıyor; aktif oturum sunum listesi dolu (ilk / orta / son içerik); aktif oturum sunum listesi boş (bugünkü görünüm); ilerletme bekleme/hata (Türkçe mesaj, içerik konumu korunur); bitiriliyor; bitmiş özet; sunucu/ağ hatası; yetkisiz erişim ("Yetkiniz yok"). Katılımcı ekranı: yükleniyor; aktif eğitim yok; aktif oturum — katılmadı (içerik gizli); katıldı — sunumsuz; katıldı — sunumlu (içerik türüne göre metin/slayt, görüntü, video, PDF, web sayfası); ayrıldı; oturum sona erdi; sunucu/ağ hatası. Signage ekranı: sunumlu eğitim yayını (her içerik türü); sunumsuz eğitim yayını; yayın bitişi/normal döngü; sınav/uyarı önceliği bugünkü gibi.
- **Design reference:** none — the flow above is the design.
- **Accessibility:** Eğitmen içerik seçimi ve İleri/Geri klavyeyle tam kullanılabilir, tüm alanlar etiketlidir, seçim sırası ekranda metinle de belirtilir ("2 / 5 seçildi"), hata mesajları `alert`, içerik değişimi `status` ile duyurulur; güncellenen içerik başlığı odak kaybı yaratmadan okunabilir; kontrast yeterlidir. Katılımcı ekranı dar ekranlarda taşmadan okunur.

## Constraints & out of scope

- Tüm zaman damgaları UTC saklanır; canlı güncellemeler mevcut SignalR altyapısıyla en geç 5 saniyede yansır, hedef yük ~60 online katılımcı ve ~10 signage ekranıdır. Mevcut sıkı CSP, güvenli çıktı, ProblemDetails ve dosya güvenliği kuralları geçerlidir. Sunum içerikleri yalnız mevcut içerik kütüphanesinden gelir; yeni dosya yükleme akışı eklenmez. Bu spec yeni bir kişisel veri işlemez.
- **OUT OF SCOPE:** yeni içerik türü, içerik yükleme/düzenleme ekranı değişikliği, eğitmenin canlı kamera/mikrofon/ses-görüntü yayını ve `ConsentLog` kapısı, oturum sırasında sunum listesini ekleme/çıkarma/sıralama, sunumda otomatik ilerleme veya süre sayacı, eğitmenin canlı soru/sınav akışını değiştirme (0011 ayrı kalır), sunum anlık görüntüsünün raporlara/dışa aktarmaya eklenmesi, içerik kütüphanesi filtre/arama/paylaşılan klasörler, katılımcı ekranında içerik indirme veya not alma, eğitmen için çoklu cihaz senkron kontrolü, geçmiş oturum sunumunu tekrar oynatma, 0006/0009/0011/0014'ün mevcut davranışlarını değiştirmek.

## Acceptance criteria

- [ ] AC-1 — `Yönetici` ve `İSG Sorumlusu` oturum başlatırken 0–50 benzersiz **aktif** içerikten sıralı sunum listesi seçebilir; seçim sırası korunur, liste boş bırakıldığında oturum 0009 davranışıyla çalışır; pasif/var olmayan/yinelenen içerik ve 50 üstü seçim Türkçe hata mesajıyla reddedilir ve girilen diğer değerler korunur.
- [ ] AC-2 — Sunum listesi oturum başlatıldığı andaki içeriklerin anlık görüntüsüdür: kütüphanede sonradan yapılan düzenleme, pasifleştirme veya silme aktif oturumdaki sunumu değiştirmez; aktif oturumda sunum listesi/sırası değiştirilemez; sunum konumu sunucu yeniden başlatması ve istemci yeniden bağlanmasında korunur.
- [ ] AC-3 — Sunum listesi dolu oturum başladığında ilk içerik sunulmaya başlar; eğitmen "Sonraki"/"Önceki" ile sırayla ilerler/geri döner; ilk içerikte geri, son içerikte ileri komutu mevcut içeriği değiştirmez; eğitmen paneli o anki içeriği, türünü ve "X / N" konumunu gösterir.
- [ ] AC-4 — Oturuma katılmış `Katılımcı` kendi ekranında o anki sunum içeriğini (başlık + türe özgü içerik) ve "X / N" konumunu görür ve eğitmenin ilerleme komutundan en geç 5 saniye içinde güncellenir; katılmamış veya ayrılmış katılımcı sunum içeriğini göremez; katılımcı içeriği değiştiremez.
- [ ] AC-5 — Signage ekranı eğitim yayını sırasında sunum doluysa o anki içeriği başlık ve "X / N" ile en geç 5 saniye içinde gösterir; boşsa 0014 eğitim görünümü değişmeden kalır; anlık uyarı ve canlı sınav önceliği değişmez; yayın salt-okunurdur, kişisel veri içermez, web sayfası 0006 R-3 sandbox/http(s) kurallarıyla gösterilir; oturum bitince normal döngüye dönülür.
- [ ] AC-6 — Sunum listesi seçimi ve ilerleme komutları yalnız `Yönetici` ve `İSG Sorumlusu` içindir (diğer roller 403, anonim 401, `Görüntüleyici`/`Katılımcı` mutasyon gönderemez); mutasyonlar CSRF korumalıdır; sunum içeriğine erişim mevcut oturum/rol sınırlarını aşmaz.
- [ ] AC-7 — Eğitmen ekranı (içerik seçimi boş/seçili/hatalı, sunumlu ilk/orta/son içerik, sunumsuz aktif oturum, ilerletme hatası, bitmiş özet, yükleniyor, sunucu hatası, yetkisiz erişim) ve katılımcı ekranı (katılmadı, katıldı sunumsuz/sunumlu, tüm içerik türleri, ayrıldı, oturum sona erdi, yükleniyor, hata) tüm durumları Türkçe, etiketli, klavye/ekran okuyucu erişilebilir ve mobil uyumlu biçimde gösterir; hatalar `alert`, durum/içerik değişimi `status` ile duyurulur.
- [ ] AC-8 — Bu akış `ConsentLog`/`AuditLog`'a yazmaz, yeni kişisel veri toplamaz ve mevcut eğitim raporu/katılım kayıtları (0013) ile sınav/signage davranışlarını değiştirmez; ilgili mevcut testler regresyonsuz geçer.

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
