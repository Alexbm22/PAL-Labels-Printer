using System.Diagnostics;
using System.Text.Json;
using PAL_Labels_Printer.Data;
using PAL_Labels_Printer.Settings;

namespace PAL_Labels_Printer.Printing;

/// <summary>A product in the print list. <see cref="Name"/> is kept so the row still reads if the product leaves the catalog.</summary>
internal sealed record QueueItem(string Code, string Name, int Count);

/// <summary>
/// The print list: one row per product with 0–100 labels, plus the ids of the goods receipts added to it.
/// Saved to queue.json under <see cref="AppPaths.Root"/>.
/// </summary>
internal sealed class PrintQueue
{
    public const int MaxLabels = 100;

    private static string FilePath => Path.Combine(AppPaths.Root, "queue.json");

    private readonly List<QueueItem> items = [];
    private readonly HashSet<string> receiptIds = [];
    private Task saving = Task.CompletedTask;

    /// <summary>Raised after every change, with the index of the row that was added or edited, or -1.</summary>
    public event Action<int>? Changed;

    public IReadOnlyList<QueueItem> Items => items;

    /// <summary>
    /// True when <paramref name="receipt"/> was added since the list was last cleared and at least one of its
    /// products is still in the list (removing its rows one by one takes it out).
    /// </summary>
    public bool ContainsReceipt(GoodsReceipt receipt) =>
        receiptIds.Contains(receipt.Id) && receipt.Products.Any(line => IndexOf(line.Code, line.Name) >= 0);

    public int TotalLabels => items.Sum(item => item.Count);

    /// <summary>
    /// The identity of a product in the list and in catalog lookups: its code, or its name when it has no code,
    /// so products without a code are not merged into one row.
    /// </summary>
    public static string Key(string code, string name) => code.Length > 0 ? code : "\n" + name;

    public int IndexOf(string code, string name) => items.FindIndex(item => Key(item.Code, item.Name) == Key(code, name));

    /// <summary>Adds labels to the product's row (capped at <see cref="MaxLabels"/>), or appends a new row. Returns its index.</summary>
    public int Add(string code, string name, int count)
    {
        int index = AddCore(code, name, count);
        Changed?.Invoke(index);
        return index;
    }

    /// <summary>Adds every line of <paramref name="receipt"/> with <see cref="LabelsFor"/> labels.</summary>
    public void AddReceipt(GoodsReceipt receipt)
    {
        foreach (var line in receipt.Products)
            AddCore(line.Code, line.Name, LabelsFor(line));
        receiptIds.Add(receipt.Id);
        Changed?.Invoke(-1);
    }

    public void SetCount(int index, int count)
    {
        items[index] = items[index] with { Count = Math.Clamp(count, 0, MaxLabels) };
        Changed?.Invoke(index);
    }

    public void RemoveAt(int index)
    {
        items.RemoveAt(index);
        Changed?.Invoke(-1);
    }

    public void Clear()
    {
        items.Clear();
        receiptIds.Clear();
        Changed?.Invoke(-1);
    }

    /// <summary>
    /// The rows that print, in list order: at least one label and a product still in the catalog
    /// (<paramref name="productOf"/> returns null for a product that left it).
    /// </summary>
    public List<(Product Product, int Count)> Printable(Func<QueueItem, Product?> productOf) =>
        [.. items.Where(item => item.Count > 0)
            .Select(item => (Product: productOf(item), item.Count))
            .Where(row => row.Product != null)
            .Select(row => (row.Product!, row.Count))];

    /// <summary>
    /// Labels for a receipt line: the received quantity rounded up, capped at <see cref="MaxLabels"/>;
    /// 0 when the quantity is missing, zero or negative (a return).
    /// </summary>
    public static int LabelsFor(ReceiptLine line) =>
        line.ReceivedQuantity is decimal quantity && quantity > 0 ? (int)Math.Min(Math.Ceiling(quantity), MaxLabels) : 0;

    /// <summary>Reads queue.json; a missing or corrupt file leaves the list empty. Does not raise <see cref="Changed"/>.</summary>
    public async Task LoadAsync()
    {
        QueueFile? file;
        try
        {
            await using var stream = File.OpenRead(FilePath);
            file = await JsonSerializer.DeserializeAsync<QueueFile>(stream);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return;
        }
        // System.Text.Json does not enforce the non-nullable annotations.
        foreach (var item in file?.Items ?? [])
        {
            if (item?.Code != null)
                AddCore(item.Code, item.Name ?? "", item.Count);
        }
        receiptIds.UnionWith(file?.ReceiptIds?.Where(id => id != null) ?? []);
    }

    /// <summary>
    /// Writes the current list to queue.json. Writes run one at a time in call order, so the last state wins;
    /// a failed write throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>.
    /// </summary>
    public Task SaveAsync()
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new QueueFile(items, [.. receiptIds]));
        return saving = WriteAfter(saving, bytes);

        static async Task WriteAfter(Task previous, byte[] bytes)
        {
            try
            {
                await previous;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Already reported by the call that started it.
            }
            Directory.CreateDirectory(AppPaths.Root);
            await AppPaths.WriteAtomicAsync(FilePath, bytes);
        }
    }

    private int AddCore(string code, string name, int count)
    {
        int index = IndexOf(code, name);
        if (index < 0)
        {
            items.Add(new QueueItem(code, name, Math.Clamp(count, 0, MaxLabels)));
            return items.Count - 1;
        }
        items[index] = items[index] with { Count = Math.Clamp(items[index].Count + count, 0, MaxLabels) };
        return index;
    }

    private sealed record QueueFile(List<QueueItem>? Items, List<string>? ReceiptIds);

    [Conditional("DEBUG")]
    public static void SelfCheck()
    {
        var queue = new PrintQueue();
        queue.Add("A", "a", 60);
        Debug.Assert(queue.Add("A", "a", 60) == 0 && queue.Items is [{ Count: 100 }], "merge and cap");
        queue.Add("", "x", 1);
        queue.Add("", "y", 1);
        Debug.Assert(queue.Items.Count == 3, "products without a code stay separate");
        var receipt = new GoodsReceipt("r1", "NIR", "1", default, new("S"),
            [new("a", "A", 1m, false), new("z", "Z", null, false)]);
        queue.AddReceipt(receipt);
        Debug.Assert(queue.Items[0].Count == 100 && queue.Items[3] is { Code: "Z", Count: 0 } && queue.ContainsReceipt(receipt));
        queue.RemoveAt(3);
        queue.RemoveAt(0);
        Debug.Assert(!queue.ContainsReceipt(receipt), "a receipt whose rows were all removed is no longer in the list");
        queue.SetCount(0, 0);
        queue.Add("G", "gone", 2);
        var product = new Product("1", "", "y", 1m, true, 21m, "RON", false);
        var printable = queue.Printable(item => item.Name == "gone" ? null : product);
        Debug.Assert(printable.Count == 1 && printable[0].Count == 1, "0-label rows and products gone from the catalog are skipped");
        Debug.Assert(LabelsFor(new("n", "c", 2.5m, false)) == 3 && LabelsFor(new("n", "c", 500m, false)) == 100);
        Debug.Assert(LabelsFor(new("n", "c", -1m, false)) == 0 && LabelsFor(new("n", "c", 0m, false)) == 0);
    }
}
