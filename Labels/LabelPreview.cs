using BinaryKits.Zpl.Viewer;
using BinaryKits.Zpl.Viewer.ElementDrawers;
using SkiaSharp;

namespace PAL_Labels_Printer.Labels;

/// <summary>
/// Draws a filled label offline with BinaryKits.Zpl.Viewer. The Zebra printer fonts do not exist on Windows, so text
/// is drawn with a similar font: positions, sizes and the barcode match the printout, letter shapes do not exactly.
/// </summary>
internal static class LabelPreview
{
    private const int DotsPerMm = 8; // 203 dpi

    // Pixels per printer dot: the view shrinks the label, and shrinking a larger drawing keeps text and bars sharp.
    private const int Scale = 2;

    // The viewer would otherwise draw '-' as an en dash, which is not what the printer does.
    private static readonly DrawerOptions Options = new() { ReplaceDashWithEnDash = false, OpaqueBackground = true };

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
            var label = new ZplAnalyzer(storage).Analyze(zpl).LabelInfos[0];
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
}
