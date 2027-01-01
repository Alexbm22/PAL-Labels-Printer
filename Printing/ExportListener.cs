using System.Net;
using System.Text;
using System.Text.Json;
using PAL_Labels_Printer.Data;
using PAL_Labels_Printer.Labels;
using PAL_Labels_Printer.Logging;

namespace PAL_Labels_Printer.Printing;

/// <summary>A product as the inventory page of SmartBill shows it; <see cref="Quantity"/> is null when the page has none.</summary>
internal sealed record ExportedProduct(string Code, string Name, decimal? Quantity, decimal Price);

/// <summary>
/// Answers the browser extension (tools/smartbill-barcode-extension) on this computer. A POST request with a product as JSON
/// adds it to the print list; an empty one to /products gets the names and codes of the whole catalog. Windows lets every user
/// listen on localhost, with no administrator rights and no firewall question, and other computers cannot reach it.
/// </summary>
internal static class ExportListener
{
    // The extension has the same address in background.js, panel.js and manifest.json.
    private const string Address = "http://localhost:47391/";
    private const string CatalogPath = "/products";
    private const int MaxBytes = 16 * 1024;

    /// <summary>
    /// Answers requests until <paramref name="ct"/> is cancelled, or not at all when the port is taken (logged).
    /// Call it on the UI thread: <paramref name="add"/> runs there. It returns whether the product was added and the text
    /// the extension shows to the user.
    /// </summary>
    public static async Task RunAsync(
        Func<ExportedProduct, (bool Added, string Text)> add, IInventorySource inventory, CancellationToken ct)
    {
        using var listener = new HttpListener { Prefixes = { Address } };
        try
        {
            listener.Start();
        }
        catch (HttpListenerException e)
        {
            Log.Warning($"{Address} cannot be opened; the browser extension cannot reach the app", e);
            return;
        }
        using var stop = ct.Register(listener.Stop);
        while (true)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception e) when (ct.IsCancellationRequested && e is HttpListenerException or ObjectDisposedException)
            {
                return;
            }
            Handle(context, add, inventory);
        }
    }

    /// <summary>
    /// Answers one request. It is async void, like an event handler, so that an unexpected error is reported by Program.Main
    /// and does not end the loop in <see cref="RunAsync"/>.
    /// </summary>
    private static async void Handle(
        HttpListenerContext context, Func<ExportedProduct, (bool Added, string Text)> add, IInventorySource inventory)
    {
        try
        {
            var (status, text) = await AnswerAsync(context.Request, add, inventory);
            Send(context.Response, status, text);
        }
        catch (Exception e) when (e is HttpListenerException or IOException)
        {
            Log.Warning("The connection with the browser extension was lost", e);
        }
        catch
        {
            // The product may already be in the print list.
            Send(context.Response, HttpStatusCode.InternalServerError,
                "PAL Labels Printer a întâmpinat o eroare. Verifică lista de printare înainte să încerci din nou.");
            throw;
        }
    }

    private static void Send(HttpListenerResponse response, HttpStatusCode status, string text)
    {
        response.StatusCode = (int)status;
        response.ContentType = "text/plain; charset=utf-8";
        response.Close(Encoding.UTF8.GetBytes(text), willBlock: false);
    }

    private static async Task<(HttpStatusCode Status, string Text)> AnswerAsync(
        HttpListenerRequest request, Func<ExportedProduct, (bool Added, string Text)> add, IInventorySource inventory)
    {
        // The browser writes Origin itself, so no web page can pass for an extension.
        if (request.HttpMethod != "POST" || request.Headers["Origin"]?.StartsWith("chrome-extension://", StringComparison.Ordinal) != true)
            return (HttpStatusCode.Forbidden, "");
        if (request.Url?.AbsolutePath == CatalogPath)
            return inventory.SyncedAt is null
                ? (HttpStatusCode.Conflict, "PAL Labels Printer nu are încă produsele din SmartBill. Așteaptă să se termine " +
                                             "sincronizarea, apoi caută din nou.")
                : (HttpStatusCode.OK, CatalogJson(inventory));
        const string invalid = "Aplicația nu a înțeles datele primite. Folosește aceeași versiune pentru extensie și aplicație.";
        try
        {
            // System.Text.Json does not enforce the non-nullable annotations.
            if (request.ContentLength64 is > 0 and <= MaxBytes
                && await JsonSerializer.DeserializeAsync<ExportedProduct>(request.InputStream, JsonSerializerOptions.Web)
                    is { Code: not null, Name.Length: > 0, Price: > 0 } product)
            {
                var (added, text) = add(product);
                return (added ? HttpStatusCode.OK : HttpStatusCode.Conflict, text);
            }
            Log.Warning("The browser extension sent a product with missing values");
        }
        catch (JsonException e)
        {
            Log.Warning("The browser extension sent invalid JSON", e);
        }
        return (HttpStatusCode.BadRequest, invalid);
    }

    /// <summary>The name and the codes of every product; the last code is its Cod de bare.</summary>
    private static string CatalogJson(IInventorySource inventory) => JsonSerializer.Serialize(
        new
        {
            inventory.SyncedAt,
            Products = inventory.Products.Select(p => new { p.Name, Codes = LabelTemplate.CodeParts(p.Code) }),
        },
        JsonSerializerOptions.Web);
}
