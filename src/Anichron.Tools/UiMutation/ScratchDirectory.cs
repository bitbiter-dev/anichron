namespace Anichron.Tools.UiMutation;

/// <summary>A temporary directory, deleted with what it holds on disposal.</summary>
internal sealed class ScratchDirectory : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory();

    public string Path => directory.FullName;

    public void Dispose() => directory.Delete(recursive: true);
}
