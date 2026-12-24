using Anichron.Infrastructure.Configuration;
using Anichron.Worker.Infrastructure;
using Anichron.Worker.Startup;
using Anichron.Worker.Work;

if ((LinuxOnly.Refusal(OperatingSystem.IsLinux()) ?? NotRoot.Refusal(LinuxUser.EffectiveId())) is { } refusal)
{
    await Console.Error.WriteLineAsync(refusal);
    return 1;
}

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
