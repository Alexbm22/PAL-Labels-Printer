using PAL_Labels_Printer.Data;
using PAL_Labels_Printer.Printing;

namespace PAL_Labels_Printer.UI;

/// <summary>
/// The Produse tab: search box, match count, help line and the catalog table. A click or Enter on a product asks
/// for the number of labels and adds it to the print list.
/// </summary>
internal sealed class CatalogPanel : UserControl
{
    private const string NoProductsText = "Nu există produse. Configurează SmartBill în Setări, apoi apasă Reîncarcă.";

    private readonly PrintQueue queue;
    private readonly Func<Product, Task<Product?>> latest;
    private readonly ProductGrid grid = new() { Dock = DockStyle.Fill, Margin = new Padding(0, 16, 0, 0) };
    private readonly TextBox searchBox = new() { BorderStyle = BorderStyle.None, BackColor = Theme.Surface };
    private readonly Button clearButton;
    private readonly Label countLabel;
    private ProductSearch search = new([]);
    private int catalogCount;
    private bool choosing;

    /// <summary>A product was added; the text is the status-bar confirmation.</summary>
    public event Action<string>? Done;

    /// <param name="latest">
    /// Returns the product as SmartBill has it now (or as cached when SmartBill cannot answer), or null when it must
    /// not be added. Called before the label dialog opens.
    /// </param>
    public CatalogPanel(PrintQueue queue, ToolTip toolTips, Func<Product, Task<Product?>> latest)
    {
        this.queue = queue;
        this.latest = latest;
        Dock = DockStyle.Fill;

        clearButton = Theme.IconButton(Icons.Cancel, "Șterge căutarea", DeviceDpi);
        clearButton.Visible = false;
        clearButton.Click += (_, _) =>
        {
            searchBox.Clear();
            searchBox.Focus();
        };
        toolTips.SetToolTip(clearButton, "Șterge căutarea (Esc)");
        toolTips.SetToolTip(searchBox, "Caută (Ctrl+F)");

        searchBox.TextChanged += (_, _) => Filter(keepPosition: false);
        searchBox.KeyDown += SearchBox_KeyDown;
        grid.RowChosen += (_, e) => Choose(grid.ProductAt(e.RowIndex));

        countLabel = new Label
        {
            AutoSize = true,
            Font = Theme.Helper,
            ForeColor = Theme.Muted,
            Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
            Margin = new Padding(8, 0, 0, 4),
        };

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(new Label
        {
            Text = "&Caută produs",
            AutoSize = true,
            Anchor = AnchorStyles.Left | AnchorStyles.Bottom,
            Margin = new Padding(0, 0, 0, 4),
        }, 0, 0);
        layout.Controls.Add(countLabel, 1, 0);
        var searchIcon = new PictureBox
        {
            Image = Icons.Get(Icons.Search, Theme.Muted, 16, DeviceDpi),
            SizeMode = PictureBoxSizeMode.AutoSize,
            Cursor = Cursors.IBeam,
        };
        var frame = new InputFrame(searchBox, clearButton, searchIcon);
        layout.Controls.Add(frame, 0, 1);
        layout.SetColumnSpan(frame, 2);
        var help = new Label
        {
            Text = "Scrie o parte din codul de produs, codul de bare sau denumire. Clic pe un produs ca să-l adaugi în listă.",
            AutoSize = true,
            Font = Theme.Helper,
            ForeColor = Theme.Muted,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 4, 0, 0),
        };
        layout.Controls.Add(help, 0, 2);
        layout.SetColumnSpan(help, 2);
        layout.Controls.Add(grid, 0, 3);
        layout.SetColumnSpan(grid, 2);
        Controls.Add(layout);
    }

    /// <summary>Shows a new catalog, keeping the search text, the selected product and the scroll position.</summary>
    public void ShowProducts(IReadOnlyList<Product> products)
    {
        search = new ProductSearch(products);
        catalogCount = products.Count;
        Filter(keepPosition: true);
    }

    /// <summary>Puts the cursor in the search box with its text selected, so typing starts a new search.</summary>
    public void FocusSearch()
    {
        searchBox.Focus();
        searchBox.SelectAll();
    }

    private void Filter(bool keepPosition)
    {
        var query = searchBox.Text.Trim();
        var found = search.Find(query);
        grid.EmptyText = query.Length == 0 || catalogCount == 0 ? NoProductsText : $"Niciun produs nu conține „{query}”.";
        grid.ShowProducts(found, keepPosition);
        countLabel.Text = query.Length == 0
            ? RoText.Count(catalogCount, "produs", "produse")
            : $"{found.Count.ToString("N0", RoText.Culture)} din {catalogCount.ToString("N0", RoText.Culture)}";
        clearButton.Visible = searchBox.TextLength > 0;
    }

    private void SearchBox_KeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyData)
        {
            case Keys.Down when grid.RowCount > 0:
                grid.Focus();
                break;
            case Keys.Enter:
                Choose(grid.SelectedProduct);
                break;
            case Keys.Escape when searchBox.TextLength > 0:
                searchBox.Clear();
                break;
            default:
                return;
        }
        // No beep, and the key does not reach the text box.
        e.SuppressKeyPress = true;
    }

    /// <summary>Gets the latest data of <paramref name="product"/>, asks for the number of labels and adds it to the list.</summary>
    private async void Choose(Product? product)
    {
        if (product is null || choosing)
            return;
        choosing = true;
        UseWaitCursor = true;
        try
        {
            product = await latest(product);
        }
        finally
        {
            choosing = false;
            UseWaitCursor = false;
        }
        if (product is null)
        {
            FocusSearch();
            return;
        }
        int index = queue.IndexOf(product.Code, product.Name);
        var note = index < 0 ? null
            : $"Deja în listă: {RoText.Count(queue.Items[index].Count, "etichetă", "etichete")}. " +
              $"Se adună (maximum {PrintQueue.MaxLabels}).";
        using var dialog = new LabelCountDialog(editing: false, product.Name,
            LabelCountDialog.Details(product.Code, product.LabelPrice), 1, note);
        if (dialog.ShowOver(this) == DialogResult.OK)
        {
            queue.Add(product.Code, product.Name, dialog.Count);
            Done?.Invoke($"Adăugat în listă: {product.Name} – {RoText.Count(dialog.Count, "etichetă", "etichete")}.");
        }
        FocusSearch();
    }
}
