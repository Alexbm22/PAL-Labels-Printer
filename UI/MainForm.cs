using PAL_Labels_Printer.Settings;

namespace PAL_Labels_Printer.UI;

/// <summary>Main window: header (logo, title, Setări), content area, status bar.</summary>
internal sealed class MainForm : Form
{
    private readonly Button settingsButton;
    private readonly Panel content;
    private readonly ToolStripStatusLabel statusLabel = new();
    private AppSettings settings = new();

    public MainForm()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "PAL Labels Printer";
        // Reuses the exe's embedded ApplicationIcon for the title bar and taskbar.
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font = Theme.Body;
        ForeColor = Theme.Ink;
        BackColor = Theme.Background;
        ClientSize = new Size(1000, 640);
        MinimumSize = new Size(640, 400);
        StartPosition = FormStartPosition.CenterScreen;

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Theme.Ink,
            Padding = new Padding(16, 8, 16, 8),
            // Keeps the 56px height while the Setări button is hidden.
            MinimumSize = new Size(0, 56),
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        header.Controls.Add(new PictureBox
        {
            Image = HeaderLogo(LogicalToDeviceUnits(32)),
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(32, 32),
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 8, 0),
        }, 0, 0);
        header.Controls.Add(new Label
        {
            Text = "PAL Labels Printer",
            Font = Theme.HeaderTitle,
            ForeColor = Color.White,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = Padding.Empty,
        }, 1, 0);

        settingsButton = Theme.SecondaryButton("&Setări", Icons.Settings, DeviceDpi);
        settingsButton.Anchor = AnchorStyles.Right;
        settingsButton.Margin = Padding.Empty;
        settingsButton.Enabled = false;
        settingsButton.Click += SettingsButton_Click;
        header.Controls.Add(settingsButton, 2, 0);

        content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background };

        var statusStrip = new StatusStrip
        {
            BackColor = Theme.SurfaceAlt,
            Font = Theme.Helper,
            ForeColor = Theme.Muted,
            SizingGrip = false,
        };
        statusStrip.Items.Add(statusLabel);

        // Fill first so it is docked last, after the header and the status bar.
        Controls.Add(content);
        Controls.Add(header);
        Controls.Add(statusStrip);
        ResumeLayout(false);
        PerformLayout();
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        settings = await SettingsStore.LoadAsync();
        settingsButton.Enabled = true;
        ShowSettingsStatus(saved: false);
    }

    /// <summary>Shows the settings page in the content area until it is saved or cancelled.</summary>
    private void SettingsButton_Click(object? sender, EventArgs e)
    {
        var view = new SettingsView(settings) { Dock = DockStyle.Fill };
        view.Closed += saved =>
        {
            content.Controls.Remove(view);
            // Disposed after the click that closed it has finished.
            BeginInvoke(view.Dispose);
            AcceptButton = null;
            CancelButton = null;
            settingsButton.Visible = true;
            settingsButton.Focus();
            if (saved != null)
            {
                settings = saved;
                ShowSettingsStatus(saved: true);
            }
        };
        settingsButton.Visible = false;
        content.Controls.Add(view);
        AcceptButton = view.SaveButton;
        CancelButton = view.CloseButton;
        view.FocusFirstField();
    }

    private void ShowSettingsStatus(bool saved)
    {
        if (!settings.HasSmartBillCredentials)
            SetStatus(Icons.Info, Theme.Muted, "Configurează SmartBill în Setări.");
        else if (saved)
            SetStatus(Icons.Success, Theme.Success, "Setările au fost salvate.");
        else
            SetStatus(null, Theme.Muted, "");
    }

    private void SetStatus(string? glyph, Color iconColor, string text)
    {
        statusLabel.Image = glyph is null ? null : Icons.Get(glyph, iconColor, 16, DeviceDpi);
        statusLabel.Text = text;
    }

    /// <summary>
    /// The logo with white letters, scaled to <paramref name="px"/>. The app icon's letters are transparent,
    /// which shows them in the dark header color.
    /// </summary>
    private static Bitmap HeaderLogo(int px)
    {
        using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("logo-on-dark.png")!;
        using var source = new Bitmap(stream);
        var bitmap = new Bitmap(px, px);
        using var g = Graphics.FromImage(bitmap);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        g.DrawImage(source, 0, 0, px, px);
        return bitmap;
    }
}
