using Anichron.Infrastructure.Configuration;
using Anichron.Worker.Infrastructure;
using Anichron.Worker.Work;

var builder = Host.CreateApplicationBuilder(args);
builder.AddAppConfiguration(WorkerIniDefaults.Entries);

builder.Services
    .AddWorkerCoreServices()
    .AddWorkerDataServices(builder.Configuration)
    .AddIngestionServices()
    .AddWorkQueueServices()
    .AddWorkerHostedServices();

var host = builder.Build();
var stop = host.Services.GetRequiredService<WorkerStop>();
await host.RunAsync();
return stop.ExitCode;
