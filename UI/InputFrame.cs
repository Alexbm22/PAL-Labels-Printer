namespace PAL_Labels_Printer.UI;

/// <summary>
/// 40px bordered box around a borderless input, with an optional accessory (an icon button) on the right and an
/// optional leading control (an icon) on the left, so text, number and drop-down fields share one height and look.
/// The border is <see cref="Theme.BorderStrong"/>, 2px <see cref="Theme.Ink"/> while focused and 2px
/// <see cref="Theme.Red"/> while <see cref="HasError"/>.
/// </summary>
internal sealed class InputFrame : TableLayoutPanel
{
    private bool hasError;

    public InputFrame(Control input, Control? accessory = null, Control? leading = null)
    {
        ColumnCount = 3;
        RowCount = 1;
        Height = 40;
        BackColor = Theme.Surface;
        Padding = new Padding(8, 0, 4, 0);
        Margin = Padding.Empty;
        Anchor = AnchorStyles.Left | AnchorStyles.Right;
        // The border is drawn at the edges, so a width change must repaint the whole box.
        ResizeRedraw = true;
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        if (leading != null)
        {
            leading.Anchor = AnchorStyles.None;
            leading.Margin = new Padding(0, 0, 8, 0);
            leading.Click += (_, _) => input.Focus();
            Controls.Add(leading, 0, 0);
        }
        // Left + Right anchors only: the cell centers the input vertically.
        input.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        input.Margin = Padding.Empty;
        Controls.Add(input, 1, 0);
        if (accessory != null)
        {
            accessory.Anchor = AnchorStyles.None;
            accessory.Margin = Padding.Empty;
            Controls.Add(accessory, 2, 0);
        }
        Click += (_, _) => input.Focus();
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool HasError
    {
        get => hasError;
        set
        {
            hasError = value;
            Invalidate();
        }
    }

    protected override void OnEnter(EventArgs e)
    {
        base.OnEnter(e);
        Invalidate();
    }

    protected override void OnLeave(EventArgs e)
    {
        base.OnLeave(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        bool focused = ContainsFocus;
        var color = hasError ? Theme.Red : focused ? Theme.Ink : Theme.BorderStrong;
        int width = LogicalToDeviceUnits(hasError || focused ? 2 : 1);
        ControlPaint.DrawBorder(e.Graphics, ClientRectangle,
            color, width, ButtonBorderStyle.Solid, color, width, ButtonBorderStyle.Solid,
            color, width, ButtonBorderStyle.Solid, color, width, ButtonBorderStyle.Solid);
    }
}
