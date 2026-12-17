using System.Text.RegularExpressions;
using Elio.Core;

namespace Elio.UI.Terminal;

/// <summary>Turns the highlight rules of the settings into what the renderer looks for in a line of output.</summary>
internal static class HighlightRules
{
    /// <summary>
    /// Compiles the rules in the order they are written. A rule that cannot be used costs that one rule and not
    /// the terminal, and the ones after it still apply.
    /// </summary>
    public static List<HighlightStyle> Compile(IEnumerable<HighlightRule> rules)
    {
        var compiled = new List<HighlightStyle>();
        foreach (HighlightRule rule in rules)
        {
            if (string.IsNullOrWhiteSpace(rule.Pattern)) continue;

            try
            {
                compiled.Add(new HighlightStyle(
                    new Regex(Pattern(rule.Pattern), Options(rule)),
                    rule.Color,
                    rule.Background,
                    rule.Underline));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
            {
                // A pattern that cannot be read is left out.
            }
        }

        return compiled;
    }

    // Case is folded unless the rule says otherwise, and a pattern is never allowed to backtrack: output comes from
    // a server, and a line of it must not be able to stall the terminal.
    private static RegexOptions Options(HighlightRule rule)
    {
        RegexOptions options = RegexOptions.NonBacktracking | RegexOptions.CultureInvariant;
        return rule.CaseSensitive ? options : options | RegexOptions.IgnoreCase;
    }

    /// <summary>
    /// The pattern to look for. A rule that is only letters and digits marks that word and not the middle of a
    /// longer one, as <c>error</c> does not mark <c>errors</c>. Anything else is a pattern already and is taken as
    /// it is written. Words of other scripts, Chinese for one, are found where they stand: their letters have no
    /// word boundaries to speak of.
    /// </summary>
    public static string Pattern(string text)
    {
        string trimmed = text.Trim();
        if (!IsPlainWord(trimmed)) return trimmed;

        // The word is marked on its own, between the characters that can stand next to one: what comes before may not
        // be a letter or a dash, and neither may what comes after. The word is the first group, so the characters
        // found around it are not colored with it.
        return "(?:^|[^A-Za-z_&-])(" + Regex.Escape(trimmed) + ")(?:$|[^A-Za-z_-])";
    }

    /// <summary>Whether the text is a word rather than a pattern, and one whose letters have word boundaries.</summary>
    public static bool IsPlainWord(string text)
    {
        if (text.Length == 0) return false;

        foreach (char c in text)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or ' ')) return false;
        }

        return true;
    }

    /// <summary>
    /// The parts of a line a rule marks, as ranges of cells.
    /// </summary>
    /// <param name="line">The line, one character per cell.</param>
    /// <remarks>
    /// A pattern that has a group marks what the group holds and nothing else, which is what the syntax definitions
    /// of other clients are written for: the characters a pattern needs around a word to know where the word starts
    /// are there to find it, not to be colored. A pattern without groups marks all that it matches.
    /// </remarks>
    public static List<(int Start, int Length)> Ranges(HighlightStyle rule, string line)
    {
        var ranges = new List<(int Start, int Length)>();
        if (!rule.HasGroup)
        {
            foreach (ValueMatch match in rule.Pattern.EnumerateMatches(line)) ranges.Add((match.Index, match.Length));
            return ranges;
        }

        for (Match match = rule.Pattern.Match(line); match.Success; match = match.NextMatch())
        {
            Group group = match.Groups[1].Success ? match.Groups[1] : match;
            if (group.Length > 0) ranges.Add((group.Index, group.Length));
        }

        return ranges;
    }
}
