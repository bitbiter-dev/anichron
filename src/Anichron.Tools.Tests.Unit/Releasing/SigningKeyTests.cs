using Anichron.Tools.Releasing;

namespace Anichron.Tools.Tests.Unit.Releasing;

public sealed class SigningKeyTests : IDisposable
{
    private const string Signers =
        """
        # hardware namespaces="git" sk-a AAAAcomment
        # short

        touch-id namespaces="git" sk-a AAAA1
        hardware namespaces="git" sk-b AAAA2 a comment
        broken namespaces="git" sk-a
        """;

    private readonly ScratchDirectory folder = new(Path.GetTempPath(), "keys-");

    public void Dispose() => folder.Dispose();

    private string Key(string name, string text)
    {
        var file = Path.Combine(folder.Path, name);
        File.WriteAllText(file, text);
        return file;
    }

    [Fact]
    public void Find_TakesTheListedKeysOfTheFolder_InItsOrder()
    {
        var hardware = Key("a.pub", "sk-b AAAA2\n");
        var touch = Key("b.pub", "sk-a AAAA1 mira@example.org\n");
        Key("c.pub", "sk-b AAAA1\n");
        Key("d.pub", "sk-a AAAAcomment\n");
        Key("e.pub", "sk-a\n");
        Key("f.pub", "");
        Key("g", "sk-a AAAA1\n");

        SigningKey.Find(Signers, folder.Path).Should().Equal(new SigningKey("hardware", hardware), new SigningKey("touch-id", touch));
    }

    [Fact]
    public void Find_WithoutTheFolder_HasNone() => SigningKey.Find(Signers, Path.Combine(folder.Path, "none")).Should().BeEmpty();

    [Fact]
    public void OnlyTheTouchIdKey_NeedsMacOSsProgramAndProvider()
    {
        var touch = new SigningKey("touch-id", "x.pub");
        var hardware = new SigningKey("hardware", "y.pub");

        touch.Program.Should().Be("/usr/bin/ssh-keygen");
        touch.Environment().Should().Equal(new Dictionary<string, string> { ["SSH_SK_PROVIDER"] = "/usr/lib/ssh-keychain.dylib" });
        hardware.Program.Should().Be("ssh-keygen");
        hardware.Environment().Should().BeEmpty();
    }
}
