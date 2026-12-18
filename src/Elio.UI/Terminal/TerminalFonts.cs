using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace Elio.UI.Terminal;

/// <summary>The fonts and cell size for one display scale and text size. Glyph lookups only happen on the render thread.</summary>
internal sealed class TerminalFonts
{
    private const int MaxCachedLigatures = 4096;

    // Two fonts come with the app, so a terminal looks the same everywhere: JetBrains Mono, which is wide and
    // sturdy, and DejaVu Sans Mono, which is thin and narrow, as the font of the client this one follows is. Any
    // font installed on the computer can be used as well; a family that cannot be found falls back to the first.
    private const string JetBrains = "JetBrains Mono";
    private const string JetBrainsLight = "JetBrains Mono Light";
    private const string JetBrainsExtraLight = "JetBrains Mono ExtraLight";
    private const string DejaVu = "DejaVu Sans Mono";

    /// <summary>The fonts that come with the app, by the name settings use for them, thinnest first.</summary>
    public static IReadOnlyList<string> Bundled { get; } = [JetBrainsExtraLight, JetBrainsLight, JetBrains, DejaVu];

    // The files of each, in the order a font is asked for: regular, bold, italic, bold and italic. A light family has
    // no bold of its own, so bold is its next weight up, which is still lighter than the family below it.
    private static readonly Dictionary<string, string[]> Files = new(StringComparer.OrdinalIgnoreCase)
    {
        [JetBrains] = ["JetBrainsMono-Regular", "JetBrainsMono-Bold", "JetBrainsMono-Italic", "JetBrainsMono-BoldItalic"],
        [JetBrainsLight] = ["JetBrainsMono-Light", "JetBrainsMono-Regular", "JetBrainsMono-LightItalic", "JetBrainsMono-Italic"],
        [JetBrainsExtraLight] = ["JetBrainsMono-ExtraLight", "JetBrainsMono-Light", "JetBrainsMono-ExtraLightItalic", "JetBrainsMono-LightItalic"],
        [DejaVu] = ["DejaVuSansMono-Regular", "DejaVuSansMono-Bold", "DejaVuSansMono-Italic", "DejaVuSansMono-BoldItalic"],
    };

    private static readonly Dictionary<string, SKTypeface[]> Loaded = [];
    private static readonly Dictionary<(string, double, double, double, double), TerminalFonts> Cache = [];

    private readonly float _size;
    private readonly float _lineSpacing;
    private readonly float _letterSpacing;
    private readonly string _family;
    private readonly SKFont[] _styles = new SKFont[4];
    private readonly Dictionary<ulong, (SKFont Font, ushort Glyph)> _glyphs = [];
    private readonly Dictionary<string, SKFont> _fallbacks = [];
    private readonly Dictionary<(string, SKFont), (ushort[], SKPoint[])> _clusters = [];
    private readonly Dictionary<(string, SKFont), ushort[]?> _ligatures = [];
    private readonly Dictionary<SKTypeface, SKShaper> _shapers = [];

    public float CellWidth { get; }
    public float CellHeight { get; }
    public float Baseline { get; }
    public float UnderlineOffset { get; }
    public double Scale { get; }

    /// <summary>The extra pixels of height each line is given, and of width each character is given.</summary>
    public float LineSpacing => _lineSpacing;
    public float LetterSpacing => _letterSpacing;

    /// <param name="lineSpacing">Extra pixels between two lines, on top of what the font's own metrics ask for.</param>
    /// <param name="letterSpacing">Extra pixels after each character. Small values keep a grid of characters lined up;</param>
    /// <param name="family">The font's family name, from <see cref="Bundled"/> or from the computer. Null is the first of them.</param>
    public static TerminalFonts For(double scale, double size, double lineSpacing = 0, double letterSpacing = 0, string? family = null)
    {
        string name = string.IsNullOrWhiteSpace(family) ? JetBrains : family.Trim();
        lock (Cache)
        {
            var key = (name, scale, size, lineSpacing, letterSpacing);
            if (!Cache.TryGetValue(key, out TerminalFonts? fonts)) Cache[key] = fonts = new TerminalFonts(scale, (float)size, (float)lineSpacing, (float)letterSpacing, name);
            return fonts;
        }
    }

    private TerminalFonts(double scale, float size, float lineSpacing, float letterSpacing, string family)
    {
        Scale = scale;
        _size = size;
        _lineSpacing = lineSpacing;
        _letterSpacing = letterSpacing;
        _family = family;

        SKTypeface[] typefaces = TypefacesFor(family);
        for (int i = 0; i < _styles.Length; i++) _styles[i] = Configure(new SKFont(typefaces[i], _size));

        // The grid is rounded to whole device pixels, otherwise neighbouring cells drift apart.
        SKFont regular = _styles[0];
        regular.GetFontMetrics(out SKFontMetrics metrics);
        float deviceScale = (float)scale;
        CellWidth = MathF.Max(1, MathF.Round((regular.MeasureText("M") + letterSpacing) * deviceScale) / deviceScale);
        CellHeight = MathF.Max(1, MathF.Ceiling(((metrics.Descent - metrics.Ascent) + lineSpacing) * deviceScale) / deviceScale);

        // Extra height is split evenly above and below the text, so a line sits in the middle of its cell
        // rather than at the top of a taller one. Without any the baseline is where the font puts it.
        Baseline = MathF.Round((-metrics.Ascent + (lineSpacing / 2)) * deviceScale) / deviceScale;
        UnderlineOffset = Math.Max(metrics.UnderlinePosition ?? 2, 1);
    }

    // The four styles of one family: from the app's own files when it is one of the two it brings, and from the
    // computer otherwise. A family the computer does not have is answered with the app's first font, so that a
    // settings file written elsewhere still opens a terminal.
    private static SKTypeface[] TypefacesFor(string family)
    {
        lock (Loaded)
        {
            if (Loaded.TryGetValue(family, out SKTypeface[]? found)) return found;
            Loaded[family] = found = Load(family);
            return found;
        }
    }

    private static SKTypeface[] Load(string family)
    {
        if (Files.TryGetValue(family, out string[]? files)) return [.. files.Select(name => FromFile(name))];

        SKTypeface[] installed =
        [
            Installed(family, SKFontStyle.Normal),
            Installed(family, SKFontStyle.Bold),
            Installed(family, SKFontStyle.Italic),
            Installed(family, SKFontStyle.BoldItalic),
        ];

        // A name nothing knows is answered with a default face, which is not the family that was asked for.
        if (installed[0].FamilyName.Trim().Equals(family, StringComparison.OrdinalIgnoreCase)) return installed;

        foreach (SKTypeface typeface in installed) typeface.Dispose();
        return Load(JetBrains);
    }

    private static SKTypeface FromFile(string name)
    {
        using Stream stream = typeof(TerminalFonts).Assembly.GetManifestResourceStream($"Elio.UI.Fonts.{name}.ttf")!;
        return SKTypeface.FromStream(stream);
    }

    private static SKTypeface Installed(string family, SKFontStyle style) =>
        SKTypeface.FromFamilyName(family, style) ?? SKTypeface.Default;

    /// <summary>
    /// The families on this computer that would sit in a terminal's grid, which is any whose letters are all as
    /// wide as one another, with the two the app brings in front.
    /// </summary>
    public static IReadOnlyList<string> Monospaced()
    {
        var families = new List<string>(Bundled);
        var known = new HashSet<string>(Bundled, StringComparer.OrdinalIgnoreCase);

        foreach (string family in SKFontManager.Default.FontFamilies.OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
        {
            if (known.Contains(family)) continue;

            using SKTypeface? typeface = SKTypeface.FromFamilyName(family);
            if (typeface is null) continue;

            using var font = new SKFont(typeface);
            if (!font.MeasureText("M").Equals(font.MeasureText("i"))) continue;

            known.Add(family);
            families.Add(family);
        }

        return families;
    }

    private static SKFont Configure(SKFont font)
    {
        // Hinting is what keeps a stem on the pixel grid, and so what keeps the text sharp on a screen that is not
        // a high-density one: it does nothing for a font that carries no instructions of its own, and a good deal
        // for one that does. Greyscale smoothing, not subpixel: a subpixel renderer tints the edges of letters,
        // which on a dark background reads as colour rather than as sharpness.
        font.Edging = SKFontEdging.Antialias;
        font.Hinting = SKFontHinting.Slight;
        font.Subpixel = true;
        return font;
    }

    public SKFont Style(bool bold, bool italic) => _styles[(bold ? 1 : 0) + (italic ? 2 : 0)];

    public (SKFont Font, ushort Glyph) Resolve(uint codepoint, bool bold, bool italic)
    {
        ulong key = codepoint | (bold ? 1UL << 32 : 0) | (italic ? 1UL << 33 : 0);
        if (_glyphs.TryGetValue(key, out var found)) return found;

        SKFont font = Style(bold, italic);
        ushort glyph = font.GetGlyph((int)codepoint);
        if (glyph == 0)
        {
            SKFont? fallback = Fallback(codepoint, bold, italic);
            if (fallback is not null && fallback.GetGlyph((int)codepoint) is var other && other != 0) (font, glyph) = (fallback, other);
        }

        return _glyphs[key] = (font, glyph);
    }

    private SKShaper Shaper(SKFont font)
    {
        if (!_shapers.TryGetValue(font.Typeface, out SKShaper? shaper)) _shapers[font.Typeface] = shaper = new SKShaper(font.Typeface);
        return shaper;
    }

    /// <summary>Places a character made of several code points, such as a letter with a combining accent.</summary>
    public (ushort[] Glyphs, SKPoint[] Positions) Shape(string cluster, SKFont font)
    {
        var key = (cluster, font);
        if (_clusters.TryGetValue(key, out var shaped)) return shaped;

        SKShaper.Result result = Shaper(font).Shape(cluster, 0, 0, font);
        return _clusters[key] = (result.Codepoints.Select(c => (ushort)c).ToArray(), result.Points);
    }

    /// <summary>
    /// Swaps in ligature glyphs for a run of cells. The font keeps one glyph per cell, so the grid is unaffected.
    /// </summary>
    public void ApplyLigatures(string text, SKFont font, Span<ushort> glyphs)
    {
        var key = (text, font);
        if (!_ligatures.TryGetValue(key, out ushort[]? shaped))
        {
            if (_ligatures.Count >= MaxCachedLigatures) _ligatures.Clear();

            uint[] output = Shaper(font).Shape(text, 0, 0, font).Codepoints;
            shaped = output.Length == text.Length ? output.Select(c => (ushort)c).ToArray() : null;
            _ligatures[key] = shaped;
        }

        shaped?.CopyTo(glyphs);
    }

    private SKFont? Fallback(uint codepoint, bool bold, bool italic)
    {
        var style = (bold, italic) switch
        {
            (true, true) => SKFontStyle.BoldItalic,
            (true, false) => SKFontStyle.Bold,
            (false, true) => SKFontStyle.Italic,
            _ => SKFontStyle.Normal,
        };

        SKTypeface? typeface = SKFontManager.Default.MatchCharacter(_family, style, null, (int)codepoint);
        if (typeface is null) return null;

        string name = $"{typeface.FamilyName}/{typeface.FontWeight}/{typeface.FontSlant}";
        if (!_fallbacks.TryGetValue(name, out SKFont? font)) _fallbacks[name] = font = Configure(new SKFont(typeface, _size));
        return font;
    }
}
