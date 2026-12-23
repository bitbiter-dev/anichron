namespace Anichron.Tests.Integration.Originals;

/// <summary>Two users' storage roots on a real file system, and the swaps a user can make in their own.</summary>
internal sealed class Libraries : IDisposable
{
    private readonly DirectoryInfo temp = Directory.CreateTempSubdirectory("anichron-originals-");

    public Libraries()
    {
        Directory.CreateDirectory(Mira);
        Directory.CreateDirectory(Alice);
    }

    public string Originals => Path.Combine(temp.FullName, "originals");

    public string Mira => Path.Combine(Originals, "mira");

    public string Alice => Path.Combine(Originals, "alice");

    public static byte[] MirasBytes => [0x6d, 0x69, 0x72, 0x61];

    public static byte[] AlicesBytes => [0x61, 0x6c, 0x69, 0x63, 0x65, 0x21];

    public static string Write(string root, string relativePath, byte[] bytes)
    {
        var path = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>Replaces the file or folder at a path, in one rename, with a link to another path.</summary>
    /// <param name="path">What is replaced.</param>
    /// <param name="target">What the link points at.</param>
    public static void SwapForLink(string path, string target)
    {
        var link = $"{path}.link";
        File.CreateSymbolicLink(link, target);
        if (Directory.Exists(target))
        {
            Directory.Delete(path, recursive: true);
            Directory.Move(link, path);
        }
        else
        {
            File.Move(link, path, overwrite: true);
        }
    }

    public void Dispose() => temp.Delete(recursive: true);
}
