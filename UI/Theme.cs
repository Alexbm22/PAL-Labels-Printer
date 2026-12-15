namespace PAL_Labels_Printer.UI;

/// <summary>Colors, fonts and control styles from DESIGN.md. Sizes are logical px at 96 dpi.</summary>
internal static class Theme
{
    public static readonly Color Red = Color.FromArgb(0xB6, 0x0E, 0x17);
    public static readonly Color RedHover = Color.FromArgb(0x9C, 0x0C, 0x14);
    public static readonly Color RedPressed = Color.FromArgb(0x82, 0x0A, 0x10);
    public static readonly Color RedTint = Color.FromArgb(0xFB, 0xE9, 0xEA);
    public static readonly Color Ink = Color.FromArgb(0x20, 0x23, 0x26);
    public static readonly Color Muted = Color.FromArgb(0x5C, 0x63, 0x70);
    public static readonly Color HeaderMuted = Color.FromArgb(0xA9, 0xAF, 0xB7);
    public static readonly Color Background = Color.FromArgb(0xF3, 0xF4, 0xF6);
    public static readonly Color Surface = Color.FromArgb(0xFF, 0xFF, 0xFF);
    public static readonly Color SurfaceAlt = Color.FromArgb(0xE8, 0xEA, 0xED);
    public static readonly Color Hover = Color.FromArgb(0xDD, 0xE0, 0xE4);
    public static readonly Color Pressed = Color.FromArgb(0xD0, 0xD4, 0xD9);
    public static readonly Color Border = Color.FromArgb(0xD3, 0xD7, 0xDC);
    public static readonly Color BorderStrong = Color.FromArgb(0x8A, 0x90, 0x99);
    public static readonly Color DisabledBg = Color.FromArgb(0xE4, 0xE6, 0xE9);
    public static readonly Color DisabledText = Color.FromArgb(0x7C, 0x82, 0x8A);
    public static readonly Color Success = Color.FromArgb(0x1E, 0x7B, 0x34);
    public static readonly Color SuccessTint = Color.FromArgb(0xE7, 0xF4, 0xEA);
    public static readonly Color Warning = Color.FromArgb(0x8A, 0x53, 0x00);
    public static readonly Color WarningTint = Color.FromArgb(0xFF, 0xF4, 0xE0);

    public static readonly Font Body = new("Segoe UI", 10f);
    public static readonly Font BodySemibold = new("Segoe UI Semibold", 10f);
    public static readonly Font BodyBold = new("Segoe UI", 10f, FontStyle.Bold);
    public static readonly Font Helper = new("Segoe UI", 9f);
    public static readonly Font SectionTitle = new("Segoe UI Semibold", 12f);
    public static readonly Font HeaderTitle = new("Segoe UI Semibold", 14f);

    /// <summary>The one red main action of a screen.</summary>
    public static Button PrimaryButton(string text, string glyph, int dpi)
    {
        var button = BaseButton(text, glyph, Color.White, dpi);
        button.Font = BodyBold;
        button.BackColor = Red;
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = RedHover;
        button.FlatAppearance.MouseDownBackColor = RedPressed;
        button.EnabledChanged += (_, _) => button.BackColor = button.Enabled ? Red : DisabledBg;
        return button;
    }

    public static Button SecondaryButton(string text, string glyph, int dpi)
    {
        var button = BaseButton(text, glyph, Ink, dpi);
        button.BackColor = SurfaceAlt;
        button.FlatAppearance.BorderColor = BorderStrong;
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.MouseOverBackColor = Hover;
        button.FlatAppearance.MouseDownBackColor = Pressed;
        button.EnabledChanged += (_, _) => button.BackColor = button.Enabled ? SurfaceAlt : DisabledBg;
        return button;
    }

    /// <summary>Secondary button with red text and icon, for delete and clear actions; always confirm them.</summary>
    public static Button DestructiveButton(string text, string glyph, int dpi)
    {
        var button = SecondaryButton(text, glyph, dpi);
        button.ForeColor = Red;
        button.Font = BodyBold;
        button.Image = Icons.Get(glyph, Red, 20, dpi, logicalGap: 8);
        return button;
    }

    /// <summary>9pt line in <paramref name="color"/> with a 16px status icon drawn in its left padding; starts hidden.</summary>
    public static Label MessageLabel(Color color, string glyph, int dpi)
    {
        var icon = Icons.Get(glyph, color, 16, dpi);
        var label = new Label
        {
            AutoSize = true,
            Font = Helper,
            ForeColor = color,
            Padding = new Padding(20, 0, 0, 0),
            Margin = new Padding(0, 8, 0, 0),
            Visible = false,
        };
        label.Paint += (_, e) => e.Graphics.DrawImage(icon, 0, (label.Height - icon.Height) / 2);
        return label;
    }

    /// <summary>Transparent glyph button for toolbars and field accessories; always pair it with a ToolTip.</summary>
    public static Button IconButton(string glyph, string accessibleName, int dpi)
    {
        var button = new Button
        {
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            BackColor = Color.Transparent,
            Image = Icons.Get(glyph, Ink, 16, dpi),
            Size = new Size(32, 32),
            AccessibleName = accessibleName,
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Hover;
        button.FlatAppearance.MouseDownBackColor = Pressed;
        return button;
    }

    /// <summary>White panel with a 1px <see cref="Border"/>, padding 24.</summary>
    public static TableLayoutPanel GroupPanel()
    {
        var panel = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = Surface,
            Padding = new Padding(24),
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.Paint += (_, e) =>
        {
            using var pen = new Pen(Border);
            e.Graphics.DrawRectangle(pen, 0, 0, panel.Width - 1, panel.Height - 1);
        };
        panel.Resize += (_, _) => panel.Invalidate();
        return panel;
    }

    private static Button BaseButton(string text, string glyph, Color foreground, int dpi) => new()
    {
        Text = text,
        ForeColor = foreground,
        FlatStyle = FlatStyle.Flat,
        Cursor = Cursors.Hand,
        Image = Icons.Get(glyph, foreground, 20, dpi, logicalGap: 8),
        TextImageRelation = TextImageRelation.ImageBeforeText,
        AutoSize = true,
        MinimumSize = new Size(120, 40),
        Padding = new Padding(16, 0, 16, 0),
    };
}
