using System.ComponentModel;
using System.Globalization;
using PAL_Labels_Printer.Data;
using PAL_Labels_Printer.Labels;
using PAL_Labels_Printer.Logging;
using PAL_Labels_Printer.Printing;
using PAL_Labels_Printer.Settings;

namespace PAL_Labels_Printer.UI;

/// <summary>
/// Main window: header (logo, title, Reîncarcă, Setări); two columns, the label sources on the left (Produse and
/// NIR-uri tabs) and, on the right, the print list (with Printează) and the label preview of its current row under it; status bar. Shows the cached SmartBill data and the saved print list
/// at startup and refreshes the data in the background every <see cref="AutoSyncMinutes"/>.
/// </summary>
internal sealed class MainForm : Form
{
    // A sync costs ~190 requests; hourly is ~4,600 of the 50,000 daily requests shared with the company's other integrations.
    private const int AutoSyncMinutes = 60;

    // How long a click on a product waits for SmartBill before the cached product is used.
    private const int ProductCheckSeconds = 5;
    private const string ProductCheckText = "Se verifică produsul în SmartBill…";

    private static readonly CultureInfo Ro = CultureInfo.GetCultureInfo("ro-RO");

    private readonly Container components = new();
    private readonly Button reloadButton;
    private readonly Button settingsButton;
    private readonly Button printButton;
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
    private bool printing;

    // Set by errors that the same settings cannot fix (401, 403, unknown CIF); cleared by a save or a successful sync.
    private bool autoSyncPaused;

    // Until when (Environment.TickCount64) another unexpected error is only logged, see ShowUnexpectedError.
    private long quietUntil;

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
        printButton = Theme.PrimaryButton("&Printează", Icons.Print, DeviceDpi);
        printButton.MinimumSize = new Size(160, 48);
        printButton.Enabled = false;
        printButton.Click += async (_, _) => await PrintAsync();
        toolTips.SetToolTip(printButton, "Printează (Ctrl+P)");
        queue.Changed += _ => printButton.Enabled = !printing && queue.Items.Count > 0;

        catalog = new CatalogPanel(queue, toolTips, LatestAsync);
        receipts = new ReceiptsPanel(queue) { Visible = false };
        queuePanel = new QueuePanel(queue, printButton);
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

        columns = new ColumnsPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(16),
            // On a screen lower than this (e.g. 1366x768 at 125%) the page scrolls; squeezed further, the print list
            // would have no visible rows.
            AutoScroll = true,
            AutoScrollMinSize = new Size(0, LogicalToDeviceUnits(560)),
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
        syncTimer.Interval = AutoSyncMinutes * 60_000;
        syncTimer.Start();
        bool queueRead = true;
        try
        {
            settings = await SettingsStore.LoadAsync();
            queueRead = await queue.LoadAsync();
            template = await LabelTemplate.LoadAsync();
            LogSettings("Settings loaded");
            queuePanel.ShowTemplate(template);
            await inventory.LoadCacheAsync();
            Log.Info($"Saved data loaded: {queue.Items.Count} rows in the print list, {inventory.Products.Count} products " +
                $"and {inventory.Receipts.Count} receipts, downloaded {inventory.SyncedAt?.ToString("yyyy-MM-dd HH:mm") ?? "never"}");
            ShowInventory();
        }
        finally
        {
            // Also after an unexpected error in the saved data: Setări and Reîncarcă can replace that data.
            settingsButton.Enabled = reloadButton.Enabled = true;
            printButton.Enabled = queue.Items.Count > 0;
        }
        catalog.FocusSearch();
        if (!queueRead)
            MessageDialog.Error(this, "Lista de printare nu a putut fi citită",
                "Fișierul în care era salvată lista este deteriorat sau blocat. Adaugă din nou produsele care nu s-au printat.");
        // Only once the saved list is loaded; awaited last, so that an unexpected error in it is reported.
        var exports = ExportListener.RunAsync(AddExported, inventory, closing.Token);
        await SyncNowAsync(manual: false);
        await exports;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Log.Info($"Closed ({e.CloseReason})");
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
        if (keyData == (Keys.Control | Keys.P) && columns.Visible)
        {
            printButton.PerformClick();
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
                LogSettings("Settings saved");
                queuePanel.ShowTemplate(template);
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
        {
            Log.Info("Automatic sync skipped: " + (autoSyncPaused
                ? "SmartBill refused the token or the CIF; waiting for new settings or a successful manual sync"
                : "the daily SmartBill request limit is nearly used up"));
            return;
        }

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
        catch (Exception ex) when (ex is SmartBillException or HttpRequestException or OperationCanceledException)
        {
            // OperationCanceledException here is the HttpClient timeout.
            ShowSyncError($"{(manual ? "Manual" : "Automatic")} sync failed", ex);
        }
        finally
        {
            syncing = false;
            reloadButton.Enabled = true;
        }
    }

    /// <summary>
    /// The product as SmartBill has it now, also shown from then on in the catalog and the print list. The cached
    /// product when SmartBill is not set up, has refused these credentials, or gives no answer within
    /// <see cref="ProductCheckSeconds"/>; null when SmartBill no longer has it or the window is closing.
    /// </summary>
    private async Task<Product?> LatestAsync(Product product)
    {
        if (!settings.HasSmartBillCredentials || autoSyncPaused || string.IsNullOrEmpty(product.Id))
            return product;

        var (oldIcon, oldText) = (statusLabel.Image, statusLabel.Text);
        SetStatus(Icons.Info, Theme.Muted, ProductCheckText);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(ProductCheckSeconds));
        try
        {
            var latest = await inventory.RefreshProductAsync(
                settings.SmartBillToken, settings.SmartBillCif, product, timeout.Token);
            if (latest != product)
                ShowInventory();
            // Unless a sync has written a newer status meanwhile.
            if (statusLabel.Text == ProductCheckText)
                (statusLabel.Image, statusLabel.Text) = (oldIcon, oldText);
            if (latest is null)
                MessageDialog.Error(this, "Produsul nu mai există în SmartBill",
                    $"„{product.Name}” nu mai este în catalogul SmartBill, așa că nu poate fi adăugat în listă.");
            return latest;
        }
        catch (OperationCanceledException) when (closing.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex) when (ex is SmartBillException or HttpRequestException or OperationCanceledException)
        {
            // OperationCanceledException here is the time limit or the HttpClient timeout.
            ShowSyncError($"Product {product.Id} not checked in SmartBill (limit {ProductCheckSeconds} s), the saved one is used", ex);
            return product;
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

    /// <summary>
    /// Adds a product sent by the browser extension to the print list, with the values it has in SmartBill's inventory.
    /// Returns whether it was added and what the extension tells the user.
    /// </summary>
    private (bool Added, string Text) AddExported(ExportedProduct product)
    {
        // The list is cleared after a print, and every open dialog (an owned form) is about the list as it was when it opened.
        if (printing || OwnedForms.Length > 0)
            return (false, "PAL Labels Printer este ocupat. Așteaptă să se termine printarea sau închide fereastra deschisă " +
                           "în aplicație, apoi încearcă din nou.");
        int labels = PrintQueue.LabelsFor(product.Quantity);
        int total = queue.Items[queue.Add(product.Code, product.Name, labels, product.Price)].Count;
        Log.Info($"Added from the browser extension: \"{product.Code}\", {labels} labels, price {product.Price}");
        var text = $"Adăugat în listă: {product.Name} – {RoText.Count(labels, "etichetă", "etichete")} la {RoText.Price(product.Price)}.";
        if (total != labels)
            text += $" Acum are {RoText.Count(total, "etichetă", "etichete")}.";
        ShowDone(text);
        return (true, text);
    }

    /// <summary>
    /// Sends the print list to the printer chosen in Settings as one job, then clears the list. Rows with 0 labels or
    /// whose product left SmartBill are not printed; products without a valid barcode print only after a confirmation.
    /// On any failure the list stays and a dialog says what to do.
    /// </summary>
    private async Task PrintAsync()
    {
        if (printing)
            return;
        if (template is null)
        {
            MessageDialog.Error(this, "Nu există un șablon de etichetă", "Încarcă șablonul în Setări.");
            return;
        }
        if (settings.PrinterName is not { Length: > 0 } printer)
        {
            MessageDialog.Error(this, "Nu este aleasă o imprimantă", "Alege imprimanta de etichete în Setări.");
            return;
        }
        var rows = queue.Printable(queuePanel.ProductOf);
        if (rows.Count == 0)
        {
            MessageDialog.Error(this, "Nu e nimic de printat",
                "Produsele din listă au 0 etichete sau nu mai există în SmartBill.");
            return;
        }
        int noBarcode = rows.Count(row => !QueuePanel.HasBarcode(row.Product));
        if (noBarcode > 0 && !MessageDialog.Confirm(this, "Printezi fără cod de bare?",
                $"{RoText.Count(noBarcode, "produs are", "produse au")} codul de bare gol sau cu caractere speciale " +
                "și se printează fără el.", "&Printează", Icons.Print))
            return;

        int labels = rows.Sum(row => row.Count);
        int skipped = queue.Items.Count - rows.Count;
        var job = template.Job(rows.Select(row =>
            (row.Product.Name, row.Product.Code, RoText.Price(row.Product.LabelPrice), row.Count)));
        var document = "PAL Labels Printer – " + RoText.Count(labels, "etichetă", "etichete");
        Log.Info($"Printing {labels} labels of {rows.Count} products ({job.Length} bytes) on \"{printer}\"; {skipped} rows skipped");

        // The list cannot change between sending it and clearing it.
        printing = true;
        printButton.Enabled = settingsButton.Enabled = columns.Enabled = false;
        UseWaitCursor = true;
        SetStatus(Icons.Info, Theme.Muted, "Se printează…");
        try
        {
            bool sent = await Task.Run(() =>
            {
                if (RawPrinter.IsOffline(printer))
                    return false;
                RawPrinter.Send(printer, document, job);
                return true;
            });
            if (!sent)
            {
                Log.Warning("Print not started: Windows says the printer is not ready");
                SetStatus(Icons.Warning, Theme.Warning, "Etichetele nu s-au printat: imprimanta nu răspunde.");
                MessageDialog.Error(this, "Imprimanta nu răspunde",
                    "Pornește imprimanta, verifică cablul USB și că imprimanta nu e pusă pe pauză în Windows, " +
                    "apoi încearcă din nou. Lista de printare a rămas neschimbată.");
                return;
            }
            Log.Info("Printed: the Windows spooler accepted the job; the list is cleared");
            queue.Clear();
            var text = $"S-au trimis {RoText.Count(labels, "etichetă", "etichete")} la imprimantă.";
            if (skipped > 0)
                text += $" {RoText.Count(skipped, "produs nu s-a", "produse nu s-au")} printat " +
                        "(0 etichete sau lipsă din SmartBill).";
            SetStatus(Icons.Success, Theme.Success, text);
        }
        catch (Win32Exception ex)
        {
            Log.Warning("Print failed", ex);
            SetStatus(Icons.Warning, Theme.Warning, "Etichetele nu s-au printat.");
            MessageDialog.Error(this, "Etichetele nu s-au printat", PrintErrorText(ex.NativeErrorCode, printer) +
                " Lista de printare a rămas neschimbată.");
        }
        finally
        {
            printing = false;
            UseWaitCursor = false;
            columns.Enabled = settingsButton.Enabled = true;
            printButton.Enabled = queue.Items.Count > 0;
        }
    }

    /// <summary>What a Windows print error means for the user; the exception's own text is never shown.</summary>
    private static string PrintErrorText(int code, string printer) => code switch
    {
        1801 => $"Imprimanta „{printer}” nu mai este instalată în Windows. Alege imprimanta în Setări.",
        1722 => "Serviciul de printare Windows nu rulează. Repornește calculatorul și încearcă din nou.",
        _ => string.Create(CultureInfo.InvariantCulture, $"Windows nu a acceptat lucrarea de printare (cod {code})."),
    };

    private async void SaveQueue()
    {
        try
        {
            await queue.SaveAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning("queue.json cannot be saved; the latest changes to the print list are lost if the app closes now", ex);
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

    /// <summary>
    /// Shows a failed SmartBill request in the status bar; the old data stays. <paramref name="what"/> and the cause go to
    /// the log, which is where the network, timeout and SmartBill server errors shown as "Offline" are told apart.
    /// </summary>
    private void ShowSyncError(string what, Exception ex)
    {
        Log.Warning(what, ex);
        var age = inventory.SyncedAt is { } at
            ? "date din " + at.ToString("dd.MM.yyyy HH:mm", Ro)
            : "nu există date salvate";
        switch ((ex as SmartBillException)?.Kind)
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

    /// <summary>
    /// Tells the user that something failed for a reason the code did not expect (already logged); the app stays open.
    /// Does nothing while the dialog is open and for 2 s after, so an error that repeats (e.g. at every mouse move) does
    /// not keep the user in dialogs.
    /// </summary>
    public void ShowUnexpectedError()
    {
        if (Environment.TickCount64 < quietUntil)
            return;
        quietUntil = long.MaxValue;
        SetStatus(Icons.Error, Theme.Red, "A apărut o eroare neprevăzută.");
        MessageDialog.Error(this, "A apărut o eroare neprevăzută",
            "Ultima acțiune poate să nu se fi terminat. Verifică lista de printare și încearcă din nou. Dacă eroarea se " +
            "repetă, trimite jurnalul de erori din Setări.");
        quietUntil = Environment.TickCount64 + 2000;
    }

    /// <summary>Logs the settings in use; the token and the CIF only as set or not.</summary>
    private void LogSettings(string what) =>
        Log.Info($"{what}: printer {(settings.PrinterName is { } printer ? $"\"{printer}\"" : "not chosen")}, " +
            $"SmartBill {(settings.HasSmartBillCredentials ? "token and CIF set" : "not set up")}, " +
            (template is null ? "no template" : $"template \"{template.FileName}\" {template.WidthDots}x{template.HeightDots} dots"));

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
    /// The two columns. Focus never scrolls them: focusing the search box, which happens after every added product, would
    /// scroll the tabs above it out of view.
    /// </summary>
    private sealed class ColumnsPanel : TableLayoutPanel
    {
        protected override Point ScrollToControl(Control activeControl) => AutoScrollPosition;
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
