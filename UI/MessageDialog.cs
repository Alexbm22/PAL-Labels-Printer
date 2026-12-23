using PAL_Labels_Printer.Logging;

namespace PAL_Labels_Printer.UI;

/// <summary>In-app confirmation and error dialogs, in place of system message boxes.</summary>
internal sealed class MessageDialog : OverlayDialog
{
    private MessageDialog(string heading, string text, string glyph, Color glyphColor, params Button[] buttons)
        : base(heading, glyph, glyphColor)
    {
        Content.Controls.Add(TextLabel(text, Theme.Body, Theme.Ink, 8));
        Content.Controls.Add(ButtonRow(null, buttons));
        ResumeLayout(false);
        PerformLayout();
    }

    /// <summary>
    /// Asks before a destructive action: <paramref name="action"/> (red, with <paramref name="glyph"/>, the default, so
    /// Enter confirms) and Anulează (Esc). Returns true when the action was chosen.
    /// </summary>
    public static bool Confirm(Control owner, string heading, string text, string action, string glyph = Icons.Delete)
    {
        var confirm = Theme.PrimaryButton(action, glyph, owner.DeviceDpi);
        confirm.DialogResult = DialogResult.OK;
        var cancel = Theme.SecondaryButton("A&nulează", Icons.Cancel, owner.DeviceDpi);
        cancel.DialogResult = DialogResult.Cancel;
        using var dialog = new MessageDialog(heading, text, Icons.Warning, Theme.Warning, confirm, cancel)
        {
            AcceptButton = confirm,
            CancelButton = cancel,
        };
        dialog.ActiveControl = confirm;
        return dialog.ShowOver(owner) == DialogResult.OK;
    }

    /// <summary>
    /// Reports a failure: <paramref name="heading"/> says what failed, <paramref name="text"/> why and what to do. Both
    /// also go to the log, so it shows what the user saw.
    /// </summary>
    public static void Error(Control owner, string heading, string text)
    {
        Log.Info($"Shown to the user: {heading}. {text}");
        var close = Theme.SecondaryButton("Î&nchide", Icons.Cancel, owner.DeviceDpi);
        close.DialogResult = DialogResult.Cancel;
        using var dialog = new MessageDialog(heading, text, Icons.Error, Theme.Red, close)
        {
            AcceptButton = close,
            CancelButton = close,
        };
        dialog.ActiveControl = close;
        dialog.ShowOver(owner);
    }
}
