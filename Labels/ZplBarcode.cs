using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace PAL_Labels_Printer.Labels;

/// <summary>Barcode layout rules for a filled label template.</summary>
internal static partial class ZplBarcode
{
    /// <summary>
    /// Width in dots of a Code 128 subset B barcode (ZebraDesigner exports <c>^FD&gt;:…</c>):
    /// start 11 + 11 per character + check 11 + stop 13 modules.
    /// </summary>
    public static int Width(int chars, int moduleWidth) => (11 * chars + 35) * moduleWidth;

    /// <summary>
    /// Moves the <c>^BC</c> field so a barcode for <paramref name="code"/> is centered on the label width (<c>^PW</c>).
    /// ZPL has no centering for barcodes, so the x of the field's <c>^FT</c>/<c>^FO</c> is rewritten per code.
    /// Returns the ZPL unchanged when it has no <c>^PW</c>, no <c>^BC</c> or no field origin before it.
    /// </summary>
    public static string Center(string zpl, string code)
    {
        var pw = PwRegex().Match(zpl);
        int bc = zpl.IndexOf("^BC", StringComparison.Ordinal);
        if (!pw.Success || bc < 0)
            return zpl;

        // The barcode's own field starts after the previous ^FS.
        int fieldStart = zpl.LastIndexOf("^FS", bc, StringComparison.Ordinal) + 1;
        string field = zpl[fieldStart..bc];
        var origin = OriginRegex().Matches(field).LastOrDefault();
        if (origin is null)
            return zpl;

        var by = ByRegex().Matches(zpl[..bc]).LastOrDefault();
        int module = by is null ? 2 : int.Parse(by.Groups[1].Value, CultureInfo.InvariantCulture);
        int labelWidth = int.Parse(pw.Groups[1].Value, CultureInfo.InvariantCulture);
        int x = Math.Max(0, (labelWidth - Width(code.Length, module)) / 2);

        var group = origin.Groups[1];
        int at = fieldStart + group.Index;
        return zpl[..at] + x.ToString(CultureInfo.InvariantCulture) + zpl[(at + group.Length)..];
    }

    [GeneratedRegex(@"\^PW(\d+)")]
    private static partial Regex PwRegex();

    [GeneratedRegex(@"\^F[TO](\d+),")]
    private static partial Regex OriginRegex();

    [GeneratedRegex(@"\^BY(\d+)")]
    private static partial Regex ByRegex();

    [Conditional("DEBUG")]
    public static void SelfCheck()
    {
        const string zpl = "^XA^PW400^LL320^FT0,169^A0N,39,38^FB399,1,10,C^FD{{PRET}}^FS\r\n"
                           + "^BY2,3,85^FT88,282^BCN,,Y,N\r\n^FH\\^FD>:{{COD}}^FS^XZ";
        Debug.Assert(Width(8, 2) == 246, "PAL12345 at ^BY2, measured on a render");
        Debug.Assert(Center(zpl, "PAL12345").Contains("^FT77,282^BC"), "(400 - 246) / 2");
        Debug.Assert(Center(zpl, "PAL12345").Contains("^FT0,169^A0N"), "other fields keep their x");
        Debug.Assert(Center(zpl, new string('A', 40)).Contains("^FT0,282^BC"), "too wide: start at the left edge");
        Debug.Assert(Center(zpl.Replace("^BY2,3,85", "^BY1,3,85"), "PAL12345").Contains("^FT138,282^BC"), "^BY1");
        Debug.Assert(Center("^XA^FDx^FS^XZ", "PAL12345") == "^XA^FDx^FS^XZ", "no ^BC: unchanged");
    }
}
