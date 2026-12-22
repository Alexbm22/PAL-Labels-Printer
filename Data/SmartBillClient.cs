using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using PAL_Labels_Printer.Logging;

namespace PAL_Labels_Printer.Data;

internal enum SmartBillError { Auth, Forbidden, CompanyNotFound, ProductNotFound, RateLimited, Other }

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

    // V3 allows 60 reads per 10 s per user + company. Throttled requests get 50 of them; the other 10 are for the
    // single-product reloads, which never wait (one per click on a product, at most ~10 per 10 s).
    // Holds when the last throttled responses arrived (Environment.TickCount64), shared by every client instance;
    // the gate sends one throttled request at a time.
    private const int WindowRequests = 50;
    private const long WindowMs = 10_000;
    private static readonly Queue<long> RecentRequests = new();
    private static readonly SemaphoreSlim RateGate = new(1, 1);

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

    /// <summary>One product or service by its SmartBill id (<c>prod_…</c>).</summary>
    public Task<Product> GetProductAsync(string id, CancellationToken ct) =>
        GetAsync<Product>("products/" + Uri.EscapeDataString(id), "", throttled: false, ct);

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
            var page = await GetAsync<Page<T>>(resource, query, throttled: true, ct).ConfigureAwait(false);
            var items = page.Items ?? [];
            all.AddRange(items);
            progress?.Report(all.Count);
            if (page.Pagination?.Next is null || items.Count == 0)
                return all;
            after = id(items[^1]);
        }
    }

    /// <summary>
    /// GET with retry on 429/503 when Retry-After asks for at most <see cref="MaxRetryWait"/>.
    /// <paramref name="throttled"/> sends through <see cref="SendThrottledAsync"/>; otherwise at once.
    /// Throws <see cref="SmartBillException"/>, <see cref="HttpRequestException"/> (also when the answer is cut short or
    /// garbled) or <see cref="OperationCanceledException"/> (<paramref name="ct"/> or timeout).
    /// </summary>
    private async Task<T> GetAsync<T>(string resource, string query, bool throttled, CancellationToken ct)
    {
        for (int attempt = 1; ; attempt++)
        {
            TimeSpan wait;
            using (var request = new HttpRequestMessage(HttpMethod.Get,
                       companyPath + resource + (query.Length > 0 ? "?" + query : "")))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var response = await (throttled
                    ? SendThrottledAsync(request, ct)
                    : Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)).ConfigureAwait(false);
                ReadDailyQuota(response);

                // HttpClient.Timeout stops at the headers; without a limit of its own, a stalled body would never end.
                using var bodyTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                bodyTimeout.CancelAfter(Http.Timeout);
                if (response.IsSuccessStatusCode)
                {
                    try
                    {
                        await using var body = await response.Content.ReadAsStreamAsync(bodyTimeout.Token).ConfigureAwait(false);
                        return await JsonSerializer.DeserializeAsync<T>(body, Json, bodyTimeout.Token).ConfigureAwait(false)
                            ?? throw new SmartBillException(SmartBillError.Other, $"SmartBill {resource}: empty response");
                    }
                    catch (JsonException e)
                    {
                        // A proxy or maintenance page answering 200 with HTML, or a changed field type.
                        throw new SmartBillException(SmartBillError.Other,
                            $"SmartBill {resource}: invalid JSON at {e.Path} (line {e.LineNumber})");
                    }
                    catch (Exception e) when (e is IOException or InvalidDataException)
                    {
                        // The connection dropped in the middle of the answer, or the gzip data is broken.
                        throw new HttpRequestException(HttpRequestError.ResponseEnded,
                            $"SmartBill {resource}: the answer was cut short or garbled", e);
                    }
                }

                if (response.StatusCode is not (HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
                    || response.Headers.RetryAfter?.Delta is not { } delta || delta > MaxRetryWait
                    || attempt == MaxAttempts)
                {
                    throw await ErrorAsync(response, resource, bodyTimeout.Token).ConfigureAwait(false);
                }
                wait = delta;
                Log.Warning($"SmartBill {resource}: HTTP {(int)response.StatusCode}, trying again in {wait.TotalSeconds:0} s");
            }
            await Task.Delay(wait, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Sends <paramref name="request"/> no sooner than 10 s after the response of the throttled request
    /// <see cref="WindowRequests"/> places before it, so the server never counts more than that many in any 10 s window.
    /// </summary>
    private static async Task<HttpResponseMessage> SendThrottledAsync(HttpRequestMessage request, CancellationToken ct)
    {
        await RateGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (RecentRequests.Count == WindowRequests)
            {
                var wait = RecentRequests.Peek() + WindowMs - Environment.TickCount64;
                if (wait > 0)
                    await Task.Delay(TimeSpan.FromMilliseconds(wait), ct).ConfigureAwait(false);
                RecentRequests.Dequeue();
            }
            try
            {
                return await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            }
            finally
            {
                // The server counted the request no later than now, whatever the outcome.
                RecentRequests.Enqueue(Environment.TickCount64);
            }
        }
        finally
        {
            RateGate.Release();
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
        catch (Exception e) when (e is JsonException or IOException or InvalidDataException)
        {
            // Not a V3 error body (e.g. a gateway page), or cut short or garbled: the status code alone decides.
        }

        var errors = problem?.Errors ?? [];
        var kind = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => SmartBillError.Auth,
            HttpStatusCode.Forbidden => SmartBillError.Forbidden,
            HttpStatusCode.TooManyRequests => SmartBillError.RateLimited,
            HttpStatusCode.NotFound when errors.Any(e => e.Code == "company_not_found") => SmartBillError.CompanyNotFound,
            HttpStatusCode.NotFound when errors.Any(e => e.Code == "product_not_found") => SmartBillError.ProductNotFound,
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
