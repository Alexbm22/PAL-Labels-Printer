# Project status

Derived from the code on branch `feature/settings-page` (2026-12-14). Legend: ✅ done · 🟡 partial · ❌ missing · — not needed.

Summary: minimal UI shell (header, status bar, `Theme`, icon helper) and the in-window Settings page with DPAPI-protected SmartBill credentials. No SmartBill, sync, template or print code yet.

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
| Product grid (virtual mode) | ❌ | `MainForm` content area is empty. |
| Instant search (partial, case/diacritic-insensitive, < 100 ms) | ❌ | |
| Pick a receipt, add all/some of its products | ❌ | SmartBill has the endpoints; details pending. |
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
| `IInventorySource` interface | ❌ | |
| HTTP client (Basic auth, CIF param, 401 message) | ❌ | Endpoints will be supplied by the user. Final price comes from SmartBill. |
| Settings screen (email, token, CIF) | 🟡 | [UI/SettingsView.cs](../UI/SettingsView.cs): page inside the main window (not a dialog), validation (email, CIF = optional RO + 2–10 digits, all-three-or-none), token masked with show toggle. "Testează conexiunea" waits for an endpoint. |
| DPAPI secret storage | ✅ | [Settings/SettingsStore.cs](../Settings/SettingsStore.cs): `secrets.bin` (DPAPI, `CurrentUser`) + plain `settings.json`, atomic writes, corrupt files → defaults. |

## 4. Offline cache and sync

| Item | Status | Notes |
|---|---|---|
| JSON cache per entity, atomic write | ❌ | |
| Show cache at startup, sync in background | ❌ | |
| Auto sync (Settings: default 5 min, min 2 min) + Refresh button | 🟡 | Interval setting done (2–60 min, default 5). Timer and Refresh button missing. |
| No overlapping syncs; "Offline – date din …" status | ❌ | |
| Refresh keeps selection, queue, scroll | ❌ | |

## 5. UI shell (per DESIGN.md)

| Item | Status | Notes |
|---|---|---|
| `Theme` colors class | ✅ | [UI/Theme.cs](../UI/Theme.cs): colors, fonts, primary/secondary/icon buttons, group panel. [UI/InputFrame.cs](../UI/InputFrame.cs): uniform 40px input box with focus/error border. |
| Glyph icon helper (Segoe Fluent Icons) | ✅ | [UI/Icons.cs](../UI/Icons.cs): cached bitmaps, DPI-scaled at creation (not on monitor DPI change). |
| Header / content / status bar layout | ✅ | [UI/MainForm.cs](../UI/MainForm.cs). Status shows "Configurează SmartBill în Setări." when credentials are missing. |
| Keyboard shortcuts, mnemonics | ❌ | |
| Logging (daily file in `Logs/`, 30-day retention, never secrets) | ❌ | |
