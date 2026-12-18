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

public class HighlightSyntaxTests
{
    public static TheoryData<string> Definitions()
    {
        var data = new TheoryData<string>();
        foreach ((string id, _) in HighlightSyntax.All)
        {
            if (id.Length > 0) data.Add(id);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Definitions))]
    public void EveryDefinitionCompilesWhole(string id)
    {
        List<HighlightRule> rules = HighlightSyntax.Rules(id);

        // A rule the engine cannot read is dropped without a word, so a definition that loses one is a defect here.
        Assert.NotEmpty(rules);
        Assert.Equal(rules.Count, HighlightRules.Compile(rules).Count);
    }

    [Theory]
    [MemberData(nameof(Definitions))]
    public void EveryDefinitionMarksTheWordsItIsAbout(string id)
    {
        List<HighlightStyle> rules = HighlightRules.Compile(HighlightSyntax.Rules(id));

        // Each definition is given a line it is meant to have something to say about.
        string line = id switch
        {
            "standard" => "checking disks: connection refused for 10.0.0.1 - done, failed",
            "shell" => "if [ -f /tmp/x ]; then echo $HOME # note",
            "cisco" => "interface GigabitEthernet0/1 is up, logging event link-status",
            "perl" => "use warnings; my $x = shift; if ($x) { print \"ok\"; }",
            _ => "select * from users where id = 1 -- no",
        };

        int marked = rules.Sum(rule => HighlightRules.Ranges(rule, line).Count);

        Assert.True(marked > 0, $"{id} marked nothing in: {line}");
    }

    [Fact]
    public void TheStandardDefinitionMarksTheShellsOwnWordsToo()
    {
        // The client's standard definition is the keywords and the shell syntax in one: "for" and "fi" are marked.
        List<HighlightStyle> rules = HighlightRules.Compile(HighlightSyntax.Rules("standard"));
        string line = "for f in *; do if [ -f $f ]; then echo $f; fi; done";

        var marked = new HashSet<string>();
        foreach (HighlightStyle rule in rules)
            foreach ((int start, int length) in HighlightRules.Ranges(rule, line))
                marked.Add(line.Substring(start, length));

        Assert.Contains("for", marked);
        Assert.Contains("if", marked);
        Assert.Contains("fi", marked);
        Assert.Contains("$f", marked);
    }

    [Fact]
    public void ARuleMarksItsGroupAndNotTheCharactersAroundIt()
    {
        // The characters a word is found between are there to find it, not to be colored with it.
        HighlightStyle rule = Assert.Single(HighlightRules.Compile([new HighlightRule { Pattern = @"(?:^|[^A-Za-z_-])(error)(?:$|[^A-Za-z_-])", Color = 0xFF0000 }]));

        List<(int Start, int Length)> ranges = HighlightRules.Ranges(rule, "an error here");

        (int start, int length) = Assert.Single(ranges);
        Assert.Equal(3, start);
        Assert.Equal(5, length);
    }

    [Fact]
    public void CaseIsToldApartOnlyWhereTheRuleSaysSo()
    {
        var loose = new HighlightRule { Pattern = "(ERROR)", Color = 0xFF0000 };
        var strict = new HighlightRule { Pattern = "(ERROR)", Color = 0xFF0000, CaseSensitive = true };

        var compiled = HighlightRules.Compile([loose, strict]);

        Assert.Single(HighlightRules.Ranges(compiled[0], "an error here"));
        Assert.Empty(HighlightRules.Ranges(compiled[1], "an error here"));
        Assert.Single(HighlightRules.Ranges(compiled[1], "an ERROR here"));
    }

    [Fact]
    public void AnUnderlineGoesWithTheRule()
    {
        HighlightStyle rule = Assert.Single(HighlightRules.Compile([new HighlightRule { Pattern = "(http://x)", Color = 0x00FF00, Underline = true }]));

        Assert.True(rule.Underline);
    }
}

public class TerminalFontTests
{
    [Fact]
    public void TheFontTheTerminalStartsWithComesWithTheApp()
    {
        Elio.UI.Terminal.TerminalFonts fonts = Elio.UI.Terminal.TerminalFonts.For(1, 13, 0, 0, "DejaVu Sans Mono");

        Assert.True(fonts.CellWidth > 0);
        Assert.True(fonts.CellHeight > 0);
    }

    [Fact]
    public void AFamilyTheComputerDoesNotHaveFallsBackToTheOneTheAppBrings()
    {
        Elio.UI.Terminal.TerminalFonts missing = Elio.UI.Terminal.TerminalFonts.For(1, 13, 0, 0, "No Such Font Family 12345");
        Elio.UI.Terminal.TerminalFonts jetBrains = Elio.UI.Terminal.TerminalFonts.For(1, 13, 0, 0, "JetBrains Mono");

        Assert.Equal(jetBrains.CellWidth, missing.CellWidth);
        Assert.Equal(jetBrains.CellHeight, missing.CellHeight);
    }

    [Theory]
    [InlineData("JetBrains Mono ExtraLight")]
    [InlineData("JetBrains Mono Light")]
    [InlineData("JetBrains Mono")]
    [InlineData("DejaVu Sans Mono")]
    public void EveryFontTheAppBringsCanBeLoaded(string family)
    {
        Elio.UI.Terminal.TerminalFonts fonts = Elio.UI.Terminal.TerminalFonts.For(1, 13, 0, 0, family);

        Assert.True(fonts.CellWidth > 0);
        Assert.True(fonts.CellHeight > 0);
    }

    [Fact]
    public void TheTerminalStartsInAFontThatIsHinted()
    {
        // Hinting is what keeps a stem on the pixel grid, and so what keeps the text sharp on a screen that is not
        // a high-density one. DejaVu Sans Mono carries those instructions; JetBrains Mono does not.
        Assert.Equal("DejaVu Sans Mono", new AppSettings().TerminalFont);
        Assert.Contains(new AppSettings().TerminalFont, Elio.UI.Terminal.TerminalFonts.Bundled);
    }

    [Fact]
    public void TheThinFontIsInTheListSettingsOffers()
    {
        IReadOnlyList<string> families = Elio.UI.Terminal.TerminalFonts.Monospaced();

        Assert.Contains("DejaVu Sans Mono", families);
        Assert.Contains("JetBrains Mono", families);
    }
}
