using Anichron.Tools.Terminal;

namespace Anichron.Tools.Tests.Unit.Terminal;

public sealed class ColumnsTests
{
    [Theory]
    [InlineData("")]
    [InlineData("a b", 1, 1, 1)]
    [InlineData("é…→", 1, 1, 1)]
    [InlineData("✅❌⭐", 2, 2, 2)]
    [InlineData("😀🚀", 2, 2)]
    [InlineData("✔", 1)]
    [InlineData("✔\ufe0f", 2)]
    [InlineData("👍🏽", 2)]
    [InlineData("👩\u200d👩\u200d👧", 2)]
    [InlineData("🇨🇭🈁", 2, 2)]
    [InlineData("写한あ", 2, 2, 2)]
    [InlineData("Ａ！", 2, 2)]
    [InlineData("ｱｶ", 1, 1)]
    [InlineData("ｶ\uff9eﾊ\uff9f", 2, 2)]
    [InlineData("\uff9e", 1)]
    [InlineData("✄✅✆", 1, 2, 1)]
    [InlineData("\u0e01\u0e33\u0ea5\u0eb3", 2, 2)]
    [InlineData("\u0e19\u0e49\u0e33", 2)]
    [InlineData("e\u0301a", 1, 1)]
    [InlineData("\u20dd", 0)]
    [InlineData("\u0915\u093f", 1)]
    [InlineData("\u0301", 0)]
    [InlineData("\u200b\u0007a", 0, 0, 1)]
    [InlineData("\u001b[31mab\u001b[0m", 0, 1, 1, 0)]
    [InlineData("\u001b[1;38:5:9ma\u001b[?25l\u001b[0 q写", 0, 1, 0, 0, 2)]
    public void EachCharacterTakesItsColumns(string text, params int[] columns)
    {
        var each = Columns.OfEach(text).ToList();

        each.Select(character => character.Columns).Should().Equal(columns);
        string.Concat(each.Select(character => character.Text)).Should().Be(text);
    }
}
