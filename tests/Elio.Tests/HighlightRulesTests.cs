using Elio.Core;
using Elio.UI.Terminal;

namespace Elio.Tests;

public class HighlightRulesTests
{
    [Fact]
    public void AWordMarksThatWordAndNotTheMiddleOfALongerOne()
    {
        string pattern = HighlightRules.Pattern("error");
        var regex = new System.Text.RegularExpressions.Regex(pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        Assert.Matches(regex, "an error happened");
        Assert.DoesNotMatch(regex, "these errors happened");
    }

    [Fact]
    public void APatternIsTakenAsItIsWritten()
    {
        string pattern = HighlightRules.Pattern(@"\b(err|warn)\b");

        Assert.Equal(@"\b(err|warn)\b", pattern);
    }

    [Fact]
    public void TextOfAnotherScriptIsFoundWhereItStands()
    {
        // Chinese has no word boundaries to speak of, so a boundary around the word would never be there.
        string pattern = HighlightRules.Pattern("错误");
        var regex = new System.Text.RegularExpressions.Regex(pattern);

        Assert.Equal("错误", pattern);
        Assert.Matches(regex, "这里有一个错误发生了");
    }

    [Fact]
    public void ARuleThatCannotBeReadCostsThatRuleAndNothingElse()
    {
        var rules = new List<HighlightRule>
        {
            new() { Pattern = "([", Color = 0xFF0000 },
            new() { Pattern = "warn", Color = 0xFFFF00 },
        };

        List<HighlightStyle> compiled = HighlightRules.Compile(rules);

        Assert.Single(compiled);
        Assert.Equal(0xFFFF00u, compiled[0].Foreground);
    }

    [Fact]
    public void TheColorsOfARuleAreKept()
    {
        var rules = new List<HighlightRule> { new() { Pattern = "failed", Color = 0xFF6B6B, Background = 0x3A1111 } };

        HighlightStyle style = Assert.Single(HighlightRules.Compile(rules));

        Assert.Equal(0xFF6B6Bu, style.Foreground);
        Assert.Equal(0x3A1111u, style.Background);
    }

    [Fact]
    public void TheRulesNewSettingsStartWithCanAllBeRead()
    {
        List<HighlightStyle> compiled = HighlightRules.Compile(HighlightPresets.Create());

        // Seven presets, and every one of them has to survive being read as a pattern.
        Assert.Equal(HighlightPresets.Create().Count, compiled.Count);
    }
}
