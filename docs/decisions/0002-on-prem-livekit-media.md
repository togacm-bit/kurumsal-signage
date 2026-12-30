# ADR 0002 — Canlı eğitim toplantı medyası için on-prem LiveKit SFU

- Status: Accepted
- Date: 2026-12-28

## Context

Spec 0035, canlı toolbox eğitimine isteğe bağlı çift yönlü bir medya kanalı ekler: eğitmenin
kamera/mikrofonu katılmış `Katılımcılara` ve signage ekranlarına gerçek zamanlı ulaşır; söz
verilen katılımcıların medyası yalnız eğitmene iletilir; her medya türü kendi açık rızasına
(`ConsentLog` `v1`) bağlıdır; kayıt yoktur. Hedef yük ~60 katılımcı + ~10 signage ekranıdır.
Kurulum tek fabrika sunucusunda on-prem çalışır; `docs/architecture.md` dış bulut medya/SFU/TURN
sunucusunu kapsam dışı tutar. WebRTC tarayıcı API'leri yalnız P2P mesh'i mümkün kılar; 70 alıcı
için eğitmen tarayıcısında 70 ayrı kodlama/bağlantı ve TURN olmadan sıkı ağlarda kırılganlık
üretir. Proje ekibi küçüktür ve bakımı yapılabilir, olgun bir SFU ister.

## Decision

Medya iletimi fabrika sunucusunda çalışan **on-prem LiveKit SFU** (Docker/servis, LiveKit'in
yerleşik TURN'ü dahil) üzerinden yapılır. Backend, LiveKit API anahtarıyla imzalanmış kısa ömürlü
HS256 oda jetonlarını kendi içinde üretir (yeni NuGet sunucu SDK'sı eklenmez) ve LiveKit
RoomService API'sini yalnız oda/katılımcı temizliği için çağırır. Frontend, `livekit-client`
2.26.3 (Apache-2.0) paketini `shared/media` altındaki ince bir adaptör arkasında kullanır. Sunucu tarafı referans dağıtım sürümü `livekit/livekit-server:v1.9.11` olarak sabitlenir (TLS/WSS, 7880 HTTP/WS, 7881 TCP ve 7882/UDP RTC portları; sürüm yükseltmesi ayrı değişiklik ve duman testi gerektirir).

Odalar izolasyonu sağlar: ana oda `training-{sessionId}` (eğitmen yayınlar; katılmış
`Katılımcı` ve signage abone olur; katılımcı yayın yapamaz) ve söz verilen her katılımcı için ayrı
oda `training-{sessionId}-floor-{userId}-{grantId:N}` (her söz vermede yeni `grantId`; yalnız o
katılımcı yayınlar, yalnız eğitmen abone olur; grant-başına oda nesli, eski bir temizlik işinin
yeni grant'i kesmesini önler). Medya kanalı ve söz durumu PostgreSQL'de tutulur; değişimler
içeriksiz SignalR `MediaChanged` sinyaliyle duyurulur ve yetkili REST uçlarından tazelenir.

## Consequences

**Kazanımlar:** 60+10 ölçeğinde olgun SFU, simulcast/adaptif kalite, yeniden bağlanma ve
LiveKit içinde TURN; oda izolasyonuyla "katılımcı medyası yalnız eğitmene" kuralı sunucu
tarafında zorlanır; jetonlar kısa ömürlüdür ve her medya açma anında rıza/rol/oturum denetimiyle
yeniden üretilir; tarayıcıda kamera/mikrofon zorunlu değildir.

**Maliyetler:** Fabrika sunucusunda yeni bir servis, TLS sertifikası, port/güvenlik duvarı
açıklığı, yedekleme/izleme ve sürüm yükseltme yükü doğar; LiveKit jeton ve Twirp RoomService
sözleşmesi bu projede elle kodlanır ve LiveKit sürümü sabitlenmelidir; yeni bir npm bağımlılığı
lisans/CVE incelemesi ve lockfile bakımı gerektirir (docs/security.md); gerçek A/V akışı birim
testte değil, sahte medya cihazlı yerel LiveKit duman testinde doğrulanır; `connect-src` CSP'si
LiveKit istemcisinin gerektirdiği asgari origini kapsamalıdır; eğitmen/sunucu ağ kesintisinde
medya kesilir ama eğitim/sunum/katılım akışları çalışmaya devam eder.

## Alternatives considered

- **MediaMTX + tarayıcı yerel WebRTC (WHIP/WHEP):** Yeni npm paketi gerektirmez ve eğitmen
  yayınını fan-out eder; ancak WHIP/WHEP sinyalleşmesi, auth hook'u ve söz kesmede akış
  sonlandırma kodu bize kalır, çoklu söz odası ve adaptif kalite LiveKit'in gerisindedir, yine
  yeni bir on-prem servis gerekir. Önerilmedi.
- **SignalR üzerinden P2P mesh:** Yeni servis/paket yoktur; ancak eğitmen tarayıcısı 70 alıcı
  için 70 bağlantı/kodlama yapar, TURN yoktur; hedef yükte kararlı çalışması beklenmez.
  Reddedildi.
- **Bulut LiveKit/Twilio benzeri SFU:** Kurulum kolaydır; ancak medya trafiğinin fabrika
  dışına çıkmaması ve KVKK/on-prem sınırıyla çelişir. Reddedildi.
- **Kendi SFU'muzu yazmak:** .NET'te DTLS/SRTP/ICE yığını ve ölçekleme için ayrı bir platform
  ürünü olur; ekip kapasitesini aşar ve riski büyütür. Reddedildi.

## Revisit triggers

- Eşzamanlı katılımcı sayısı 60'ın belirgin üzerine çıkar veya çoklu fabrika/tenant gerekir.
- LiveKit servisinin fabrika içi operasyon yükü (güncelleme, TLS, izleme) karşılanamaz hâle gelir
  veya LiveKit lisansı/bakımı değişir.
- `livekit-client` paketinde kritik CVE veya bakım sorunu çıkar, ya da tarayıcı yerel WebRTC
  API'leriyle daha sade bir yol yeterli olur.
- Fabrika ağı dışarıya kapalıyken yerel TURN/simulcast gereksinimi veya oturum kaydı zorunluluğu
  doğar; bu ayrı bir ADR/spec gerektirir.
