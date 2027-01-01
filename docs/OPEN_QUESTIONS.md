# Open questions

Anything listed here is NOT decided. Do not implement a guess.

## Settings

- **"Testează conexiunea" (SmartBill)**: possibly not needed. Saving new credentials already starts a sync, and the status bar shows the result (success, "Autentificare eșuată", unknown CIF).
- **Test print**: postponed by the user (2026-12-14). Open: what the test label contains (fixed ZPL vs. the chosen template with a sample product).

## Labels

- **Barcodes of 14–31 characters** print at `^BY1` (0,125 mm bars) to fit 50 mm. Not tried with the shop scanner. If they do not scan: accept it, or a larger label / shorter codes.

- **Preview vs. a real ZD420 print**: the preview is matched to Labelary, not to a printed label. To check on paper: font 0 prints '-' as a long dash with space around it (as Labelary does; the preview and `FitText` assume it), and the imported template's `^A@N,23,22,TT0003M_` code text prints in Swiss 721 (preview: Arial). If the printer has no Swiss 721, that text prints in another font. `FitCode` measures every font with font 0 widths, so a Swiss 721 code text, about 15% wider, can still run off the label.

## SmartBill

- **CIF with "RO" prefix**: Settings accept `RO12345678` and `12345678`. Not verified whether the V3 path accepts the prefix; a wrong form shows "CIF-ul nu a fost găsit în SmartBill".
- **Latest data when adding a NIR**: a product added from the catalog is reloaded from SmartBill first; the lines added with "Adaugă în listă" are not (they print with the catalog data of the last sync, at most ~1 h old). Reloading them would cost one request per line (receipt lines carry only code and name, so the id comes from the catalog) and a wait of seconds for a large NIR.
- **Products with `currency` other than RON**: `LabelPrice` is in that currency, but the label shows "lei". Not handled yet.

## Browser extension

- **Net prices**: not seen signed in, at Kramp or at Granit. To check with the shop's accounts: a price appears and it is the one on the supplier's page; for Kramp also whether it is without VAT.
- **Purchase price where S2S has none**: Net articol / 1.25, as asked, is 20% under the net price, but it was also described as 25% under it (Net articol × 0.75). To confirm which one is meant.
- **Inventory line in the shop's account**: seen there only with no product chosen; the rest was tested on a local page. To check there: the row of the file is over the fields, both prices appear and Adauga accepts them, and a product that is already in stock shows only the row.
- **VAT in the inventory's Pret vanzare**: printed as shown, so it is taken as including VAT, like every price in the catalog (18,114 of 18,114). Not confirmed by the shop.
- **SmartBill's real forms**: only the NIR line was seen signed in (2026-12-23), and there both fields appear. To check, without saving: Cod produs and Cod de bare both appear in "Adaugare produs" and "Modificare date produs", and an invoice shows Cod produs with Cod de bare under the line (if Cod de bare opens above Cod instead, the line was not recognized). Also to check there: a product scanned into Cod produs is found as before. In a field that is not recognized, Alt+B shows its id and name.
- **Search inside codes**: not confirmed that the search finds a barcode inside a longer code. If it does not, "Niciun alt produs găsit cu acest cod" proves nothing, and two computers whose numbers meet would give the same barcodes. To check: the barcode of an existing product, typed in Cod de bare of "Adaugare produs", must say "există deja".
- **Products that are imported** (Excel, e-Factura) do not pass through these forms, so they get no barcode. The label app does not warn about a missing barcode or one that two products share.
