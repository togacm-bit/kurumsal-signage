using System.Globalization;
using KurumsalSignage.Api.Auth;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Api.Endpoints;

public sealed record ReorderSignageContentsRequest(List<Guid>? Ids);

public static class SignageContentEndpoints
{
    public static IEndpointRouteBuilder MapSignageContentEndpoints(this IEndpointRouteBuilder app)
    {
        var contents = app.MapGroup("/api/signage/contents");

        contents.MapGet("/", async (
                HttpContext httpContext,
                SignageContentService service) =>
            {
                var result = await service.ListAsync(Actor(httpContext), httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            });

        contents.MapPost("/", async (
                HttpContext httpContext,
                SignageContentService service) =>
            {
                var (input, upload, error) = await ReadContentFormAsync(
                    httpContext,
                    isCreate: true,
                    httpContext.RequestAborted);
                if (error is not null)
                {
                    return error;
                }

                var result = await service.CreateAsync(
                    Actor(httpContext),
                    input!,
                    upload,
                    httpContext.RequestAborted);
                return result.Succeeded
                    ? Results.Created($"/api/signage/contents/{result.Value!.Id}", result.Value)
                    : MapError(result.Error!);
            })
            .DisableAntiforgery()
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .AddEndpointFilter<ContentBodyLimitEndpointFilter>();

        contents.MapPut("/{id:guid}", async (
                Guid id,
                HttpContext httpContext,
                SignageContentService service) =>
            {
                var (input, upload, error) = await ReadContentFormAsync(
                    httpContext,
                    isCreate: false,
                    httpContext.RequestAborted);
                if (error is not null)
                {
                    return error;
                }

                var result = await service.UpdateAsync(
                    Actor(httpContext),
                    id,
                    input!,
                    upload,
                    httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .DisableAntiforgery()
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .AddEndpointFilter<ContentBodyLimitEndpointFilter>();

        contents.MapDelete("/{id:guid}", async (
                Guid id,
                HttpContext httpContext,
                SignageContentService service) =>
            {
                var result = await service.DeleteAsync(Actor(httpContext), id, httpContext.RequestAborted);
                return result.Succeeded ? Results.NoContent() : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        contents.MapPut("/order", async (
                ReorderSignageContentsRequest? request,
                HttpContext httpContext,
                SignageContentService service) =>
            {
                var result = await service.ReorderAsync(
                    Actor(httpContext),
                    request?.Ids,
                    httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        contents.MapGet("/{id:guid}/file", async (
                Guid id,
                HttpContext httpContext,
                SignageContentService service) =>
            {
                var result = await service.OpenFileAsync(Actor(httpContext), id, httpContext.RequestAborted);
                if (!result.Succeeded)
                {
                    return MapError(result.Error!);
                }

                var download = result.Value!;
                httpContext.Response.RegisterForDispose(download.Content);
                httpContext.Response.Headers["X-Content-Type-Options"] = "nosniff";
                httpContext.Response.Headers.ContentDisposition = "inline";
                return Results.File(download.Content, download.ContentType, enableRangeProcessing: true);
            });

        return app;
    }

    private static async Task<(SignageContentInput? Input, ContentFileUpload? Upload, IResult? Error)> ReadContentFormAsync(
        HttpContext httpContext,
        bool isCreate,
        CancellationToken cancellationToken)
    {
        if (!httpContext.Request.HasFormContentType)
        {
            return (null, null, Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "İstek çok parçalı form verisi içermelidir."));
        }

        // Form okuması handler içinde bilerek ertelenir: böylece antiforgery ve gövde-limit
        // endpoint filtreleri gövde ayrıştırılmadan önce çalışır (plan 0006 A-4, A-5).
        var form = await httpContext.Request.ReadFormAsync(cancellationToken);

        var typeValue = form["type"].ToString().Trim();
        if (typeValue.Length == 0
            || !Enum.TryParse<SignageContentType>(typeValue, ignoreCase: true, out var type)
            || !Enum.IsDefined(type))
        {
            return (null, null, MapError(SignageErrors.InvalidContentType()));
        }

        var durationValue = form["durationSeconds"].ToString().Trim();
        int durationSeconds;
        if (durationValue.Length == 0)
        {
            if (!isCreate)
            {
                return (null, null, MapError(SignageErrors.InvalidDuration()));
            }

            durationSeconds = SignageContent.DefaultDurationSeconds;
        }
        else if (!int.TryParse(durationValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out durationSeconds))
        {
            return (null, null, MapError(SignageErrors.InvalidDuration()));
        }

        var isActiveValue = form["isActive"].ToString().Trim();
        bool isActive;
        if (isActiveValue.Length == 0)
        {
            if (!isCreate)
            {
                return (null, null, MapError(SignageErrors.InvalidActiveState()));
            }

            isActive = true;
        }
        else if (!bool.TryParse(isActiveValue, out isActive))
        {
            return (null, null, MapError(SignageErrors.InvalidActiveState()));
        }

        var input = new SignageContentInput(
            type,
            form["title"].ToString(),
            form["body"].ToString(),
            form["url"].ToString(),
            durationSeconds,
            isActive);

        var formFile = form.Files.GetFile("file");
        if (formFile is { Length: 0 } && string.IsNullOrEmpty(formFile.FileName))
        {
            // Boş dosya alanı seçim yapılmamış sayılır (istemci boş multipart bölümü göndermiş olabilir).
            formFile = null;
        }

        var upload = formFile is null
            ? null
            : new ContentFileUpload(
                () => formFile.OpenReadStream(),
                formFile.Length,
                formFile.ContentType);

        return (input, upload, null);
    }

    private static UserRole Actor(HttpContext httpContext) =>
        httpContext.Items[SessionCookieEvents.CurrentSessionKey] is ValidatedSession validated
            ? validated.User.Role
            : UserRole.Participant;

    private static IResult MapError(ServiceError error) => error.Code switch
    {
        "forbidden" => Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: error.Message),
        "content_not_found" => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: error.Message),
        "operation_conflict" => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: error.Message),
        _ => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: error.Message)
    };
}
