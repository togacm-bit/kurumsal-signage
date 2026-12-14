# ADR 0001 — Cookie tabanlı sunucu taraflı oturum

- Status: Accepted
- Date: 2026-12-14

## Context

SPA (React) ile ASP.NET Core API aynı on-prem sunucuda çalışır. Kimlik doğrulama yerel kullanıcı adı/parola ile yapılır; oturumun iptal edilebilir olması gerekir (kullanıcı pasifleştirme, personel tek aktif oturum, görüntüleyici cihaz iptali). Sistem ~70 eşzamanlı kullanıcı ve ~10 signage ekranı hedefler.

## Decision

Oturum, `HttpOnly`, `SameSite=Lax`, `Secure` bir çerezle taşınan opak bir oturum kimliğidir; gerçek oturum kaydı `user_sessions` tablosunda tutulur ve her istekte sunucuda doğrulanır. Parola saklama ASP.NET Core `PasswordHasher` (PBKDF2-SHA512) ile yapılır. Mutasyon uçları antiforgery token ister.

## Consequences

- İptal ve rol değişikliği anında etkilidir; istemciye veri sızdırmadan 401/403 dönülür.
- Her istekte bir oturum sorgusu vardır (indeksli `user_id`); ~70 kullanıcı için kabul edilebilir.
- Çerez + antiforgery, JWT'ye göre tarayıcıda saklanacak token yönetimi gerektirmez.
- API'yi başka bir alan adından tüketmek CORS/`SameSite` ayarı gerektirir; bu sürümde aynı origin varsayılır.

## Alternatives considered

- **JWT bearer + refresh token:** sunucu tarafı iptal için ek token blacklist/depolama gerektirir; tarayıcıda saklama yüzeyi büyür. Bu ölçekte kazanç sağlamadı.
- **ASP.NET Core Identity'nin hazır cookie şeması:** kullanıcı/rol tablosunu ve oturum davranışını büyük ölçüde sabitler; `user_sessions` ile görüntüleyici cihaz iptali ve tek personel oturumu gibi kurallar daha dolambaçlı olurdu.

## Revisit triggers

- API'nin ayrı bir origin'den tüketilmesi.
- Kullanıcı sayısının oturum sorgusunu darboğaz yapması (istek başına DB).
- Harici kimlik sağlayıcı (AD/SSO) devreye girmesi.
