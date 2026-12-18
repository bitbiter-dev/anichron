using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class ScratchDirectoryTests
{
    [Fact]
    public void AScratchDirectory_IsGoneWithWhatItHeldOnceDisposed()
    {
        var scratch = new ScratchDirectory();
        Directory.CreateDirectory(Path.Combine(scratch.Path, "inner"));
        File.WriteAllText(Path.Combine(scratch.Path, "inner", "file"), "held");

        scratch.Dispose();

        Directory.Exists(scratch.Path).Should().BeFalse();
    }
}
