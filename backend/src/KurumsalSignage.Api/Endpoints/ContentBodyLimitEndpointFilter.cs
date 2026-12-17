using KurumsalSignage.Domain.Signage;
using Microsoft.AspNetCore.Http.Features;

namespace KurumsalSignage.Api.Endpoints;

/// <summary>
/// Yükseltilmiş gövde limitini yalnız içerik yükleme uçlarına endpoint düzeyinde uygular (plan 0006
/// A-4); global Kestrel <c>MaxRequestBodySize</c> varsayılanına dokunulmaz. Filtre, form gövdesi
/// okunmadan önce çalışır; özellik yazılabilir değilse (ör. TestServer) sessizce geçer.
/// </summary>
public sealed class ContentBodyLimitEndpointFilter : IEndpointFilter
{
    private readonly SignageContentLimits _limits;

    public ContentBodyLimitEndpointFilter(SignageContentLimits limits) => _limits = limits;

    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var feature = context.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
        {
            feature.MaxRequestBodySize = _limits.MultipartBodyLengthLimit;
        }

        return next(context);
    }
}
