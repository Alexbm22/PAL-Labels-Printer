using PAL_Labels_Printer.Data;
using PAL_Labels_Printer.Labels;

namespace PAL_Labels_Printer.UI;

/// <summary>
/// Catalog table (Cod produs, Cod de bare, Denumire, Preț) over a product list that can be swapped on every search.
/// </summary>
internal sealed class ProductGrid : ListGrid
{
    private IReadOnlyList<Product> products = [];

    public ProductGrid()
    {
        AddColumn("Cod produs", 26);
        AddColumn("Cod de bare", 1, widest: WidestBarcode);
        AddColumn("Denumire", 72);
        AddColumn("Preț", 1, number: true, widest: WidestPrice);
    }

    public Product? SelectedProduct => ProductAt(CurrentRowIndex);

    public Product? ProductAt(int row) => row >= 0 && row < products.Count ? products[row] : null;

    /// <summary>
    /// Shows <paramref name="list"/>. With <paramref name="keepPosition"/> (a data refresh) the selected product stays
    /// selected by code and the scroll position stays; otherwise (a new search) the first row is selected at the top.
    /// </summary>
    public void ShowProducts(IReadOnlyList<Product> list, bool keepPosition)
    {
        int select = 0, top = 0;
        if (keepPosition)
        {
            top = FirstDisplayedScrollingRowIndex;
            if (SelectedProduct is { } selected)
            {
                var key = Printing.PrintQueue.Key(selected.Code, selected.Name);
                select = Math.Max(0, IndexOf(list, p => Printing.PrintQueue.Key(p.Code, p.Name) == key));
            }
        }
        products = list;
        ShowRows(list.Count, select, top);
    }

    protected override void OnCellValueNeeded(DataGridViewCellValueEventArgs e)
    {
        base.OnCellValueNeeded(e);
        if (ProductAt(e.RowIndex) is not { } product)
            return;
        e.Value = e.ColumnIndex switch
        {
            0 => LabelTemplate.CodeText(product.Code),
            1 => LabelTemplate.BarcodeValue(product.Code),
            2 => product.Name,
            _ => RoText.Price(product.LabelPrice),
        };
    }

    private static int IndexOf(IReadOnlyList<Product> list, Func<Product, bool> match)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (match(list[i]))
                return i;
        }
        return -1;
    }
}
