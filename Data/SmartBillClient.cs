using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace PAL_Labels_Printer.Data;

internal enum SmartBillError { Auth, Forbidden, CompanyNotFound, RateLimited, Other }

/// <summary>
/// A SmartBill error response. <see cref="Exception.Message"/> is diagnostic text for the log (status, error type,
/// error codes, resource); it never contains the token or the CIF.
/// </summary>
internal sealed class SmartBillException(SmartBillError kind, string message) : Exception(message)
{
    public SmartBillError Kind { get; } = kind;
}

/// <summary>The daily request budget from the X-RateLimit-Daily-* headers, shared by every app using the same account.</summary>
internal sealed record DailyQuota(long Remaining, long Limit, DateTimeOffset Reset)
{
    /// <summary>Less than 10% of the daily limit is left and the limit has not been reset yet.</summary>
    public bool IsLow => Remaining < Limit / 10 && DateTimeOffset.UtcNow < Reset;
}

/// <summary>Read-only SmartBill API V3 client: Bearer token, company CIF in the path, cursor pagination.</summary>
internal sealed class SmartBillClient(string token, string cif)
{
    private const int PageSize = 100;
    private const int MaxAttempts = 3;
    private static readonly TimeSpan MaxRetryWait = TimeSpan.FromSeconds(60);

    /// <summary>camelCase names, case-insensitive; also used for the cache files.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // The app's only HttpClient. The token is set per request because it can change in Settings.
    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10),
    })
    {
        BaseAddress = new Uri("https://ws.smartbill.ro/SBORO/api/"),
        Timeout = TimeSpan.FromSeconds(30),
        DefaultRequestHeaders = { Accept = { new MediaTypeWithQualityHeaderValue("application/json") } },
    };

    private readonly string companyPath = $"v3/companies/{Uri.EscapeDataString(cif)}/";

    /// <summary>The daily budget seen on the last response; null until a response carried the headers.</summary>
    public DailyQuota? DailyQuota { get; private set; }

    /// <summary>All catalog products and services. Reports the running count after each page.</summary>
    public Task<List<Product>> GetProductsAsync(IProgress<int>? progress, CancellationToken ct) =>
        GetAllPagesAsync<Product>("products", "", p => p.Id, progress, ct);

    /// <summary>Active goods receipts issued on or after <paramref name="from"/>, with their product lines.</summary>
    public Task<List<GoodsReceipt>> GetActiveReceiptsAsync(DateOnly from, CancellationToken ct) =>
        GetAllPagesAsync<GoodsReceipt>("goods-receipts",
            "status=active&dateFrom=" + from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "&",
            r => r.Id, null, ct);

    /// <summary>
    /// Follows the cursor with <c>after</c> = the last item's id until <c>pagination.next</c> is null.
    /// The <c>next</c> URL itself is not requested, so the token is only ever sent to the base address.
    /// </summary>
    private async Task<List<T>> GetAllPagesAsync<T>(
        string resource, string filter, Func<T, string> id, IProgress<int>? progress, CancellationToken ct)
    {
        var all = new List<T>();
        string? after = null;
        while (true)
        {
            var query = $"{filter}limit={PageSize}" + (after is null ? "" : "&after=" + Uri.EscapeDataString(after));
            var page = await GetAsync<Page<T>>(resource, query, ct).ConfigureAwait(false);
            var items = page.Items ?? [];
            all.AddRange(items);
            progress?.Report(all.Count);
            if (page.Pagination?.Next is null || items.Count == 0)
                return all;
            after = id(items[^1]);
        }
    }

    /// <summary>GET with retry on 429/503 when Retry-After asks for at most <see cref="MaxRetryWait"/>.</summary>
    private async Task<T> GetAsync<T>(string resource, string query, CancellationToken ct)
    {
        for (int attempt = 1; ; attempt++)
        {
            TimeSpan wait;
            using (var request = new HttpRequestMessage(HttpMethod.Get, companyPath + resource + "?" + query))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                    .ConfigureAwait(false);
                ReadDailyQuota(response);

                if (response.IsSuccessStatusCode)
                {
                    await using var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                    try
                    {
                        return await JsonSerializer.DeserializeAsync<T>(body, Json, ct).ConfigureAwait(false)
                            ?? throw new SmartBillException(SmartBillError.Other, $"SmartBill {resource}: empty response");
                    }
                    catch (JsonException e)
                    {
                        // A proxy or maintenance page answering 200 with HTML, or a changed field type.
                        throw new SmartBillException(SmartBillError.Other,
                            $"SmartBill {resource}: invalid JSON at {e.Path} (line {e.LineNumber})");
                    }
                }

                if (response.StatusCode is not (HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
                    || response.Headers.RetryAfter?.Delta is not { } delta || delta > MaxRetryWait
                    || attempt == MaxAttempts)
                {
                    throw await ErrorAsync(response, resource, ct).ConfigureAwait(false);
                }
                wait = delta;
            }
            await Task.Delay(wait, ct).ConfigureAwait(false);
        }
    }

    private static async Task<SmartBillException> ErrorAsync(
        HttpResponseMessage response, string resource, CancellationToken ct)
    {
        Problem? problem = null;
        try
        {
            await using var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            problem = await JsonSerializer.DeserializeAsync<Problem>(body, Json, ct).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            // Not a V3 error body (e.g. a gateway page): the status code alone decides.
        }

        var errors = problem?.Errors ?? [];
        var kind = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => SmartBillError.Auth,
            HttpStatusCode.Forbidden => SmartBillError.Forbidden,
            HttpStatusCode.TooManyRequests => SmartBillError.RateLimited,
            HttpStatusCode.NotFound when errors.Any(e => e.Code == "company_not_found") => SmartBillError.CompanyNotFound,
            _ => SmartBillError.Other,
        };
        var codes = string.Join(", ", errors.Select(e => e.Param is null ? e.Code : $"{e.Code} ({e.Param})"));
        return new SmartBillException(kind, $"SmartBill {resource}: HTTP {(int)response.StatusCode} {problem?.Type} [{codes}]");
    }

    private void ReadDailyQuota(HttpResponseMessage response)
    {
        if (Header(response, "X-RateLimit-Daily-Remaining") is { } remaining
            && Header(response, "X-RateLimit-Daily-Limit") is { } limit
            && Header(response, "X-RateLimit-Daily-Reset") is { } reset
            && reset <= DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            DailyQuota = new DailyQuota(remaining, limit, DateTimeOffset.FromUnixTimeSeconds(reset));
        }
    }

    private static long? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values)
        && long.TryParse(values.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private sealed record Page<T>(List<T>? Items, PageLinks? Pagination);

    private sealed record PageLinks(string? Next);

    private sealed record Problem(string? Type, List<ProblemError>? Errors);

    private sealed record ProblemError(string? Code, string? Param);
}
