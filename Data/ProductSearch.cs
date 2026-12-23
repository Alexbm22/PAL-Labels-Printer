using System.Diagnostics;
using System.Globalization;
using System.Text;
using PAL_Labels_Printer.Labels;

namespace PAL_Labels_Printer.Data;

/// <summary>
/// Catalog search: every word of the query must appear in the product's code or name, in any order, ignoring case
/// and diacritics. The keys are normalized once per catalog, so a search is a plain substring scan.
/// </summary>
internal sealed class ProductSearch
{
    private readonly IReadOnlyList<Product> products;
    private readonly string[] keys;

    // What a typed or scanned code can be: the Cod produs, the Cod de bare or the whole code of each product.
    private readonly string[][] codes;

    public ProductSearch(IReadOnlyList<Product> products)
    {
        this.products = products;
        keys = new string[products.Count];
        codes = new string[products.Count][];
        for (int i = 0; i < keys.Length; i++)
        {
            var code = products[i].Code;
            codes[i] = [LabelTemplate.CodeText(code), LabelTemplate.BarcodeValue(code), code];
            // Cod produs is shown with tidied separators and must also be found the way it is shown.
            keys[i] = Normalize($"{codes[i][0]} {code} {products[i].Name}");
        }
    }

    /// <summary>
    /// The matching products in catalog order, with exact code matches first (a typed Cod produs or a scanned
    /// Cod de bare). An empty query returns the whole catalog.
    /// </summary>
    public IReadOnlyList<Product> Find(string query)
    {
        var words = Normalize(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
            return products;

        var code = query.Trim();
        var result = new List<Product>();
        int exact = 0;
        for (int i = 0; i < keys.Length; i++)
        {
            if (!ContainsAll(keys[i], words))
                continue;
            if (codes[i].Contains(code, StringComparer.OrdinalIgnoreCase))
                result.Insert(exact++, products[i]);
            else
                result.Add(products[i]);
        }
        return result;
    }

    /// <summary>Lowercase, without diacritics (see <see cref="RemoveDiacritics"/>).</summary>
    public static string Normalize(string text) => RemoveDiacritics(text.ToLowerInvariant());

    /// <summary>The text without diacritics: ș and ş become s, ț and ţ become t, ă and â become a, î becomes i.</summary>
    public static string RemoveDiacritics(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var plain = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                plain.Append(c);
        }
        return plain.ToString();
    }

    private static bool ContainsAll(string key, string[] words)
    {
        foreach (var word in words)
        {
            if (!key.Contains(word, StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    [Conditional("DEBUG")]
    public static void SelfCheck()
    {
        static Product P(string code, string name) => new("", code, name, 0, true, 0, "RON", false);
        var search = new ProductSearch([P("FU-102", "Filtru ulei John Deere"), P("AB-1", "Șurub țeavă"), P("fu-10", "Filtru aer")]);
        Debug.Assert(search.Find("  ").Count == 3);
        Debug.Assert(search.Find("deere FILTRU").Single().Code == "FU-102");
        Debug.Assert(search.Find("surub teava").Single().Code == "AB-1");
        Debug.Assert(search.Find("şurub ţeavă").Single().Code == "AB-1", "cedilla ş ţ");
        Debug.Assert(search.Find("FU-10") is [{ Code: "fu-10" }, { Code: "FU-102" }], "exact code first");
        var split = new ProductSearch(
            [P("93-1B 2800000000019", "Lama"), P("93-1, X7 2800000000026", "Lama"), P("93-1 2800000000033", "Cui")]);
        Debug.Assert(split.Find("93-1") is [{ Name: "Cui" }, _, _], "exact Cod produs first");
        Debug.Assert(split.Find("93-1,X7").Count == 1 && split.Find("93-1, X7").Count == 1,
            "Cod produs as shown and as in SmartBill");
        Debug.Assert(split.Find("2800000000026").Count == 1, "scanned Cod de bare");
    }
}
