# Open questions

Anything listed here is NOT decided. Do not implement a guess.

## Settings

- **"Testează conexiunea" (SmartBill)**: no button yet. Needs one read-only SmartBill endpoint (URL + parameters) from the user. Add it to the SmartBill group in `UI/SettingsView.cs` once known.
- **Test print**: postponed by the user (2026-12-14). Open: what the test label contains (fixed ZPL vs. the chosen template with a sample product).

## Labels

- DPI check on template import and handling of the printer-settings block in exported ZPL.
- Offline preview library (BinaryKits.Zpl.Viewer planned, to verify).

## SmartBill

- Endpoints, JSON fields and parameters for products, receipts and final price: to be supplied by the user.
