using System.Diagnostics;
using System.Text.Json;
using PAL_Labels_Printer.Logging;
using PAL_Labels_Printer.Settings;

namespace PAL_Labels_Printer.Data;

/// <summary>
/// <see cref="IInventorySource"/> backed by SmartBill API V3, cached as Cache\products.json and Cache\receipts.json.
/// </summary>
internal sealed class SmartBillInventory : IInventorySource
{
    private const int ReceiptDays = 90;

    private static string ProductsPath => Path.Combine(AppPaths.Cache, "products.json");
    private static string ReceiptsPath => Path.Combine(AppPaths.Cache, "receipts.json");

    // Serializes the replacements of Products by a sync and by RefreshProductAsync, which can finish on different threads.
    private readonly Lock productsLock = new();
    private DailyQuota? quota;

    public IReadOnlyList<Product> Products { get; private set; } = [];
    public IReadOnlyList<GoodsReceipt> Receipts { get; private set; } = [];
    public DateTime? SyncedAt { get; private set; }
    public bool IsDailyQuotaLow => quota?.IsLow == true;

    public async Task LoadCacheAsync()
    {
        if (await AppPaths.ReadJsonAsync<CacheFile<Product>>(ProductsPath, SmartBillClient.Json).ConfigureAwait(false)
            is { Items: { } products } productFile)
        {
            Products = products;
            SyncedAt = productFile.SyncedAt;
        }
        if (await AppPaths.ReadJsonAsync<CacheFile<GoodsReceipt>>(ReceiptsPath, SmartBillClient.Json).ConfigureAwait(false)
            is { Items: { } receipts })
            Receipts = receipts;
    }

    public async Task SyncAsync(string token, string cif, IProgress<int>? progress, CancellationToken ct)
    {
        var client = new SmartBillClient(token, cif);
        var watch = Stopwatch.StartNew();
        try
        {
            // Receipts first: a few pages, so a new NIR shows up in seconds instead of after ~180 product pages.
            var from = DateOnly.FromDateTime(DateTime.Today.AddDays(-ReceiptDays));
            var receipts = (await client.GetActiveReceiptsAsync(from, ct).ConfigureAwait(false))
                .Select(r => r with
                {
                    Products = (r.Products ?? [])
                        .Where(line => !line.IsService)
                        .Select(line => line with { Code = line.Code ?? "", Name = line.Name ?? "" })
                        .ToList(),
                })
                .ToList();
            await WriteAsync(ReceiptsPath, new CacheFile<GoodsReceipt>(DateTime.Now, receipts)).ConfigureAwait(false);
            Receipts = receipts;

            // System.Text.Json does not enforce the non-nullable annotations, so missing strings become "".
            var products = (await client.GetProductsAsync(progress, ct).ConfigureAwait(false))
                .Where(p => !p.IsService)
                .Select(p => p with { Code = p.Code ?? "", Name = p.Name ?? "" })
                .ToList();
            var now = DateTime.Now;
            await WriteAsync(ProductsPath, new CacheFile<Product>(now, products)).ConfigureAwait(false);
            lock (productsLock)
                Products = products;
            SyncedAt = now;
        }
        finally
        {
            quota = client.DailyQuota ?? quota;
        }
        Log.Info($"Sync finished in {watch.Elapsed.TotalSeconds:0} s: {Products.Count} products, {Receipts.Count} receipts; {quota}");
    }

    public async Task<Product?> RefreshProductAsync(string token, string cif, Product product, CancellationToken ct)
    {
        var client = new SmartBillClient(token, cif);
        Product? latest;
        try
        {
            latest = await client.GetProductAsync(product.Id, ct).ConfigureAwait(false);
            latest = latest.IsService ? null : latest with { Code = latest.Code ?? "", Name = latest.Name ?? "" };
        }
        catch (SmartBillException e) when (e.Kind == SmartBillError.ProductNotFound)
        {
            latest = null;
        }
        finally
        {
            quota = client.DailyQuota ?? quota;
        }

        if (latest is null)
            Log.Info($"Product {product.Id} (code \"{product.Code}\") is no longer in SmartBill; taken out of the catalog");
        if (latest != product)
        {
            lock (productsLock)
            {
                Products = latest is null
                    ? [.. Products.Where(p => p.Id != product.Id)]
                    : [.. Products.Select(p => p.Id == product.Id ? latest : p)];
            }
        }
        return latest;
    }

    /// <summary>Saves a downloaded list for the next start. A failed write is only logged: this run has the list in memory.</summary>
    private static async Task WriteAsync<T>(string path, CacheFile<T> file)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Cache);
            await AppPaths.WriteAtomicAsync(path, JsonSerializer.SerializeToUtf8Bytes(file, SmartBillClient.Json))
                .ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"{Path.GetFileName(path)} cannot be saved; the next start shows older data until its first sync", e);
        }
    }

    private sealed record CacheFile<T>(DateTime SyncedAt, List<T>? Items);
}
