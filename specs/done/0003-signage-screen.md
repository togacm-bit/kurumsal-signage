# Spec 0003 — signage-screen

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0003-plan.md`
- Self-critique: done

## Intent

Fabrikadaki dinlenme odası TV/ekranlarına yayın yapacak **Görüntüleyici** deneyimini kurmak istiyoruz: ekran kenar alanında **Kazasız Gün Sayacı**, **saat** ve hava durumu yer tahsisini barındıran, yatay ve dikey yönlendirmeyi destekleyen salt-okunur bir signage ekranı (BR-3). Kazasız gün sayacı, `İSG Sorumlusu`'nun kaydettiği kaza tarihlerinden (kaza yoksa başlangıç gününden) `Europe/Istanbul` takvim gününe göre sunucu tarafında hesaplanır. Başarı: bir Görüntüleyici cihazı hesabıyla girdiğinde doğru sayacı ve saati gösteren, hiçbir mutasyon gönderemeyen ekrana düşer; `İSG Sorumlusu` sayacı yönetebilir. **Kapsam dışı:** içerik yükleme/oynatma (BR-4), hava durumu dış servis entegrasyonu, canlı eğitim/soru yayını, anlık uyarı gönderimi, cihaz eşleme mekanizması.

## Requirements

- **R-1 — Görüntüleyici ekranı:** `Görüntüleyici` rolündeki kullanıcı giriş yaptığında signage ekranına yönlendirilir. Ekran üç bölgeden oluşur: kenar alan (Kazasız Gün Sayacı, saat, hava durumu yer tahsisi), orta alan (bilgi metni paneli). Ekran yatay ve dikey yönlendirmede okunabilir yerleşim sunar.
- **R-2 — Sayaç hesabı:** Sayaç, en son kayıtlı kaza tarihinden bu yana geçen tam takvim gün sayısıdır; kaza kaydı yoksa kayıtlı başlangıç gününden sayar. Hesap sunucu tarafında, `Europe/Istanbul` takvim gününe göre yapılır; saat dilimi kaymalarından etkilenmez. Başlangıç günü olarak bugün verildiğinde sayaç 0 gösterir.
- **R-3 — Kaza kayıtları:** Kaza kaydı bir tarih ve opsiyonel kısa açıklamadan oluşur. Kayıt listesi **append-only**'dir: hiçbir rol silemez veya düzenleyemez. Kayıt eklemek ve kayıt listesini görüntülemek yalnızca `İSG Sorumlusu` ve `Yönetici` yapabilir.
- **R-4 — Başlangıç günü:** Sayaç için tek bir başlangıç günü tanımlanır; `İSG Sorumlusu` ve `Yönetici` ayarlayabilir. Başlangıç günü ve hiçbir kaza kaydı yokken ekran sayaç alanında açık bir "sayaç yapılandırılmadı" durumu gösterir; başlangıç günü girildiğinde sayaç görünür.
- **R-5 — Geçerlilik:** Gelecek tarihli kaza kaydı veya başlangıç günü reddedilir ve kullanıcıya Türkçe bir hata mesajı gösterilir.
- **R-6 — Saat:** Ekrandaki saat `Europe/Istanbul` yerel saatinde gösterilir.
- **R-7 — Bilgi metni:** Orta alandaki bilgi metnini `İSG Sorumlusu` ve `Yönetici` düzenleyebilir; `Görüntüleyici` yalnızca görüntüler. Boş metin geçerli bir durumdur: orta alan boş kalır, uydurma varsayılan metin gösterilmez.
- **R-8 — Hava durumu yer tahsisi:** Kenar alan hava durumu widget'ı için yer tahsis eder; hava durumu verisi yoksa widget gösterilmez ve yer kaplamaz.
- **R-9 — Canlılık:** Açık kalan ekran, yeni takvim günü başladığında sayacı kendiliğinden yeniler; veri alınamadığında sessiz boş ekran yerine açık bir hata durumu gösterir.
- **R-10 — Salt-okunur cihaz:** `Görüntüleyici` oturumu signage deneyiminden hiçbir mutasyon gönderemez (BR-2).

## User experience

- **Flow (Görüntüleyici):** Cihaz, mevcut `Görüntüleyici` hesabıyla giriş yapar (0002 akışı) → otomatik signage ekranına düşer → ekran sayaç, saat ve bilgi metnini gösterir. Çıkış dışında hiçbir etkileşim gerektirmez.
- **Flow (İSG Sorumlusu / Yönetici):** Yönetim arayüzünden kaza kaydı ekler, başlangıç gününü ayarlar, bilgi metnini düzenler → değişiklik signage ekranına yansır.
- **States:** yükleme; normal; "sayaç yapılandırılmadı" (başlangıç günü ve kaza yokken); veri alınamadı (hata); hava durumu yok (widget gizli); yetkisiz erişim (Görüntüleyici/Katılımcı yönetim uçlarında).
- **Design reference:** none — the flow above is the design.
- **Accessibility:** TV ekranı birincil hedef; klavye yolu gerekmez. Yönetim arayüzü klavye ile operasyonel, alanlar etiketli, kontrast beklenesi.

## Constraints & out of scope

- Tüm zamanlar UTC saklanır; hesap ve gösterim `Europe/Istanbul` baz alınır (domain invariant).
- **OUT OF SCOPE:** içerik yükleme/oynatma ve gösterim süresi yönetimi (BR-4), hava durumu dış servis entegrasyonu ve periyodik önbellek (BR-7), canlı eğitim/soru yayını, anlık uyarı, cihaz eşleme/kimlik mekanizması, katılım raporları.
- Split: proposed 0003 kazasız gün çekirdeği (kayıt + yönetim) + 0004 signage ekranı; kept as one — togacm-bit, 2026-12-15 (temel tutarlılık; ekran sayaçsız anlamsız — 0002'deki tek-spec kararına benzer).
- Sensitive area: none (auth-rbac ve kvkk-audit alanlarına dokunulmuyor; kaza kaydında kişi verisi tutulmuyor — yalnız tarih ve serbest metin).

## Acceptance criteria

- [x] AC-1 — `Görüntüleyici` rolü giriş yaptığında signage ekranına yönlendirilir; ekran kenar alanında kazasız gün sayacını ve saati, orta alanda bilgi metnini gösterir.
- [x] AC-2 — Sayaç, en son kaza kaydından (kaza yoksa başlangıç gününden) geçen tam takvim günü sayısını `Europe/Istanbul` takvimine göre gösterir; hesap sunucudan gelir; bugün verilen başlangıç günü sayaçta 0 gösterir.
- [x] AC-3 — Aynı takvim günü içinde sayaç değeri değişmez; açık kalan ekran yeni takvim günü başladığında sayacı kendiliğinden yeniler.
- [x] AC-4 — Kaza kaydı eklemek yalnızca `İSG Sorumlusu` ve `Yönetici` tarafından yapılabilir; `Görüntüleyici` ve `Katılımcı` reddedilir ve reddin mesajı kayıt varlığını sızdırmaz.
- [x] AC-5 — Kaza kayıtları silinemez ve düzenlenemez; denemeler reddedilir.
- [x] AC-6 — Gelecek tarihli kaza kaydı veya başlangıç günü reddedilir ve Türkçe hata mesajı gösterilir.
- [x] AC-7 — Başlangıç günü ve kaza kaydı yokken ekran "sayaç yapılandırılmadı" durumunu gösterir; başlangıç günü girildiğinde sayaç görünür olur.
- [x] AC-8 — Ekrandaki saat `Europe/Istanbul` yerel saatinde gösterilir.
- [x] AC-9 — Ekran yatay ve dikey yönlendirmede okunabilir yerleşim sunar; her iki yön de bileşen görünürlüğü testleriyle ve ship galerisi ekran görüntüleriyle kanıtlanır.
- [x] AC-10 — Bilgi metnini yalnızca `İSG Sorumlusu` ve `Yönetici` düzenleyebilir; `Görüntüleyici` düzenleyemez. Boş metin kaydedilebilir ve orta alan o zaman boş kalır.
- [x] AC-11 — Hava durumu verisi yokken hava widget'ı gösterilmez ve yer kaplamaz.
- [x] AC-12 — Sayaç/panel verisi alınamadığında ekran açık bir hata durumu gösterir; sessiz boş ekran olmaz.
- [x] AC-13 — `Görüntüleyici` oturumu signage deneyimi altında hiçbir mutasyon gönderemez.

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
| Fix rounds | 2 |
| Review findings: real / noise / deferred | 9 / 2 / 0 |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 |
