# Project status

Derived from the code on branch `feature/app-icon-title` (2026-12-12). Legend: ✅ done · 🟡 partial · ❌ missing · — not needed.

Summary: the repo is the default Visual Studio WinForms template plus an app icon and window title. No feature code exists yet.

## Project skeleton

| Item | Status | Notes / files |
|---|---|---|
| Solution + project, `net10.0-windows`, WinForms, nullable | ✅ | [PAL Labels Printer.slnx](../PAL%20Labels%20Printer.slnx), [PAL Labels Printer.csproj](../PAL%20Labels%20Printer.csproj) |
| Entry point | ✅ | [Program.cs](../Program.cs): `ApplicationConfiguration.Initialize()` + `Form1` |
| App icon + window title | 🟡 | `app.ico` set as `ApplicationIcon`; [Form1.cs](../Form1.cs) reuses it via `ExtractAssociatedIcon`; title "Pal Labels Printer" in [Form1.Designer.cs](../Form1.Designer.cs). Uncommitted. Must change to "PAL Labels Printer" (decided), also in `AssemblyInfo.cs`. |
| Assembly info | 🟡 | [Properties/AssemblyInfo.cs](../Properties/AssemblyInfo.cs) with `GenerateAssemblyInfo=false`. A legacy file; csproj properties would do the same job. |
| Leftover template files | 🟡 | [App.config](../App.config) targets .NET Framework 4.7.2 (ignored by .NET 10). `Properties/Settings.*`, `Properties/Resources.*`, and `Form1.resx` are empty. |
| `desktop.ini` | 🟡 | Untracked, contains an absolute local path. Not in `.gitignore`. |
| NuGet packages | ❌ | None referenced. |
| Single-file self-contained publish (`win-x64`) | ❌ | Deployment = copy one exe. |
| Test project | — | Not wanted (user decision). |
| Design rules | ✅ | [DESIGN.md](../DESIGN.md) (docs only; no `Theme` class or icon helper in code yet). |

## 1. Product selection

| Item | Status | Notes |
|---|---|---|
| Product grid (virtual mode) | ❌ | `Form1` is empty (800×450, no controls). |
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
| Printer choice in Settings + test print | ❌ | |
| Clear error when printer offline; queue kept | ❌ | |

## 3. SmartBill integration

| Item | Status | Notes |
|---|---|---|
| `IInventorySource` interface | ❌ | |
| HTTP client (Basic auth, CIF param, 401 message) | ❌ | Endpoints will be supplied by the user. Final price comes from SmartBill. |
| Settings screen (email, token, CIF) | ❌ | |
| DPAPI secret storage | ❌ | |

## 4. Offline cache and sync

| Item | Status | Notes |
|---|---|---|
| JSON cache per entity, atomic write | ❌ | |
| Show cache at startup, sync in background | ❌ | |
| Auto sync (Settings: default 5 min, min 2 min) + Refresh button | ❌ | |
| No overlapping syncs; "Offline – date din …" status | ❌ | |
| Refresh keeps selection, queue, scroll | ❌ | |

## 5. UI shell (per DESIGN.md)

| Item | Status | Notes |
|---|---|---|
| `Theme` colors class | ❌ | |
| Glyph icon helper (Segoe Fluent Icons) | ❌ | |
| Header / content / status bar layout | ❌ | |
| Keyboard shortcuts, mnemonics | ❌ | |
| Logging (daily file in `Logs/`, 30-day retention, never secrets) | ❌ | |
