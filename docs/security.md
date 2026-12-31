# Security

## Secrets
- Sırlar (parola, JWT signing key, DB connection string, API anahtarları) asla repoya, spec'lere, prompt'lara veya sohbete yazılmaz.
- `.env` dosyaları `.gitignore` içindedir; yalnızca örnek şablon olarak `.env.example` tutulur. Geliştirmede `dotnet user-secrets`, üretimde ortam değişkenleri kullanılır.
- Ajanlar hata ayıklama sırasında bile gizli değerleri yazdırmaz.

## Input & output
- Tüm API ve SignalR girişleri sunucu tarafında şema/model doğrulamasından geçer; istemciden gelen hiçbir rol, kullanıcı ID'si veya zaman damgası güvenilir kabul edilmez.
- Dosya yüklemeleri web root dışında, rastgele `Guid` adıyla saklanır (path traversal engellenir); izin verilen MIME + magic-byte ve azami boyut sunucuda zorunlu tutulur.
- Harici web sayfası signage içeriklerinde yalnızca `http/https` şemasına izin verilir ve `sandbox` kısıtlı `iframe` + sıkı CSP uygulanır.
- Hata yanıtlarında stack trace, SQL mesajı veya iç dosya yolu döndürülmez.

## AuthN / AuthZ
- İlk etapta yerel kullanıcı adı + parola ile giriş yapılır (DC/AD senkronizasyonu yoktur; ileride `IAuthProvider` üzerinden AD/SSO eklenebilir).
- Parolalar `Argon2id` (veya ASP.NET Core Identity PBKDF2-SHA512) ile hashlenir; giriş uçlarında rate-limiting ve brute-force kilitleme uygulanır. Ters proxy arkasında giriş rate-limit'i istemci başına bölümlensin diye yalnız `ReverseProxy:KnownProxies` / `ReverseProxy:KnownNetworks` ile açıkça listelenen güvenilir proxy'lerden gelen `X-Forwarded-For` başlığı işlenir; yapılandırma boşken başlık yok sayılır (B-2).
- Varsayılan-reddet (default-deny): her REST endpoint ve SignalR Hub metodu açıkça rol (`Yönetici`, `İSG Sorumlusu`, `Görüntüleyici`, `Katılımcı`) ile yetkilendirilir. `Görüntüleyici` yalnızca salt-okunur yayın alır.
- KVKK ve ISO 27001 gereği ses/görüntü işleme öncesi açık rıza alınır ve `ConsentLog` (append-only) olarak saklanır; kritik aksiyonlar `AuditLog` (append-only) olarak kaydedilir.
- Canlı eğitim medya kanalı (spec 0035, ADR 0002) için: medya erişimi yalnız sunucunun ürettiği kısa ömürlü (varsayılan 120 sn, 30–600) LiveKit oda jetonlarıyla verilir; jeton claim'leri rol/oturum/katılım/söz/rıza matrisine göre daraltılır (`canPublishData=false`, ana odada eğitmen dışındakiler yayın yapamaz, katılımcı yalnız kendi söz odasına yayın yapar, signage yalnız abone olur). Rıza kapısı her medya açma denemesinde sunucuda denetlenir; rıza yokken hiçbir medya iletilmez, geri çekilen rıza açık medyayı keser. Kanal kapatma/söz kesme LiveKit temizliği başarısızsa fail-closed davranır (503, durum değişmez); ayrılma/oturum bitişi/rıza geri çekme temizliği kalıcı outbox (`training_media_cleanup_jobs`) ile aynı transaction'da yazılır ve worker başarıya kadar yeniden dener. LiveKit API anahtarları repoda tutulmaz; yalnız ortam değişkeni/user-secrets ile verilir; medya trafiği fabrika içi ağda kalır, kayıt/saklama/dışa aktarma yapılmaz.

## Dependencies
- Yeni NuGet veya npm paketi eklemeden önce lisans (ticari kullanıma uygunluk), aktif bakım durumu ve bilinen CVE'ler kontrol edilir.
- `package-lock.json` ve NuGet kilit dosyaları sürüm kontrolünde tutulur.
- Excel içe/dışa aktarım ve kimlik doğrulama gibi kritik işler için tek bir standart kütüphane kullanılır; tekrarlayan/gereksiz paketler reddedilir.
- On-prem LiveKit istemcisi için lisans/CVE incelemesi yapılan `livekit-client` 2.26.3 (Apache-2.0) npm paketi `package-lock.json`'da sabitlenmiştir (spec 0035 PB-3 istisnası); backend LiveKit jeton imzalama ve Twirp istemcisi elle yazılmıştır, yeni NuGet paketi yoktur. CSP `connect-src` bu istemci için `'self' ws: wss: https:` şema kısıtıyla genişletilir; `default-src`/`script-src`/`media-src` dar kalır (`csp.test.ts`).

## Review lens
Security is a mandatory dimension of every independent review (see `prompts/review.md`), not a
separate afterthought phase.
