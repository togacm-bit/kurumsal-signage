# Spec 0002 — identity-rbac

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0002-plan.md`
- Self-critique: done

## Intent

Yönetici, tesisin kendi sunucusunda çalışan sistemde yerel kullanıcı adı ve parola ile giriş yapabilsin; her kullanıcı dört sabit rolden birine (`Yönetici`, `İSG Sorumlusu`, `Görüntüleyici`, `Katılımcı`) atanmış olsun. Başarı, doğru kullanıcının rolüne uygun ekranı görmesi ve yetkisi olmayan hiçbir işlemi hiçbir yoldan yapamamasıdır; özellikle `Görüntüleyici` hiçbir mutasyon veya soru yanıtı gönderemez. Bu spec yalnızca kimlik ve yetki temelini kurar; SSO/AD, self-registration, eğitim oturumları, KVKK onayı ve denetim logu bilinçli olarak kapsam dışıdır. Parolalar geri döndürülemez biçimde saklanır ve giriş hataları kullanıcı varlığını sızdırmaz.

## Requirements

- **R-1 — Giriş:** Kullanıcı, kullanıcı adı ve parola ile giriş yapar. Doğru bilgilerle giriş yapan kullanıcı rolüne uygun ana ekrana yönlendirilir. Hatalı girişte kullanıcı adının var olup olmadığını sızdırmayan tek tip Türkçe hata gösterilir. Kullanıcı adı büyük/küçük harf farkı gözetmeden eşleşir ve küçük harfe normalize edilerek benzersiz tutulur; parola büyük/küçük harfe duyarlıdır.
- **R-2 — Parola güvenliği:** Parolalar geri döndürülemez biçimde saklanır; hiçbir ekran, kayıt veya yanıt parolayı geri göstermez. Parola en az 8 karakterdir; kurala uymayan yeni parola Türkçe hata ile reddedilir.
- **R-3 — Kilitlenme:** Aynı hesapta art arda 5 hatalı girişten sonra hesap 15 dakika kilitlenir; kilitliyken doğru parola da reddedilir. Kilit süresi beşinci hatalı denemeden itibaren başlar; başarılı giriş hatalı deneme sayacını sıfırlar. Kilit durumu kullanıcıya ayrı bir mesajla değil, R-1'deki tek tip hata mesajıyla bildirilir.
- **R-4 — İlk yönetici:** İlk `Yönetici`, kurulum yapılandırmasındaki bilgilerden oluşturulur ve ilk girişinde parolasını değiştirmek zorundadır; parola değiştirilene kadar giriş ve parola değiştirme dışında hiçbir işlem yapamaz. Yapılandırma yoksa veya geçersizse uygulama hiç açılmaz ve operatöre Türkçe açık yapılandırma hatası verir; yarım çalışan bir sistem bırakılmaz.
- **R-5 — Kullanıcı yönetimi:** Yalnızca `Yönetici` kullanıcı oluşturabilir, rol atayabilir, geçici parola belirleyebilir veya sıfırlayabilir ve hesabı pasifleştirebilir. Kullanıcı adı benzersizdir; aynı kullanıcı adıyla ikinci hesap reddedilir. Her kullanıcının tam olarak bir rolü vardır; dört sabit rol dışındaki değer reddedilir. Geçici parolayla açılan veya parolası sıfırlanan kullanıcı, sonraki girişinde parolasını değiştirmek zorundadır. Pasifleştirilen kullanıcı giriş yapamaz ve mevcut oturumları anında geçersiz olur. Kullanıcı hesabı hiçbir zaman silinmez; yalnızca pasifleştirilir.
- **R-6 — Rol sınırları:** Roller sabittir ve yetkileri şöyledir:
  - `Yönetici`: tüm işlemler ve kullanıcı/rol yönetimi.
  - `İSG Sorumlusu`: signage içeriği, eğitim, sınav ve kazasız gün sayacı işlemleri; kullanıcı/rol yönetimi yok.
  - `Görüntüleyici`: yalnızca görüntüleme; hiçbir mutasyon ve hiçbir soru yanıtı yok.
  - `Katılımcı`: eğitimi izleme ve soru yanıtlama; yönetim mutasyonu yok.

  Yetki denetimi her istekte sunucuda yapılır; arayüzde gizlemek yeterli değildir. Yetkisiz istek, hedefin varlığını ve içeriğini sızdırmadan reddedilir.
- **R-7 — Oturumlar:** Personel (`Yönetici`, `İSG Sorumlusu`) oturumu 8 saat sonra sona erer ve yeniden giriş gerekir. `Görüntüleyici` cihaz oturumu otomatik süreyle sona ermez; yalnızca `Yönetici` iptal eder ve cihaz hesabını `Yönetici` açar. `Katılımcı` oturumu, katıldığı eğitim oturumu bitince sona erer; eğitim modülü gelene kadar azami 8 saat geçerlidir. Çıkış yapan kullanıcının oturumu anında geçersiz olur. Personel için aynı anda tek aktif oturum geçerlidir; yeni giriş öncekini kapatır. `Görüntüleyici` ve `Katılımcı` rollerinde birden fazla eşzamanlı oturum serbesttir.
- **R-8 — Erişim durumları:** Giriş yapmamış kullanıcı korunan bir ekran istediğinde giriş sayfasına yönlendirilir; giriş yapmış ama yetkisi olmayan kullanıcı Türkçe "yetkiniz yok" durumu görür. Hata durumlarında teknik ayrıntı (stack trace, iç kimlik, depo bilgisi) gösterilmez.

## User experience

- Flow: Kullanıcı uygulama adresini açar → giriş sayfası → kullanıcı adı/parola → doğruysa rolüne uygun ana ekran. İlk girişte veya parola sıfırlamadan sonra parola değiştirme ekranı araya girer. `Yönetici` ana ekrandan kullanıcı listesine ulaşır; kullanıcı oluşturur, rol atar, geçici parola verir, pasifleştirir. Çıkış, oturumu sonlandırıp giriş sayfasına döner.
- States:
  - `loading`: Giriş isteği işlenirken kısa yükleniyor durumu.
  - `success`: Rol ana ekranı; `Yönetici` için kullanıcı yönetimi girişi.
  - `error`: Hatalı veya kilitli girişte tek tip Türkçe hata; teknik ayrıntı yok.
  - `password-change-required`: İlk giriş / sıfırlama sonrası zorunlu parola değiştirme.
  - `no-permission`: Yetkisiz ekranda Türkçe "yetkiniz yok" durumu.
  - `session-expired`: Süresi dolmuş oturumda giriş sayfasına yönlendirme ve Türkçe bilgi.
- Design reference: none — the flow above is the design
- Accessibility: Form alanları etiketli; klavyeyle tamamlanabilir; hata ve durum mesajları `role="alert"` / `role="status"` ile duyurulur; yüksek kontrastlı okunabilir metin.

## Constraints & out of scope

- **Sensitive area: auth-rbac** (`docs/domain.md`) — bu spec hassas alana dokunur.
- Parola en az 8 karakter; 5 hatalı deneme / 15 dakika kilit.
- Personel oturumu 8 saat; görüntüleyici cihaz oturumu kalıcı ve iptal edilebilir; katılımcı oturumu eğitimle sınırlı.
- Tüm zamanlar UTC saklanır, `Europe/Istanbul` yerel saatinde gösterilir.
- Performans: Yerel ortamda giriş yanıtı < 500 ms.
- OUT OF SCOPE: SSO/AD, self-registration, e-posta ile parola sıfırlama, MFA, `AuditLog` ve KVKK `ConsentLog`, signage/eğitim/sınav işlevleri, özel rol tanımlama, kullanıcı silme.
- Split: proposed 0002 authentication + 0003 user/role management; kept as one — foundational cohesion (RBAC enforcement needs both), 10 acceptance criteria.

## Acceptance criteria

- [ ] AC-1 — Doğru kullanıcı adı ve parolayla giriş yapan kullanıcı, rolüne uygun ana ekrana yönlendirilir.
- [ ] AC-2 — Hatalı kullanıcı adı ve hatalı parola aynı Türkçe hata mesajını üretir; mesaj kullanıcı adının varlığını sızdırmaz.
- [ ] AC-3 — Art arda 5 hatalı denemeden sonra hesap 15 dakika kilitlenir; kilit süresince doğru parola reddedilir; süre dolunca giriş başarılı olur ve sayaç sıfırlanır.
- [ ] AC-4 — Parolalar geri döndürülemez biçimde saklanır; depoda veya yanıtta düz metin parola bulunmaz; 8 karakterden kısa parola Türkçe hatayla reddedilir.
- [ ] AC-5 — İlk `Yönetici` yapılandırmadan oluşur; ilk girişte parola değişikliği zorunludur ve değiştirilene kadar diğer işlemler engellenir; yapılandırma yoksa uygulama Türkçe açık hatayla başlamaz.
- [ ] AC-6 — Yalnızca `Yönetici` kullanıcı oluşturabilir, rol atayabilir, parola sıfırlayabilir ve pasifleştirebilir; diğer roller reddedilir; kullanıcı adı benzersiz, rol dört sabit rolden biri, aksi Türkçe hatayla reddedilir.
- [ ] AC-7 — Pasifleştirilen kullanıcı giriş yapamaz ve mevcut oturumu anında geçersiz olur.
- [ ] AC-8 — Rol sınırları sunucuda uygulanır: `Görüntüleyici` hiçbir mutasyon veya soru yanıtı gönderemez; `Katılımcı` yönetim mutasyonu yapamaz; `İSG Sorumlusu` kullanıcı/rol yönetemez; yetkisiz istekler veri sızdırmadan reddedilir.
- [ ] AC-9 — Personel oturumu 8 saat sonra, görüntüleyici oturumu `Yönetici` iptal edince, katılımcı oturumu eğitim bitince (eğitim yokken 8 saat) sona erer; çıkış oturumu anında geçersiz kılar; personel yeni girişte önceki oturum kapanır.
- [ ] AC-10 — Giriş yapmamış kullanıcı giriş sayfasına yönlendirilir; yetkisiz kullanıcı Türkçe "yetkiniz yok" durumunu görür; hata ve oturum durumlarında teknik ayrıntı gösterilmez.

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
