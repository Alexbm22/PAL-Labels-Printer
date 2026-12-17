using System.ComponentModel;
using System.Globalization;
using PAL_Labels_Printer.Data;
using PAL_Labels_Printer.Labels;
using PAL_Labels_Printer.Printing;
using PAL_Labels_Printer.Settings;

namespace PAL_Labels_Printer.UI;

/// <summary>
/// Main window: header (logo, title, Reîncarcă, Setări); two columns, the label sources on the left (Produse and
/// NIR-uri tabs) and, on the right, the print list with the label preview of its current row under it; status bar. Shows the cached SmartBill data and the saved print list
/// at startup and refreshes the data in the background every <see cref="AutoSyncMinutes"/>.
/// </summary>
internal sealed class MainForm : Form
{
    // A sync costs ~190 requests; hourly is ~4,600 of the 50,000 daily requests shared with the company's other integrations.
    private const int AutoSyncMinutes = 60;

    private static readonly CultureInfo Ro = CultureInfo.GetCultureInfo("ro-RO");

    private readonly Container components = new();
    private readonly Button reloadButton;
    private readonly Button settingsButton;
    private readonly Panel content;
    private readonly TableLayoutPanel columns;
    private readonly RadioButton productsTab;
    private readonly CatalogPanel catalog;
    private readonly ReceiptsPanel receipts;
    private readonly QueuePanel queuePanel;
    private readonly LabelPreviewView preview = new();
    private readonly PrintQueue queue = new();
    private readonly ToolStripStatusLabel statusLabel = new();
    private readonly System.Windows.Forms.Timer syncTimer;
    private readonly CancellationTokenSource closing = new();
    private readonly IInventorySource inventory = new SmartBillInventory();
    private AppSettings settings = new();
    private LabelTemplate? template;

    // The print list's current row, kept to redraw its preview when the template changes.
    private (QueueItem? Item, Product? Product) current;
    private bool syncing;

    // Set by errors that the same settings cannot fix (401, 403, unknown CIF); cleared by a save or a successful sync.
    private bool autoSyncPaused;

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
        ClientSize = new Size(1100, 660);
        MinimumSize = new Size(960, 560);
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Theme.Ink,
            Padding = new Padding(16, 8, 16, 8),
            // Keeps the 56px height while the Setări button is hidden.
            MinimumSize = new Size(0, 56),
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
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

        reloadButton = Theme.SecondaryButton("&Reîncarcă", Icons.Reload, DeviceDpi);
        reloadButton.Anchor = AnchorStyles.Right;
        reloadButton.Margin = new Padding(0, 0, 8, 0);
        reloadButton.Enabled = false;
        reloadButton.Click += async (_, _) => await SyncNowAsync(manual: true);
        new ToolTip(components).SetToolTip(reloadButton, "Reîncarcă (F5)");
        header.Controls.Add(reloadButton, 2, 0);

        settingsButton = Theme.SecondaryButton("&Setări", Icons.Settings, DeviceDpi);
        settingsButton.Anchor = AnchorStyles.Right;
        settingsButton.Margin = Padding.Empty;
        settingsButton.Enabled = false;
        settingsButton.Click += SettingsButton_Click;
        header.Controls.Add(settingsButton, 3, 0);

        var toolTips = new ToolTip(components);
        catalog = new CatalogPanel(queue, toolTips);
        receipts = new ReceiptsPanel(queue) { Visible = false };
        queuePanel = new QueuePanel(queue);
        catalog.Done += ShowDone;
        receipts.Done += ShowDone;
        queuePanel.Done += ShowDone;
        queue.Changed += _ => SaveQueue();
        queuePanel.CurrentChanged += (item, product) =>
        {
            current = (item, product);
            preview.ShowLabel(template, item, product);
        };

        productsTab = Tab("Pr&oduse", catalog);
        var tabs = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 0, 0, 16),
        };
        tabs.Controls.Add(productsTab);
        tabs.Controls.Add(Tab("&NIR-uri", receipts));
        tabs.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, tabs.Height - 1, tabs.Width, tabs.Height - 1);
        };
        var sourcePages = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        sourcePages.Controls.Add(catalog);
        sourcePages.Controls.Add(receipts);

        var sourceCard = Card(new Padding(0, 0, 12, 0), tabs, sourcePages);
        // The print list takes most of the right column; the preview gets the rest and scales the label to it.
        var queueColumn = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(12, 0, 0, 0),
        };
        queueColumn.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        queueColumn.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        queueColumn.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        queueColumn.Controls.Add(Card(Padding.Empty, queuePanel), 0, 0);
        queueColumn.Controls.Add(Card(new Padding(0, 24, 0, 0), preview), 0, 1);

        columns = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(16),
        };
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        columns.Controls.Add(sourceCard, 0, 0);
        columns.Controls.Add(queueColumn, 1, 0);

        content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background };
        content.Controls.Add(columns);

        var statusStrip = new StatusStrip
        {
            BackColor = Theme.SurfaceAlt,
            Font = Theme.Helper,
            ForeColor = Theme.Muted,
            SizingGrip = false,
        };
        statusStrip.Items.Add(statusLabel);

        syncTimer = new System.Windows.Forms.Timer(components);
        syncTimer.Tick += async (_, _) => await SyncNowAsync(manual: false);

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
        await queue.LoadAsync();
        template = await LabelTemplate.LoadAsync();
        await inventory.LoadCacheAsync();
        ShowInventory();
        catalog.FocusSearch();
        settingsButton.Enabled = reloadButton.Enabled = true;
        syncTimer.Interval = AutoSyncMinutes * 60_000;
        syncTimer.Start();
        await SyncNowAsync(manual: false);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        closing.Cancel();
        base.OnFormClosed(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F5)
        {
            reloadButton.PerformClick();
            return true;
        }
        if (keyData == (Keys.Control | Keys.F) && columns.Visible)
        {
            productsTab.Checked = true;
            catalog.FocusSearch();
            return true;
        }
        // AcceptButton is the Settings page's Save button while that page is shown.
        if (keyData == (Keys.Control | Keys.S) && AcceptButton != null)
        {
            AcceptButton.PerformClick();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            components.Dispose();
            closing.Dispose();
        }
        base.Dispose(disposing);
    }

    /// <summary>Shows the settings page in the content area until it is saved or cancelled.</summary>
    private void SettingsButton_Click(object? sender, EventArgs e)
    {
        var view = new SettingsView(settings, template) { Dock = DockStyle.Fill };
        view.Closed += async saved =>
        {
            content.Controls.Remove(view);
            // Disposed after the click that closed it has finished.
            BeginInvoke(view.Dispose);
            AcceptButton = null;
            CancelButton = null;
            settingsButton.Visible = true;
            columns.Visible = true;
            settingsButton.Focus();
            if (saved != null)
            {
                var credentialsChanged = saved.SmartBillToken != settings.SmartBillToken
                                         || saved.SmartBillCif != settings.SmartBillCif;
                settings = saved;
                template = view.Template;
                preview.ShowLabel(template, current.Item, current.Product);
                autoSyncPaused = false;
                // With new credentials the sync result is the confirmation; otherwise this message stays visible.
                if (credentialsChanged)
                    await SyncNowAsync(manual: true);
                else
                    SetStatus(Icons.Success, Theme.Success, "Setările au fost salvate.");
            }
        };
        settingsButton.Visible = false;
        columns.Visible = false;
        content.Controls.Add(view);
        AcceptButton = view.SaveButton;
        CancelButton = view.CloseButton;
        // No field is focused when the page opens; Tab enters the first one.
        view.ClearFieldFocus();
    }

    /// <summary>
    /// Downloads the SmartBill data and shows the outcome in the status bar. Does nothing while a sync is running.
    /// Automatic syncs also wait while <see cref="autoSyncPaused"/> is set or the daily request limit is nearly used up.
    /// </summary>
    private async Task SyncNowAsync(bool manual)
    {
        if (syncing)
            return;
        if (!settings.HasSmartBillCredentials)
        {
            SetStatus(Icons.Info, Theme.Muted, "Configurează SmartBill în Setări.");
            return;
        }
        if (!manual && (autoSyncPaused || inventory.IsDailyQuotaLow))
            return;

        syncing = true;
        reloadButton.Enabled = false;
        SetStatus(Icons.Info, Theme.Muted, "Se sincronizează NIR-urile din SmartBill…");
        var progress = new Progress<int>(count => SetStatus(Icons.Info, Theme.Muted,
            "Se sincronizează produsele din SmartBill… " + count.ToString("N0", Ro)));
        try
        {
            await inventory.SyncAsync(settings.SmartBillToken, settings.SmartBillCif, progress, closing.Token);
            ShowInventory();
            autoSyncPaused = false;
            ShowSynced();
        }
        catch (OperationCanceledException) when (closing.IsCancellationRequested)
        {
            // The window is closing.
        }
        catch (Exception ex) when (ex is SmartBillException or HttpRequestException or OperationCanceledException
                                       or IOException or UnauthorizedAccessException)
        {
            // OperationCanceledException here is the HttpClient timeout.
            ShowSyncError((ex as SmartBillException)?.Kind);
        }
        finally
        {
            syncing = false;
            reloadButton.Enabled = true;
        }
    }

    /// <summary>Shows the current products and receipts; the search, selections, scroll positions and print list stay.</summary>
    private void ShowInventory()
    {
        catalog.ShowProducts(inventory.Products);
        receipts.ShowReceipts(inventory.Receipts);
        queuePanel.ShowCatalog(inventory.Products);
    }

    private void ShowDone(string text) => SetStatus(Icons.Success, Theme.Success, text);

    private async void SaveQueue()
    {
        try
        {
            await queue.SaveAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus(Icons.Warning, Theme.Warning,
                "Lista de printare nu a putut fi salvată pe disc. Verifică spațiul liber pe disc.");
        }
    }

    /// <summary>
    /// A tab of the sources card: text in <see cref="Theme.Muted"/>, or <see cref="Theme.Ink"/> with a 2px red line
    /// under it while checked; checking it shows <paramref name="page"/> and hides its sibling pages.
    /// </summary>
    private RadioButton Tab(string text, Control page)
    {
        var tab = new RadioButton
        {
            Text = text,
            Appearance = Appearance.Button,
            FlatStyle = FlatStyle.Flat,
            Font = Theme.SectionTitle,
            ForeColor = Theme.Muted,
            BackColor = Theme.Surface,
            AutoSize = true,
            MinimumSize = new Size(0, 40),
            Padding = new Padding(8, 0, 8, 0),
            Margin = new Padding(0, 0, 8, 0),
            TextAlign = ContentAlignment.MiddleCenter,
            Cursor = Cursors.Hand,
            Checked = page.Visible,
        };
        tab.FlatAppearance.BorderSize = 0;
        tab.FlatAppearance.CheckedBackColor = Theme.Surface;
        tab.FlatAppearance.MouseOverBackColor = Theme.Hover;
        tab.FlatAppearance.MouseDownBackColor = Theme.Pressed;
        tab.CheckedChanged += (_, _) =>
        {
            tab.ForeColor = tab.Checked ? Theme.Ink : Theme.Muted;
            if (tab.Checked)
            {
                foreach (Control sibling in page.Parent!.Controls)
                    sibling.Visible = sibling == page;
            }
        };
        tab.Paint += (_, e) =>
        {
            if (!tab.Checked)
                return;
            using var brush = new SolidBrush(Theme.Red);
            int line = LogicalToDeviceUnits(2);
            e.Graphics.FillRectangle(brush, 0, tab.Height - line, tab.Width, line);
        };
        if (tab.Checked)
            tab.ForeColor = Theme.Ink;
        return tab;
    }

    /// <summary>A <see cref="Theme.GroupPanel"/> filling its column with <paramref name="rows"/> stacked; the last one takes the remaining height.</summary>
    private static TableLayoutPanel Card(Padding margin, params Control[] rows)
    {
        var card = Theme.GroupPanel();
        card.AutoSize = false;
        card.Dock = DockStyle.Fill;
        card.Margin = margin;
        foreach (var row in rows)
        {
            card.RowStyles.Add(row == rows[^1] ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            card.Controls.Add(row);
        }
        return card;
    }

    private void ShowSynced()
    {
        var text = string.Create(Ro, $"Sincronizat la {inventory.SyncedAt:HH:mm} – " +
            $"{RoText.Count(inventory.Products.Count, "produs", "produse")}, " +
            $"{RoText.Count(inventory.Receipts.Count, "NIR", "NIR-uri")}.");
        if (inventory.IsDailyQuotaLow)
            SetStatus(Icons.Warning, Theme.Warning, text + " " + QuotaLowText);
        else
            SetStatus(Icons.Success, Theme.Success, text);
    }

    private const string QuotaLowText =
        "Limita zilnică de cereri SmartBill e aproape atinsă; sincronizarea automată reia după resetare.";

    /// <summary>The old data stays; <paramref name="kind"/> is null for network, timeout and disk errors.</summary>
    private void ShowSyncError(SmartBillError? kind)
    {
        var age = inventory.SyncedAt is { } at
            ? "date din " + at.ToString("dd.MM.yyyy HH:mm", Ro)
            : "nu există date salvate";
        switch (kind)
        {
            case SmartBillError.Auth:
                PauseAutoSync("Autentificare eșuată – verifică Setările");
                break;
            case SmartBillError.Forbidden:
                PauseAutoSync("SmartBill refuză accesul – verifică drepturile utilizatorului API " +
                    "(Produse, Recepții, Furnizori) și abonamentul.");
                break;
            case SmartBillError.CompanyNotFound:
                PauseAutoSync("CIF-ul nu a fost găsit în SmartBill – verifică Setările.");
                break;
            case SmartBillError.RateLimited:
                SetStatus(Icons.Warning, Theme.Warning, $"Prea multe cereri către SmartBill – {age}." +
                    (inventory.IsDailyQuotaLow ? " " + QuotaLowText : ""));
                break;
            default:
                SetStatus(Icons.Warning, Theme.Warning, "Offline – " + age);
                break;
        }
    }

    private void PauseAutoSync(string text)
    {
        autoSyncPaused = true;
        SetStatus(Icons.Error, Theme.Red, text);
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
