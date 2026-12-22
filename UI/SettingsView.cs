using System.ComponentModel;
using System.Drawing.Printing;
using System.Security.Cryptography;
using PAL_Labels_Printer.Data;
using PAL_Labels_Printer.Labels;
using PAL_Labels_Printer.Logging;
using PAL_Labels_Printer.Printing;
using PAL_Labels_Printer.Settings;

namespace PAL_Labels_Printer.UI;

/// <summary>
/// Settings page shown inside the main window's content area: the printer, the label template, the
/// SmartBill credentials and the button that opens the log folder. A template picked here is written to disk only by Salvează. A centered column of cards (max 720px wide) scrolls above a fixed bar with Salvează / Anulează.
/// </summary>
internal sealed class SettingsView : UserControl
{
    private const int MaxColumnWidth = 720;

    private readonly Container components = new();
    private readonly ToolTip toolTips;
    private readonly AppSettings original;

    private readonly Panel scroll;
    private readonly TableLayoutPanel column;
    private readonly TableLayoutPanel buttonBar;
    private readonly TextBox tokenBox = Input();
    private readonly TextBox cifBox = Input();
    private readonly InputFrame cifFrame;
    private readonly ComboBox printerBox;
    private readonly Label cifError;
    private readonly Label credentialsError;
    private readonly Label printerWarning;
    private readonly Button tokenToggle;
    private readonly Label templateInfo;
    private readonly TableLayoutPanel templateWarnings;
    private readonly LabelPreviewView templatePreview = new(title: false);
    private LabelTemplate? template;
    private bool templateChanged;

    // A long name shows how the name wraps; the code has two parts, of which the barcode takes the last.
    private static readonly Product SampleProduct =
        new("", "PAL-EXEMPLU 5941234567890", "Filtru ulei motor pentru tractor John Deere 6110 (exemplu)", 1234.5m, true, 21, "RON", false);

    /// <summary>Raised when the page should close: with the saved settings, or null when the user cancels.</summary>
    public event Action<AppSettings?>? Closed;

    /// <summary>The main window's AcceptButton (Enter) while this page is shown.</summary>
    public Button SaveButton { get; }

    /// <summary>The main window's CancelButton (Esc) while this page is shown.</summary>
    public Button CloseButton { get; }

    /// <summary>The label template, including one picked on this page; saved only when <see cref="Closed"/> brings settings.</summary>
    public LabelTemplate? Template => template;

    public SettingsView(AppSettings current, LabelTemplate? template)
    {
        original = current;
        this.template = template;
        toolTips = new ToolTip(components);

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = Theme.Body;
        ForeColor = Theme.Ink;
        BackColor = Theme.Background;

        cifError = Theme.MessageLabel(Theme.Red, Icons.Error, DeviceDpi);
        credentialsError = Theme.MessageLabel(Theme.Red, Icons.Error, DeviceDpi);
        printerWarning = Theme.MessageLabel(Theme.Warning, Icons.Warning, DeviceDpi);

        // SmartBill
        tokenBox.Text = current.SmartBillToken;
        tokenBox.UseSystemPasswordChar = true;
        tokenToggle = Theme.IconButton(Icons.Preview, "Arată token", DeviceDpi);
        tokenToggle.Click += (_, _) => SetTokenVisible(tokenBox.UseSystemPasswordChar);
        toolTips.SetToolTip(tokenToggle, "Arată token");

        cifBox.Text = current.SmartBillCif;
        cifBox.Validating += (_, _) => ValidateCif();
        cifFrame = new InputFrame(cifBox);

        var smartBill = Card("SmartBill", "Datele de conectare la contul SmartBill al firmei.",
            Field("&Token API", new InputFrame(tokenBox, tokenToggle), null,
                "Se generează în SmartBill Cloud, la Configurare → Integrări."),
            Field("&CIF firmă", cifFrame, cifError),
            credentialsError);

        // Printer
        printerBox = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Surface,
            Cursor = Cursors.Hand,
        };
        printerBox.SelectedIndexChanged += (_, _) => printerWarning.Visible = false;
        var printer = Card("Imprimantă", "Imprimanta pe care se tipăresc etichetele.",
            Field("Im&primantă etichete", new InputFrame(printerBox), printerWarning));

        // Label template
        templateInfo = new Label { AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 16, 0, 0) };
        var openButton = Theme.SecondaryButton("&Deschide fișier", Icons.OpenFile, DeviceDpi);
        openButton.Anchor = AnchorStyles.Left;
        openButton.Margin = new Padding(0, 8, 0, 0);
        openButton.Click += OpenButton_Click;
        toolTips.SetToolTip(openButton, "Alege fișierul .prn exportat din ZebraDesigner");
        templateWarnings = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = Padding.Empty,
        };
        templateWarnings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        templatePreview.Dock = DockStyle.None;
        templatePreview.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        templatePreview.Height = LogicalToDeviceUnits(240);
        templatePreview.Margin = new Padding(0, 16, 0, 0);
        var templateCard = Card("Șablon etichetă",
            "Eticheta făcută în ZebraDesigner 3 și salvată cu „Print to File”, ca fișier .prn.",
            templateInfo, openButton, templateWarnings, templatePreview);

        // Log
        var logButton = Theme.SecondaryButton("Deschide &folderul", Icons.OpenFolder, DeviceDpi);
        logButton.Anchor = AnchorStyles.Left;
        logButton.Margin = new Padding(0, 16, 0, 0);
        logButton.Click += LogButton_Click;
        toolTips.SetToolTip(logButton, "Folderul are câte un fișier pe zi; cel de azi e selectat");
        var log = Card("Jurnal de erori",
            "Dacă ceva nu merge, deschide folderul și trimite fișierul selectat persoanei care se ocupă de aplicație.", logButton);

        column = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Padding = new Padding(0, 24, 0, 24),
            Margin = Padding.Empty,
        };
        column.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        column.Controls.Add(new Label
        {
            Text = "Setări",
            Font = Theme.HeaderTitle,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 16),
        });
        foreach (var card in new[] { printer, templateCard, smartBill, log })
        {
            card.Margin = new Padding(0, 0, 0, 24);
            column.Controls.Add(card);
        }
        log.Margin = Padding.Empty;

        scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroll.Controls.Add(column);
        // Layout runs before the panel measures its scroll range; from Resize, a shrinking column left a stale range.
        scroll.Layout += (_, _) => LayoutColumn();

        SaveButton = Theme.PrimaryButton("&Salvează", Icons.Save, DeviceDpi);
        SaveButton.Margin = new Padding(0, 0, 8, 0);
        SaveButton.Click += SaveButton_Click;
        toolTips.SetToolTip(SaveButton, "Salvează (Ctrl+S)");
        CloseButton = Theme.SecondaryButton("&Anulează", Icons.Cancel, DeviceDpi);
        CloseButton.Margin = Padding.Empty;
        CloseButton.CausesValidation = false;
        CloseButton.Click += (_, _) => Closed?.Invoke(null);
        toolTips.SetToolTip(CloseButton, "Anulează (Esc)");
        // An empty stretching first column pushes Salvează and Anulează to the right edge.
        buttonBar = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Theme.Surface,
            Padding = new Padding(16),
        };
        buttonBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        buttonBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttonBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttonBar.Controls.Add(SaveButton, 1, 0);
        buttonBar.Controls.Add(CloseButton, 2, 0);
        buttonBar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, 0, buttonBar.Width, 0);
        };

        // Fill first so it is docked last, above the button bar.
        Controls.Add(scroll);
        Controls.Add(buttonBar);
        ClearFocusOnBackgroundClick(this);
        ShowTemplate();
        ResumeLayout(false);
        PerformLayout();
    }

    /// <summary>
    /// Takes the keyboard focus off the fields. The focus goes to the scroll area, not to the form,
    /// because Windows sends the mouse wheel to the focused window and the form cannot scroll the page.
    /// </summary>
    public void ClearFieldFocus() => scroll.Focus();

    /// <summary>A mouse press on the page background or a label (not a field or button) takes the keyboard focus off the fields.</summary>
    private void ClearFocusOnBackgroundClick(Control parent)
    {
        parent.MouseDown += (_, _) => ClearFieldFocus();
        foreach (Control child in parent.Controls)
        {
            if (child is not (InputFrame or ButtonBase))
                ClearFocusOnBackgroundClick(child);
        }
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        List<string> installed;
        try
        {
            // EnumPrinters can stall on unreachable network printers, so it runs off the UI thread.
            installed = await Task.Run(() => PrinterSettings.InstalledPrinters.Cast<string>().ToList());
        }
        catch (Win32Exception ex)
        {
            // Thrown when the Windows print spooler is not running.
            Log.Warning("The list of installed printers cannot be read", ex);
            ShowWarning("Lista de imprimante nu poate fi citită. Verifică serviciul de imprimare Windows.");
            return;
        }
        if (!IsDisposed)
            FillPrinters(installed, original.PrinterName);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        LayoutColumn();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            components.Dispose();
        base.Dispose(disposing);
    }

    /// <summary>Centers the column at up to <see cref="MaxColumnWidth"/> px, with at least 16 px on each side.</summary>
    private void LayoutColumn()
    {
        int side = LogicalToDeviceUnits(16);
        int width = Math.Max(0, Math.Min(scroll.ClientSize.Width - 2 * side, LogicalToDeviceUnits(MaxColumnWidth)));
        int left = (scroll.ClientSize.Width - width) / 2;
        column.MinimumSize = column.MaximumSize = new Size(width, 0);
        column.Location = new Point(left, scroll.AutoScrollPosition.Y);
        // The button bar lines up with the column edges.
        buttonBar.Padding = new Padding(left, side, buttonBar.ClientSize.Width - left - width, side);
    }

    private async void SaveButton_Click(object? sender, EventArgs e)
    {
        // Non-short-circuit & so every field shows its error at once.
        if (!(ValidateCif() & ValidateCredentialsComplete()))
            return;

        AppSettings.TryNormalizeCif(cifBox.Text, out var cif);
        var result = new AppSettings
        {
            SmartBillToken = tokenBox.Text.Trim(),
            SmartBillCif = cif,
            // Keeps a missing saved printer until the user picks another one.
            PrinterName = printerBox.SelectedItem as string ?? original.PrinterName,
        };

        bool saved = false;
        // Anulează (Esc) mid-save would close the page while the save may still fail and need this page.
        SaveButton.Enabled = CloseButton.Enabled = false;
        UseWaitCursor = true;
        try
        {
            if (templateChanged)
                await template!.SaveAsync();
            templateChanged = false;
            await SettingsStore.SaveAsync(result);
            saved = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            Log.Warning("Settings not saved", ex);
            MessageDialog.Error(this, "Setările nu au fost salvate",
                "Nu s-a putut scrie în folderul aplicației. Verifică spațiul liber pe disc și încearcă din nou.");
        }
        finally
        {
            UseWaitCursor = false;
            SaveButton.Enabled = CloseButton.Enabled = true;
        }
        if (saved)
            Closed?.Invoke(result);
    }

    /// <summary>Reads a ZebraDesigner export; it replaces the current template on this page, and on disk at Salvează.</summary>
    private async void OpenButton_Click(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Alege șablonul de etichetă",
            Filter = "Export ZebraDesigner (*.prn;*.zpl)|*.prn;*.zpl|Toate fișierele (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        string text;
        try
        {
            if (new FileInfo(dialog.FileName).Length > LabelTemplate.MaxFileBytes)
            {
                MessageDialog.Error(this, "Șablonul nu a fost încărcat",
                    "Fișierul e prea mare pentru o etichetă. Alege fișierul .prn exportat din ZebraDesigner.");
                return;
            }
            text = await File.ReadAllTextAsync(dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning("The template file cannot be read", ex);
            MessageDialog.Error(this, "Șablonul nu a fost încărcat",
                "Fișierul nu a putut fi citit. Verifică dacă e deschis în alt program și încearcă din nou.");
            return;
        }
        if (!LabelTemplate.IsZpl(text))
        {
            MessageDialog.Error(this, "Șablonul nu a fost încărcat",
                "Fișierul nu conține o etichetă ZPL. În ZebraDesigner 3 alege „Print to File” și încarcă fișierul .prn " +
                "creat (nu fișierul de design .nlbl).");
            return;
        }
        template = LabelTemplate.Parse(text, Path.GetFileName(dialog.FileName), DateTime.Now);
        templateChanged = true;
        ShowTemplate();
    }

    private async void LogButton_Click(object? sender, EventArgs e)
    {
        if (!await Log.ShowInFolderAsync() && !IsDisposed)
            MessageDialog.Error(this, "Folderul nu a putut fi deschis",
                $"Verifică spațiul liber pe disc, apoi deschide folderul din Windows Explorer: {AppPaths.Logs}");
    }

    /// <summary>Shows the template's file, its import warnings and a label for <see cref="SampleProduct"/>.</summary>
    private void ShowTemplate()
    {
        templateInfo.ForeColor = template is null ? Theme.Muted : Theme.Ink;
        templateInfo.Text = template is null
            ? "Niciun șablon încărcat. Fără șablon etichetele nu se pot previzualiza sau printa."
            : (template.FileName ?? "template.zpl")
              + (template.ImportedAt is { } at ? " · importat la " + at.ToString("dd.MM.yyyy HH:mm", RoText.Culture) : "")
              + (templateChanged ? " · se păstrează când apeși Salvează" : "");

        templateWarnings.SuspendLayout();
        foreach (Control old in templateWarnings.Controls.Cast<Control>().ToList())
            old.Dispose();
        foreach (var text in template?.Warnings ?? [])
        {
            var warning = Theme.MessageLabel(Theme.Warning, Icons.Warning, DeviceDpi);
            warning.Text = text;
            warning.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            warning.Visible = true;
            templateWarnings.Controls.Add(warning);
        }
        templateWarnings.ResumeLayout();

        templatePreview.ShowLabel(template, new QueueItem(SampleProduct.Code, SampleProduct.Name, 1), SampleProduct,
            noTemplate: "Încarcă un fișier .prn ca să vezi eticheta.");
    }

    private bool ValidateCif()
    {
        var cif = cifBox.Text.Trim();
        return ShowError(cifFrame, cifError,
            cif.Length == 0 || AppSettings.TryNormalizeCif(cif, out _)
                ? null
                : "Introdu CIF-ul: opțional RO, apoi 2–10 cifre.");
    }

    private bool ValidateCredentialsComplete()
    {
        bool hasToken = tokenBox.Text.Trim().Length > 0;
        bool hasCif = cifBox.Text.Trim().Length > 0;
        return ShowError(null, credentialsError,
            hasToken == hasCif ? null : "Completează tokenul și CIF-ul, sau lasă-le pe amândouă goale.");
    }

    /// <summary>Shows or clears the red border and the error line under a field. Returns true when valid.</summary>
    private static bool ShowError(InputFrame? frame, Label label, string? message)
    {
        if (frame != null)
            frame.HasError = message != null;
        label.Text = message ?? "";
        label.Visible = message != null;
        return message == null;
    }

    private void SetTokenVisible(bool visible)
    {
        tokenBox.UseSystemPasswordChar = !visible;
        var text = visible ? "Ascunde token" : "Arată token";
        tokenToggle.AccessibleName = text;
        toolTips.SetToolTip(tokenToggle, text);
    }

    private void FillPrinters(List<string> installed, string? savedName)
    {
        printerBox.Items.AddRange(installed.ToArray());

        if (installed.Count == 0)
        {
            ShowWarning("Nu există nicio imprimantă instalată în Windows.");
        }
        else if (savedName != null)
        {
            if (installed.Contains(savedName))
                printerBox.SelectedItem = savedName;
            else
                ShowWarning($"Imprimanta salvată „{savedName}” nu mai este instalată. Alege alta.");
        }
        else
        {
            printerBox.SelectedItem =
                installed.FirstOrDefault(p => p.Contains("ZD420", StringComparison.OrdinalIgnoreCase))
                ?? installed.FirstOrDefault(p => p.Contains("Zebra", StringComparison.OrdinalIgnoreCase));
        }
    }

    private void ShowWarning(string text)
    {
        printerWarning.Text = text;
        printerWarning.Visible = true;
    }

    private static TextBox Input() => new()
    {
        BorderStyle = BorderStyle.None,
        BackColor = Theme.Surface,
    };

    /// <summary>White card: title, one-line description, then the fields 16px apart.</summary>
    private static TableLayoutPanel Card(string title, string description, params Control[] fields)
    {
        var card = Theme.GroupPanel();
        card.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        card.Controls.Add(new Label { Text = title, Font = Theme.SectionTitle, AutoSize = true, Margin = Padding.Empty });
        card.Controls.Add(new Label
        {
            Text = description,
            Font = Theme.Helper,
            ForeColor = Theme.Muted,
            AutoSize = true,
            Margin = new Padding(0, 4, 0, 0),
        });
        foreach (var field in fields)
        {
            if (field is TableLayoutPanel)
                field.Margin = new Padding(0, 16, 0, 0);
            card.Controls.Add(field);
        }
        return card;
    }

    /// <summary>Label above the input, optional helper text and an optional error/warning line below.</summary>
    private static TableLayoutPanel Field(string label, InputFrame input, Label? message, string? helper = null)
    {
        var field = new TableLayoutPanel
        {
            AutoSize = true,
            // GrowOnly would keep the height of the first, narrow layout pass where every label wraps.
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
        };
        field.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        field.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 0, 0, 4) });
        field.Controls.Add(input);
        if (helper != null)
        {
            field.Controls.Add(new Label
            {
                Text = helper,
                AutoSize = true,
                Font = Theme.Helper,
                ForeColor = Theme.Muted,
                Margin = new Padding(0, 4, 0, 0),
            });
        }
        if (message != null)
            field.Controls.Add(message);
        return field;
    }
}
