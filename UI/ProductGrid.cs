using System.Globalization;
using PAL_Labels_Printer.Data;

namespace PAL_Labels_Printer.UI;

/// <summary>Read-only catalog table in virtual mode (Cod, Denumire, Preț), styled per DESIGN.md.</summary>
internal sealed class ProductGrid : DataGridView
{
    private const string EmptyText = "Nu există produse. Configurează SmartBill în Setări, apoi apasă Reîncarcă.";

    private static readonly CultureInfo Ro = CultureInfo.GetCultureInfo("ro-RO");

    private IReadOnlyList<Product> products = [];

    public ProductGrid()
    {
        VirtualMode = true;
        ReadOnly = true;
        DoubleBuffered = true;
        ResizeRedraw = true;
        AllowUserToAddRows = false;
        AllowUserToDeleteRows = false;
        AllowUserToResizeRows = false;
        RowHeadersVisible = false;
        SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        MultiSelect = false;
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        BorderStyle = BorderStyle.None;
        BackgroundColor = Theme.Background;
        CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        GridColor = Theme.Border;
        RowTemplate.Height = LogicalToDeviceUnits(32);

        EnableHeadersVisualStyles = false;
        ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        ColumnHeadersHeight = LogicalToDeviceUnits(32);
        var header = ColumnHeadersDefaultCellStyle;
        header.BackColor = header.SelectionBackColor = Theme.SurfaceAlt;
        header.ForeColor = header.SelectionForeColor = Theme.Ink;
        header.Font = Theme.BodySemibold;
        header.Padding = new Padding(LogicalToDeviceUnits(8), 0, LogicalToDeviceUnits(8), 0);

        DefaultCellStyle.BackColor = Theme.Background;
        DefaultCellStyle.ForeColor = Theme.Ink;
        DefaultCellStyle.SelectionBackColor = Theme.RedTint;
        DefaultCellStyle.SelectionForeColor = Theme.Ink;
        DefaultCellStyle.Font = Theme.Body;
        DefaultCellStyle.Padding = header.Padding;
        AlternatingRowsDefaultCellStyle.BackColor = Theme.Surface;

        Columns.Add(Column("Cod", 25));
        Columns.Add(Column("Denumire", 60));
        var price = Column("Preț", 15);
        price.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        price.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        Columns.Add(price);
    }

    /// <summary>
    /// Shows <paramref name="list"/>.
    /// shortcut: selection and scroll stay on the same row index, not the same product; key them by code once the queue exists.
    /// </summary>
    public void ShowProducts(IReadOnlyList<Product> list)
    {
        products = list;
        RowCount = list.Count;
        Invalidate();
    }

    protected override void OnCellValueNeeded(DataGridViewCellValueEventArgs e)
    {
        base.OnCellValueNeeded(e);
        if (e.RowIndex >= products.Count)
            return;
        var product = products[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => product.Code,
            1 => product.Name,
            _ => product.LabelPrice.ToString("N2", Ro) + " lei",
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (RowCount > 0)
            return;
        var area = Rectangle.FromLTRB(0, ColumnHeadersHeight, ClientSize.Width, ClientSize.Height);
        TextRenderer.DrawText(e.Graphics, EmptyText, Font, area, Theme.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
    }

    private static DataGridViewTextBoxColumn Column(string header, int weight) => new()
    {
        HeaderText = header,
        FillWeight = weight,
        MinimumWidth = 80,
        SortMode = DataGridViewColumnSortMode.NotSortable,
    };
}
