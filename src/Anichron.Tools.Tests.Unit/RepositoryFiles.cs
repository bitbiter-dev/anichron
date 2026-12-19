namespace Anichron.Tools.Tests.Unit;

internal static class RepositoryFiles
{
    public static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(System.IO.Path.Combine(directory.FullName, ".github", "workflows")))
            directory = directory.Parent!;
        return directory.FullName;
    }

    public static string Path(string relative) => System.IO.Path.Combine(Root(), relative);
}
