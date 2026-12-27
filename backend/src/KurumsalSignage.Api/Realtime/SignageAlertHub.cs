using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using AppAuthenticationService = KurumsalSignage.Application.Identity.AuthenticationService;

namespace KurumsalSignage.Api.Realtime;

/// <summary>
/// Anlık uyarı yayını için SignalR hub'ı (spec 0007 R-3). İstemciye açık sunucu metodu yoktur;
/// yalnız sunucu <c>AlertChanged</c> ve içeriksiz <c>ScreenChanged</c> (spec 0019) olaylarını yayınlar.
/// Bağlantı tüm kimlikli rollere açıktır.
/// </summary>
[Authorize]
public sealed class SignageAlertHub(IHubConnectionRegistry connections, AppAuthenticationService authentication)
    : SessionTrackedHub(connections, authentication)
{
}
