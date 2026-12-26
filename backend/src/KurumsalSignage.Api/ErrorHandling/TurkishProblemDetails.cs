using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace KurumsalSignage.Api.ErrorHandling;

public static class TurkishProblemDetails
{
    public const string UnexpectedErrorTitle = "Beklenmeyen bir hata oluştu.";

    private const string FrameworkDefaultTitle = "An error occurred while processing your request.";

    public static void Customize(ProblemDetailsContext context)
    {
        var statusCode = context.ProblemDetails.Status ?? context.HttpContext.Response.StatusCode;
        if (statusCode != StatusCodes.Status500InternalServerError)
        {
            return;
        }

        var title = context.ProblemDetails.Title;
        if (string.IsNullOrWhiteSpace(title)
            || string.Equals(title, FrameworkDefaultTitle, StringComparison.Ordinal))
        {
            context.ProblemDetails.Title = UnexpectedErrorTitle;
        }
    }
}
