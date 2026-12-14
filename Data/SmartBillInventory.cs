using System.Text.Json;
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

    private DailyQuota? quota;

    public IReadOnlyList<Product> Products { get; private set; } = [];
    public IReadOnlyList<GoodsReceipt> Receipts { get; private set; } = [];
    public DateTime? SyncedAt { get; private set; }
    public bool IsDailyQuotaLow => quota?.IsLow == true;

    public async Task LoadCacheAsync()
    {
        if (await ReadAsync<Product>(ProductsPath).ConfigureAwait(false) is { Items: { } products } productFile)
        {
            Products = products;
            SyncedAt = productFile.SyncedAt;
        }
        if (await ReadAsync<GoodsReceipt>(ReceiptsPath).ConfigureAwait(false) is { Items: { } receipts })
            Receipts = receipts;
    }

    public async Task SyncAsync(string token, string cif, IProgress<int>? progress, CancellationToken ct)
    {
        var client = new SmartBillClient(token, cif);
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
            Products = products;
            SyncedAt = now;
        }
        finally
        {
            quota = client.DailyQuota ?? quota;
        }
    }

    private static async Task<CacheFile<T>?> ReadAsync<T>(string path)
    {
        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<CacheFile<T>>(stream, SmartBillClient.Json).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static async Task WriteAsync<T>(string path, CacheFile<T> file)
    {
        Directory.CreateDirectory(AppPaths.Cache);
        await AppPaths.WriteAtomicAsync(path, JsonSerializer.SerializeToUtf8Bytes(file, SmartBillClient.Json))
            .ConfigureAwait(false);
    }

    private sealed record CacheFile<T>(DateTime SyncedAt, List<T>? Items);
}
