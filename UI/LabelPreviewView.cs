using System.Drawing.Drawing2D;
using PAL_Labels_Printer.Data;
using PAL_Labels_Printer.Labels;
using PAL_Labels_Printer.Logging;
using PAL_Labels_Printer.Printing;

namespace PAL_Labels_Printer.UI;

/// <summary>
/// The label of the print list's current row, drawn from the template. The label keeps its proportions, scales with
/// the space it gets and has a 1px <see cref="Theme.BorderStrong"/> outline; when there is nothing to draw, a
/// <see cref="Theme.Muted"/> message says why.
/// </summary>
internal sealed class LabelPreviewView : UserControl
{
    private readonly PictureBox box = new() { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = new Padding(0, 16, 0, 0) };
    private Bitmap? image;
    private string message = "";
    private string? shownZpl;

    // Increased by every request, so a drawing that finishes after a newer request is dropped.
    private int version;

    /// <param name="title">Whether to show the "Previzualizare etichetă" title above the label (not inside a card that has its own).</param>
    public LabelPreviewView(bool title = true)
    {
        Dock = DockStyle.Fill;
        box.Paint += Box_Paint;
        box.Resize += (_, _) => box.Invalidate();

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        if (title)
            layout.Controls.Add(new Label { Text = "Previzualizare etichetă", Font = Theme.SectionTitle, AutoSize = true, Margin = Padding.Empty }, 0, 0);
        else
            box.Margin = Padding.Empty;
        layout.Controls.Add(box, 0, 1);
        Controls.Add(layout);
        ShowMessage("Alege un produs din lista de printare.");
    }

    /// <summary>
    /// Shows the label of <paramref name="item"/>; <paramref name="product"/> is null when it left the catalog.
    /// <paramref name="noTemplate"/> replaces the message shown when there is no template.
    /// </summary>
    public async void ShowLabel(LabelTemplate? template, QueueItem? item, Product? product,
        string noTemplate = "Nu există un șablon de etichetă. Încarcă-l în Setări.")
    {
        if (template is null)
        {
            ShowMessage(noTemplate);
            return;
        }
        if (item is null)
        {
            ShowMessage("Alege un produs din lista de printare.");
            return;
        }
        if (product is null)
        {
            ShowMessage("Produsul nu mai există în SmartBill – nu se printează.");
            return;
        }

        var zpl = template.Fill(product.Name, product.Code, RoText.Price(product.LabelPrice));
        if (zpl == shownZpl)
            return;
        shownZpl = zpl;
        int request = ++version;
        Bitmap drawn;
        try
        {
            drawn = await LabelPreview.RenderAsync(zpl, template.WidthDots, template.HeightDots);
        }
        catch (Exception ex)
        {
            // The viewer is a third-party parser of a user-made template; any failure only costs the preview.
            Log.Error($"The label preview of code \"{product.Code}\" cannot be drawn", ex);
            if (request == version)
                ShowMessage("Previzualizarea nu poate fi afișată pentru acest șablon.");
            return;
        }
        if (request != version || IsDisposed)
        {
            drawn.Dispose();
            return;
        }
        SetImage(drawn);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            image?.Dispose();
        base.Dispose(disposing);
    }

    private void ShowMessage(string text)
    {
        version++;
        shownZpl = null;
        message = text;
        SetImage(null);
    }

    private void SetImage(Bitmap? drawn)
    {
        image?.Dispose();
        image = drawn;
        box.Invalidate();
    }

    private void Box_Paint(object? sender, PaintEventArgs e)
    {
        if (image is null)
        {
            TextRenderer.DrawText(e.Graphics, message, Font, box.ClientRectangle, Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }

        // The largest rectangle with the label's proportions, centered horizontally, at the top, inside a 1px frame.
        var area = Rectangle.Inflate(box.ClientRectangle, -1, -1);
        float scale = Math.Min((float)area.Width / image.Width, (float)area.Height / image.Height);
        int width = (int)(image.Width * scale), height = (int)(image.Height * scale);
        var label = new Rectangle(area.Left + (area.Width - width) / 2, area.Top, width, height);

        e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        e.Graphics.DrawImage(image, label);
        // Default offset for the frame: HighQuality moves lines half a pixel up and left, out of the box at the top.
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Default;
        using var pen = new Pen(Theme.BorderStrong);
        e.Graphics.DrawRectangle(pen, label.Left - 1, label.Top - 1, label.Width + 1, label.Height + 1);
    }
}
