# Open questions

Anything listed here is NOT decided. Do not implement a guess.

## Settings

- **"Testează conexiunea" (SmartBill)**: possibly not needed. Saving new credentials already starts a sync, and the status bar shows the result (success, "Autentificare eșuată", unknown CIF).
- **Test print**: postponed by the user (2026-12-14). Open: what the test label contains (fixed ZPL vs. the chosen template with a sample product).

## Labels

- **Product name longer than 3 lines**: the preview draws every line; the printer (per the `^FB` docs) prints the extra text over the 3rd line. Not seen on a printed label yet. Options: accept it, or the app shortens the name with "…".

## SmartBill

- **CIF with "RO" prefix**: Settings accept `RO12345678` and `12345678`. Not verified whether the V3 path accepts the prefix; a wrong form shows "CIF-ul nu a fost găsit în SmartBill".
- **Products with `currency` other than RON**: `LabelPrice` is in that currency, but the label shows "lei". Not handled yet.
