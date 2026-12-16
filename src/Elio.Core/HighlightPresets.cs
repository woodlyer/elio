namespace Elio.Core;

/// <summary>
/// The rules new settings start with: the words and shapes that matter in the output of servers and build tools,
/// colored the way other terminal clients color them. They can be edited, removed or added to in Settings.
/// </summary>
public static class HighlightPresets
{
    /// <summary>The colors the presets use, dull enough to leave the program's own colors alone.</summary>
    private const uint Red = 0xFF6B6B;
    private const uint Amber = 0xFFB86C;
    private const uint Green = 0x7EE787;
    private const uint Blue = 0x6CB6FF;
    private const uint Purple = 0xBD93F9;
    private const uint Grey = 0x8B949E;

    // Text behind the words that mean something went wrong, so that a failure is seen before it is read.
    private const uint RedBackground = 0x3A1111;
    private const uint AmberBackground = 0x33260F;

    public static List<HighlightRule> Create() =>
    [
        new() { Pattern = @"\b(error|errors|failed|failure|fatal|panic|exception|denied)\b", Color = Red, Background = RedBackground },
        new() { Pattern = @"\b(warn|warning|warnings|deprecated)\b", Color = Amber, Background = AmberBackground },
        new() { Pattern = @"\b(ok|success|succeeded|passed|done)\b", Color = Green },
        new() { Pattern = @"\b(info|notice)\b", Color = Blue },
        new() { Pattern = @"\b(debug|trace|verbose)\b", Color = Grey },
        new() { Pattern = @"\b\d{1,3}(\.\d{1,3}){3}\b", Color = Purple },
        new() { Pattern = @"https?://[^\s""']+", Color = Blue },
        new() { Pattern = @"\b\d+(\.\d+)?(ms|s|us|µs|ns|MB|GB|KB)\b", Color = Grey },
    ];
}
