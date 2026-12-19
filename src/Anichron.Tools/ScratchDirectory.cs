namespace Anichron.Tools;

/// <summary>A new directory under <paramref name="root"/>, its path normalised, deleted with what it holds on disposal.</summary>
/// <param name="root">Where it goes, as <c>TMPDIR</c> would name it: a doubled or trailing slash is dropped.</param>
/// <param name="prefix">The start of its name.</param>
internal sealed class ScratchDirectory(string root, string prefix) : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateDirectory(System.IO.Path.Combine(root, prefix + System.IO.Path.GetRandomFileName()));

    /// <summary>Initializes a new instance of the <see cref="ScratchDirectory"/> class under the temporary directory.</summary>
    public ScratchDirectory()
        : this(System.IO.Path.GetTempPath(), "anichron-tools.")
    {
    }

    public string Path => directory.FullName;

    public void Dispose() => directory.Delete(recursive: true);
}
