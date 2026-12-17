using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using BinaryKits.Zpl.Viewer;
using BinaryKits.Zpl.Viewer.ElementDrawers;
using SkiaSharp;

namespace PAL_Labels_Printer.Labels;

/// <summary>
/// Draws a filled label offline with BinaryKits.Zpl.Viewer. The Zebra printer fonts do not exist on Windows, so text
/// is drawn with similar fonts: positions, sizes, line widths and the barcode match the printout, letter shapes do not
/// exactly.
/// </summary>
internal static partial class LabelPreview
{
    private const int DotsPerMm = 8; // 203 dpi

    // Pixels per printer dot: the view shrinks the label, and shrinking a larger drawing keeps text and bars sharp.
    private const int Scale = 2;

    private static readonly DrawerOptions Options = CreateOptions();

    /// <summary>
    /// Font 0 is drawn with the embedded <c>font0-preview.otf</c> (built by <c>tools/make_preview_font.py</c>), which
    /// has the advance widths and cap height of font 0, its long '-' included; the viewer's own '-' replacement is off.
    /// A printer TrueType font (<c>^A@</c>; the viewer drops its file name) is drawn with Arial: ZebraDesigner exports
    /// the printer's Swiss 721 (<c>TT0003M_</c>) that way, and Arial has its widths.
    /// </summary>
    private static DrawerOptions CreateOptions()
    {
        var options = new DrawerOptions { ReplaceDashWithEnDash = false, OpaqueBackground = true };
        using var stream = typeof(LabelPreview).Assembly.GetManifestResourceStream("font0-preview.otf")!;
        var font0 = SKTypeface.FromData(SKData.Create(stream));
        var trueType = SKTypeface.FromFamilyName("Arial");
        var fallback = options.FontManager.FontLoader;
        options.FontManager.FontLoader = name => name switch { "0" => font0, "@" => trueType, _ => fallback(name) };
        return options;
    }

    // shortcut: one drawing at a time, since the viewer's thread safety is not documented; fine for one label per selection.
    private static readonly Lock Gate = new();

    /// <summary>
    /// Draws the first label of <paramref name="zpl"/>, sized <paramref name="widthDots"/> × <paramref name="heightDots"/>,
    /// off the UI thread, at <see cref="Scale"/> pixels per dot.
    /// </summary>
    public static Task<Bitmap> RenderAsync(string zpl, int widthDots, int heightDots) => Task.Run(() =>
    {
        SKData png;
        lock (Gate)
        {
            var storage = new PrinterStorage();
            var label = new ZplAnalyzer(storage).Analyze(ShiftCentered(zpl)).LabelInfos[0];
            using var surface = SKSurface.Create(new SKImageInfo(widthDots * Scale, heightDots * Scale));
            surface.Canvas.Clear(SKColors.White);
            surface.Canvas.Scale(Scale);
            new ZplElementDrawer(storage, Options).DrawSurface(surface, label.ZplElements,
                (double)widthDots / DotsPerMm, (double)heightDots / DotsPerMm, DotsPerMm);
            using var snapshot = surface.Snapshot();
            png = snapshot.Encode(SKEncodedImageFormat.Png, 100);
        }
        using var stream = png.AsStream(streamDisposesData: true);
        using var image = Image.FromStream(stream);
        // A Bitmap read from a stream needs the stream open for its lifetime; the copy does not.
        return new Bitmap(image);
    });

    /// <summary>
    /// The printer centers a font 0 <c>^FB</c> line as if it ended with a space, half a space (0.15 × font width) left
    /// of where the viewer puts it, so the field's x moves left by that much. Only the order ZebraDesigner writes
    /// (origin, <c>^A0N</c>, <c>^FB</c>) is matched.
    /// </summary>
    private static string ShiftCentered(string zpl) => CenteredRegex().Replace(zpl, m =>
    {
        int x = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        int fontWidth = int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
        return string.Create(CultureInfo.InvariantCulture,
            $"^F{m.Groups[1].Value}{Math.Max(0, x - fontWidth * 3 / 20)}{m.Groups[3].Value}");
    });

    [GeneratedRegex(@"\^F([TO])(\d+)(,\d+\^A0N?,\d+,(\d+)\^FB\d+,\d+,-?\d+,C)")]
    private static partial Regex CenteredRegex();

    [Conditional("DEBUG")]
    public static void SelfCheck()
    {
        Debug.Assert(ShiftCentered("^FT13,169^A0N,39,38^FB387,1,10,C^FH^FDx^FS^FT7,40^A0N,27,28^FB386,2,6,L,0^FDy^FS")
            == "^FT8,169^A0N,39,38^FB387,1,10,C^FH^FDx^FS^FT7,40^A0N,27,28^FB386,2,6,L,0^FDy^FS",
            "a centered font 0 block moves left by half a space; a left-aligned one stays");
    }
}
