using PAL_Labels_Printer.Data;
using PAL_Labels_Printer.Labels;
using PAL_Labels_Printer.Logging;
using PAL_Labels_Printer.Printing;

namespace PAL_Labels_Printer.UI;

/// <summary>
/// The print list: title, totals, a warning line, the rows (Cod produs above Cod de bare, Denumire, Preț, Etichete, edit,
/// delete), then Golește lista with the Printează button next to it.
/// The edit button or Enter edits a row's count in <see cref="LabelCountDialog"/>; the delete button or the Delete key
/// removes it after a confirmation. The rest of the row only selects it. Rows whose product left the catalog, with
/// 0 labels, or whose code makes no barcode or one too wide for the label, are marked.
/// </summary>
internal sealed class QueuePanel : UserControl
{
    private readonly PrintQueue queue;
    private readonly ListGrid grid = new()
    {
        Dock = DockStyle.Fill,
        Margin = new Padding(0, 16, 0, 0),
        // The summary line above already says the list is empty.
        EmptyText = "Alege un produs din stânga sau adaugă un NIR.",
    };
    private readonly DataGridViewImageColumn editColumn;
    private readonly DataGridViewImageColumn deleteColumn;
    private readonly Label summary;
    private readonly Label warning;
    private readonly Button clearButton;
    private readonly Bitmap warningIcon;
    private readonly Bitmap editIcon;
    private readonly Bitmap deleteIcon;
    private Point hoveredCell = new(-1, -1);
    private Dictionary<string, Product> catalog = [];
    private LabelTemplate? template;

    /// <summary>The list was changed here; the text is the status-bar confirmation.</summary>
    public event Action<string>? Done;

    /// <summary>
    /// The current row, its product or its price may have changed: the current row's item and product
    /// (<see cref="ProductOf"/>), or two nulls when no row is current.
    /// </summary>
    public event Action<QueueItem?, Product?>? CurrentChanged;

    /// <param name="printButton">The main window's Printează button, placed next to Golește lista.</param>
    public QueuePanel(PrintQueue queue, Button printButton)
    {
        this.queue = queue;
        Dock = DockStyle.Fill;
        warningIcon = Icons.Get(Icons.Warning, Theme.Warning, 16, DeviceDpi);
        editIcon = Icons.Get(Icons.Edit, Theme.Ink, 16, DeviceDpi);
        deleteIcon = Icons.Get(Icons.Delete, Theme.Red, 16, DeviceDpi);
        // Taller rows and 48px action cells: the whole cell is the button, so it is easy to hit.
        grid.RowTemplate.Height = grid.LogicalToDeviceUnits(44);

        // One column for both codes: with two there is no room left for the name. The header has two lines as well.
        grid.ColumnHeadersHeight = grid.RowTemplate.Height;
        grid.AddColumn("Cod produs\nCod de bare", 10, widest: ListGrid.WidestBarcode);
        grid.AddColumn("Denumire", 88);
        grid.AddColumn("Preț", 1, number: true, widest: ListGrid.WidestPrice);
        grid.AddColumn("Etichete", 1, number: true);
        editColumn = AddActionColumn();
        deleteColumn = AddActionColumn();
        grid.ClickableColumn = IsAction;
        grid.CellMouseEnter += (_, e) => SetHovered(new Point(e.ColumnIndex, e.RowIndex));
        grid.CellMouseLeave += (_, _) => SetHovered(new Point(-1, -1));
        grid.CellValueNeeded += Grid_CellValueNeeded;
        grid.CurrentCellChanged += (_, _) => RaiseCurrentChanged();
        grid.CellIcon = (row, column) => column == 0 && Problem(row) != null ? warningIcon : null;
        grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.CellStyle != null && Problem(e.RowIndex) != null)
                e.CellStyle.BackColor = Theme.WarningTint;
            if (e.CellStyle != null && hoveredCell == new Point(e.ColumnIndex, e.RowIndex))
                e.CellStyle.BackColor = e.CellStyle.SelectionBackColor = Theme.Hover;
        };
        grid.CellToolTipTextNeeded += (_, e) =>
        {
            if (e.RowIndex >= 0)
                e.ToolTipText = e.ColumnIndex == editColumn.Index ? "Editează (Enter)"
                    : e.ColumnIndex == deleteColumn.Index ? "Șterge (Delete)"
                    : Problem(e.RowIndex) ?? "";
        };
        grid.RowChosen += (_, e) =>
        {
            // Only the action columns raise it on a click; Enter comes with column -1 and edits.
            if (e.ColumnIndex == deleteColumn.Index)
                Remove(e.RowIndex);
            else
                Edit(e.RowIndex);
        };
        grid.KeyDown += (_, e) =>
        {
            if (e.KeyData == Keys.Delete && grid.CurrentRowIndex >= 0)
            {
                Remove(grid.CurrentRowIndex);
                e.Handled = true;
            }
        };

        summary = new Label { AutoSize = true, Font = Theme.Helper, ForeColor = Theme.Muted, Margin = new Padding(0, 4, 0, 0) };
        warning = Theme.MessageLabel(Theme.Warning, Icons.Warning, DeviceDpi);
        warning.Anchor = AnchorStyles.Left | AnchorStyles.Right;

        clearButton = Theme.DestructiveButton("&Golește lista", Icons.Delete, DeviceDpi);
        clearButton.Anchor = AnchorStyles.Left;
        clearButton.Margin = new Padding(0, 0, 8, 0);
        // A button beside the main-screen primary takes its size, so the pair lines up.
        clearButton.MinimumSize = printButton.MinimumSize;
        clearButton.Click += (_, _) => ClearList();
        printButton.Anchor = AnchorStyles.Left;
        printButton.Margin = Padding.Empty;
        var buttons = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 16, 0, 0),
        };
        buttons.Controls.Add(clearButton, 0, 0);
        buttons.Controls.Add(printButton, 1, 0);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        // Explicit rows: a hidden control (the warning) gets no cell, which would shift the grid out of the stretching row.
        layout.Controls.Add(new Label { Text = "Listă de printare", Font = Theme.SectionTitle, AutoSize = true, Margin = Padding.Empty }, 0, 0);
        layout.Controls.Add(summary, 0, 1);
        layout.Controls.Add(warning, 0, 2);
        layout.Controls.Add(grid, 0, 3);
        layout.Controls.Add(buttons, 0, 4);
        Controls.Add(layout);

        queue.Changed += ShowQueue;
        ShowQueue(-1);
    }

    /// <summary>An icon-only button column: 48px wide, the whole cell is the click target.</summary>
    private DataGridViewImageColumn AddActionColumn()
    {
        var column = new DataGridViewImageColumn
        {
            HeaderText = "",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Width = grid.LogicalToDeviceUnits(48),
            Resizable = DataGridViewTriState.False,
            SortMode = DataGridViewColumnSortMode.NotSortable,
        };
        // Without this an empty image cell shows the "missing image" cross.
        column.DefaultCellStyle.NullValue = null;
        grid.Columns.Add(column);
        return column;
    }

    private bool IsAction(int column) => column == editColumn.Index || column == deleteColumn.Index;

    /// <summary>Gives the action cell under the mouse the <see cref="Theme.Hover"/> background, like a button.</summary>
    private void SetHovered(Point cell)
    {
        if (cell.Y < 0 || !IsAction(cell.X))
            cell = new Point(-1, -1);
        if (cell == hoveredCell)
            return;
        var old = hoveredCell;
        hoveredCell = cell;
        foreach (var c in new[] { old, cell })
            if (c.Y >= 0 && c.Y < grid.RowCount)
                grid.InvalidateCell(c.X, c.Y);
    }

    /// <summary>Uses a new catalog for prices and for marking rows whose product is gone. Rows are never removed.</summary>
    public void ShowCatalog(IReadOnlyList<Product> products)
    {
        catalog = new Dictionary<string, Product>(products.Count);
        foreach (var product in products)
            catalog.TryAdd(PrintQueue.Key(product.Code, product.Name), product);
        ShowQueue(-1);
    }

    /// <summary>Uses a new label template to mark codes whose barcode does not fit the label.</summary>
    public void ShowTemplate(LabelTemplate? value)
    {
        template = value;
        ShowQueue(-1);
    }

    /// <summary>
    /// The product a list row prints: with the row's own name and price when it came from an inventory in SmartBill, else the
    /// one in the catalog; null when it left the catalog.
    /// </summary>
    public Product? ProductOf(QueueItem item) => item.Price is { } price
        ? new Product("", item.Code, item.Name, price, IsVatIncluded: true, VatPercentage: 0, "RON", IsService: false)
        : catalog.GetValueOrDefault(PrintQueue.Key(item.Code, item.Name));

    private Product? ProductAt(int row) => ProductOf(queue.Items[row]);

    private string NameAt(int row) => ProductAt(row)?.Name ?? queue.Items[row].Name;

    /// <summary>Why the row is marked, or null.</summary>
    private string? Problem(int row)
    {
        if (row >= queue.Items.Count)
            return null;
        if (ProductAt(row) is not { } product)
            return "Produsul nu mai există în SmartBill.";
        if (queue.Items[row].Count == 0)
            return "0 etichete – nu se printează.";
        if (!HasBarcode(product))
            return NoBarcodeText;
        return template?.BarcodeTooWide(product.Code) == true ? TooWideText : null;
    }

    private const string NoBarcodeText = "Cod de bare gol sau cu caractere speciale – eticheta se printează fără el.";
    private const string TooWideText = "Cod de bare prea lung – nu încape pe etichetă.";

    /// <summary>False when the product's code cannot be a barcode: its label prints without one.</summary>
    public static bool HasBarcode(Product product) => LabelTemplate.IsBarcodeCode(LabelTemplate.BarcodeValue(product.Code));

    /// <summary>Redraws the list and makes <paramref name="select"/> the current, visible row (-1: keep the position).</summary>
    private void ShowQueue(int select)
    {
        var items = queue.Items;
        int top = grid.FirstDisplayedScrollingRowIndex;
        int current = select >= 0 ? select : Math.Min(grid.CurrentRowIndex, items.Count - 1);
        grid.ShowRows(items.Count, current, select >= 0 ? -1 : top);

        summary.Text = items.Count == 0 ? "Lista e goală."
            : $"{RoText.Count(items.Count, "produs", "produse")} · {RoText.Count(queue.TotalLabels, "etichetă", "etichete")}";
        clearButton.Enabled = items.Count > 0;

        int missing = Enumerable.Range(0, items.Count).Count(row => ProductAt(row) is null);
        int zero = items.Count(item => item.Count == 0);
        var problems = new List<string>();
        if (missing > 0)
            problems.Add($"{RoText.Count(missing, "produs", "produse")} nu mai există în SmartBill.");
        if (zero > 0)
            problems.Add($"{RoText.Count(zero, "produs", "produse")} {(zero == 1 ? "are" : "au")} 0 etichete și nu se printează.");
        int noBarcode = Enumerable.Range(0, items.Count).Count(row => Problem(row) == NoBarcodeText);
        if (noBarcode > 0)
            problems.Add($"{RoText.Count(noBarcode, "produs", "produse")} fără cod de bare valid.");
        int tooWide = Enumerable.Range(0, items.Count).Count(row => Problem(row) == TooWideText);
        if (tooWide > 0)
            problems.Add($"{RoText.Count(tooWide, "produs", "produse")} cu cod de bare prea lung pentru etichetă.");
        warning.Text = string.Join(" ", problems);
        warning.Visible = problems.Count > 0;
        RaiseCurrentChanged();
    }

    private void RaiseCurrentChanged()
    {
        // The grid raises CurrentCellChanged while its rows are being replaced, with an index from the old rows.
        int row = grid.CurrentRowIndex;
        bool valid = row >= 0 && row < queue.Items.Count;
        CurrentChanged?.Invoke(valid ? queue.Items[row] : null, valid ? ProductAt(row) : null);
    }

    private void Edit(int row)
    {
        var item = queue.Items[row];
        var name = NameAt(row);
        using var dialog = new LabelCountDialog(editing: true, name,
            LabelCountDialog.Details(item.Code, ProductAt(row)?.LabelPrice), item.Count, Problem(row));
        switch (dialog.ShowOver(this))
        {
            case DialogResult.OK:
                queue.SetCount(row, dialog.Count);
                Done?.Invoke($"Modificat: {name} – {RoText.Count(dialog.Count, "etichetă", "etichete")}.");
                break;
            case DialogResult.Abort:
                Remove(row);
                break;
        }
        grid.Focus();
    }

    private void Remove(int row)
    {
        var name = NameAt(row);
        if (MessageDialog.Confirm(this, "Scoți produsul din listă?",
                $"{name} – {RoText.Count(queue.Items[row].Count, "etichetă", "etichete")}.", "Șterge"))
        {
            queue.RemoveAt(row);
            Done?.Invoke($"S-a scos din listă: {name}.");
        }
        grid.Focus();
    }

    private void ClearList()
    {
        if (!MessageDialog.Confirm(this, "Golești lista de printare?",
                $"Se scot {RoText.Count(queue.Items.Count, "produs", "produse")} " +
                $"({RoText.Count(queue.TotalLabels, "etichetă", "etichete")}).", "Golește lista"))
            return;
        Log.Info($"Print list cleared by the user: {queue.Items.Count} products, {queue.TotalLabels} labels");
        queue.Clear();
        Done?.Invoke("Lista a fost golită.");
    }

    private void Grid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex >= queue.Items.Count)
            return;
        var item = queue.Items[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => LabelTemplate.CodeText(item.Code) + "\n" + LabelTemplate.BarcodeValue(item.Code),
            1 => NameAt(e.RowIndex),
            2 => ProductAt(e.RowIndex) is { } product ? RoText.Price(product.LabelPrice) : "—",
            3 => item.Count.ToString(RoText.Culture),
            4 => editIcon,
            _ => deleteIcon,
        };
    }
}
