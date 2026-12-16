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
                    new Regex(Pattern(rule.Pattern), RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
                    rule.Color,
                    rule.Background));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
            {
                // A pattern that cannot be read is left out.
            }
        }

        return compiled;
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

        // Output comes from the server, so a pattern must never be able to stall on it.
        return $@"\b{Regex.Escape(trimmed)}\b";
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
}
