namespace Anichron.API.Infrastructure;

public static class ApplicationExtensions
{
    extension(WebApplication app)
    {
        public WebApplication UseApiProblems()
        {
            app.UseExceptionHandler();
            app.UseWhen(
                context => ApiPaths.IsApi(context.Request.Path),
                api => api.UseStatusCodePages());
            return app;
        }

        /// <summary>Applies a trusted proxy's forwarded headers, and warns once about a peer it does not trust.</summary>
        public WebApplication UseForwardedHeadersSupport()
        {
            app.UseForwardedHeaders();
            var warning = app.Services.GetRequiredService<UntrustedProxyWarning>();
            app.Use((context, next) =>
            {
                warning.Observe(context);
                return next(context);
            });
            return app;
        }
    }
}
