namespace Anichron.API.Infrastructure;

public static class UnroutedRequests
{
    extension(WebApplication app)
    {
        /// <summary>
        /// Answers, ahead of authentication, every request no route matched, so the fallback policy sees only routes:
        /// routing's own <c>405</c> and <c>415</c>, and a <c>404</c> for the rest.
        /// </summary>
        public WebApplication UseUnroutedAnswers()
        {
            app.Use((context, next) => context.GetEndpoint() switch
            {
                RouteEndpoint => next(context),
                { RequestDelegate: { } rejection } => rejection(context),
                _ => Results.NotFound().ExecuteAsync(context),
            });
            return app;
        }
    }
}
