using Anichron.Tools.Dod;

namespace Anichron.Tools.Tests.Unit.Dod;

public sealed class DefinitionTests
{
    [Fact]
    public void TheGatedRows_AreTheRowsUnderRows_OutsideCode()
    {
        const string text = """
            ## Rows

            | Id | Trigger | Obligation | Rule | Kind |
            | tests | a change | tests | CLAUDE.md | diff |
            ```
            | fenced | a change | none | CLAUDE.md | diff |
            ## Not a heading
            ```
            | docs | a doc | docs | CLAUDE.md | judgement |

            ## After
            | later | a change | none | CLAUDE.md | diff |
            """;

        Definition.GatedRows(text).Select(row => row.Id).Should().Equal("tests", "docs");
    }
}
