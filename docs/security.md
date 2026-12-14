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
- Parolalar `Argon2id` (veya ASP.NET Core Identity PBKDF2-SHA512) ile hashlenir; giriş uçlarında rate-limiting ve brute-force kilitleme uygulanır.
- Varsayılan-reddet (default-deny): her REST endpoint ve SignalR Hub metodu açıkça rol (`Yönetici`, `İSG Sorumlusu`, `Görüntüleyici`, `Katılımcı`) ile yetkilendirilir. `Görüntüleyici` yalnızca salt-okunur yayın alır.
- KVKK ve ISO 27001 gereği ses/görüntü işleme öncesi açık rıza alınır ve `ConsentLog` (append-only) olarak saklanır; kritik aksiyonlar `AuditLog` (append-only) olarak kaydedilir.

## Dependencies
- Yeni NuGet veya npm paketi eklemeden önce lisans (ticari kullanıma uygunluk), aktif bakım durumu ve bilinen CVE'ler kontrol edilir.
- `package-lock.json` ve NuGet kilit dosyaları sürüm kontrolünde tutulur.
- Excel içe/dışa aktarım ve kimlik doğrulama gibi kritik işler için tek bir standart kütüphane kullanılır; tekrarlayan/gereksiz paketler reddedilir.

## Review lens
Security is a mandatory dimension of every independent review (see `prompts/review.md`), not a
separate afterthought phase.
