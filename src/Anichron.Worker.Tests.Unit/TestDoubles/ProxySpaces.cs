using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using Microsoft.Extensions.Options;

namespace Anichron.Worker.Tests.Unit.TestDoubles;

internal static class ProxySpaces
{
    /// <summary>A space that admits every file.</summary>
    public static ProxySpace Roomy() => new(() => new ProxyDiskSpace(long.MaxValue, 0));

    /// <summary>The admission at the default settings.</summary>
    public static ProxyAdmission Admission() => new(Options.Create(new WorkerSettings()));
}
