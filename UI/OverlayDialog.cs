using System.Runtime.InteropServices;

namespace PAL_Labels_Printer.UI;

/// <summary>
/// Base of the in-app dialogs: a borderless <see cref="Theme.Surface"/> form with a 1px <see cref="Theme.BorderStrong"/>
/// border and padding 24, shown centered over the main window, which is dimmed meanwhile (<see cref="ShowOver"/>).
/// The constructor leaves layout suspended: a derived constructor adds its rows to <see cref="Content"/>, then calls
/// <c>ResumeLayout(false)</c> and <c>PerformLayout()</c>.
/// </summary>
internal abstract class OverlayDialog : Form
{
    // At least 488 px wide with the 24 px padding.
    protected const int ContentWidth = 440;

    /// <summary>The single column the dialog's rows are added to; the title row is already in it.</summary>
    protected readonly TableLayoutPanel Content;

    /// <param name="glyph">Optional status icon drawn before the title, in <paramref name="glyphColor"/>.</param>
    protected OverlayDialog(string title, string? glyph = null, Color glyphColor = default)
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = title;
        Font = Theme.Body;
        ForeColor = Theme.Ink;
        BackColor = Theme.Surface;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        Content = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Margin = Padding.Empty,
            // The form's own Padding would only apply to docked children.
            Padding = new Padding(24),
            // No maximum width: text rows wrap at ContentWidth, but a button row wider than that (larger fonts,
            // DPI scaling) widens the dialog instead of overlapping its buttons.
            MinimumSize = new Size(ContentWidth + 48, 0),
        };
        Content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        // The layout covers the whole borderless form, so the 1px border is drawn on it.
        Content.Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, Content.ClientRectangle, Theme.BorderStrong,
            ButtonBorderStyle.Solid);

        var titleLabel = TextLabel(title, Theme.SectionTitle, Theme.Ink, 0);
        if (glyph != null)
        {
            var icon = Icons.Get(glyph, glyphColor, 20, DeviceDpi);
            titleLabel.Padding = new Padding(28, 0, 0, 0);
            // Label.Image is laid out inside the padding, over the text; drawn here it sits in the left padding,
            // centered on the first line of the title.
            titleLabel.Paint += (_, e) =>
                e.Graphics.DrawImage(icon, 0, Math.Max(0, (titleLabel.Font.Height - icon.Height) / 2));
        }
        Content.Controls.Add(titleLabel);
        Controls.Add(Content);
    }

    /// <summary>Shows the dialog centered over <paramref name="owner"/>, whose window is covered by a dimming layer meanwhile.</summary>
    public DialogResult ShowOver(Control owner)
    {
        var window = owner.FindForm()!;
        // Over a minimized window the dialog would open off the screen and block the app without being seen.
        if (window.WindowState == FormWindowState.Minimized)
            ShowWindow(window.Handle, SW_RESTORE);
        using var dim = new Form
        {
            FormBorderStyle = FormBorderStyle.None,
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            BackColor = Theme.Ink,
            Opacity = 0.4,
            Bounds = window.RectangleToScreen(window.ClientRectangle),
        };
        dim.Show(window);
        try
        {
            return ShowDialog(dim);
        }
        finally
        {
            window.Activate();
        }
    }

    /// <summary>Wrapping label; & in the text (e.g. a product name) is shown, not used as a mnemonic.</summary>
    protected static Label TextLabel(string text, Font font, Color color, int top) => new()
    {
        Text = text,
        Font = font,
        ForeColor = color,
        AutoSize = true,
        MaximumSize = new Size(ContentWidth, 0),
        UseMnemonic = false,
        Margin = new Padding(0, top, 0, 0),
    };

    /// <summary>
    /// The bottom button row, 24 below the content: <paramref name="left"/> (optional) at the left edge,
    /// <paramref name="right"/> at the right edge, 8 apart.
    /// </summary>
    protected static TableLayoutPanel ButtonRow(Button? left, params Button[] right)
    {
        // An empty stretching column pushes the right-hand buttons to the right edge.
        var row = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = right.Length + 2,
            RowCount = 1,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 24, 0, 0),
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (left != null)
        {
            left.Margin = new Padding(0, 0, 8, 0);
            row.Controls.Add(left, 0, 0);
        }
        for (int i = 0; i < right.Length; i++)
        {
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            right[i].Margin = new Padding(0, 0, i < right.Length - 1 ? 8 : 0, 0);
            row.Controls.Add(right[i], i + 2, 0);
        }
        return row;
    }

    // Unlike WindowState = Normal, it brings back a window that was maximized as maximized.
    private const int SW_RESTORE = 9;

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int command);
}
