# Project status

Derived from the code on branch `feature/settings-http-client` (2026-12-14). Legend: ✅ done · 🟡 partial · ❌ missing · — not needed.

Summary: UI shell (header with Reîncarcă/Setări, status bar, `Theme`, icon helper), the in-window Settings page with DPAPI-protected SmartBill credentials, and the SmartBill V3 client with JSON cache and background sync. Read-only product grid. No search, template or print code yet.

## Project skeleton

| Item | Status | Notes / files |
|---|---|---|
| Solution + project, `net10.0-windows`, WinForms, nullable | ✅ | [PAL Labels Printer.slnx](../PAL%20Labels%20Printer.slnx), [PAL Labels Printer.csproj](../PAL%20Labels%20Printer.csproj) |
| Entry point | ✅ | [Program.cs](../Program.cs): `ApplicationConfiguration.Initialize()` + [UI/MainForm.cs](../UI/MainForm.cs). `ApplicationHighDpiMode` = `PerMonitorV2`. |
| App icon + window title | ✅ | `app.ico` (16–128 px, built from `UI/logo-on-dark.png`) set as `ApplicationIcon`; `MainForm` reuses it via `ExtractAssociatedIcon` for the title bar. The header draws the embedded `UI/logo-on-dark.png`. Title "PAL Labels Printer", also in `AssemblyInfo.cs`. |
| Assembly info | 🟡 | [Properties/AssemblyInfo.cs](../Properties/AssemblyInfo.cs) with `GenerateAssemblyInfo=false`; declares `SupportedOSPlatform("windows6.1")` by hand. A legacy file; csproj properties would do the same job. |
| Leftover template files | 🟡 | [App.config](../App.config) targets .NET Framework 4.7.2 (ignored by .NET 10). `Properties/Settings.*` and `Properties/Resources.*` are empty. `Form1` removed. |
| `desktop.ini` | 🟡 | Untracked, contains an absolute local path. Not in `.gitignore`. |
| NuGet packages | 🟡 | `System.Security.Cryptography.ProtectedData` (DPAPI). |
| Single-file self-contained publish (`win-x64`) | ❌ | Deployment = copy one exe. |
| Test project | — | Not wanted (user decision). |
| Design rules | ✅ | [DESIGN.md](../DESIGN.md), implemented by [UI/Theme.cs](../UI/Theme.cs) and [UI/Icons.cs](../UI/Icons.cs). |

## 1. Product selection

| Item | Status | Notes |
|---|---|---|
| Product grid (virtual mode) | 🟡 | [UI/ProductGrid.cs](../UI/ProductGrid.cs): read-only Cod / Denumire / Preț (`LabelPrice`, `ro-RO`), empty-state text. Refresh keeps row index, not the product. |
| Instant search (partial, case/diacritic-insensitive, < 100 ms) | ❌ | |
| Pick a receipt, add all/some of its products | ❌ | Data ready: `IInventorySource.Receipts` (active, last 90 days, with lines). |
| Print queue (product + editable count 1–100) | ❌ | |
| Label count dialog when adding from catalog | ❌ | |
| Count rules: round up receipt qty, cap 100, merge duplicates (by code) | ❌ | |
| Mark queue rows whose product disappeared after refresh | ❌ | |

## 2. Labels

| Item | Status | Notes |
|---|---|---|
| "Șabloane" screen (import, name, preview, save, rename, replace, delete) | ❌ | |
| Import checks (placeholders, `^BC`+`{{COD}}`, `^PW`/`^LL`, `^GF` text, DPI, add `^CI28`/`^FH`) | ❌ | DPI check and printer-settings block still open. |
| Template storage `%LocalAppData%\PAL Labels Printer\Templates\*.zpl` + `*.json` | ❌ | |
| Fill placeholders with `^FH` escaping | ❌ | |
| Barcode validation (empty, non-ASCII, too long) | ❌ | Long codes: auto-narrow `^BY`, warn if still too wide. |
| Long text wrapping `^FB` | — | Set by the template author in ZebraDesigner. |
| Offline preview (per product + batch) | ❌ | Planned: BinaryKits.Zpl.Viewer, to verify. |
| Raw print via spooler (USB), `^PQ`, single job | ❌ | |
| Printer choice in Settings + test print | 🟡 | Printer choice done (all installed printers, preselects ZD420/Zebra, warns when the saved one is gone). Test print postponed (see OPEN_QUESTIONS). |
| Clear error when printer offline; queue kept | ❌ | |

## 3. SmartBill integration

| Item | Status | Notes |
|---|---|---|
| `IInventorySource` interface | ✅ | [Data/IInventorySource.cs](../Data/IInventorySource.cs), implemented by [Data/SmartBillInventory.cs](../Data/SmartBillInventory.cs). |
| HTTP client (V3, Bearer token, CIF in path) | ✅ | [Data/SmartBillClient.cs](../Data/SmartBillClient.cs): one shared `HttpClient` (gzip), cursor pagination (`limit=100`), retry on 429/503 with `Retry-After` ≤ 60 s, daily quota from `X-RateLimit-Daily-*`, V3 error codes → `SmartBillError`. Products (services excluded) and active receipts of the last 90 days. Label price with VAT: `Product.LabelPrice`. |
| Settings screen (token, CIF) | ✅ | [UI/SettingsView.cs](../UI/SettingsView.cs): page inside the main window (not a dialog), validation (CIF = optional RO + 2–10 digits, both-or-none), token masked with show toggle. Saving starts a sync only when the token or CIF changed. |
| DPAPI secret storage | ✅ | [Settings/SettingsStore.cs](../Settings/SettingsStore.cs): `secrets.bin` (DPAPI, `CurrentUser`) + plain `settings.json`, atomic writes, corrupt files → defaults. |

## 4. Offline cache and sync

| Item | Status | Notes |
|---|---|---|
| JSON cache per entity, atomic write | ✅ | `Cache/products.json`, `Cache/receipts.json` (`{ syncedAt, items }`), via `AppPaths.WriteAtomicAsync`. A list is replaced only when fully downloaded. |
| Show cache at startup, sync in background | ✅ | [UI/MainForm.cs](../UI/MainForm.cs) `OnLoad`; progress count in the status bar. |
| Auto sync (fixed 60 min) + Refresh button | ✅ | WinForms timer (`MainForm.AutoSyncMinutes`), "Reîncarcă" button + F5. Receipts download first, then products. Invalid JSON from SmartBill counts as an "Offline" error. Auto sync pauses after 401/403/unknown CIF and while the daily quota is below 10%. |
| No overlapping syncs; "Offline – date din …" status | ✅ | |
| Refresh keeps selection, queue, scroll | ❌ | No grid or queue yet. |

## 5. UI shell (per DESIGN.md)

| Item | Status | Notes |
|---|---|---|
| `Theme` colors class | ✅ | [UI/Theme.cs](../UI/Theme.cs): colors, fonts, primary/secondary/icon buttons, group panel. [UI/InputFrame.cs](../UI/InputFrame.cs): uniform 40px input box with focus/error border. |
| Glyph icon helper (Segoe Fluent Icons) | ✅ | [UI/Icons.cs](../UI/Icons.cs): cached bitmaps, DPI-scaled at creation (not on monitor DPI change). |
| Header / content / status bar layout | ✅ | [UI/MainForm.cs](../UI/MainForm.cs). Status bar shows sync progress, result and errors (icon + text). |
| Keyboard shortcuts, mnemonics | ❌ | |
| Logging (daily file in `Logs/`, 30-day retention, never secrets) | ❌ | |
