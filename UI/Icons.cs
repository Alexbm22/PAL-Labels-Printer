using System.Drawing.Drawing2D;

namespace PAL_Labels_Printer.UI;

/// <summary>Segoe Fluent Icons glyphs (fallback Segoe MDL2 Assets, same code points) rendered to bitmaps.</summary>
internal static class Icons
{
    public const string Print = "\uE749";
    public const string Settings = "\uE713";
    public const string Save = "\uE74E";
    public const string Cancel = "\uE711";
    public const string Preview = "\uE890";
    public const string Reload = "\uE72C";
    public const string Search = "\uE721";
    public const string Add = "\uE710";
    public const string Edit = "\uE70F";
    public const string Delete = "\uE74D";
    public const string OpenFile = "\uE8E5";
    public const string OpenFolder = "\uE838";
    public const string RadioOff = "\uECCA";
    public const string RadioOn = "\uECCB";

    public const string Success = "\uE930";
    public const string Warning = "\uE7BA";
    public const string Error = "\uE783";
    public const string Info = "\uE946";

    private static readonly string FontName =
        IsInstalled("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";

    // Bitmaps are shared by every control that shows them, so they are cached and never disposed.
    private static readonly Dictionary<(string, int, int, int), Bitmap> Cache = new();

    /// <summary>
    /// Renders <paramref name="glyph"/> at <paramref name="logicalSize"/> px (96 dpi) scaled to <paramref name="dpi"/>,
    /// followed by <paramref name="logicalGap"/> px of transparent space (the gap before a button's text; a non-zero gap marks a button image).
    /// shortcut: scaled once at creation, not on a per-monitor DPI change; re-render on DpiChanged if the shop uses two monitors.
    /// </summary>
    public static Bitmap Get(string glyph, Color color, int logicalSize, int dpi, int logicalGap = 0)
    {
        var key = (glyph, color.ToArgb(), logicalSize * dpi / 96, logicalGap * dpi / 96);
        if (Cache.TryGetValue(key, out var cached))
            return cached;

        int px = key.Item3;
        // Button images are lifted: a Button with ImageBeforeText draws its image 1 px below center at any DPI, and
        // Segoe UI capitals sit ~1 logical px above the line's center. Empty rows at the bottom move the glyph up.
        int lift = logicalGap > 0 ? 1 + (dpi + 48) / 96 : 0;
        var bitmap = new Bitmap(px + key.Item4, px + 2 * lift);
        using (var g = Graphics.FromImage(bitmap))
        using (var family = new FontFamily(FontName))
        using (var path = new GraphicsPath())
        using (var brush = new SolidBrush(color))
        using (var transform = new Matrix())
        {
            // Text layout places full-em glyphs (the gear) off-center and clips them, so the outline's own bounds
            // are centered and shrunk to fit the px box, minus a 1 px margin per side so anti-aliased edges are not cut.
            path.AddString(glyph, family, (int)FontStyle.Regular, px, PointF.Empty, StringFormat.GenericTypographic);
            var bounds = path.GetBounds();
            float fit = px - 2f * Math.Max(1, dpi / 96);
            float scale = Math.Min(1f, fit / Math.Max(bounds.Width, bounds.Height));
            transform.Translate(px / 2f, px / 2f);
            transform.Scale(scale, scale);
            transform.Translate(-(bounds.X + bounds.Width / 2), -(bounds.Y + bounds.Height / 2));
            path.Transform(transform);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillPath(brush, path);
        }

        Cache[key] = bitmap;
        return bitmap;
    }

    /// <summary>A Font falls back to a default family when the name is not installed.</summary>
    private static bool IsInstalled(string family)
    {
        using var font = new Font(family, 10f);
        return font.Name == family;
    }
}
