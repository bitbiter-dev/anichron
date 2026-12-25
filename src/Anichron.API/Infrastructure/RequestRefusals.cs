using Anichron.API.Settings;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http.Features;

namespace Anichron.API.Infrastructure;

/// <summary>
/// Refuses an API request before the rate limiter spends a permit on it: a body over
/// <see cref="AppDefaults.RequestBody.MaxBytes"/>, or a request sent by another site's page.
/// </summary>
public static class RequestRefusals
{
    private const string fetchSiteHeader = "Sec-Fetch-Site";

    extension(WebApplication app)
    {
        public WebApplication UseRequestRefusals()
        {
            app.UseWhen(
                context => ApiPaths.IsApi(context.Request.Path),
                api => api.Use(async (context, next) =>
                {
                    if (await RefusalAsync(context) is { } refusal)
                        await refusal.ExecuteAsync(context);
                    else
                        await next(context);
                }));
            return app;
        }
    }

    /// <summary>Gives the 413 the server answers for a body over the limit its code and text.</summary>
    /// <param name="context">The problem being written.</param>
    internal static void DescribeTooLarge(ProblemDetailsContext context)
    {
        if (context.ProblemDetails.Status != StatusCodes.Status413PayloadTooLarge)
            return;
        context.ProblemDetails.Detail = ProblemMessages.RequestBodyTooLarge;
        context.ProblemDetails.Extensions[ApiProblems.CodeExtension] = ErrorCodes.RequestBodyTooLarge;
    }

    private static async Task<IResult?> RefusalAsync(HttpContext context)
    {
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } serverLimit)
            serverLimit.MaxRequestBodySize = AppDefaults.RequestBody.MaxBytes;
        if (context.Request.ContentLength > AppDefaults.RequestBody.MaxBytes)
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

        var site = context.Request.Headers[fetchSiteHeader].ToString();
        if (site == "cross-site" || (site == "same-site" && !await OriginAllowedAsync(context)))
            return ApiProblems.Problem(StatusCodes.Status403Forbidden, ErrorCodes.CrossSiteRequest, ProblemMessages.CrossSiteRequest);
        return null;
    }

    private static async Task<bool> OriginAllowedAsync(HttpContext context)
    {
        var origin = context.Request.Headers.Origin;
        if (origin.Count == 0)
            return true;
        var policy = await context.RequestServices.GetRequiredService<ICorsPolicyProvider>().GetPolicyAsync(context, null);
        return origin.Count == 1 && policy?.IsOriginAllowed(origin.ToString()) == true;
    }
}
