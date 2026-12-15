using System.Diagnostics;
using System.Globalization;

namespace PAL_Labels_Printer.UI;

/// <summary>Romanian number and price formatting for UI text.</summary>
internal static class RoText
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("ro-RO");

    /// <summary>
    /// "1 produs", "5 produse", "20 de produse", "101 produse": from 20 up, Romanian adds "de" unless the last two
    /// digits are 01–19.
    /// </summary>
    public static string Count(int n, string one, string many)
    {
        if (n == 1)
            return "1 " + one;
        var number = n.ToString("N0", Culture);
        int lastTwo = n % 100;
        return n >= 20 && (lastTwo == 0 || lastTwo >= 20) ? $"{number} de {many}" : $"{number} {many}";
    }

    /// <summary>"1.234,50 lei".</summary>
    public static string Price(decimal value) => value.ToString("N2", Culture) + " lei";

    [Conditional("DEBUG")]
    public static void SelfCheck()
    {
        string P(int n) => Count(n, "produs", "produse");
        Debug.Assert(P(0) == "0 produse" && P(1) == "1 produs" && P(19) == "19 produse" && P(20) == "20 de produse");
        Debug.Assert(P(101) == "101 produse" && P(100) == "100 de produse" && P(18002) == "18.002 produse");
    }
}
