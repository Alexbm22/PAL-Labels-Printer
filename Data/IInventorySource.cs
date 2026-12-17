namespace PAL_Labels_Printer.Data;

/// <summary>The products and goods receipts the UI works with: cached on disk and refreshed from SmartBill.</summary>
internal interface IInventorySource
{
    /// <summary>The whole catalog (services excluded), including products with zero stock.</summary>
    IReadOnlyList<Product> Products { get; }

    /// <summary>Active goods receipts of the last 90 days (service lines excluded).</summary>
    IReadOnlyList<GoodsReceipt> Receipts { get; }

    /// <summary>When the products were last downloaded; null when there is no cached catalog.</summary>
    DateTime? SyncedAt { get; }

    /// <summary>True when automatic syncs should wait for SmartBill's daily request limit to reset.</summary>
    bool IsDailyQuotaLow { get; }

    /// <summary>Loads the cached data. A missing or corrupt cache file leaves that list empty.</summary>
    Task LoadCacheAsync();

    /// <summary>
    /// Downloads the receipts, then the products. Each list is saved and replaced only when it was downloaded
    /// completely. Throws <see cref="SmartBillException"/>, <see cref="HttpRequestException"/>,
    /// <see cref="OperationCanceledException"/> (timeout or <paramref name="ct"/>), or <see cref="IOException"/> /
    /// <see cref="UnauthorizedAccessException"/> (cache write); the lists not yet replaced keep their previous data.
    /// </summary>
    Task SyncAsync(string token, string cif, IProgress<int>? progress, CancellationToken ct);

    /// <summary>
    /// Downloads <paramref name="product"/> again and puts the result in <see cref="Products"/> in its place (in memory;
    /// the cache file is rewritten by the next sync). Returns null, and takes it out of <see cref="Products"/>, when
    /// SmartBill no longer has it or it became a service. Throws <see cref="SmartBillException"/>,
    /// <see cref="HttpRequestException"/> or <see cref="OperationCanceledException"/>; <see cref="Products"/> stays as it was.
    /// </summary>
    Task<Product?> RefreshProductAsync(string token, string cif, Product product, CancellationToken ct);
}
