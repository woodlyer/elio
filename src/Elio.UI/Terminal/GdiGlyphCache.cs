using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using SkiaSharp;

namespace Elio.UI.Terminal;

/// <summary>
/// Rasterizes individual terminal glyphs with Win32 GDI (ExtTextOutW) into 1:1 device-pixel SKImages so Skia can
/// blit them with nearest-neighbor sampling. This reproduces the hinting and embedded bitmap strikes of Windows
/// native terminals (such as MobaXterm and PuTTY) without affecting non-Windows platforms.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class GdiGlyphCache : IDisposable
{
    public readonly record struct GlyphEntry(SKImage Image, int WidthPx, int HeightPx, int OffsetX);

    private const int DefaultCharset = 1;
    private const int Gb2312Charset = 134;
    private const int OutDefaultPrecis = 0;
    private const int ClipDefaultPrecis = 0;
    private const int DefaultQuality = 0;
    private const int NonAntialiasedQuality = 3;
    private const int AntialiasedQuality = 4;

    // Light-on-dark gamma lift for small anti-aliased GDI text: compensates for linear alpha blending on dark
    // backgrounds so thin 1px stems at 10-14px stay crisp and readable instead of looking dim and muddy.
    private static readonly byte[] AlphaBoost = BuildAlphaBoost();

    private static byte[] BuildAlphaBoost()
    {
        byte[] lut = new byte[256];
        for (int i = 0; i < 256; i++)
            lut[i] = (byte)Math.Clamp((int)Math.Round(Math.Pow(i / 255.0, 0.72) * 255.0), 0, 255);
        return lut;
    }
    private const int FixedPitch = 1;
    private const int DefaultPitch = 0;
    private const int TransparentBk = 1;
    private const int GgiMarkNonExistingGlyphs = 0x0001;
    private const int TaTop = 0;
    private const int TaLeft = 0;
    private const int BiRgb = 0;
    private const int DibRgbColors = 0;

    private static readonly Lock BundledLock = new();
    private static bool _bundledRegistered;
    private static readonly List<nint> BundledHandles = [];

    private static readonly Dictionary<string, (string Face, int RegularWeight, int BoldWeight)> BundledFaces = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DejaVu Sans Mono"] = ("DejaVu Sans Mono", 400, 700),
        ["JetBrains Mono"] = ("JetBrains Mono", 400, 700),
        ["JetBrains Mono Light"] = ("JetBrains Mono", 300, 400),
        ["JetBrains Mono ExtraLight"] = ("JetBrains Mono", 200, 300),
    };

    private static readonly string[] BundledFiles =
    [
        "DejaVuSansMono-Regular",
        "DejaVuSansMono-Bold",
        "DejaVuSansMono-Italic",
        "DejaVuSansMono-BoldItalic",
        "JetBrainsMono-ExtraLight",
        "JetBrainsMono-ExtraLightItalic",
        "JetBrainsMono-Light",
        "JetBrainsMono-LightItalic",
        "JetBrainsMono-Regular",
        "JetBrainsMono-Bold",
        "JetBrainsMono-Italic",
        "JetBrainsMono-BoldItalic",
    ];

    private readonly nint _hdc;
    private readonly nint[] _latinFonts = new nint[4];
    private readonly nint[] _cjkFonts = new nint[4];
    private readonly Dictionary<ulong, GlyphEntry?> _cache = [];
    private readonly Dictionary<int, (nint Bitmap, nint Bits)> _dibs = [];
    private readonly int _cellWidthPx;
    private readonly int _cellHeightPx;
    private readonly int _verticalOffsetPx;
    private readonly int _cjkVerticalOffsetPx;
    private bool _disposed;

    public int CellWidthPx => _cellWidthPx;
    public int CellHeightPx => _cellHeightPx;

    public GdiGlyphCache(string family, double scale, float size, float lineSpacing, float letterSpacing, bool crispPixels)
    {
        EnsureBundledFontsRegistered();

        int pixelHeight = Math.Max(6, (int)MathF.Round(size * (float)scale));
        int quality = crispPixels ? NonAntialiasedQuality : AntialiasedQuality;

        string face = family;
        int regularWeight = 400;
        int boldWeight = 700;
        if (BundledFaces.TryGetValue(family, out var mapped))
        {
            face = mapped.Face;
            regularWeight = mapped.RegularWeight;
            boldWeight = mapped.BoldWeight;
        }

        _hdc = CreateCompatibleDC(0);
        SetBkMode(_hdc, TransparentBk);
        SetTextColor(_hdc, 0x00FFFFFFu);
        SetTextAlign(_hdc, TaLeft | TaTop);

        for (int i = 0; i < 4; i++)
        {
            bool bold = (i & 1) != 0;
            bool italic = (i & 2) != 0;
            _latinFonts[i] = CreateGdiFont(face, pixelHeight, bold ? boldWeight : regularWeight, italic, DefaultCharset, quality, FixedPitch);
        }

        // Measure the primary Latin regular font with GDI so CellWidth/CellHeight match native Windows metrics.
        nint prev = SelectObject(_hdc, _latinFonts[0]);
        GetTextMetricsW(_hdc, out TEXTMETRICW tm);
        int mWidth = GetCharWidth(_hdc, 'M');
        SelectObject(_hdc, prev);

        int rawAdvance = mWidth > 0 ? mWidth : tm.tmAveCharWidth;
        _cellWidthPx = Math.Max(1, rawAdvance + (int)MathF.Round(letterSpacing * (float)scale));
        int lineExtraPx = (int)MathF.Round(lineSpacing * (float)scale);
        _cellHeightPx = Math.Max(1, tm.tmHeight + lineExtraPx);
        _verticalOffsetPx = lineExtraPx / 2;

        // If the chosen terminal font is itself a CJK face (e.g. SimHei / 黑体), use it for CJK glyphs too;
        // otherwise default to NSimSun with cWidth = _cellWidthPx so CJK glyphs fill the 2-cell slot squarely.
        string cjkFace = IsCjkFace(face) ? face : "NSimSun";
        int cjkHeightPx = Math.Max(6, Math.Min(pixelHeight, _cellHeightPx));
        // For NSimSun/SimSun at small sizes (<= 16px), DEFAULT_QUALITY lets Windows use crisp embedded bitmap strikes
        // just like MobaXterm and PuTTY.
        int cjkQuality = !crispPixels && cjkHeightPx <= 16 && (cjkFace.Equals("NSimSun", StringComparison.OrdinalIgnoreCase) || cjkFace.Equals("SimSun", StringComparison.OrdinalIgnoreCase))
            ? DefaultQuality
            : quality;
        for (int i = 0; i < 4; i++)
        {
            bool bold = (i & 1) != 0;
            bool italic = (i & 2) != 0;
            _cjkFonts[i] = CreateGdiFont(cjkFace, cjkHeightPx, bold ? 700 : 400, italic, Gb2312Charset, cjkQuality, DefaultPitch, _cellWidthPx);
        }

        prev = SelectObject(_hdc, _cjkFonts[0]);
        GetTextMetricsW(_hdc, out TEXTMETRICW cjkTm);
        SelectObject(_hdc, prev);
        _cjkVerticalOffsetPx = Math.Max(0, (_cellHeightPx - cjkTm.tmHeight) / 2);
    }

    public bool TryGetGlyph(uint codepoint, bool bold, bool italic, out GlyphEntry entry)
    {
        if (_disposed || codepoint is 0 or ' ' || codepoint > 0xFFFF)
        {
            entry = default;
            return false;
        }

        ulong key = codepoint | (bold ? 1UL << 32 : 0) | (italic ? 1UL << 33 : 0);
        if (_cache.TryGetValue(key, out GlyphEntry? cached))
        {
            if (cached is GlyphEntry hit)
            {
                entry = hit;
                return true;
            }

            entry = default;
            return false;
        }

        GlyphEntry? rendered = Rasterize((char)codepoint, bold, italic);
        _cache[key] = rendered;
        if (rendered is GlyphEntry result)
        {
            entry = result;
            return true;
        }

        entry = default;
        return false;
    }

    private GlyphEntry? Rasterize(char ch, bool bold, bool italic)
    {
        int styleIndex = (bold ? 1 : 0) + (italic ? 2 : 0);
        bool cjk = IsCjkCodepoint(ch);

        nint font = cjk ? _cjkFonts[styleIndex] : _latinFonts[styleIndex];
        nint prev = SelectObject(_hdc, font);

        if (!HasGlyph(_hdc, ch))
        {
            nint fallback = cjk ? _latinFonts[styleIndex] : _cjkFonts[styleIndex];
            SelectObject(_hdc, fallback);
            if (!HasGlyph(_hdc, ch))
            {
                SelectObject(_hdc, prev);
                return null;
            }
        }

        // Only handle standard single-width (ASCII/narrow) and double-width (CJK) glyphs in GDI;
        // let Skia handle exotic symbols, arrows, box-drawing, and emoji seamlessly.
        bool wide = cjk && ch >= 0x2E80;
        int glyphWidthPx = wide ? _cellWidthPx * 2 : _cellWidthPx;

        // Add 1px horizontal headroom when a glyph overflows its cell slightly (e.g., italics or wide punctuation).
        int bmpWidth = Math.Max(1, glyphWidthPx + 2);
        int bmpHeight = Math.Max(1, _cellHeightPx);
        var (dib, bits) = GetOrCreateDib(bmpWidth, bmpHeight);

        nint prevBmp = SelectObject(_hdc, dib);

        int byteCount = bmpWidth * bmpHeight * 4;
        byte[] buffer = new byte[byteCount];
        Marshal.Copy(buffer, 0, bits, byteCount);

        string text = ch.ToString();
        int drawX = 0;
        if (wide)
        {
            int actualWidth = GetCharWidth(_hdc, ch);
            if (actualWidth > 0 && actualWidth < glyphWidthPx) drawX = (glyphWidthPx - actualWidth) / 2;
        }

        int drawY = wide ? _cjkVerticalOffsetPx : _verticalOffsetPx;
        ExtTextOutW(_hdc, drawX, drawY, 0, 0, text, 1, 0);
        GdiFlush();

        Marshal.Copy(bits, buffer, 0, byteCount);
        SelectObject(_hdc, prevBmp);
        SelectObject(_hdc, prev);

        // Convert white-on-black DIB coverage into premultiplied white alpha pixels for tinting with SKColorFilter,
        // applying a light-on-dark gamma lift so small fonts stay sharp and legible.
        for (int i = 0; i < buffer.Length; i += 4)
        {
            byte b = buffer[i];
            byte g = buffer[i + 1];
            byte r = buffer[i + 2];
            byte a = AlphaBoost[Math.Max(r, Math.Max(g, b))];
            buffer[i] = a;
            buffer[i + 1] = a;
            buffer[i + 2] = a;
            buffer[i + 3] = a;
        }

        var info = new SKImageInfo(bmpWidth, bmpHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        SKImage? image = SKImage.FromPixelCopy(info, buffer, bmpWidth * 4);
        if (image is null) return null;

        return new GlyphEntry(image, bmpWidth, bmpHeight, 0);
    }

    private (nint Bitmap, nint Bits) GetOrCreateDib(int width, int height)
    {
        int key = (width << 16) | height;
        if (_dibs.TryGetValue(key, out var found)) return found;

        var bmi = new BITMAPINFO
        {
            bmiHeader = new BITMAPINFOHEADER
            {
                biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = width,
                biHeight = -height, // top-down DIB
                biPlanes = 1,
                biBitCount = 32,
                biCompression = BiRgb,
            },
        };

        nint bitmap = CreateDIBSection(_hdc, ref bmi, DibRgbColors, out nint bits, 0, 0);
        var entry = (bitmap, bits);
        _dibs[key] = entry;
        return entry;
    }

    private static bool HasGlyph(nint hdc, char ch)
    {
        ushort[] indices = new ushort[1];
        uint count = GetGlyphIndicesW(hdc, ch.ToString(), 1, indices, GgiMarkNonExistingGlyphs);
        return count == 1 && indices[0] != 0xFFFF && indices[0] != 0;
    }

    private static int GetCharWidth(nint hdc, char ch)
    {
        if (!GetCharABCWidthsW(hdc, ch, ch, out ABC abc)) return 0;
        return abc.abcA + (int)abc.abcB + abc.abcC;
    }

    private static nint CreateGdiFont(string faceName, int pixelHeight, int weight, bool italic, int charset, int quality, int pitch, int width = 0) =>
        CreateFontW(
            -pixelHeight,
            width,
            0,
            0,
            weight,
            italic ? 1u : 0u,
            0,
            0,
            (uint)charset,
            OutDefaultPrecis,
            ClipDefaultPrecis,
            (uint)quality,
            (uint)pitch,
            faceName);

    private static bool IsCjkCodepoint(char ch) =>
        ch is (>= '\u4E00' and <= '\u9FFF')
            or (>= '\u3400' and <= '\u4DBF')
            or (>= '\u3000' and <= '\u303F')
            or (>= '\uFF00' and <= '\uFFEF');

    private static bool IsCjkFace(string face) =>
        face.Contains("SimHei", StringComparison.OrdinalIgnoreCase)
        || face.Contains("黑体", StringComparison.Ordinal)
        || face.Contains("SimSun", StringComparison.OrdinalIgnoreCase)
        || face.Contains("宋体", StringComparison.Ordinal)
        || face.Contains("YaHei", StringComparison.OrdinalIgnoreCase)
        || face.Contains("雅黑", StringComparison.Ordinal)
        || face.Contains("DengXian", StringComparison.OrdinalIgnoreCase)
        || face.Contains("FangSong", StringComparison.OrdinalIgnoreCase)
        || face.Contains("KaiTi", StringComparison.OrdinalIgnoreCase)
        || face.Contains("Sarasa", StringComparison.OrdinalIgnoreCase);

    private static void EnsureBundledFontsRegistered()
    {
        lock (BundledLock)
        {
            if (_bundledRegistered) return;
            _bundledRegistered = true;

            foreach (string name in BundledFiles)
            {
                using Stream? stream = typeof(GdiGlyphCache).Assembly.GetManifestResourceStream($"Elio.UI.Fonts.{name}.ttf");
                if (stream is null) continue;

                byte[] bytes = new byte[stream.Length];
                stream.ReadExactly(bytes);

                nint mem = Marshal.AllocHGlobal(bytes.Length);
                try
                {
                    Marshal.Copy(bytes, 0, mem, bytes.Length);
                    nint handle = AddFontMemResourceEx(mem, (uint)bytes.Length, 0, out _);
                    if (handle != 0) BundledHandles.Add(handle);
                }
                finally
                {
                    Marshal.FreeHGlobal(mem);
                }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        foreach (GlyphEntry? entry in _cache.Values) entry?.Image.Dispose();
        _cache.Clear();

        foreach (var (bitmap, _) in _dibs.Values) DeleteObject(bitmap);
        _dibs.Clear();

        foreach (nint font in _latinFonts)
            if (font != 0) DeleteObject(font);
        foreach (nint font in _cjkFonts)
            if (font != 0) DeleteObject(font);

        if (_hdc != 0) DeleteDC(_hdc);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TEXTMETRICW
    {
        public int tmHeight;
        public int tmAscent;
        public int tmDescent;
        public int tmInternalLeading;
        public int tmExternalLeading;
        public int tmAveCharWidth;
        public int tmMaxCharWidth;
        public int tmWeight;
        public int tmOverhang;
        public int tmDigitizedAspectX;
        public int tmDigitizedAspectY;
        public ushort tmFirstChar;
        public ushort tmLastChar;
        public ushort tmDefaultChar;
        public ushort tmBreakChar;
        public byte tmItalic;
        public byte tmUnderlined;
        public byte tmStruckOut;
        public byte tmPitchAndFamily;
        public byte tmCharSet;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ABC
    {
        public int abcA;
        public uint abcB;
        public int abcC;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public int biCompression;
        public int biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public int biClrUsed;
        public int biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
        public uint bmiColors;
    }

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateFontW(
        int cHeight,
        int cWidth,
        int cEscapement,
        int cOrientation,
        int cWeight,
        uint bItalic,
        uint bUnderline,
        uint bStrikeOut,
        uint iCharSet,
        uint iOutPrecision,
        uint iClipPrecision,
        uint iQuality,
        uint iPitchAndFamily,
        string pszFaceName);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint hdc);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint hdc, nint h);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint ho);

    [DllImport("gdi32.dll")]
    private static extern int SetBkMode(nint hdc, int mode);

    [DllImport("gdi32.dll")]
    private static extern uint SetTextColor(nint hdc, uint color);

    [DllImport("gdi32.dll")]
    private static extern uint SetTextAlign(nint hdc, uint align);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetTextMetricsW(nint hdc, out TEXTMETRICW lptm);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCharABCWidthsW(nint hdc, uint wFirst, uint wLast, out ABC lpABC);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetGlyphIndicesW(nint hdc, string lpstr, int c, [Out] ushort[] pgi, uint fl);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ExtTextOutW(nint hdc, int x, int y, uint options, nint lprect, string lpString, uint c, nint lpDx);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GdiFlush();

    [DllImport("gdi32.dll")]
    private static extern nint CreateDIBSection(nint hdc, ref BITMAPINFO pbmi, uint usage, out nint ppvBits, nint hSection, uint offset);

    [DllImport("gdi32.dll")]
    private static extern nint AddFontMemResourceEx(nint pbFont, uint cbFont, nint pdv, out uint pcFonts);
}
