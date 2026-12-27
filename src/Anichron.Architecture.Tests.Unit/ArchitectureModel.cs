using ArchUnitNET.Loader;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.IO.Abstractions;
using System.Reflection;
using ArchUnitArchitecture = ArchUnitNET.Domain.Architecture;

namespace Anichron.Architecture.Tests.Unit;

internal static class ArchitectureModel
{
    private static readonly Lazy<ArchUnitArchitecture> Loaded = new(Load);

    public static ArchUnitArchitecture Instance => Loaded.Value;

    public static Assembly ApiAssembly => Assembly.Load("Anichron.API");
    public static Assembly CoreAssembly => Assembly.Load("Anichron.Core");
    public static Assembly InfrastructureAssembly => Assembly.Load("Anichron.Infrastructure");
    public static Assembly WorkerAssembly => Assembly.Load("Anichron.Worker");
    public static Assembly ToolsAssembly => Assembly.Load("Anichron.Tools");

    private static ArchUnitArchitecture Load()
        => new ArchLoader()
            .LoadAssemblies(
                ApiAssembly, CoreAssembly, InfrastructureAssembly, WorkerAssembly, ToolsAssembly,
                typeof(ArchitectureModel).Assembly,
                typeof(IFileSystem).Assembly, typeof(LoggerExtensions).Assembly, typeof(Process).Assembly)
            .Build();
}
