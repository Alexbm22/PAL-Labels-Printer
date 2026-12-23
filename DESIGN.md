# Design Rules

WinForms, flat, minimal. Goal: print labels fast. If a rule blocks you, ask; do not invent a style.

## Hard rules

- All UI text is Romanian, sentence case, 2nd person ("Alege imprimanta"). Use ș ț (comma-below), never ş ţ.
- Font: Segoe UI only. 10pt body, 12pt semibold section title, 14pt semibold header title, 9pt helper text. Never below 9pt.
- Colors come from the static `Theme` class. Never hard-code hex. Never pure black.
- Exactly one red-filled button per screen (the main action). Every other button is gray.
- Every button has an icon + text. Icon-only only in table rows/toolbars, with a ToolTip.
- No animations, gradients, shadows, emoji, or a second icon set.
- Spacing: 4, 8, 16, 24, 32 px only.
- Layout with `TableLayoutPanel` / `FlowLayoutPanel` + `Dock`/`Anchor`. No fixed positions. Must work at 1366x768 @100% and 1920x1080 @150%.

## Colors (`Theme`)

| Token | Hex | Use |
|---|---|---|
| `Red` / `RedHover` / `RedPressed` | `#B60E17` / `#9C0C14` / `#820A10` | Primary button, errors, active tab |
| `RedTint` | `#FBE9EA` | Selected row |
| `Ink` | `#202326` | Text, header bar |
| `Muted` | `#5C6370` | Helper and status text |
| `Background` | `#F3F4F6` | Window |
| `Surface` | `#FFFFFF` | Panels, inputs, tables |
| `SurfaceAlt` / `Hover` / `Pressed` | `#E8EAED` / `#DDE0E4` / `#D0D4D9` | Secondary buttons, table header, status bar |
| `Border` / `BorderStrong` | `#D3D7DC` / `#8A9099` | Panels, grid / inputs, secondary buttons |
| `DisabledBg` | `#E4E6E9` | Disabled controls (never red) |
| `Success` | `#1E7B34` | Success |
| `Warning` / `WarningTint` | `#8A5300` / `#FFF4E0` | Warnings |

- No red text or lines on the `Ink` header (only the logo is red there).
- Status is never color alone: always icon + text.
- Do not invent new text/background pairs.

## Screen layout

1. Header: `Ink`, 56px, logo (32px) + white title.
2. Content: `Background`, groups in `Surface` cards with 1px `Border`, padding 24: 12pt title, 9pt `Muted` one-line description, fields 16 apart. Max 2 nested levels.
3. Secondary screens (e.g. Setări) open inside the content area, never as a separate window: centered column, max 720px wide, scrolls; action buttons in a fixed `Surface` bar at the bottom, aligned with the column.
4. Status bar: `StatusStrip`, `SurfaceAlt`, 9pt `Muted`.
5. All dialogs (number of labels, confirmations, errors) open inside the app, never as a system window (no `MessageBox`/`TaskDialog`): `OverlayDialog`, a borderless modal form, `Surface`, 1px `BorderStrong`, padding 24, centered over the window, which is covered by an `Ink` layer at 40% opacity while the dialog is open. One exception: an error that ends the app (`Program.ReportFatal`), when there may be no window left, uses a system `MessageBox`.
6. Tabs: 12pt semibold text, `Muted`; the active tab is `Ink` with a 2px `Red` line under it; a 1px `Border` line under the tab row.

- Window padding 16, between groups 24, between related controls 8, label to field 4.
- Labels above fields. Action buttons bottom-right: primary first, then `Anulează`.

## Buttons

| Type | Look | Use |
|---|---|---|
| Primary | `Red` fill, white bold text, no border | The one main action |
| Secondary | `SurfaceAlt` fill, `Ink` text, 1px `BorderStrong` | Everything else |
| Destructive | Secondary, but `Red` bold text/icon | Delete/clear; always confirm |
| Icon-only | Transparent, no border | Table rows, toolbars |

- Hover/pressed: Red → `RedHover`/`RedPressed`; others → `Hover`/`Pressed`.
- `FlatStyle.Flat`, square corners, `Cursors.Hand`. Height 40px (main-screen primary 48px, and a button in the same row as it), min width 120px.
- Label: imperative verb, max 3 words ("Printează etichetă").
- Disabled: `DisabledBg` fill, text grayed by Windows. Keep it visible and explain why in the ToolTip.
- `AcceptButton` = primary, `CancelButton` = `Anulează`/`Închide`.

## Icons

Segoe Fluent Icons (fallback Segoe MDL2 Assets), same code points. Render the glyph to a bitmap with one shared helper and set `Button.Image`. Monochrome, same color as the text. 20px in buttons, 16px in tables/status bar, 8px gap before text. Same meaning = same icon.

| Action | Text | Glyph | Action | Text | Glyph |
|---|---|---|---|---|---|
| Print | Printează | `E749` | Search | Caută | `E721` |
| Preview | Previzualizare | `E890` | Filter | Filtrează | `E71C` |
| Label | Etichetă | `E8EC` | Reload | Reîncarcă | `E72C` |
| Add | Adaugă | `E710` | Copy | Copiază | `E8C8` |
| Edit | Editează | `E70F` | Open file | Deschide fișier | `E8E5` |
| Save | Salvează | `E74E` | History | Istoric | `E81C` |
| Delete | Șterge | `E74D` | Settings | Setări | `E713` |
| Cancel/Close | Anulează / Închide | `E711` | Back | Înapoi | `E72B` |
| Confirm | Confirmă | `E8FB` | Open folder | Deschide folderul | `E838` |

Status icons: Success `E930`, Warning `E7BA`, Error `E783`, Info `E946`.

## Forms and tables

- Visible label above every field, never placeholder-only. Pre-fill defaults (copies = 1).
- Numbers: `NumericUpDown`. Fixed choices: `ComboBox` `DropDownList`. Inputs (`InputFrame`): 40px high, full width, `Surface`, 1px `BorderStrong`, 10pt; 2px `Ink` when focused, 2px `Red` when invalid. Field accessories (e.g. show token) sit inside the frame.
- Validate on focus loss and on submit. Show the Error icon + 9pt `Red` text under the field saying what to fix ("Introdu o cantitate între 1 și 999.").
- Tab order follows visual order. Dialogs focus the first field on open. The Settings page opens with no field focused (focus sits on its scroll area so the mouse wheel scrolls); Tab enters the first field, and a click on the page background or a label clears the field focus.
- Hand cursor (`Cursors.Hand`) on everything a click acts on: buttons, tabs, dropdowns, `NumericUpDown` arrows, clickable table rows (`ListGrid.ClickableRows`, data rows only; `ListGrid.ClickableColumn` limits it to button columns). Text inputs keep the I-beam; headers, empty areas and display-only tables keep the arrow.
- `DataGridView`: header `SurfaceAlt` + `Ink` semibold (`EnableHeadersVisualStyles = false`); rows 36px, horizontal `Border` lines only, alternating `Background`/`Surface`, no row header; selection `RedTint` + `Ink`, full-row, read-only by default; text left, numbers right.
- A table whose selected row fills another view (the NIR list): a radio glyph (16px) before the first cell, filled `Red` on the selected row, empty `BorderStrong` on the others. A click below the rows or on the blank space around them clears the selection and empties the dependent view. The dependent table shows no selection highlight.
- Row actions (the print list): icon-only button columns, 48px wide, with 44px rows; the whole cell is the target, `Hover` background under the mouse, ToolTip with the shortcut. Edit `E70F` in `Ink`, delete `E74D` in `Red`. The rest of the row only selects it.
- Two values in one column, only where two columns do not fit (the codes in the print list): one above the other in the cell and in the 44px header, each line cut on its own; a row's icon is before the first line.
- Empty table: centered `Muted` message with the next step ("Nu există etichete. Apasă Adaugă etichetă.").
- A row that needs attention: `WarningTint` background, the Warning icon (16px) before the text of its first cell, the reason in the cell ToolTip and a summary line (icon + text) above the table.

## Feedback

- Action over 300ms: `async`/`await`, disable its button, `WaitCursor`, status text ("Se printează..."). Never freeze the UI.
- Success: status bar message with Success icon. No popup.
- Error: `MessageDialog.Error` (Error icon before the title, `Închide`). Title = what failed, text = why + what to do. No English exception text; it goes to the log (`Log.Warning`). The dialog's own text is logged too.
- Confirm only destructive actions (adding a NIR again is not one: it is added with no confirmation), via `MessageDialog.Confirm` (Warning icon) with action-named buttons ("Șterge" / "Anulează"); the action is the default button. Never "Da / Nu" or "OK".

## Keyboard

- Everything works without a mouse. Unique mnemonic per button (`&Printează`).
- `Ctrl+P` print, `Ctrl+S` save, `Ctrl+F` search, `F5` reload, `Delete` delete (confirm), `Enter` primary, `Esc` cancel.
- Keep focus cues. ToolTips show the shortcut ("Printează (Ctrl+P)").

## Romanian

- Dates `dd.MM.yyyy`, time `HH:mm`, decimal comma, via `CultureInfo("ro-RO")`. Source files UTF-8.
- Glossary: etichetă, imprimantă, previzualizare, număr de copii, șablon, produs, cantitate, setări, istoric, eroare.
