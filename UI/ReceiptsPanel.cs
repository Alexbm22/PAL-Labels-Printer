using PAL_Labels_Printer.Data;
using PAL_Labels_Printer.Labels;
using PAL_Labels_Printer.Printing;

namespace PAL_Labels_Printer.UI;

/// <summary>
/// The NIR-uri tab: the active goods receipts (newest first), the lines of the selected one with their label counts,
/// and Adaugă în listă, which puts every line in the print list.
/// </summary>
internal sealed class ReceiptsPanel : UserControl
{
    private readonly PrintQueue queue;
    private readonly ListGrid receiptGrid = new()
    {
        Dock = DockStyle.Fill,
        Margin = new Padding(0, 16, 0, 0),
        EmptyText = "Nu există NIR-uri active în ultimele 90 de zile.",
    };
    private readonly ListGrid lineGrid = new() { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 0), ClickableRows = false };
    private readonly Button addButton;
    private readonly Bitmap inQueueIcon;
    private readonly Bitmap radioOn;
    private readonly Bitmap radioOff;
    private List<GoodsReceipt> receipts = [];

    /// <summary>A receipt was added; the text is the status-bar confirmation.</summary>
    public event Action<string>? Done;

    public ReceiptsPanel(PrintQueue queue)
    {
        this.queue = queue;
        Dock = DockStyle.Fill;
        inQueueIcon = Icons.Get(Icons.Success, Theme.Success, 16, DeviceDpi);
        radioOn = Icons.Get(Icons.RadioOn, Theme.Red, 16, DeviceDpi);
        radioOff = Icons.Get(Icons.RadioOff, Theme.BorderStrong, 16, DeviceDpi);

        receiptGrid.AddColumn("Data", 18);
        receiptGrid.AddColumn("Număr", 18);
        receiptGrid.AddColumn("Furnizor", 34);
        receiptGrid.AddColumn("Produse", 12, number: true);
        receiptGrid.AddColumn("Stare", 18);
        receiptGrid.CellValueNeeded += ReceiptGrid_CellValueNeeded;
        receiptGrid.CellIcon = (row, column) => column switch
        {
            0 => row == receiptGrid.CurrentRowIndex ? radioOn : radioOff,
            4 when IsQueued(row) => inQueueIcon,
            _ => null,
        };
        receiptGrid.CurrentCellChanged += (_, _) => ShowLines();
        // A click below the last row, or on the already selected row, clears the selection.
        // MouseDown runs before the grid moves the current row, so the re-click is noted here and acted on in CellClick.
        bool reclick = false;
        receiptGrid.MouseDown += (_, e) =>
        {
            var hit = receiptGrid.HitTest(e.X, e.Y);
            reclick = hit.RowIndex >= 0 && hit.RowIndex == receiptGrid.CurrentRowIndex;
            if (hit.Type == DataGridViewHitTestType.None)
                Deselect();
        };
        receiptGrid.CellClick += (_, _) =>
        {
            if (reclick)
                Deselect();
            reclick = false;
        };

        lineGrid.AddColumn("Cod produs", 26);
        lineGrid.AddColumn("Cod de bare", 1, widest: ListGrid.WidestBarcode);
        lineGrid.AddColumn("Denumire", 71);
        lineGrid.AddColumn("Cantitate", 1, number: true);
        lineGrid.AddColumn("Etichete", 1, number: true);
        lineGrid.CellValueNeeded += LineGrid_CellValueNeeded;
        // Display-only: no row highlight, so the selected NIR is the only highlighted row on the tab.
        lineGrid.DefaultCellStyle.SelectionBackColor = lineGrid.DefaultCellStyle.BackColor;
        lineGrid.AlternatingRowsDefaultCellStyle.SelectionBackColor = lineGrid.AlternatingRowsDefaultCellStyle.BackColor;

        addButton = Theme.PrimaryButton("&Adaugă în listă", Icons.Add, DeviceDpi);
        addButton.Anchor = AnchorStyles.Right;
        addButton.Margin = new Padding(0, 16, 0, 0);
        addButton.Click += (_, _) => AddSelected();

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var hint = new Label
        {
            Text = "NIR-urile active din ultimele 90 de zile. Alege unul ca să-i vezi produsele.",
            AutoSize = true,
            Font = Theme.Helper,
            ForeColor = Theme.Muted,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = Padding.Empty,
        };
        var linesTitle = new Label
        {
            Text = "Produse din NIR-ul selectat",
            AutoSize = true,
            Font = Theme.BodySemibold,
            Margin = new Padding(0, 16, 0, 0),
        };
        layout.Controls.Add(hint);
        layout.Controls.Add(receiptGrid);
        layout.Controls.Add(linesTitle);
        layout.Controls.Add(lineGrid);
        layout.Controls.Add(addButton);
        Controls.Add(layout);
        // A click on the tab's blank space or labels clears the selection.
        foreach (var blank in new Control[] { this, layout, hint, linesTitle })
            blank.MouseDown += (_, _) => Deselect();

        // The In listă marks follow the list (rows added, removed or cleared).
        queue.Changed += _ => receiptGrid.Invalidate();
        ShowLines();
    }

    private GoodsReceipt? Selected =>
        receiptGrid.CurrentRowIndex is var row and >= 0 && row < receipts.Count ? receipts[row] : null;

    /// <summary>Shows new receipts, newest first, keeping the selected one (or none).</summary>
    public void ShowReceipts(IReadOnlyList<GoodsReceipt> list)
    {
        var selectedId = Selected?.Id;
        int top = receiptGrid.FirstDisplayedScrollingRowIndex;
        receipts = list.OrderByDescending(r => r.IssueDate).ThenByDescending(r => r.Number.Length).ThenByDescending(r => r.Number, StringComparer.Ordinal).ToList();
        int select = selectedId is null ? -1 : receipts.FindIndex(r => r.Id == selectedId);
        receiptGrid.ShowRows(receipts.Count, select, top);
        if (select < 0)
            Deselect();
        ShowLines();
    }

    /// <summary>Clears the selected receipt; its lines go away with it.</summary>
    private void Deselect()
    {
        receiptGrid.CurrentCell = null;
        receiptGrid.ClearSelection();
        ShowLines();
    }

    private bool IsQueued(int row) => row < receipts.Count && queue.ContainsReceipt(receipts[row]);

    private static string Title(GoodsReceipt receipt) => $"{receipt.SeriesName} {receipt.Number}".Trim();

    private void ShowLines()
    {
        var receipt = Selected;
        lineGrid.EmptyText = receipt is null ? "Alege un NIR din lista de sus." : "NIR-ul nu are produse.";
        lineGrid.ShowRows(receipt?.Products.Count ?? 0);
        addButton.Enabled = receipt is { Products.Count: > 0 };
        // The radio marks follow the current row.
        receiptGrid.Invalidate();
    }

    private void AddSelected()
    {
        if (Selected is not { } receipt)
            return;
        queue.AddReceipt(receipt);
        int labels = receipt.Products.Sum(PrintQueue.LabelsFor);
        Done?.Invoke($"Adăugat în listă: {Title(receipt)} – {RoText.Count(receipt.Products.Count, "produs", "produse")}, " +
                     $"{RoText.Count(labels, "etichetă", "etichete")}.");
    }

    private void ReceiptGrid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex >= receipts.Count)
            return;
        var receipt = receipts[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => receipt.IssueDate.ToString("dd.MM.yyyy", RoText.Culture),
            1 => Title(receipt),
            2 => receipt.Supplier?.Name,
            3 => receipt.Products.Count.ToString("N0", RoText.Culture),
            _ => IsQueued(e.RowIndex) ? "În listă" : "",
        };
    }

    private void LineGrid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (Selected is not { } receipt || e.RowIndex >= receipt.Products.Count)
            return;
        var line = receipt.Products[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => LabelTemplate.CodeText(line.Code),
            1 => LabelTemplate.BarcodeValue(line.Code),
            2 => line.Name,
            3 => line.ReceivedQuantity?.ToString("#,##0.###", RoText.Culture) ?? "—",
            _ => PrintQueue.LabelsFor(line).ToString(RoText.Culture),
        };
    }
}
