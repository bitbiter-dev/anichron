using Anichron.API.Endpoints;
using Anichron.API.Endpoints.Admin;
using Anichron.API.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace Anichron.API;

public static class ApiEndpoints
{
    extension(WebApplication app)
    {
        public WebApplication MapApiEndpoints()
        {
            app.MapHealthChecks(ApiPaths.Healthz, new HealthCheckOptions
            {
                ResponseWriter = HealthCheckResponseWriter.WriteResponseAsync
            }).AllowAnonymous();

            var api = app.MapGroup(ApiPaths.Base);
            ((IEndpointConventionBuilder)api).Finally(EndpointResponses.DescribeErrorsAsProblems);
            api.MapAuthEndpoints();
            api.MapUserEndpoints();
            api.MapAdminEndpoints();
            api.MapProxyEndpoints();
            api.MapMediaEndpoints();
            api.MapFlashbackEndpoints();
            api.MapLibraryEndpoints();
            api.MapBurstEndpoints();
            api.MapStorageConfigEndpoints();
            api.MapWorkItemEndpoints();
            api.MapWorkerEndpoints();
            api.MapWorkScheduleEndpoints();
            api.MapProxySweepEndpoints();
            return app;
        }
    }
}
