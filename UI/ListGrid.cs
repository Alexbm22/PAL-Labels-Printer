using System.Runtime.InteropServices;

namespace PAL_Labels_Printer.UI;

/// <summary>
/// Read-only virtual-mode table styled per DESIGN.md: 32px rows, horizontal lines, alternating rows, full-row
/// selection, and a centered <see cref="Theme.Muted"/> message when empty. Raises <see cref="RowChosen"/> on a row
/// click or Enter, and can draw a 16px icon before a cell's text (<see cref="CellIcon"/>). A text with a line break is
/// drawn on two lines.
/// </summary>
internal class ListGrid : DataGridView
{
    // Message filters belong to a thread: this registers it on the UI thread that creates the first table.
    static ListGrid() => Application.AddMessageFilter(new WheelUnderCursor());

    public ListGrid()
    {
        VirtualMode = true;
        ReadOnly = true;
        DoubleBuffered = true;
        ResizeRedraw = true;
        // Tab leaves the table instead of walking its cells.
        StandardTab = true;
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
        RowTemplate.Height = LogicalToDeviceUnits(36);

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
    }

    /// <summary>Shown centered under the header while the table has no rows.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string EmptyText { get; set; } = "";

    /// <summary>
    /// A clickable cell (see <see cref="ClickableColumn"/>) was clicked or Enter was pressed on the current row;
    /// <see cref="DataGridViewCellEventArgs.ColumnIndex"/> is -1 for Enter.
    /// </summary>
    public event EventHandler<DataGridViewCellEventArgs>? RowChosen;

    /// <summary>Whether a click on a row does something; data rows then show the hand cursor.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool ClickableRows { get; set; } = true;

    /// <summary>Which columns of a clickable row a click acts on (null: all of them).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<int, bool>? ClickableColumn { get; set; }

    /// <summary>Returns the icon drawn before the text of the cell at (row, column), or null for plain text.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<int, int, Bitmap?>? CellIcon { get; set; }

    /// <summary>The current row, or -1.</summary>
    public int CurrentRowIndex => CurrentCell?.RowIndex ?? -1;

    /// <summary>A typical widest price, for <see cref="AddColumn"/>.</summary>
    public const string WidestPrice = "99.999,99 lei";

    /// <summary>The usual length of a barcode, 13 digits, for <see cref="AddColumn"/>.</summary>
    public const string WidestBarcode = "0000000000000";

    /// <summary>
    /// A text column sharing the width by <paramref name="weight"/>, never narrower than its header or
    /// <paramref name="widest"/>; weight 1 keeps it that narrow. Numbers align right.
    /// </summary>
    public DataGridViewTextBoxColumn AddColumn(string header, int weight, bool number = false, string widest = "")
    {
        int text = Math.Max(TextRenderer.MeasureText(header, Theme.BodySemibold).Width,
            TextRenderer.MeasureText(widest, Theme.Body).Width);
        var column = new DataGridViewTextBoxColumn
        {
            HeaderText = header,
            FillWeight = weight,
            // Cell padding (8 + 8) and a little air.
            MinimumWidth = Math.Max(LogicalToDeviceUnits(64), text + LogicalToDeviceUnits(20)),
            SortMode = DataGridViewColumnSortMode.NotSortable,
        };
        if (number)
            column.DefaultCellStyle.Alignment = column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        Columns.Add(column);
        return column;
    }

    /// <summary>
    /// Replaces the rows with <paramref name="count"/> virtual rows, makes <paramref name="select"/> the current row
    /// and, when possible, <paramref name="top"/> the first visible one.
    /// </summary>
    public void ShowRows(int count, int select = -1, int top = -1)
    {
        // Lowering RowCount removes rows one by one; Clear drops them at once. Otherwise the rows are kept: an empty
        // table hides its scroll bar for a moment, and the Fill columns do not come back to the same widths.
        if (count < RowCount)
            Rows.Clear();
        RowCount = count;
        if (count > 0)
        {
            // Starts where refilled rows start: first row current, scrolled to the top.
            if (top < 0 && Visible && DisplayedRowCount(false) > 0)
                FirstDisplayedScrollingRowIndex = 0;
            CurrentCell = Rows[select >= 0 && select < count ? select : 0].Cells[0];
            if (top >= 0 && top < count && Visible && DisplayedRowCount(false) > 0)
                FirstDisplayedScrollingRowIndex = top;
        }
        Invalidate();
    }

    protected override void OnCellClick(DataGridViewCellEventArgs e)
    {
        base.OnCellClick(e);
        if (IsClickable(e))
            RowChosen?.Invoke(this, e);
    }

    protected override void OnCellMouseEnter(DataGridViewCellEventArgs e)
    {
        base.OnCellMouseEnter(e);
        Cursor = IsClickable(e) ? Cursors.Hand : Cursors.Default;
    }

    private bool IsClickable(DataGridViewCellEventArgs e) =>
        ClickableRows && e.RowIndex >= 0 && e.ColumnIndex >= 0 && (ClickableColumn?.Invoke(e.ColumnIndex) ?? true);

    protected override void OnCellMouseLeave(DataGridViewCellEventArgs e)
    {
        base.OnCellMouseLeave(e);
        Cursor = Cursors.Default;
    }

    // Enter reaches ProcessDataGridViewKey while the read-only table has focus, and ProcessDialogKey otherwise.
    protected override bool ProcessDataGridViewKey(KeyEventArgs e) =>
        (e.KeyData == Keys.Enter && ChooseCurrentRow()) || base.ProcessDataGridViewKey(e);

    protected override bool ProcessDialogKey(Keys keyData) =>
        (keyData == Keys.Enter && ChooseCurrentRow()) || base.ProcessDialogKey(keyData);

    private bool ChooseCurrentRow()
    {
        if (CurrentRowIndex < 0)
            return false;
        RowChosen?.Invoke(this, new DataGridViewCellEventArgs(-1, CurrentRowIndex));
        return true;
    }

    protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
    {
        base.OnCellPainting(e);
        if (e.Handled || e.RowIndex < 0 || e.ColumnIndex < 0 || e.CellStyle is not { Font: not null })
            return;
        var icon = CellIcon?.Invoke(e.RowIndex, e.ColumnIndex);
        var lines = (e.FormattedValue as string ?? "").Split('\n', 2);
        if (icon is null && lines.Length == 1)
            return;

        e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.SelectionBackground
                              | DataGridViewPaintParts.Border);
        var bounds = e.CellBounds;
        int left = bounds.Left + e.CellStyle.Padding.Left, right = bounds.Right - e.CellStyle.Padding.Right;
        int height = e.CellStyle.Font.Height, top = bounds.Top + (bounds.Height - lines.Length * height) / 2;
        int start = left;
        if (icon != null)
        {
            e.Graphics!.DrawImage(icon, left, top + (height - icon.Height) / 2);
            start += icon.Width + LogicalToDeviceUnits(4);
        }
        var selected = (e.State & DataGridViewElementStates.Selected) != 0;
        foreach (var line in lines)
        {
            TextRenderer.DrawText(e.Graphics!, line, e.CellStyle.Font, Rectangle.FromLTRB(start, top, right, top + height),
                selected ? e.CellStyle.SelectionForeColor : e.CellStyle.ForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            // Only the first line makes room for the icon.
            (start, top) = (left, top + height);
        }
        e.Handled = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (RowCount > 0 || EmptyText.Length == 0)
            return;
        var area = Rectangle.FromLTRB(LogicalToDeviceUnits(16), ColumnHeadersHeight,
            ClientSize.Width - LogicalToDeviceUnits(16), ClientSize.Height);
        TextRenderer.DrawText(e.Graphics, EmptyText, Font, area, Theme.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
    }

    /// <summary>
    /// Sends the mouse wheel to the table under the cursor, so it scrolls without being clicked first. Windows sends
    /// the wheel to the focused control; a table in another form (e.g. behind a dialog) is left alone.
    /// </summary>
    private sealed class WheelUnderCursor : IMessageFilter
    {
        private const int WM_MOUSEWHEEL = 0x020A;

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != WM_MOUSEWHEEL)
                return false;
            var hovered = FromChildHandle(WindowFromPoint(Cursor.Position));
            // The table itself or one of its scroll bars.
            if ((hovered as ListGrid ?? hovered?.Parent as ListGrid) is not { } grid
                || grid.Handle == m.HWnd || grid.FindForm() != Form.ActiveForm)
                return false;
            SendMessage(grid.Handle, m.Msg, m.WParam, m.LParam);
            return true;
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point point);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}
