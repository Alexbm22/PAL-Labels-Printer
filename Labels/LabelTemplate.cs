using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PAL_Labels_Printer.Data;
using PAL_Labels_Printer.Logging;
using PAL_Labels_Printer.Settings;

namespace PAL_Labels_Printer.Labels;

/// <summary>
/// A label template exported from ZebraDesigner 3 ("Print to File"): the <c>^XA…^XZ</c> label format with the
/// <c>{{DENUMIRE}}</c>, <c>{{COD}}</c> and <c>{{PRET}}</c> placeholders, filled once per product.
/// Saved as <c>Templates\template.zpl</c> (the export as imported) and <c>Templates\template.json</c> (metadata).
/// </summary>
internal sealed partial class LabelTemplate
{
    /// <summary>
    /// Most lines of the product name. ZebraDesigner 3 exports a left-aligned text with no <c>^FB</c>, so the app adds
    /// one, and a longer name is cut after its last whole word that fits (see <see cref="FitText"/>).
    /// </summary>
    public const int NameLines = 2;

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
    private readonly string setup;
    private readonly string format;

    private LabelTemplate(string source, string setup, string format, string? fileName, DateTime? importedAt)
    {
        this.source = source;
        this.setup = setup;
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
    /// The printer-settings block ZebraDesigner writes before it is not part of the format: it is sent once per print
    /// job (see <see cref="Job"/>) without its <c>^JU</c> commands, so the printer's saved configuration never changes.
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
        var setup = JuRegex().Replace(zpl[..start], "");
        return new LabelTemplate(zpl, setup, format, fileName, importedAt);
    }

    /// <summary>Reads the saved template; null when there is none, or it is damaged or cannot be read (the log says why).</summary>
    public static async Task<LabelTemplate?> LoadAsync()
    {
        string zpl;
        try
        {
            zpl = await File.ReadAllTextAsync(FilePath);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning("template.zpl cannot be read, so the app starts without a template", e);
            return null;
        }
        if (!IsZpl(zpl))
        {
            // The spooler would accept a job made from it and the list would be cleared with nothing printed.
            Log.Warning("template.zpl is damaged (it has no ^XA), so the app starts without a template");
            return null;
        }
        // The label still prints without its file name and import date.
        var metadata = await AppPaths.ReadJsonAsync<TemplateFile>(MetadataPath);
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
    /// The part of a product code that goes into the barcode, shown in the app as Cod de bare: the last of its parts
    /// separated by spaces or commas ("cod1 cod2 cod3" and "cod1,cod2,cod3" give "cod3"), or the whole code when it has
    /// one part.
    /// </summary>
    public static string BarcodeValue(string code) => CodeParts(code) is [.., var last] ? last : "";

    /// <summary>
    /// The part of a product code printed by a <c>{{COD}}</c> text field, shown in the app as Cod produs: every part but
    /// the last, with a run of separators written as one comma when it holds a comma, else one space ("cod1 cod2 cod3"
    /// gives "cod1 cod2", "cod1,cod2, cod3 cod4" gives "cod1,cod2,cod3"), or the whole code when it has one part.
    /// </summary>
    public static string CodeText(string code)
    {
        var parts = CodeParts(code);
        if (parts.Length < 2)
            return parts.FirstOrDefault() ?? "";
        var head = code[..code.LastIndexOf(parts[^1], StringComparison.Ordinal)].Trim(' ', ',', '\t');
        return SeparatorRegex().Replace(head, m => m.Value.Contains(',') ? "," : " ");
    }

    /// <summary>The codes in a product code, separated by spaces or commas; the last one is <see cref="BarcodeValue"/>.</summary>
    public static string[] CodeParts(string code) => code.Split([' ', ',', '\t'], StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// True when <paramref name="code"/> can be a Code 128 barcode: not empty, printable ASCII only.
    /// Otherwise the label is printed without its barcode.
    /// </summary>
    public static bool IsBarcodeCode(string code) => code.Length > 0 && code.All(c => c is >= ' ' and <= '~');

    /// <summary>True when the barcode of <paramref name="code"/> is wider than the label even at the narrowest bars (<c>^BY1</c>).</summary>
    public bool BarcodeTooWide(string code) => !BarcodeFits(BarcodeValue(code).Length, 1);

    /// <summary>
    /// One label for a product, printed <paramref name="count"/> times (<c>^PQ</c>). Values lose their diacritics
    /// (the printer font has no ș ț) and are hex-escaped with each field's <c>^FH</c> character. The name wraps on up
    /// to <see cref="NameLines"/> lines and is cut to fit them. The barcode narrows (<c>^BY</c>) until the code fits,
    /// is centered, and is left out when <see cref="IsBarcodeCode"/> is false. The barcode holds
    /// <see cref="BarcodeValue"/> of the code; a <c>{{COD}}</c> text field holds <see cref="CodeText"/>, cut to one line.
    /// </summary>
    public string Fill(string name, string code, string price, int count = 1)
    {
        var barcodeValue = BarcodeValue(code);
        bool barcode = IsBarcodeCode(barcodeValue);
        var label = new StringBuilder(format.Length + 64);
        foreach (var field in Fields())
            label.Append(FillField(field, name, code, price, barcode ? barcodeValue : null));
        var zpl = barcode ? ZplBarcode.Center(label.ToString(), barcodeValue) : label.ToString();

        var quantity = "^PQ" + count.ToString(CultureInfo.InvariantCulture);
        if (PqRegex().IsMatch(zpl))
            return PqRegex().Replace(zpl, quantity, 1);
        int end = zpl.LastIndexOf("^XZ", StringComparison.Ordinal);
        return end < 0 ? zpl + quantity : zpl.Insert(end, quantity);
    }

    /// <summary>
    /// The print job for the whole list, as the bytes sent to the printer: the template's printer settings once,
    /// then one filled label per product with its count.
    /// </summary>
    public byte[] Job(IEnumerable<(string Name, string Code, string Price, int Count)> labels) =>
        Encoding.UTF8.GetBytes(setup + string.Concat(labels.Select(l => Fill(l.Name, l.Code, l.Price, l.Count))));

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
        var nameValue = Plain(name);
        if (text.Contains(Name, StringComparison.Ordinal) && !text.Contains("^FB", StringComparison.Ordinal))
            (text, nameValue) = WrapName(text, nameValue);
        if (isBarcode)
            text = NarrowBarcode(text, barcode!.Length);

        // In Code 128 data '>' starts an invocation code; "><" prints a '>'.
        var codeValue = isBarcode ? barcode!.Replace(">", "><") : FitCode(text, Plain(CodeText(code)));
        return text
            .Replace(Name, Escape(nameValue, hex))
            .Replace(Code, Escape(codeValue, hex))
            .Replace(Price, Escape(Plain(price), hex));
    }

    /// <summary>
    /// Adds <c>^FB</c> to the name field: from its x to the same margin on the right, <see cref="NameLines"/> lines.
    /// With <c>^FT</c> the block's origin is the baseline of its last possible line, so y moves down to keep the first
    /// line where the template author put it; with <c>^FO</c> the block grows down from the origin.
    /// The printer writes text past the last line over that line, so <paramref name="name"/> is cut to fit the block.
    /// </summary>
    private (string Text, string Name) WrapName(string text, string name)
    {
        var origin = OriginRegex().Match(text);
        var font = FontRegex().Match(text);
        if (!origin.Success || !font.Success)
            return (text, name);
        int x = int.Parse(origin.Groups[2].Value, CultureInfo.InvariantCulture);
        int y = int.Parse(origin.Groups[3].Value, CultureInfo.InvariantCulture);
        int height = int.Parse(font.Groups[1].Value, CultureInfo.InvariantCulture);
        int fontWidth = font.Groups[2].Success ? int.Parse(font.Groups[2].Value, CultureInfo.InvariantCulture) : height;
        int width = WidthDots - 2 * x;
        if (width < height)
            return (text, name);

        if (origin.Groups[1].Value == "T")
            y += (NameLines - 1) * (height + NameLineSpacing);
        text = text.Insert(font.Index + font.Length,
            string.Create(CultureInfo.InvariantCulture, $"^FB{width},{NameLines},{NameLineSpacing},L,0"));
        return (text[..origin.Index]
                + string.Create(CultureInfo.InvariantCulture, $"^F{origin.Groups[1].Value}{x},{y}")
                + text[(origin.Index + origin.Length)..],
            FitText(name, width, fontWidth, NameLines));
    }

    /// <summary>
    /// The code text cut to one line, from the field's x to the same margin on the right, so it never runs off the
    /// label. Left whole when the field has no origin or font, or starts past the middle of the label.
    /// </summary>
    private string FitCode(string text, string code)
    {
        var origin = OriginRegex().Match(text);
        var font = FontRegex().Match(text);
        if (!origin.Success || !font.Success)
            return code;
        int width = WidthDots - 2 * int.Parse(origin.Groups[2].Value, CultureInfo.InvariantCulture);
        int height = int.Parse(font.Groups[1].Value, CultureInfo.InvariantCulture);
        int fontWidth = font.Groups[2].Success ? int.Parse(font.Groups[2].Value, CultureInfo.InvariantCulture) : height;
        return width < height ? code : FitText(code, width, fontWidth, 1).TrimEnd(',');
    }

    /// <summary>
    /// The words of <paramref name="name"/> that fit on <paramref name="lines"/> lines of <paramref name="width"/> dots,
    /// wrapped like the printer wraps a <c>^FB</c> block; the rest is cut. A word longer than a whole line keeps the
    /// letters that fit and ends the text.
    /// </summary>
    private static string FitText(string name, int width, int fontWidth, int lines)
    {
        double CharWidth(char c) => (c is >= ' ' and <= '~' ? Font0Widths[c - ' '] : 50) * fontWidth / 50.0;
        var fitted = new StringBuilder();
        int line = 1;
        double used = 0; // dots taken on the current line
        foreach (var word in name.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            double space = used > 0 ? CharWidth(' ') : 0, wordWidth = word.Sum(CharWidth);
            if (used > 0 && used + space + wordWidth > width)
            {
                if (++line > lines)
                    break;
                (used, space) = (0, 0);
            }
            if (fitted.Length > 0)
                fitted.Append(' ');
            if (wordWidth > width)
            {
                foreach (var c in word)
                {
                    if ((used += CharWidth(c)) > width)
                        break;
                    fitted.Append(c);
                }
                break;
            }
            fitted.Append(word);
            used += space + wordWidth;
        }
        return fitted.ToString().TrimEnd();
    }

    /// <summary>
    /// Advance widths of the printer's font 0 (CG Triumvirate Bold Condensed) for ' '…'~' at <c>^A0N,50,50</c>,
    /// rounded up; other characters count as 50. Width scales with the font's width (<c>^A0N,h,w</c>).
    /// Measured on the Labelary ZPL emulator; '-' is as wide as an en dash in that font. The preview font is built
    /// from this table by <c>tools/make_preview_font.py</c>: run it again after changing a value.
    /// </summary>
    private static ReadOnlySpan<byte> Font0Widths =>
    [
        15, 15, 24, 24, 24, 46, 31, 15, 15, 15, 24, 46, 15, 46, 15, 15, // space ! " # $ % & ' ( ) * + , - . /
        24, 24, 24, 24, 24, 24, 24, 24, 24, 24, 15, 15, 50, 46, 50, 23, // 0-9 : ; < = > ?
        46, 28, 28, 27, 30, 25, 25, 30, 31, 14, 23, 28, 24, 38, 31, 29, // @ A-O
        28, 29, 30, 27, 25, 31, 27, 41, 28, 28, 25, 15, 24, 15, 25, 25, // P-Z [ \ ] ^ _
        15, 23, 25, 23, 25, 24, 14, 25, 25, 13, 13, 23, 13, 38, 25, 24, // ` a-o
        25, 25, 17, 22, 14, 25, 23, 34, 23, 23, 20, 25, 25, 25, 50,     // p-z { | } ~
    ];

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

    [GeneratedRegex(@"\^A[0-9A-Z@][NRIB]?,(\d+)(?:,(\d+))?")]
    private static partial Regex FontRegex();

    [GeneratedRegex(@"\^BY(\d+)")]
    private static partial Regex ByRegex();

    [GeneratedRegex(@"\^(BY|FO|FT)")]
    private static partial Regex FieldStartRegex();

    [GeneratedRegex(@"[ ,\t]+")]
    private static partial Regex SeparatorRegex();

    [GeneratedRegex(@"\^PQ\d+")]
    private static partial Regex PqRegex();

    // ^JUS saves the settings permanently, ^JUF/^JUN restore defaults: none of them belongs in a print job.
    [GeneratedRegex(@"\^JU[A-Z]")]
    private static partial Regex JuRegex();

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
        Debug.Assert(label.Contains("^FT13,71^A0N,25,25^FB374,2,6,L,0^FH\\^CI28^FDSurub \\5E teava\\5C^FS"),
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
        var codeText = Parse("^XA^FO1,1^A0N,20,20^FD{{COD}}^FS^XZ");
        Debug.Assert(codeText.Fill("x", "a b c", "1").Contains("^FDa b^FS") && codeText.Fill("x", " a,b", "1").Contains("^FDa^FS")
                     && CodeText("cod1,cod2 cod3") == "cod1,cod2" && CodeText("cod1,cod2, cod3 cod4") == "cod1,cod2,cod3"
                     && CodeText("cod1  cod2 ,cod3") == "cod1 cod2" && CodeText(" A-1 ") == "A-1" && CodeText(" , ") == "",
            "a {{COD}} text field holds every part of the code but the last");
        // At ^A0N,50,50 'H' is 31 dots, a space and a comma 15: 400 dots hold "HHHH HHHH" or 12 H then a comma.
        var wideCode = Parse("^XA^PW400^FO0,10^A0N,50,50^FD{{COD}}^FS^XZ");
        Debug.Assert(wideCode.Fill("x", "HHHH HHHH HHHH x", "1").Contains("^FDHHHH HHHH^FS")
                     && wideCode.Fill("x", "HHHHHHHHHHHH,HHH x", "1").Contains("^FDHHHHHHHHHHHH^FS"),
            "a code text wider than the label is cut to one line");

        // At ^A0N,50,50 'H' is 31 dots and a space 15: on 400 dots "HHHH HHHH" fits a line, a third HHHH does not.
        var name = Parse("^XA^PW400^FO0,10^A0N,50,50^FD{{DENUMIRE}}^FS^XZ");
        Debug.Assert(name.Fill("HHHH  HHHH HHHH HHHH HHHH", "", "1").Contains("^FO0,10^A0N,50,50^FB400,2,6,L,0^FH_^CI28^FDHHHH HHHH HHHH HHHH^FS"),
            "name cut after the last whole word that fits on 2 lines");
        Debug.Assert(name.Fill("HH " + new string('H', 30), "", "1").Contains("^FDHH " + new string('H', 12) + "^FS"),
            "a word longer than a line keeps the letters that fit on the next line");

        var plain = Parse("^XA^FO10,10^A0N,30,30^FD{{COD}}^FS^XZ").Fill("x", "a_b", "1", 2);
        Debug.Assert(plain == "^XA^FO10,10^A0N,30,30^FH_^CI28^FDa_5Fb^FS^PQ2^XZ", "^FH, ^CI28 and ^PQ added when missing");

        Debug.Assert(template.Fill("x", "A", "1", 3).Contains("^PQ3,0,1,Y\r\n^XZ"), "^PQ count replaced, its options kept");
        var job = Encoding.UTF8.GetString(template.Job([("a", "A1", "1", 3), ("b", "B2", "2", 1)]));
        Debug.Assert(job.StartsWith("^XA\r\n~TA000\r\n\r\n^PW400\r\n^XZ\r\n^XA\r\n^MMT", StringComparison.Ordinal)
                     && !job.Contains("^JUS") && job.Split("~TA000").Length == 2, "settings once, without ^JUS");
        Debug.Assert(job.Split("^XA\r\n^MMT").Length == 3 && job.Contains("^PQ3,0,1,Y") && job.Contains("^PQ1,0,1,Y")
                     && job.IndexOf("^FD>:A1", StringComparison.Ordinal) < job.IndexOf("^FD>:B2", StringComparison.Ordinal),
            "one label format per product, in list order");
        Debug.Assert(!template.BarcodeTooWide(new string('A', 31)) && template.BarcodeTooWide(new string('A', 32)),
            "^BY1 fits up to 31 characters on 400 dots");
    }
}
