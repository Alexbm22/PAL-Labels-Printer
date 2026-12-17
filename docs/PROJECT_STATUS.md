# Project status

Checked against the code on branch `feature/main-page-ui` (2026-12-15). Legend: ✅ done · 🟡 partial · ❌ missing · — not needed.

**Done:** UI shell, Settings page (DPAPI credentials, printer choice, label template import), SmartBill V3 client with JSON cache and background sync, main page (catalog search, NIR import, saved print list, label preview), ZPL fill for one label.
**Not started:** printing, logging, single-file publish.

## Next, in order

1. Print job: `^PQ`, settings block once without `^JUS`, queue-row barcode warnings (no barcode / too wide).
2. Raw print to the spooler (one job), remove the printed rows after success, Ctrl+P.
3. Logging.
4. Single-file self-contained publish; remove the leftover template files.

Open points that block parts of this: [OPEN_QUESTIONS.md](OPEN_QUESTIONS.md).

## Project skeleton

| Item | Status | Notes / files |
|---|---|---|
| Project: `net10.0-windows`, WinForms, nullable, `PerMonitorV2` | ✅ | [PAL Labels Printer.csproj](../PAL%20Labels%20Printer.csproj), [Program.cs](../Program.cs) (runs the `SelfCheck`s in Debug, then [UI/MainForm.cs](../UI/MainForm.cs)). |
| App icon + title | ✅ | `app.ico` as `ApplicationIcon`, reused for the title bar; header draws the embedded `UI/logo-on-dark.png`. |
| NuGet packages | ✅ | Only `System.Security.Cryptography.ProtectedData` (DPAPI). |
| Leftover files | 🟡 | [App.config](../App.config) (.NET Framework 4.7.2, ignored), empty `Properties/Settings.*` and `Properties/Resources.*`, [Properties/AssemblyInfo.cs](../Properties/AssemblyInfo.cs) with `GenerateAssemblyInfo=false` (csproj properties would do the same). `desktop.ini` is untracked, holds a local path and is not in `.gitignore`. |
| Single-file self-contained publish (`win-x64`) | ❌ | No publish properties in the csproj yet. |
| Test project | — | Not wanted. Pure logic has `[Conditional("DEBUG")]` `SelfCheck` asserts instead. |
| Design rules | ✅ | [DESIGN.md](../DESIGN.md), implemented by [UI/Theme.cs](../UI/Theme.cs) and [UI/Icons.cs](../UI/Icons.cs). |

## 1. Product selection

| Item | Status | Notes |
|---|---|---|
| Main page: two columns, Produse / NIR-uri tabs left, print list right | ✅ | [UI/MainForm.cs](../UI/MainForm.cs). Space under the list is reserved for the preview and Printează. |
| Product grid (virtual mode) | ✅ | [UI/ProductGrid.cs](../UI/ProductGrid.cs) on [UI/ListGrid.cs](../UI/ListGrid.cs) (shared table style, row click/Enter, cell icons). |
| Search (partial, case/diacritic-insensitive, < 100 ms) | ✅ | [Data/ProductSearch.cs](../Data/ProductSearch.cs): precomputed normalized keys, all words must match, exact code first. [UI/CatalogPanel.cs](../UI/CatalogPanel.cs). Not yet timed on the real ~18,000-product catalog. |
| NIR: pick, see lines, add all | ✅ | [UI/ReceiptsPanel.cs](../UI/ReceiptsPanel.cs): newest first, "În listă" mark, re-adding needs no confirmation. |
| Print queue (count 0–100, edit, delete, clear) | ✅ | [Printing/PrintQueue.cs](../Printing/PrintQueue.cs), [UI/QueuePanel.cs](../UI/QueuePanel.cs). Edit button / Enter opens the dialog, delete button / Delete key, Golește lista; delete and clear are confirmed. Saved to `queue.json`, restored at startup. |
| Count rules (round up NIR qty, cap 100, merge by code or name, 0 for missing/negative qty) | ✅ | `PrintQueue`, covered by `SelfCheck`. |
| Mark rows missing after refresh or with 0 labels | ✅ | Warning icon, `WarningTint` row, summary line under the list. |
| Label count dialog (add and edit) | ✅ | [UI/LabelCountDialog.cs](../UI/LabelCountDialog.cs). |
| In-app dialogs (no `MessageBox`) | ✅ | [UI/OverlayDialog.cs](../UI/OverlayDialog.cs) (dim layer), [UI/MessageDialog.cs](../UI/MessageDialog.cs) (`Confirm`, `Error`). |
| Romanian counts and prices | ✅ | [UI/RoText.cs](../UI/RoText.cs): "20 de produse", "1.234,50 lei". |
| Clear the list after a successful print | ❌ | Comes with printing. |

## 2. Labels and printing

| Item | Status | Notes |
|---|---|---|
| Template import in Settings (one template, replace, preview) | ✅ | Card "Șablon etichetă" in [UI/SettingsView.cs](../UI/SettingsView.cs): Deschide fișier (`.prn`/`.zpl`), file name + import date, warnings, preview with a fixed sample product. Refuses files without `^XA` (e.g. `.nlbl`) or over 5 MB. Written only by Salvează; the main preview redraws after saving. Checked in the app (import of the sample); Salvează with a new template not yet clicked through. |
| Import checks (placeholders, `^BC`+`{{COD}}`, `^PW`/`^LL`, `^GF` text) | ✅ | `LabelTemplate.Warnings`, covered by `SelfCheck`. The `^PW`/`^LL` ≠ 400×320 warning is the DPI check (a 300 dpi export is 591×472). No check yet that the wrapped name (3 lines) stays clear of the fields below it. Reference export from ZebraDesigner 3 (ZD420-203dpi driver): [samples/eticheta-50x40.prn](samples/eticheta-50x40.prn), source design `eticheta-50x40.nlbl`. It shows: UTF-8 BOM, then `0x10` + `CT~~CD,~CC^~CT~`; a settings block; `^PW400`/`^LL320`; fields as `^FH\^CI28^FD{{…}}^FS^CI27` (the `^FH` indicator is `\`, not `_`); barcode data `^FD>:{{COD}}` (Code 128 subset B start code before the placeholder); `^PQ1,0,1,Y`; printer font `^A0`, no `^GF`. A left-aligned text has a fixed `^FT` x and no `^FB`. A center-aligned text is exported as `^FT…^FB<width>,1,10,C`, so the printer centers it for any length (used for `{{PRET}}`). Font 0 text in a centered `^FB` renders about 7 dots left of center, so the sample's price box is moved right 0,88 mm (`^FT13,…^FB387`); measured on Labelary renders, not on a printed label. |
| Template storage `Templates\template.zpl` + `template.json` | ✅ | `LabelTemplate.SaveAsync` / `LoadAsync`, atomic writes; missing or corrupt metadata only loses the file name and date. |
| Fill placeholders (`^FH` escaping, `^CI28`, `^PQ`) | 🟡 | [Labels/LabelTemplate.cs](../Labels/LabelTemplate.cs) `Fill`: format block only (settings block left out), no diacritics, `^FH` character read per field (`^FH_` added when missing), `^CI28` per text field, `>` → `><` in barcode data, barcode = last part of a code with spaces or commas (`BarcodeValue`), name wrapping, `^BY` narrowing then `ZplBarcode.Center`, barcode field removed for an empty or non-ASCII code. `SelfCheck` on the sample export. `^PQ` and the print job (settings block once, no `^JUS`) come with printing. |
| Barcode rules (empty / non-ASCII confirm, auto-narrow `^BY`, too-wide warning, center per product) | 🟡 | Centering done: [Labels/ZplBarcode.cs](../Labels/ZplBarcode.cs) (`Center`, `Width`, `SelfCheck`), checked on renders of 2-, 8- and 13-character codes. Not yet called by a fill step. The rest is missing. |
| Text wrapping `^FB` | ✅ | The app adds `^FB` to `{{DENUMIRE}}` when it has none: 3 lines, 6 extra dots between lines. Checked on renders, not on a printed label (what the printer does with a 4th line is untested). |
| Offline preview (current row of the print list) | ✅ | [Labels/LabelPreview.cs](../Labels/LabelPreview.cs) (BinaryKits.Zpl.Viewer 1.3.1, off the UI thread, drawn at 2 pixels per dot and scaled down so text stays sharp), [UI/LabelPreviewView.cs](../UI/LabelPreviewView.cs): card under the print list (60/40 split of the right column), scales the label to its space; messages for no template, no row, product gone. Template read from `Templates/template.zpl` until the Settings import exists. The viewer ignores the `^FB` line limit (draws every line) and does not draw `><` as `>`. It pulls `SixLabors.ImageSharp` 3.1.12 (known vulnerabilities in image decoders, build warnings NU1902/NU1903); the viewer does not call it directly, and pinning 3.2.x would make it a direct dependency under the Six Labors Split License. Single-file publish will need `IncludeNativeLibrariesForSelfExtract` (SkiaSharp). |
| Raw print via spooler (USB), one job | ❌ | |
| Printer-offline / spooler error message, queue kept | ❌ | |
| Printer choice in Settings | ✅ | All installed printers, preselects ZD420/Zebra, warns when the saved one is gone. |
| Test print | ❌ | Postponed (open question). |

## 3. SmartBill

| Item | Status | Notes |
|---|---|---|
| `IInventorySource` | ✅ | [Data/IInventorySource.cs](../Data/IInventorySource.cs), implemented by [Data/SmartBillInventory.cs](../Data/SmartBillInventory.cs). |
| V3 client | ✅ | [Data/SmartBillClient.cs](../Data/SmartBillClient.cs): one shared `HttpClient` (gzip), cursor pagination, retry on 429/503 with `Retry-After` ≤ 60 s, daily quota from `X-RateLimit-Daily-*`, V3 errors → `SmartBillError`. Products (no services) and active receipts of the last 90 days. Price with VAT: `Product.LabelPrice`. |
| Settings page (token, CIF) | ✅ | [UI/SettingsView.cs](../UI/SettingsView.cs): inside the main window, validation (CIF = optional RO + 2–10 digits, both or none), masked token with show toggle. Saving syncs only when token or CIF changed. |
| DPAPI secrets | ✅ | [Settings/SettingsStore.cs](../Settings/SettingsStore.cs): `secrets.bin` (DPAPI, `CurrentUser`) + `settings.json`, atomic writes, corrupt files → defaults. |

## 4. Cache and sync

| Item | Status | Notes |
|---|---|---|
| JSON cache per entity, atomic write | ✅ | `Cache/products.json`, `Cache/receipts.json` (`{ syncedAt, items }`) via `AppPaths.WriteAtomicAsync`. A list is replaced only when fully downloaded. |
| Cache first at startup, sync in background, no overlap | ✅ | `MainForm.OnLoad`; progress count in the status bar. |
| Auto sync every 60 min + Reîncarcă / F5 | ✅ | Receipts first, then products. Pauses after 401/403/unknown CIF and while the daily quota is below 10%. |
| "Offline – date din …" on error | ✅ | Invalid JSON from SmartBill also counts as offline. |
| Refresh keeps selection, queue, scroll | ✅ | Catalog (by code + scroll), NIR list (by id), print list (never loses rows). |

## 5. UI shell and infrastructure

| Item | Status | Notes |
|---|---|---|
| Theme, inputs, icons | ✅ | [UI/Theme.cs](../UI/Theme.cs) (colors, fonts, buttons, group panel), [UI/InputFrame.cs](../UI/InputFrame.cs) (40 px input with focus/error border), [UI/Icons.cs](../UI/Icons.cs) (Segoe Fluent Icons, cached, DPI-scaled at creation, not on monitor DPI change). |
| Header / content / status bar | ✅ | Status bar shows sync progress, result and errors. |
| Keyboard | 🟡 | F5 (Reîncarcă), Ctrl+F (search), Ctrl+S (save on the Settings page), Enter / Delete in tables, Esc clears the search, mnemonics on tabs and header buttons. Ctrl+P comes with printing. |
| Logging (daily file in `Logs/`, 30-day retention, no secrets) | ❌ | |
