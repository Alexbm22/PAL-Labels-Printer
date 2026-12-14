using System.Text.RegularExpressions;

namespace PAL_Labels_Printer.Settings;

/// <summary>User settings. SmartBill credentials are persisted only through DPAPI by <see cref="SettingsStore"/>.</summary>
internal sealed partial class AppSettings
{
    /// <summary>Windows printer name; null when none was chosen yet.</summary>
    public string? PrinterName { get; set; }

    /// <summary>SmartBill API V3 token (Bearer).</summary>
    public string SmartBillToken { get; set; } = "";

    /// <summary>Normalized company CIF (see <see cref="TryNormalizeCif"/>).</summary>
    public string SmartBillCif { get; set; } = "";

    public bool HasSmartBillCredentials =>
        SmartBillToken.Length > 0 && SmartBillCif.Length > 0;

    /// <summary>
    /// Removes whitespace and upper-cases the input, then accepts an optional "RO" prefix followed by 2–10 digits.
    /// </summary>
    public static bool TryNormalizeCif(string input, out string cif)
    {
        cif = string.Concat(input.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
        return CifPattern().IsMatch(cif);
    }

    [GeneratedRegex("^(RO)?[0-9]{2,10}$")]
    private static partial Regex CifPattern();
}
