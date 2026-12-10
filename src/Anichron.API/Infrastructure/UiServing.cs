using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Net.Http.Headers;

namespace Anichron.API.Infrastructure;

public static class UiServing
{
    private const string hashedAssets = "/assets";
    private const string index = "/index.html";

    extension(WebApplication app)
    {
        public WebApplication UseUi()
        {
            var webRoot = app.Environment.WebRootFileProvider;
            app.Use((context, next) =>
            {
                if (context.GetEndpoint() is not null)
                    return next(context);
                if (ApiPaths.IsApi(context.Request.Path))
                    return Results.Problem(statusCode: StatusCodes.Status404NotFound).ExecuteAsync(context);
                if (PrecompressedFiles.IsCopy(context.Request.Path))
                    return Results.NotFound().ExecuteAsync(context);
                if (!IsGetOrHead(context.Request))
                    return next(context);
                if (!Path.HasExtension(context.Request.Path.Value))
                    context.Request.Path = index;
                PrecompressedFiles.ServeAcceptedCopy(context, webRoot);
                return next(context);
            });
            app.UseStaticFiles(new StaticFileOptions
            {
                OnPrepareResponse = SetCacheControl,
                ContentTypeProvider = new PrecompressedFiles.ContentTypes(),
            });
            return app;
        }
    }

    private static bool IsGetOrHead(HttpRequest request)
        => HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method);

    private static void SetCacheControl(StaticFileResponseContext context)
    {
        context.Context.Response.Headers[HeaderNames.CacheControl] =
            context.Context.Request.Path.StartsWithSegments(hashedAssets)
                ? "public, max-age=31536000, immutable"
                : "no-cache";
    }
}
