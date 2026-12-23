using PAL_Labels_Printer.Labels;
using PAL_Labels_Printer.Printing;

namespace PAL_Labels_Printer.UI;

/// <summary>
/// In-app dialog for the number of labels of one product, shown over the dimmed main window. In add mode it asks
/// how many labels to add (1–100); in edit mode it changes a queued row (0–100) or removes it.
/// <see cref="ShowOver"/> returns OK (read <see cref="Count"/>), Abort (Șterge) or Cancel.
/// </summary>
internal sealed class LabelCountDialog : OverlayDialog
{
    private readonly NumericUpDown countBox;

    /// <param name="editing">Edit mode: Salvează instead of Adaugă, minimum 0, and a Șterge button.</param>
    /// <param name="details">Muted line under the name, see <see cref="Details"/>.</param>
    /// <param name="note">Optional info line under the field.</param>
    public LabelCountDialog(bool editing, string name, string details, int count, string? note)
        : base(editing ? "Modifică etichetele" : "Adaugă în listă")
    {
        Content.Controls.Add(TextLabel(name, Theme.BodySemibold, Theme.Ink, 8));
        Content.Controls.Add(TextLabel(details, Theme.Helper, Theme.Muted, 4));
        Content.Controls.Add(TextLabel("Număr de etichete", Theme.Body, Theme.Ink, 16));

        countBox = new NumericUpDown
        {
            Minimum = editing ? 0 : 1,
            Maximum = PrintQueue.MaxLabels,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Surface,
        };
        countBox.Value = Math.Clamp(count, countBox.Minimum, countBox.Maximum);
        // Controls[0] is the up/down arrow pair; the text part keeps the I-beam.
        countBox.Controls[0].Cursor = Cursors.Hand;
        var frame = new InputFrame(countBox) { Margin = new Padding(0, 4, 0, 0) };
        Content.Controls.Add(frame);

        if (note != null)
        {
            var noteLabel = Theme.MessageLabel(Theme.Muted, Icons.Info, DeviceDpi);
            noteLabel.Text = note;
            noteLabel.MaximumSize = new Size(ContentWidth, 0);
            noteLabel.Visible = true;
            Content.Controls.Add(noteLabel);
        }

        var primary = Theme.PrimaryButton(editing ? "&Salvează" : "&Adaugă", editing ? Icons.Save : Icons.Add, DeviceDpi);
        primary.Click += (_, _) =>
        {
            // Reading Value commits a number still being typed.
            Count = (int)countBox.Value;
            DialogResult = DialogResult.OK;
        };
        var cancel = Theme.SecondaryButton("A&nulează", Icons.Cancel, DeviceDpi);
        cancel.DialogResult = DialogResult.Cancel;
        AcceptButton = primary;
        CancelButton = cancel;

        Button? remove = null;
        if (editing)
        {
            remove = Theme.DestructiveButton("Ș&terge", Icons.Delete, DeviceDpi);
            remove.DialogResult = DialogResult.Abort;
        }
        Content.Controls.Add(ButtonRow(remove, primary, cancel));

        ActiveControl = countBox;
        ResumeLayout(false);
        PerformLayout();
    }

    /// <summary>
    /// The line under the product name: "Cod produs FU-102 · Cod de bare 2800000015404 · 45,00 lei"; "Fără cod" and "—" for
    /// missing values.
    /// </summary>
    public static string Details(string code, decimal? price) =>
        (LabelTemplate.BarcodeValue(code) is { Length: > 0 } barcode
            ? $"Cod produs {LabelTemplate.CodeText(code)} · Cod de bare {barcode}" : "Fără cod")
        + " · " + (price is { } p ? RoText.Price(p) : "—");

    /// <summary>The chosen number of labels, once the dialog returned OK.</summary>
    public int Count { get; private set; }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // Typing replaces the number.
        countBox.Select(0, countBox.Text.Length);
    }
}
