using System.ComponentModel;
using System.Drawing.Printing;
using System.Security.Cryptography;
using PAL_Labels_Printer.Settings;

namespace PAL_Labels_Printer.UI;

/// <summary>
/// Settings page shown inside the main window's content area: the printer, the auto-sync interval and
/// SmartBill credentials. A centered column of cards (max 720px wide) scrolls above a fixed bar with Salvează / Anulează.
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
    private readonly TextBox emailBox = Input();
    private readonly TextBox tokenBox = Input();
    private readonly TextBox cifBox = Input();
    private readonly InputFrame emailFrame;
    private readonly InputFrame cifFrame;
    private readonly NumericUpDown intervalBox;
    private readonly ComboBox printerBox;
    private readonly Label emailError;
    private readonly Label cifError;
    private readonly Label credentialsError;
    private readonly Label printerWarning;
    private readonly Button tokenToggle;

    /// <summary>Raised when the page should close: with the saved settings, or null when the user cancels.</summary>
    public event Action<AppSettings?>? Closed;

    /// <summary>The main window's AcceptButton (Enter) while this page is shown.</summary>
    public Button SaveButton { get; }

    /// <summary>The main window's CancelButton (Esc) while this page is shown.</summary>
    public Button CloseButton { get; }

    public SettingsView(AppSettings current)
    {
        original = current;
        toolTips = new ToolTip(components);

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = Theme.Body;
        ForeColor = Theme.Ink;
        BackColor = Theme.Background;

        emailError = MessageLabel(Theme.Red, Icons.Error);
        cifError = MessageLabel(Theme.Red, Icons.Error);
        credentialsError = MessageLabel(Theme.Red, Icons.Error);
        printerWarning = MessageLabel(Theme.Warning, Icons.Warning);

        // SmartBill
        emailBox.Text = current.SmartBillEmail;
        emailBox.Validating += (_, _) => ValidateEmail();
        emailFrame = new InputFrame(emailBox);

        tokenBox.Text = current.SmartBillToken;
        tokenBox.UseSystemPasswordChar = true;
        tokenToggle = Theme.IconButton(Icons.Preview, "Arată token", DeviceDpi);
        tokenToggle.Click += (_, _) => SetTokenVisible(tokenBox.UseSystemPasswordChar);
        toolTips.SetToolTip(tokenToggle, "Arată token");

        cifBox.Text = current.SmartBillCif;
        cifBox.Validating += (_, _) => ValidateCif();
        cifFrame = new InputFrame(cifBox);

        var smartBill = Card("SmartBill", "Datele de conectare la contul SmartBill al firmei.",
            Field("&Email cont SmartBill", emailFrame, emailError),
            Field("&Token API", new InputFrame(tokenBox, tokenToggle), null),
            Field("&CIF firmă", cifFrame, cifError),
            credentialsError);

        // Sync
        intervalBox = new NumericUpDown
        {
            Minimum = AppSettings.MinSyncMinutes,
            Maximum = AppSettings.MaxSyncMinutes,
            Value = Math.Clamp(current.SyncIntervalMinutes, AppSettings.MinSyncMinutes, AppSettings.MaxSyncMinutes),
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Surface,
        };
        var sync = Card("Sincronizare", "Cât de des se actualizează produsele din SmartBill.",
            Field("&Interval de sincronizare automată (minute)", new InputFrame(intervalBox), null,
                $"Între {AppSettings.MinSyncMinutes} și {AppSettings.MaxSyncMinutes} de minute."));

        // Printer
        printerBox = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Surface,
        };
        printerBox.SelectedIndexChanged += (_, _) => printerWarning.Visible = false;
        var printer = Card("Imprimantă", "Imprimanta pe care se tipăresc etichetele.",
            Field("Im&primantă etichete", new InputFrame(printerBox), printerWarning));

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
        foreach (var card in new[] { printer, sync, smartBill })
        {
            card.Margin = new Padding(0, 0, 0, 24);
            column.Controls.Add(card);
        }
        smartBill.Margin = Padding.Empty;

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
        ResumeLayout(false);
        PerformLayout();
    }

    /// <summary>Puts the keyboard focus in the first field.</summary>
    public void FocusFirstField() => printerBox.Focus();

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.S))
        {
            SaveButton.PerformClick();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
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
        catch (Win32Exception)
        {
            // Thrown when the Windows print spooler is not running.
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
        if (!(ValidateEmail() & ValidateCif() & ValidateCredentialsComplete()))
            return;

        AppSettings.TryNormalizeCif(cifBox.Text, out var cif);
        var result = new AppSettings
        {
            SmartBillEmail = emailBox.Text.Trim(),
            SmartBillToken = tokenBox.Text.Trim(),
            SmartBillCif = cif,
            SyncIntervalMinutes = (int)intervalBox.Value,
            // Keeps a missing saved printer until the user picks another one.
            PrinterName = printerBox.SelectedItem as string ?? original.PrinterName,
        };

        bool saved = false;
        // Anulează (Esc) mid-save would close the page while the save may still fail and need this page.
        SaveButton.Enabled = CloseButton.Enabled = false;
        UseWaitCursor = true;
        try
        {
            await SettingsStore.SaveAsync(result);
            saved = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            TaskDialog.ShowDialog(ParentForm!, new TaskDialogPage
            {
                Caption = "PAL Labels Printer",
                Icon = TaskDialogIcon.Error,
                Heading = "Setările nu au fost salvate",
                Text = "Nu s-a putut scrie în folderul aplicației. Verifică spațiul liber pe disc și încearcă din nou.",
                Buttons = { new TaskDialogButton("Închide") },
            });
        }
        finally
        {
            UseWaitCursor = false;
            SaveButton.Enabled = CloseButton.Enabled = true;
        }
        if (saved)
            Closed?.Invoke(result);
    }

    private bool ValidateEmail()
    {
        var email = emailBox.Text.Trim();
        return ShowError(emailFrame, emailError,
            email.Length == 0 || AppSettings.IsValidEmail(email) ? null : "Introdu o adresă de email validă.");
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
        int filled = new[] { emailBox, tokenBox, cifBox }.Count(box => box.Text.Trim().Length > 0);
        return ShowError(null, credentialsError,
            filled is 0 or 3 ? null : "Completează email, token și CIF, sau lasă-le pe toate goale.");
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

    /// <summary>Hidden 9pt line with a 16px status icon drawn in its left padding.</summary>
    private Label MessageLabel(Color color, string glyph)
    {
        var icon = Icons.Get(glyph, color, 16, DeviceDpi);
        var label = new Label
        {
            AutoSize = true,
            Font = Theme.Helper,
            ForeColor = color,
            Padding = new Padding(20, 0, 0, 0),
            Margin = new Padding(0, 8, 0, 0),
            Visible = false,
        };
        label.Paint += (_, e) => e.Graphics.DrawImage(icon, 0, (label.Height - icon.Height) / 2);
        return label;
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
