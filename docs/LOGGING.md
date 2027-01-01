# Reading the log

For whoever maintains the app: how to get the log from the shop, how to read it, and where to start for each problem.

## Getting the file

In the app: Setări → Jurnal de erori → Deschide folderul. Windows Explorer opens with today's file selected, and the shop sends it (WhatsApp, e-mail). For an older problem, the file of that day: `log-yyyy-MM-dd.txt`.

The files are in `%LocalAppData%\PAL Labels Printer\Logs\`, one per day, kept 30 days, at most 5 MB each. They hold no SmartBill token and no CIF (`***` is written instead), but they do hold product codes and names, the printer name and the Windows user name (in file paths).

## Reading an entry

    2026-12-22 14:03:11 WARN  Automatic sync failed: HttpRequestException NameResolutionError: No such host is known. (ws.smartbill.ro:443) <- SocketException 11001: No such host is known.

Date and time of the PC, level, what happened, then the cause as `type code: message`. After `<-` comes the error that caused it. Windows writes some messages in its own language; the codes are the same everywhere.

| Level | Meaning | Where to look |
|---|---|---|
| `INFO` | What the app did, and every error dialog the user saw (`Shown to the user: …`, in Romanian) | The steps before a problem |
| `WARN` | A problem the app expects and handles | Outside the code: internet, SmartBill, printer, disk |
| `ERROR` | An error the code did not expect, with its stack trace (file and line) | The code: probably a bug |

Start at the time the shop gives and look for the nearest `WARN` or `ERROR`. The `Started` line above it has the app version; the part after `+` is the git commit it was built from.

## What to do

| In the log | Usual cause | First step |
|---|---|---|
| `HttpRequestException NameResolutionError` or `ConnectionError` | No internet, or a firewall | Open a web page on that PC |
| `HttpRequestException SecureConnectionError` | Wrong date on the PC, or an antivirus or proxy that opens HTTPS traffic | Check the Windows date and time |
| `HttpRequestException ResponseEnded`, `TaskCanceledException` | The connection dropped, or no answer in time (30 s; 5 s for one product) | Slow or unstable internet; if it goes on, SmartBill |
| `HTTP 401` | The token is wrong or was replaced | Generate a new one in SmartBill Cloud → Integrări, enter it in Setări |
| `HTTP 403` | The API user has no rights, or the subscription does not include the API | SmartBill: rights for Produse, Recepții, Furnizori |
| `HTTP 404 … company_not_found` | Wrong CIF | Setări |
| `HTTP 429`, `Automatic sync skipped: the daily SmartBill request limit…` | Too many requests; the limit is shared with the company's other integrations | `DailyQuota` in the last `Sync finished` line; look for another integration |
| `HTTP 500` to `504` | SmartBill has a problem | Wait, then ask SmartBill support |
| `invalid JSON at $` | A maintenance or proxy page instead of data | As for `HTTP 500` |
| `invalid JSON at $.items[3].price` (a field) | SmartBill changed that field | Compare the official spec with `Data/Models.cs` |
| `Print not started`, after `Printer "…": …` | The state on that line: `Paused`, `Offline`, `Error`, `NotAvailable`, `works offline` | Printer switched on, USB cable; Windows: printer queue → not paused, not "Use printer offline" |
| `Print failed: Win32Exception 1801` | The printer was removed or renamed in Windows | Choose it again in Setări |
| `Print failed: Win32Exception 1722` | The Print Spooler service is stopped | Restart the service or the PC |
| `Print failed` with another code | The spooler call before the message says which step failed (`StartDocPrinter`, `WritePrinter`…) | Print a test page from Windows |
| `Printed: …` but no labels came out | Windows took the job; it does not see paper or ribbon problems over USB | The printer's lights, the Windows print queue |
| `… is damaged or cannot be read` | `'0x00' is an invalid start of a value`: a power cut while the file was being written. `IOException 0x80070020`: another program had it open | Nothing for the data from SmartBill: the next sync replaces it. For `settings.json` and `template.zpl`: set them again in Setări |
| `http://localhost:47391/ cannot be opened` | Another program uses that port, or the app is open in another Windows session on the same PC | Close the app in the other session, then restart it here. Everything works but the label button in SmartBill and new products in the extension's panel |
| `The browser extension sent …` | The extension and the app are of different versions | Copy the exe and the extension folder again, both from the same version |
| `The connection with the browser extension was lost` | The SmartBill page or the browser was closed during a click | Nothing |
| `secrets.bin cannot be read` | Saved by another Windows account, or damaged | Enter the token and the CIF again in Setări |
| `cannot be saved`, `Settings not saved` | `0x80070070`: disk full. `0x80070020`: file open in another program. `UnauthorizedAccessException`: no rights on the folder | Free disk space; the antivirus |
| `The label preview … cannot be drawn` | The preview library cannot draw this template; printing is not affected | Check the template in ZebraDesigner |
| `Unexpected error`, `Fatal error, the app closes`, `Error in a background task` | A bug | The first line of the stack trace that is in this project |
| `Started` with no `Closed` before it | The app was killed, the PC lost power, or a crash in native code left no time to log | Windows Event Viewer → Application, sources `.NET Runtime` and `Application Error` |

## Adding entries

- `Log.Info`: a step worth knowing later (not every click).
- `Log.Warning(what failed and what the app does instead, exception)`: in every `catch` of an expected error.
- `Log.Error(what, exception)`: only for errors nobody expected; it writes the stack trace.
- English, no token, no CIF, no request address (the CIF is in it). `Log.Hide` masks the first two, as a safety net.
