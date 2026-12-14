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
| `HeaderMuted` | `#A9AFB7` | Secondary text on the header only |
| `Background` | `#F3F4F6` | Window |
| `Surface` | `#FFFFFF` | Panels, inputs, tables |
| `SurfaceAlt` / `Hover` / `Pressed` | `#E8EAED` / `#DDE0E4` / `#D0D4D9` | Secondary buttons, table header, status bar |
| `Border` / `BorderStrong` | `#D3D7DC` / `#8A9099` | Panels, grid / inputs, secondary buttons |
| `DisabledBg` / `DisabledText` | `#E4E6E9` / `#7C828A` | Disabled controls (never red) |
| `Success` / `SuccessTint` | `#1E7B34` / `#E7F4EA` | Success |
| `Warning` / `WarningTint` | `#8A5300` / `#FFF4E0` | Warnings |

- No red text or lines on the `Ink` header (only the logo is red there).
- Status is never color alone: always icon + text.
- Do not invent new text/background pairs.

## Screen layout

1. Header: `Ink`, 56px, logo (32px) + white title.
2. Content: `Background`, groups in `Surface` cards with 1px `Border`, padding 24: 12pt title, 9pt `Muted` one-line description, fields 16 apart. Max 2 nested levels.
3. Secondary screens (e.g. Setări) open inside the content area, never as a separate window: centered column, max 720px wide, scrolls; action buttons in a fixed `Surface` bar at the bottom, aligned with the column.
4. Status bar: `StatusStrip`, `SurfaceAlt`, 9pt `Muted`.

- Window padding 16, between groups 24, between related controls 8, label to field 4.
- Labels above fields. Action buttons bottom-right: primary first, then `Anulează`.

## Buttons

| Type | Look | Use |
|---|---|---|
| Primary | `Red` fill, white semibold text, no border | The one main action |
| Secondary | `SurfaceAlt` fill, `Ink` text, 1px `BorderStrong` | Everything else |
| Destructive | Secondary, but `Red` text/icon | Delete/clear; always confirm |
| Icon-only | Transparent, no border | Table rows, toolbars |

- Hover/pressed: Red → `RedHover`/`RedPressed`; others → `Hover`/`Pressed`.
- `FlatStyle.Flat`, square corners, `Cursor.Hand`. Height 40px (main-screen primary 48px), min width 120px.
- Label: imperative verb, max 3 words ("Printează etichetă").
- Disabled: `DisabledBg`/`DisabledText`. Keep it visible and explain why in the ToolTip.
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
| Confirm | Confirmă | `E8FB` | | | |

Status icons: Success `E930`, Warning `E7BA`, Error `E783`, Info `E946`.

## Forms and tables

- Visible label above every field, never placeholder-only. Pre-fill defaults (copies = 1).
- Numbers: `NumericUpDown`. Fixed choices: `ComboBox` `DropDownList`. Inputs (`InputFrame`): 40px high, full width, `Surface`, 1px `BorderStrong`, 10pt; 2px `Ink` when focused, 2px `Red` when invalid. Field accessories (e.g. show token) sit inside the frame.
- Validate on focus loss and on submit. Show the Error icon + 9pt `Red` text under the field saying what to fix ("Introdu o cantitate între 1 și 999.").
- Tab order follows visual order. Focus the first field on open.
- `DataGridView`: header `SurfaceAlt` + `Ink` semibold (`EnableHeadersVisualStyles = false`); rows 32px, horizontal `Border` lines only, alternating `Background`/`Surface`, no row header; selection `RedTint` + `Ink`, full-row, read-only by default; text left, numbers right.
- Empty table: centered `Muted` message with the next step ("Nu există etichete. Apasă Adaugă etichetă.").

## Feedback

- Action over 300ms: `async`/`await`, disable its button, `WaitCursor`, status text ("Se printează..."). Never freeze the UI.
- Success: status bar message with Success icon. No popup.
- Error: `TaskDialog` with Error icon. Title = what failed, text = why + what to do. No English exception text; log it.
- Confirm only destructive actions, via `TaskDialog` with action-named buttons ("Șterge" / "Anulează"). Never "Da / Nu" or "OK".

## Keyboard

- Everything works without a mouse. Unique mnemonic per button (`&Printează`).
- `Ctrl+P` print, `Ctrl+S` save, `F5` reload, `Delete` delete (confirm), `Enter` primary, `Esc` cancel.
- Keep focus cues. ToolTips show the shortcut ("Printează (Ctrl+P)").

## Romanian

- Dates `dd.MM.yyyy`, time `HH:mm`, decimal comma, via `CultureInfo("ro-RO")`. Source files UTF-8.
- Glossary: etichetă, imprimantă, previzualizare, număr de copii, șablon, produs, cantitate, setări, istoric, eroare.
