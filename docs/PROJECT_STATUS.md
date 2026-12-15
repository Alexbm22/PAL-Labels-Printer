# Project status

Checked against the code on branch `feature/main-page-ui` (2026-12-15). Legend: ✅ done · 🟡 partial · ❌ missing · — not needed.

**Done:** UI shell, Settings page (DPAPI credentials, printer choice), SmartBill V3 client with JSON cache and background sync, main page (catalog search, NIR import, saved print list).
**Not started:** templates, ZPL fill, preview, printing, logging, single-file publish.

## Next, in order

1. Templates: import + checks, storage, "Șabloane" screen.
2. ZPL fill (`^FH` escaping, `^CI28`, `^PQ`, barcode rules).
3. Raw print to the spooler (one job), clear the list after success, Ctrl+P.
4. Offline preview.
5. Logging.
6. Single-file self-contained publish; remove the leftover template files.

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
| "Șabloane" screen (import, name, preview, rename, replace, delete) | ❌ | |
| Import checks (placeholders, `^BC`+`{{COD}}`, `^PW`/`^LL`, `^GF` text) | ❌ | DPI check and printer-settings block are open questions. |
| Template storage `Templates\*.zpl` + `*.json` | ❌ | |
| Fill placeholders (`^FH` escaping, `^CI28`, `^PQ`) | ❌ | |
| Barcode rules (empty / non-ASCII confirm, auto-narrow `^BY`, too-wide warning) | ❌ | |
| Text wrapping `^FB` | — | Set by the template author. |
| Offline preview (per product + batch) | ❌ | Library is an open question. |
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
