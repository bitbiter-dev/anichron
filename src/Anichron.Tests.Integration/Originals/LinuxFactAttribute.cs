using System.Runtime.CompilerServices;

namespace Anichron.Tests.Integration.Originals;

/// <summary>A fact that runs only on Linux, where the Worker reads an open file's real path through /proc.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class LinuxFactAttribute : FactAttribute
{
    public LinuxFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!OperatingSystem.IsLinux())
            Skip = "The Worker reads originals through /proc, which only Linux has.";
    }
}
