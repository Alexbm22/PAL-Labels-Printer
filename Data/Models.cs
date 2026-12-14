using System.Text.Json.Serialization;

namespace PAL_Labels_Printer.Data;

// Property names match the SmartBill V3 JSON (camelCase), so responses deserialize straight into these records
// and the cache files use the same shape.

/// <summary>A catalog product. Identified in the app by <see cref="Code"/>.</summary>
internal sealed record Product(
    string Id,
    string Code,
    string Name,
    decimal Price,
    bool IsVatIncluded,
    decimal VatPercentage,
    string Currency,
    bool IsService)
{
    /// <summary>The price printed on the label: VAT included, rounded to 2 decimals.</summary>
    [JsonIgnore]
    public decimal LabelPrice => IsVatIncluded
        ? Price
        : Math.Round(Price * (1 + VatPercentage / 100m), 2, MidpointRounding.AwayFromZero);
}

/// <summary>An active goods receipt (NIR) with all its product lines.</summary>
internal sealed record GoodsReceipt(
    string Id,
    string SeriesName,
    string Number,
    DateOnly IssueDate,
    ReceiptSupplier Supplier,
    List<ReceiptLine> Products);

internal sealed record ReceiptSupplier(string Name);

/// <summary>A receipt line. <see cref="ReceivedQuantity"/> can be null, or negative on a return line.</summary>
internal sealed record ReceiptLine(string Name, string Code, decimal? ReceivedQuantity, bool IsService);
