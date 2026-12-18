using KurumsalSignage.Application.Quiz;
using Microsoft.AspNetCore.Http.Features;

namespace KurumsalSignage.Api.Endpoints;

/// <summary>
/// Quiz Excel içe aktarma ucuna 5 MB dosya + multipart payı kadar gövde sınırı uygular
/// (spec 0010 R-3, plan 0010 R-5). TestServer gibi yazılabilir olmayan ortamlarda sessizce geçer;
/// dosya boyutu servis katmanında ayrıca denetlenir.
/// </summary>
public sealed class QuizImportBodyLimitEndpointFilter : IEndpointFilter
{
    public const long MultipartOverheadBytes = 1024 * 1024;

    public const long MaxRequestBodyBytes = QuizQuestionRules.ImportMaxBytes + MultipartOverheadBytes;

    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var feature = context.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
        {
            feature.MaxRequestBodySize = MaxRequestBodyBytes;
        }

        return next(context);
    }
}
