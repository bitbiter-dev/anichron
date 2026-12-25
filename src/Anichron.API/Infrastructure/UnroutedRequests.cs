namespace Anichron.API.Infrastructure;

public static class UnroutedRequests
{
    extension(WebApplication app)
    {
        /// <summary>Answers every request no route matched: routing's own <c>405</c> and <c>415</c>, and a <c>404</c> for the rest.</summary>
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
