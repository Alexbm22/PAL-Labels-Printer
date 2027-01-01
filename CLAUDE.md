# Rules

- NEVER commit or push to `main`. Use a feature branch.
- NEVER add yourself to commits: no `Co-Authored-By`, signatures, or "Generated with" lines.
- English only: code, comments, commit messages, docs.
- Comments/doc comments describe what the code does, for a developer reading it. NEVER narrate agent intent, session context, or fix history ("fixed X", "per request", "now uses Y"); put that in the commit message.
- UI/UX work: read and follow `DESIGN.md`. All user-facing text is Romanian.
- Every element a click acts on (buttons, tabs, dropdowns, spinner arrows, clickable table rows) shows the hand cursor (`Cursors.Hand`) on hover. Text inputs keep the I-beam.
- The app must be flexible for any screen size: layouts resize and stay usable on small and large screens and at any DPI scaling (use anchors/docking/layout panels, no fixed-size positioning).

# Project

"PAL Labels Printer": internal desktop app for one shop (Piese Agro Line). It prints 50×40 mm labels on a Zebra ZD420 (203 dpi, ZPL, USB) for products read from SmartBill. Users are non-technical. ~18,000 products.
Stack: C#, WinForms, `net10.0-windows`, single project, nullable enabled. No test project.

- Status of each module: `docs/PROJECT_STATUS.md`. Unresolved points: `docs/OPEN_QUESTIONS.md`. Update both when you finish or decide something.
- What each log entry means and what to do about it: `docs/LOGGING.md`. Update it when you add a `Log.Warning` or `Log.Error`.
- Anything still in `docs/OPEN_QUESTIONS.md` is NOT decided. Do not implement a guess; ask, or isolate it behind one obvious constant/method.

# Architecture

- Keep it simple: plain classes, `async`/`await`, constructor parameters. NO DI containers, MediatR, repositories-over-repositories, or layers that solve no real problem.
- Folders (namespaces follow them): `Data/` (SmartBill client, JSON cache, `IInventorySource`), `Labels/` (template import, ZPL fill, preview), `Logging/` (the daily log), `Printing/` (print list, raw spooler print, products from the browser extension), `Settings/` (settings + encrypted secrets), `UI/` (forms, `Theme`, icon helper).
- UI talks to data only through `IInventorySource`. No SmartBill types or HTTP in forms.
- Keep pure logic (ZPL fill/escaping, template import checks, search normalization, queue rules) in UI-free classes.
- One shared `HttpClient` instance.
- Deployment: copy one exe to the shop PC. Publish self-contained, single-file, `win-x64`. No installer.
- All writable data lives in `%LocalAppData%\PAL Labels Printer\`: `Templates/`, `Cache/`, `Logs/`, settings. Never write next to the exe.

# SmartBill

- Read-only. Never call write endpoints.
- Do NOT invent endpoints, JSON fields, or parameters. Source of truth: the official spec `https://api.smartbill.ro/smartbill-api-spec.yaml`.
- API V3 only: `https://ws.smartbill.ro/SBORO/api/v3/companies/{cif}/…`, header `Authorization: Bearer <token>` (token from SmartBill Cloud → Integrări). No email.
- Endpoints used: `GET products` (whole catalog), `GET products/{id}` (one product by its `prod_…` id, before it is added from the catalog) and `GET goods-receipts?status=active&dateFrom=` (last 90 days; each receipt includes its lines). Cursor pagination: `limit=100`, `after=<last id>`, stop when `pagination.next` is null.
- Rate limits (V3): 60 reads / 10 s and 50,000 requests/day per user + company, shared with other integrations. On 429/503 wait `Retry-After`. Auto sync stops while `X-RateLimit-Daily-Remaining` < 10% of the daily limit.
- Token and CIF are entered in Settings and stored only with DPAPI (`ProtectedData`, `DataProtectionScope.CurrentUser`; the shop PC uses one Windows account). Never in code, repo, logs, exception messages, or plain-text config.
- HTTP 401 → show "Autentificare eșuată – verifică Setările".
- HTTP 401 / 403 / unknown CIF stop auto sync until Settings are saved or a manual sync succeeds (no retry with the same token).
- Catalog = all products, including zero stock; services (`isService`) excluded. A product is identified by its **code**.
- Price: `Product.LabelPrice` is the only VAT computation: `price` when `isVatIncluded`, else `price × (1 + vatPercentage/100)` rounded to 2 decimals (away from zero). Format it as `123,45 lei` (`ro-RO`). A price from an inventory is printed as SmartBill's page shows it.

# Sync and performance

- UI thread never blocks: all I/O is async. Startup shows cached data first, sync runs in the background; syncs never overlap.
- Auto sync runs every 60 min, fixed (not a setting): a full sync is ~190 requests, so hourly uses <10% of the shared daily limit. Receipts are downloaded before products. There is also a Refresh button.
- Cache: one JSON file per entity, atomic write (`.tmp` + `File.Replace`). On sync error keep old data and show "Offline – date din {dd.MM.yyyy HH:mm}". A cache file that cannot be written is only logged: the downloaded data is used anyway.
- Refresh keeps selection, print queue, and scroll position. A queued product missing after refresh is marked, never removed automatically.
- Large grids use `DataGridView.VirtualMode`. Search over the whole catalog < 100 ms per keystroke: partial, case-insensitive, diacritic-insensitive; precompute normalized keys. An exact Cod produs or Cod de bare comes first.
- Logs (`Logging/Log`): one file per day in `Logs/`, in English, for the maintainer, written off the UI thread, at most 5 MB. Delete files older than 30 days at startup. Never log secrets: no token, CIF or request URL (`Log.Hide` masks the first two as a safety net).
- The shop sends the log: Setări, card "Jurnal de erori", Deschide folderul (Explorer with today's file selected). Nothing is sent automatically.

# Errors

- No `catch` without a trace: an expected error (internet, SmartBill, printer, disk) goes to `Log.Warning` with its exception, unless it is rethrown or is a normal case (file not saved yet, window closing).
- Unexpected errors are not caught locally: `Program.Main` logs them with the stack trace. On the UI thread the app stays open and shows an in-app dialog; anywhere else the process ends, after a system message box and the log folder.
- A saved file that is damaged or cannot be read counts as missing and is logged (`AppPaths.ReadJsonAsync`). For `queue.json` a dialog also tells the user that the list is lost.

# Print queue

- Main page: two columns. Left: the sources, tabs Produse / NIR-uri. Right: the print list (Printează next to Golește lista) and the label preview under it.
- The app shows the product code as two fields, split exactly as on the label: Cod produs (`LabelTemplate.CodeText`) and Cod de bare (`LabelTemplate.BarcodeValue`: always the last part, also when it is not a valid barcode; a one-part code is shown in both). Two columns in the catalog and the NIR lines, one column with two lines in the print list. The whole code stays the identity of the product.
- Labels per product: 0 to 100 (hard limit, `NumericUpDown`). No other confirmation for large counts. A row with 0 labels is marked and not printed.
- From the catalog: a click or Enter on a product first reloads it from SmartBill (`GET products/{id}`, at most 5 s, sent at once: syncs are throttled to 50 requests per 10 s so these keep 10 of the 60; the new data replaces it in the catalog in memory), then opens the in-app label dialog (1–100, default 1). If SmartBill does not answer, fails, or auto sync is paused by a 401/403/unknown CIF, the cached product is used and the status bar shows the error. A product SmartBill no longer has (404 `product_not_found`, or now a service) is taken out of the catalog and not added. In the list, each row has an edit button (or Enter) that opens the same dialog to change the count (0–100) or remove the row, and a delete button (or Delete). A click elsewhere on a list row only selects it.
- From a receipt: the user picks the NIR, sees its lines, then "Adaugă în listă" adds all of them. Count = received quantity rounded up to a whole number, capped at 100; a missing, zero or negative quantity (a return) gives 0. A NIR already in the list is added again with no confirmation (its counts add up); the NIR list only marks it "În listă".
- From an inventory in SmartBill: the browser extension (`tools/smartbill-barcode-extension/labels.js`) puts a button on every row of the inventory table. A click sends the name, code and Cantitate faptică of that row and its Pret vanzare to `Printing/ExportListener` (`http://localhost:47391/`: same PC only, no admin rights, only requests from a browser extension). The number of labels follows the rule for receipts. The label has the name and price of the inventory, also when the catalog has others or does not have the product (`QueueItem.Price`); they apply to the whole list row and stay until it is removed. SmartBill shows that price only in the window of the row's pencil (Modificare produs), so the extension opens the window, reads it and closes it with X; it never presses Modifica produs. A row with no price there is refused, never printed with the catalog price. The app must be open; it refuses while it prints or while a dialog is open.
- Adding a product already in the queue adds to its count (max 100). It never creates a new row. A product without a code is identified by its name.
- Removing a row and clearing the list always ask for confirmation.
- The list and the NIRs added to it are saved to `queue.json` after every change and restored at startup.
- After a successful print the whole list is cleared automatically, including rows that were not printed (0 labels, product gone from SmartBill). "Successful" means the Windows spooler accepted the job.

# Product codes in the browser extension

- The extension's side panel (`tools/smartbill-barcode-extension/panel.js`): type or scan any code of a product and it shows the products that have it, all their codes, and what Kramp and Granit have for each code.
- A code matches a whole part of the product code, case-insensitive. All parts of every matching product are listed, once each. "Exclude codul de bare" (on by default, remembered) leaves out the last part, unless it is the only one. A code that no product has is listed alone.
- The products come from the app (`POST http://localhost:47391/products`: name and codes, split by `LabelTemplate.CodeParts`), never from SmartBill with a token in the browser. The panel keeps a copy, so it works while the app is closed, and takes them again at every search.
- Suppliers (`suppliers.js` describes the shared form; the panel shows any supplier in `SUPPLIERS`): the search of the site itself (undocumented), with the browser's sign-in there; the extension never asks for a password. Searches start only from the user, one code after the other at each supplier, at most 10 codes, and an answer with prices is kept 10 minutes. The first refusal (HTTP error, unreadable answer) stops the search at that supplier: never retry, get around a block or a CAPTCHA, or hide that the request comes from an extension.
- Kramp (`kramp.js`): one request per code. Shown: name, brand, number, picture, net price (signed in only), EAN, original number, replaced numbers, alternatives.
- Granit (`granit.js`): the search page per code, then one request for the prices of its products, only when signed in. Shown: name, number, picture, net price in EUR without VAT, original code; the EAN is on the page of each product, which is asked for only by its button "Arată codul EAN".
- The products found by the most codes come first: Granit gives unrelated products for a code it does not have.
- A code with more than one page of results (`SKF`, `20L`; 30 at Kramp, 12 at Granit) shows only the products with exactly that code, and a link to the supplier's results.

# Settings of the browser extension

- The side panel has a second view, Setări (`tools/smartbill-barcode-extension/settings.js`), opened with the button at its top. Înapoi shows the search as it was left.
- "Fișier pentru inventare": one Excel (`.xlsx`) or CSV file with the columns of S2S's article list (`COLUMNS` in `articles.js`), found by their titles in the first row, in any order; other columns (Nr.) are ignored. It is used on the line that adds a product to an inventory (below).
- "Folosește lista pe pagina de inventar" (on by default, kept as `fillInventory`): when it is off, the extension shows and fills nothing from the file on that page, and does not warn that the file is missing. The file stays attached. Open pages follow a change at once, and the prices that the extension has written on the line are taken out.
- The file is read in the browser, without a library, and sent nowhere. Its articles are kept in `chrome.storage.local` (`articles`, `articlesFile`), which the content scripts can read too. A new file replaces the one before.
- A file is refused whole, with the reason, and the one before stays, when: a column is missing, an article has no code, a number cannot be read, or Excel has shortened a code (`2,8E+12`). Nothing is skipped or guessed without telling the user.
- CSV: separated by `,`, `;` or tab, in UTF-8 or windows-1252. The decimal sign is found from the numbers of the file, so `1.234,50` and `1,234.50` are both read.

# Inventory line in the browser extension

- `tools/smartbill-barcode-extension/inventory.js`, on SmartBill's inventory page, for the product chosen on the line that adds one. All values are from the file attached in Setări:
  - over the fields: the row of the product in the file, all its columns with their titles, so that the user can check the values. Numbers have a decimal comma and no sign for thousands;
  - under Cantitate faptica: that the purchase price is calculated, when it is. The S2S stock is only in the row;
  - Pret achizitie (fara TVA) = Val. inventar; when that is 0 or missing, Net articol / 1.25 (`NO_PURCHASE_PRICE_DIVISOR`), with at most 4 decimals;
  - Pret vanzare (cu TVA) = Brut articol, also over a price that SmartBill has put there.
- The extension only fills the two fields. The user writes the quantity and presses Adauga. The prices are written once for each chosen product, and only in fields that SmartBill shows: it asks for no price when the product is already in stock or on the inventory. A price typed by the user stays while the article is the same, also when the code changes (a barcode is added to it).
- SmartBill empties the line when a product is chosen from its list, even the same one again, but keeps the prices when another code is typed over the first. Then the extension takes out those it wrote for the product before.
- An article is a product's only when all the codes before the barcode are the same (the barcode decides between several such articles), or when the barcode is the same and the product still has all the codes of the article. The same barcode or some of the codes alone is not enough: in the real data that is often another product.
- Warnings, never a guessed price: over the fields when no file is attached; under the quantity when the product is not in the file, has no price in it, or has another barcode there.
- The row and the messages take room in the page only while they are shown. With a file attached and no product chosen there is nothing to show, so the page has no extra space; when a product is chosen, the fields move down by the height of its row.

# Labels / ZPL

- `.nlbl` files are never read. Templates are ZPL exported from ZebraDesigner 3 ("Print to File", `.prn`/`.zpl`), stored as `Templates\template.zpl` (the export as imported) + `template.json` metadata (file name, import date, size, DPI).
- One template, imported in Settings (card "Șablon etichetă", Deschide fișier → `.prn`/`.zpl`). A new import replaces it; it is written to disk only by Salvează. Files without `^XA` (e.g. `.nlbl`) or over 5 MB are refused. One template for the whole queue batch.
- The printer-settings block ZebraDesigner writes before the label format is sent once per print job, without its `^JU` commands (`^JUS` would save permanently; `^JUF`/`^JUN` restore defaults).
- Placeholders: `{{DENUMIRE}}`, `{{COD}}`, `{{PRET}}`. No unit of measure on the label.
- The template author sets fonts and positions in ZebraDesigner. ZebraDesigner 3 exports a left-aligned text with no `^FB`, so the app adds `^FB` to the `{{DENUMIRE}}` field when it has none: from its x to the same margin on the right, `LabelTemplate.NameLines` (2) lines, `NameLineSpacing` (6) extra dots between them; with `^FT` the y moves down so the first line stays where the author put it. A longer name is cut after its last whole word that fits the 2 lines (`LabelTemplate.FitText`, font 0 widths in `Font0Widths`), so it never runs into the fields below: the printer would print the extra text over the 2nd line. Any other `^FB` from the template (e.g. a centered price) is kept.
- Label text has no diacritics (ș→s, ț→t, ă/â→a, î→i): the printer font has no ș ț.
- Preview: offline with BinaryKits.Zpl.Viewer (`Labels/LabelPreview`), drawn from the same filled ZPL that is printed. Font 0 is drawn with the embedded `Labels/font0-preview.otf` (built by `tools/make_preview_font.py` from TeX Gyre Heros Cn Bold with the widths of `Font0Widths` and the cap height of font 0, '-' as a long dash), so line widths and wrapping match the printer; letter shapes only approximate it. `^A@` printer TrueType fonts (Swiss 721, `TT0003M_`) are drawn with Arial. A centered font 0 `^FB` line is moved left by half a space, as the printer centers it. Reference for all of this: the Labelary emulator.
- Import warns (does not reject) on: unknown placeholders, no placeholders, no `^BC` field with `{{COD}}`, `^PW`/`^LL` ≠ 400×320, text exported as graphics (`^GF` with no matching placeholder).
- Barcode: Code128 `^BC` with `^FD{{COD}}`, rendered by the printer. The app never draws barcodes. The barcode holds only the last part of the product code when the code has several parts separated by spaces or commas (`cod1 cod2 cod3` or `cod1,cod2,cod3` → `cod3`, `LabelTemplate.BarcodeValue`); a `{{COD}}` text field holds every part but the last (`cod1 cod2 cod3` → `cod1 cod2`, `cod1,cod2, cod3 cod4` → `cod1,cod2,cod3`: separators that hold a comma become one comma, others one space; a one-part code is printed whole, `LabelTemplate.CodeText`; a text wider than one line from its x to the same margin on the right is cut, `LabelTemplate.FitCode`), and the empty / non-ASCII checks apply to the barcode part. Codes are at most 40 chars. If a code does not fit the label width at the template's `^BY` module width, use the widest width that fits (down to `^BY1`). If it still does not fit, the queue row shows a warning; printing stays allowed.
- The barcode is centered on the label width for each product: the app rewrites the x of the barcode's `^FT`/`^FO` to `(^PW − width) / 2`, width = `(11 × chars + 35) × module width` (Code 128 subset B, as ZebraDesigner exports it: `^FD>:{{COD}}`). ZebraDesigner's own centering only fits the placeholder's length.
- A product with an empty or non-ASCII code is marked in the queue and is not printed until the user confirms it: Printează asks once for all such products. A confirmed product prints with no barcode (the `^BC` field is removed).
- Fill values with `^FH` hex escaping. Escape `^`, `~`, and the `^FH` indicator character (default `_`) too. Ensure `^CI28`.
- Quantity per product via `^PQ` (replace any existing `^PQ`). The whole queue is one spooler job, sent as raw bytes to the Windows printer (USB).
- Before sending, the app reads the printer state from Windows (`Printing/RawPrinter.IsOffline`): offline, paused, in error or not available → message, nothing sent. Windows only knows the USB connection: paper or ribbon out is not detected.
- Print errors (offline, spooler) → clear Romanian message; the queue is kept.

# Out of scope (v1)

Writing to SmartBill, multiple companies/shops, an in-app label editor, unit of measure on labels.
