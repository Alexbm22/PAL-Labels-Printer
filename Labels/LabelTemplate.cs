using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PAL_Labels_Printer.Data;
using PAL_Labels_Printer.Settings;

namespace PAL_Labels_Printer.Labels;

/// <summary>
/// A label template exported from ZebraDesigner 3 ("Print to File"): the <c>^XA…^XZ</c> label format with the
/// <c>{{DENUMIRE}}</c>, <c>{{COD}}</c> and <c>{{PRET}}</c> placeholders, filled once per product.
/// Saved as <c>Templates\template.zpl</c> (the export as imported) and <c>Templates\template.json</c> (metadata).
/// </summary>
internal sealed partial class LabelTemplate
{
    /// <summary>Most lines of the product name. ZebraDesigner 3 exports a left-aligned text with no <c>^FB</c>, so the app adds one.</summary>
    public const int NameLines = 3;

    /// <summary>Extra dots between the lines of the product name.</summary>
    public const int NameLineSpacing = 6;

    private const string Name = "{{DENUMIRE}}";
    private const string Code = "{{COD}}";
    private const string Price = "{{PRET}}";

    /// <summary>Templates are made for the ZD420 at 203 dpi: 50 × 40 mm is 400 × 320 dots.</summary>
    private const int Dpi = 203, ExpectedWidth = 400, ExpectedHeight = 320;

    /// <summary>Largest file accepted on import; an export with a few logos is far smaller.</summary>
    public const int MaxFileBytes = 5 * 1024 * 1024;

    private static string FilePath => Path.Combine(AppPaths.Templates, "template.zpl");
    private static string MetadataPath => Path.Combine(AppPaths.Templates, "template.json");

    private readonly string source;
    private readonly string format;

    private LabelTemplate(string source, string format, string? fileName, DateTime? importedAt)
    {
        this.source = source;
        this.format = format;
        FileName = fileName;
        ImportedAt = importedAt;
        WidthDots = LastNumber(PwRegex(), source) ?? ExpectedWidth;
        HeightDots = LastNumber(LlRegex(), source) ?? ExpectedHeight;
        Warnings = Check();
    }

    /// <summary>Name of the imported file; null when the metadata is missing.</summary>
    public string? FileName { get; }

    /// <summary>When the file was imported; null when the metadata is missing.</summary>
    public DateTime? ImportedAt { get; }

    /// <summary>What may print wrong with this template, as Romanian sentences. Import warns but never refuses.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>Label width from <c>^PW</c> (400 dots = 50 mm at 203 dpi when missing).</summary>
    public int WidthDots { get; }

    /// <summary>Label length from <c>^LL</c> (320 dots = 40 mm at 203 dpi when missing).</summary>
    public int HeightDots { get; }

    /// <summary>True when <paramref name="text"/> holds a ZPL label (a ZebraDesigner design file, .nlbl, does not).</summary>
    public static bool IsZpl(string text) => text.Contains("^XA", StringComparison.Ordinal);

    /// <summary>
    /// Reads the label format out of a ZebraDesigner export: the <c>^XA…^XZ</c> block holding the placeholders.
    /// The printer-settings block ZebraDesigner writes before it is not part of the format.
    /// </summary>
    public static LabelTemplate Parse(string zpl, string? fileName = null, DateTime? importedAt = null)
    {
        zpl = zpl.TrimStart('\uFEFF');
        int placeholder = zpl.IndexOf("{{", StringComparison.Ordinal);
        int start = placeholder >= 0
            ? zpl.LastIndexOf("^XA", placeholder, StringComparison.Ordinal)
            : zpl.LastIndexOf("^XA", StringComparison.Ordinal);
        start = Math.Max(start, 0);
        int end = zpl.IndexOf("^XZ", start, StringComparison.Ordinal);
        var format = end < 0 ? zpl[start..] : zpl[start..(end + 3)];
        return new LabelTemplate(zpl, format, fileName, importedAt);
    }

    /// <summary>Reads the saved template; null when there is none or it cannot be read.</summary>
    public static async Task<LabelTemplate?> LoadAsync()
    {
        string zpl;
        try
        {
            zpl = await File.ReadAllTextAsync(FilePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        TemplateFile? metadata = null;
        try
        {
            await using var stream = File.OpenRead(MetadataPath);
            metadata = await JsonSerializer.DeserializeAsync<TemplateFile>(stream);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // The label still prints without its file name and import date.
        }
        return Parse(zpl, metadata?.FileName, metadata?.ImportedAt);
    }

    /// <summary>
    /// Writes the template, replacing the saved one: the export as imported, then its metadata. Throws
    /// <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>.
    /// </summary>
    public async Task SaveAsync()
    {
        Directory.CreateDirectory(AppPaths.Templates);
        await AppPaths.WriteAtomicAsync(FilePath, Encoding.UTF8.GetBytes(source));
        await AppPaths.WriteAtomicAsync(MetadataPath, JsonSerializer.SerializeToUtf8Bytes(
            new TemplateFile(FileName, ImportedAt, WidthDots, HeightDots, Dpi)));
    }

    private sealed record TemplateFile(string? FileName, DateTime? ImportedAt, int WidthDots, int HeightDots, int Dpi);

    /// <summary>The import warnings (see <see cref="Warnings"/>).</summary>
    private List<string> Check()
    {
        var warnings = new List<string>();
        var placeholders = PlaceholderRegex().Matches(format).Select(m => m.Value).Distinct().ToList();
        var unknown = placeholders.Where(p => p is not (Name or Code or Price)).ToList();
        var missing = new[] { Name, Code, Price }.Where(p => !placeholders.Contains(p)).ToList();

        if (unknown.Count > 0)
            warnings.Add($"Câmpuri necunoscute: {string.Join(", ", unknown)}. Se printează exact așa, necompletate. "
                         + $"Câmpurile cunoscute sunt {Name}, {Code} și {Price}.");
        if (missing.Count == 3)
            warnings.Add($"Șablonul nu are niciun câmp {Name}, {Code} sau {Price}: toate etichetele ies la fel.");
        if (!Fields().Any(f => f.Contains("^BC", StringComparison.Ordinal) && f.Contains(Code, StringComparison.Ordinal)))
            warnings.Add($"Șablonul nu are un cod de bare Code 128 cu {Code}: etichetele ies fără cod de bare.");
        if (WidthDots != ExpectedWidth || HeightDots != ExpectedHeight)
            warnings.Add($"Eticheta are {WidthDots} × {HeightDots} puncte, nu {ExpectedWidth} × {ExpectedHeight} "
                         + "(50 × 40 mm la 203 dpi). Verifică mărimea etichetei și driverul ZD420-203dpi în ZebraDesigner.");
        if (missing.Count > 0 && format.Contains("^GF", StringComparison.Ordinal))
            warnings.Add($"Șablonul conține imagini și îi lipsește {string.Join(", ", missing)}. Probabil un text a fost "
                         + "exportat ca imagine: în ZebraDesigner alege pentru el un font al imprimantei (ZEBRA 0).");
        return warnings;
    }

    /// <summary>The format split after each <c>^FS</c>: every field with the commands that come before it.</summary>
    private IEnumerable<string> Fields()
    {
        for (int pos = 0; pos < format.Length;)
        {
            int end = format.IndexOf("^FS", pos, StringComparison.Ordinal);
            end = end < 0 ? format.Length : end + 3;
            yield return format[pos..end];
            pos = end;
        }
    }

    /// <summary>
    /// The part of a product code that goes into the barcode: the last of its parts separated by spaces or commas
    /// ("cod1 cod2 cod3" and "cod1,cod2,cod3" give "cod3"), or the whole code when it has one part.
    /// </summary>
    public static string BarcodeValue(string code) =>
        code.Split([' ', ',', '\t'], StringSplitOptions.RemoveEmptyEntries) is [.., var last] ? last : "";

    /// <summary>
    /// True when <paramref name="code"/> can be a Code 128 barcode: not empty, printable ASCII only.
    /// Otherwise the label is printed without its barcode.
    /// </summary>
    public static bool IsBarcodeCode(string code) => code.Length > 0 && code.All(c => c is >= ' ' and <= '~');

    /// <summary>
    /// One label for a product. Values lose their diacritics (the printer font has no ș ț) and are hex-escaped with
    /// each field's <c>^FH</c> character. The name wraps on up to <see cref="NameLines"/> lines. The barcode narrows
    /// (<c>^BY</c>) until the code fits, is centered, and is left out when <see cref="IsBarcodeCode"/> is false.
    /// The barcode holds <see cref="BarcodeValue"/> of the code; a <c>{{COD}}</c> text field holds the whole code.
    /// </summary>
    public string Fill(string name, string code, string price)
    {
        var barcodeValue = BarcodeValue(code);
        bool barcode = IsBarcodeCode(barcodeValue);
        var label = new StringBuilder(format.Length + 64);
        foreach (var field in Fields())
            label.Append(FillField(field, name, code, price, barcode ? barcodeValue : null));
        return barcode ? ZplBarcode.Center(label.ToString(), barcodeValue) : label.ToString();
    }

    /// <summary>
    /// Fills one field: the text from after the previous <c>^FS</c> up to and including its own <c>^FS</c>.
    /// <paramref name="barcode"/> is the barcode data, or null when the label has no barcode.
    /// </summary>
    private string FillField(string text, string name, string code, string price, string? barcode)
    {
        int data = text.IndexOf("^FD", StringComparison.Ordinal);
        if (data < 0 || !text.Contains("{{", StringComparison.Ordinal))
            return text;

        bool isBarcode = text.Contains("^BC", StringComparison.Ordinal);
        if (isBarcode && barcode is null)
            return text[..FieldStart(text)];

        char hex = '_';
        var fh = FhRegex().Match(text);
        if (!fh.Success)
            text = text.Insert(data, "^FH_");
        else if (fh.Groups[1].Success)
            hex = fh.Groups[1].Value[0];

        if (!isBarcode && !text.Contains("^CI28", StringComparison.Ordinal))
            text = text.Insert(text.IndexOf("^FD", StringComparison.Ordinal), "^CI28");
        if (text.Contains(Name, StringComparison.Ordinal) && !text.Contains("^FB", StringComparison.Ordinal))
            text = WrapName(text);
        if (isBarcode)
            text = NarrowBarcode(text, barcode!.Length);

        // In Code 128 data '>' starts an invocation code; "><" prints a '>'.
        var codeValue = isBarcode ? barcode!.Replace(">", "><") : Plain(code);
        return text
            .Replace(Name, Escape(Plain(name), hex))
            .Replace(Code, Escape(codeValue, hex))
            .Replace(Price, Escape(Plain(price), hex));
    }

    /// <summary>
    /// Adds <c>^FB</c> to the name field: from its x to the same margin on the right, <see cref="NameLines"/> lines.
    /// With <c>^FT</c> the block's origin is the baseline of its last possible line, so y moves down to keep the first
    /// line where the template author put it; with <c>^FO</c> the block grows down from the origin.
    /// </summary>
    private string WrapName(string text)
    {
        var origin = OriginRegex().Match(text);
        var font = FontRegex().Match(text);
        if (!origin.Success || !font.Success)
            return text;
        int x = int.Parse(origin.Groups[2].Value, CultureInfo.InvariantCulture);
        int y = int.Parse(origin.Groups[3].Value, CultureInfo.InvariantCulture);
        int height = int.Parse(font.Groups[1].Value, CultureInfo.InvariantCulture);
        int width = WidthDots - 2 * x;
        if (width < height)
            return text;

        if (origin.Groups[1].Value == "T")
            y += (NameLines - 1) * (height + NameLineSpacing);
        text = text.Insert(font.Index + font.Length,
            string.Create(CultureInfo.InvariantCulture, $"^FB{width},{NameLines},{NameLineSpacing},L,0"));
        return text[..origin.Index]
               + string.Create(CultureInfo.InvariantCulture, $"^F{origin.Groups[1].Value}{x},{y}")
               + text[(origin.Index + origin.Length)..];
    }

    /// <summary>
    /// Lowers the barcode's module width (<c>^BY</c>, ZPL default 2) to the widest one at which a code of
    /// <paramref name="chars"/> characters fits the label with its quiet zones, down to 1.
    /// </summary>
    private string NarrowBarcode(string text, int chars)
    {
        var by = ByRegex().Match(text);
        int module = by.Success ? int.Parse(by.Groups[1].Value, CultureInfo.InvariantCulture) : 2;
        int fit = module;
        while (fit > 1 && !BarcodeFits(chars, fit))
            fit--;
        if (fit == module)
            return text;
        var value = fit.ToString(CultureInfo.InvariantCulture);
        return by.Success
            ? text[..by.Groups[1].Index] + value + text[(by.Groups[1].Index + by.Groups[1].Length)..]
            : text.Insert(FieldStart(text), "^BY" + value);
    }

    /// <summary>Code 128 needs 10 modules of white space on each side.</summary>
    private bool BarcodeFits(int chars, int module) => ZplBarcode.Width(chars, module) + 20 * module <= WidthDots;

    /// <summary>Where a field's own commands start, after what the previous field left (e.g. <c>^CI27</c>).</summary>
    private static int FieldStart(string text) => FieldStartRegex().Match(text) is { Success: true } m ? m.Index : 0;

    private static string Plain(string value) => ProductSearch.RemoveDiacritics(value);

    /// <summary>Writes <c>^</c>, <c>~</c>, the <c>^FH</c> character and control characters as <c>{hex}XX</c>.</summary>
    private static string Escape(string value, char hex)
    {
        var escaped = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            if (c is '^' or '~' or < ' ' || c == hex)
                escaped.Append(hex).Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
            else
                escaped.Append(c);
        }
        return escaped.ToString();
    }

    private static int? LastNumber(Regex regex, string zpl) =>
        regex.Matches(zpl).LastOrDefault() is { } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    [GeneratedRegex(@"\{\{[^{}]*\}\}")]
    private static partial Regex PlaceholderRegex();

    [GeneratedRegex(@"\^PW(\d+)")]
    private static partial Regex PwRegex();

    [GeneratedRegex(@"\^LL(\d+)")]
    private static partial Regex LlRegex();

    [GeneratedRegex(@"\^FH([^\^~])?")]
    private static partial Regex FhRegex();

    [GeneratedRegex(@"\^F([TO])(\d+),(\d+)")]
    private static partial Regex OriginRegex();

    [GeneratedRegex(@"\^A[0-9A-Z@][NRIB]?,(\d+)(,\d+)?")]
    private static partial Regex FontRegex();

    [GeneratedRegex(@"\^BY(\d+)")]
    private static partial Regex ByRegex();

    [GeneratedRegex(@"\^(BY|FO|FT)")]
    private static partial Regex FieldStartRegex();

    [Conditional("DEBUG")]
    public static void SelfCheck()
    {
        // The label part of docs/samples/eticheta-50x40.prn, after a shortened settings block.
        const string export = "\uFEFF^XA\r\n~TA000\r\n^JUS\r\n^PW400\r\n^XZ\r\n^XA\r\n^MMT\r\n^PW400\r\n^LL320\r\n^LS0\r\n"
            + "^FT13,40^A0N,25,25^FH\\^CI28^FD{{DENUMIRE}}^FS^CI27\r\n"
            + "^FT13,169^A0N,39,38^FB387,1,10,C^FH\\^CI28^FD{{PRET}}^FS^CI27\r\n"
            + "^BY2,3,85^FT88,282^BCN,,Y,N\r\n^FH\\^FD>:{{COD}}^FS\r\n^PQ1,0,1,Y\r\n^XZ\r\n";
        var template = Parse(export);
        Debug.Assert(template is { WidthDots: 400, HeightDots: 320, Warnings.Count: 0 }, "the sample export has no warnings");
        Debug.Assert(IsZpl(export) && !IsZpl("<Label><Name>x</Name></Label>"));
        var bad = Parse("^XA^PW600^LL320^FO1,1^GFA,1,1,1,FF^FS^FO1,1^A0N,20,20^FD{{DENUMIRE}} {{PRET_VECHI}}^FS^XZ").Warnings;
        Debug.Assert(bad.Count == 4 && bad[0].Contains("{{PRET_VECHI}}") && bad[1].Contains("Code 128")
                     && bad[2].Contains("600 × 320") && bad[3].Contains("{{COD}}, {{PRET}}"),
            "unknown placeholder, no barcode, size, text exported as an image");
        Debug.Assert(Parse("^XA^FDx^FS^XZ").Warnings[0].Contains("niciun câmp"), "no placeholders");

        var label = template.Fill("Șurub ^ țeavă\\", "A>1", "1.234,50 lei");
        Debug.Assert(label.StartsWith("^XA\r\n^MMT", StringComparison.Ordinal) && !label.Contains("^JUS"), "settings block left out");
        Debug.Assert(label.Contains("^FT13,102^A0N,25,25^FB374,3,6,L,0^FH\\^CI28^FDSurub \\5E teava\\5C^FS"),
            "name: no diacritics, escaped, wrapped, first line kept at y 40");
        Debug.Assert(label.Contains("^FB387,1,10,C^FH\\^CI28^FD1.234,50 lei^FS"), "the template's own ^FB stays");
        Debug.Assert(label.Contains("^BY2,3,85^FT") && label.Contains("^FD>:A><1^FS"), "'>' doubled in barcode data");
        Debug.Assert(label.Contains($"^FT{(400 - ZplBarcode.Width(3, 2)) / 2},282^BC"), "barcode centered");

        var longCode = template.Fill("x", new string('A', 20), "1");
        Debug.Assert(longCode.Contains("^BY1,3,85"), "a 20-character code narrows to ^BY1");
        Debug.Assert(template.Fill("x", new string('A', 13), "1").Contains("^BY2,3,85"), "13 characters fit at ^BY2");

        var noBarcode = template.Fill("x", "Ț1", "1");
        Debug.Assert(!noBarcode.Contains("^BC") && !noBarcode.Contains("^BY") && noBarcode.Contains("^FS^CI27\r\n\r\n^PQ"),
            "non-ASCII code: barcode field removed, the previous field's ^CI27 kept");
        Debug.Assert(!IsBarcodeCode("") && IsBarcodeCode("AB-1 ~"));

        Debug.Assert(BarcodeValue("cod1 cod2 cod3") == "cod3" && BarcodeValue("cod1,cod2,cod3") == "cod3");
        Debug.Assert(BarcodeValue(" cod1 ,  cod2, ") == "cod2" && BarcodeValue("A-1") == "A-1" && BarcodeValue(" , ") == "");
        var lastPart = template.Fill("x", "44880GROZ 2800000015404", "1");
        Debug.Assert(lastPart.Contains("^FD>:2800000015404^FS") && lastPart.Contains("^BY2,3,85"),
            "barcode from the last part; 13 characters fit at ^BY2");
        Debug.Assert(lastPart.Contains($"^FT{(400 - ZplBarcode.Width(13, 2)) / 2},282^BC"), "centered on the last part");
        Debug.Assert(Parse("^XA^FO1,1^A0N,20,20^FD{{COD}}^FS^XZ").Fill("x", "a b", "1").Contains("^FDa b^FS"),
            "a {{COD}} text field keeps the whole code");

        var plain = Parse("^XA^FO10,10^A0N,30,30^FD{{COD}}^FS^XZ").Fill("x", "a_b", "1");
        Debug.Assert(plain == "^XA^FO10,10^A0N,30,30^FH_^CI28^FDa_5Fb^FS^XZ", "^FH and ^CI28 added when missing");
    }
}
