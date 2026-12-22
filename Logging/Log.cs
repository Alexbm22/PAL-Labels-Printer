using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using PAL_Labels_Printer.Settings;

namespace PAL_Labels_Printer.Logging;

/// <summary>
/// The maintainer's log, in English: one text file per day in <see cref="AppPaths.Logs"/>. Entries are written in order
/// on the thread pool, so a caller never waits for the disk, and a failed write never reaches it.
/// docs/LOGGING.md explains the entries.
/// </summary>
internal static class Log
{
    private const int KeepDays = 30;

    // An error that repeats in a loop stops here instead of filling the disk; the file also stays small enough to send.
    private const long MaxFileBytes = 5 * 1024 * 1024;

    private static readonly Lock Gate = new();
    private static Task writing = Task.CompletedTask;
    private static string[] secrets = [];

    // Entries the disk refused so far. Only the queued writes use it, and they run one at a time.
    private static string unwritten = "";

    private static string TodayPath => Path.Combine(AppPaths.Logs,
        string.Create(CultureInfo.InvariantCulture, $"log-{DateTime.Now:yyyy-MM-dd}.txt"));

    /// <summary>
    /// The first entry of a run: app version (with its git commit), Windows and .NET. Deletes the files older than
    /// <see cref="KeepDays"/> days.
    /// </summary>
    public static void Start()
    {
        Queue(DeleteOldFiles);
        Info($"Started: version {Application.ProductVersion}, {RuntimeInformation.OSDescription}, " +
             RuntimeInformation.FrameworkDescription);
    }

    /// <summary>What the app did: the trail that leads to a problem.</summary>
    public static void Info(string text) => Add("INFO ", text);

    /// <summary>
    /// A problem the app expects and handles (internet, SmartBill, printer, disk), with its
    /// <paramref name="cause"/> on the same line.
    /// </summary>
    public static void Warning(string text, Exception? cause = null) => Add("WARN ", text + Causes(cause));

    /// <summary>An error the code did not expect, so probably a bug; written with its stack trace.</summary>
    public static void Error(string text, Exception error) => Add("ERROR", text + Environment.NewLine + error);

    /// <summary>
    /// Writes *** instead of <paramref name="values"/> (the SmartBill token and CIF) in every later entry, whatever text
    /// brings them in.
    /// </summary>
    public static void Hide(params string[] values) => secrets = [.. secrets.Union(values).Where(v => v.Length > 0)];

    /// <summary>Completes when the disk has written, or refused, every entry added so far.</summary>
    public static Task FlushAsync()
    {
        lock (Gate)
            return writing;
    }

    /// <summary>
    /// Opens the log folder in Windows Explorer with today's file selected, ready to be sent. False when the file could
    /// not be written or Explorer does not start.
    /// </summary>
    public static async Task<bool> ShowInFolderAsync()
    {
        Info("Log folder opened by the user");
        await FlushAsync().ConfigureAwait(false);
        var path = TodayPath;
        if (!File.Exists(path))
            return false;
        try
        {
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            using var process = Process.Start(explorer, $"/select,\"{path}\"");
            return true;
        }
        catch (Win32Exception e)
        {
            Warning("Windows Explorer cannot be started", e);
            return false;
        }
    }

    private static void Add(string level, string text)
    {
        var entry = Entry(DateTime.Now, level, text, secrets);
        Queue(() => Append(entry));
    }

    private static void Queue(Action write)
    {
        lock (Gate)
            writing = writing.ContinueWith(_ => write(), TaskScheduler.Default);
    }

    /// <summary>One entry: date, time, level and text; the lines after the first are indented.</summary>
    private static string Entry(DateTime at, string level, string text, string[] hidden)
    {
        foreach (var secret in hidden)
            text = text.Replace(secret, "***", StringComparison.Ordinal);
        return string.Create(CultureInfo.InvariantCulture, $"{at:yyyy-MM-dd HH:mm:ss} {level} ")
               + text.TrimEnd().ReplaceLineEndings(Environment.NewLine + "    ") + Environment.NewLine;
    }

    /// <summary>
    /// ": type code: message" for <paramref name="error"/> and each exception inside it. The codes are there because
    /// Windows writes the messages in its own language.
    /// </summary>
    private static string Causes(Exception? error)
    {
        var text = new StringBuilder();
        for (var e = error; e != null; e = e.InnerException)
        {
            var code = e switch
            {
                Win32Exception windows => $" {windows.NativeErrorCode}",
                HttpRequestException http => $" {http.HttpRequestError}",
                IOException => $" 0x{e.HResult:X8}",
                _ => "",
            };
            text.Append(text.Length == 0 ? ": " : " <- ").Append(e.GetType().Name).Append(code).Append(": ").Append(e.Message);
        }
        return text.ToString();
    }

    private static void Append(string entry)
    {
        unwritten += entry;
        try
        {
            Directory.CreateDirectory(AppPaths.Logs);
            var path = TodayPath;
            if (new FileInfo(path) is not { Exists: true, Length: >= MaxFileBytes })
                File.AppendAllText(path, unwritten, Encoding.UTF8);
            unwritten = "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Disk full, or another program has the file open: written together with the next entry.
        }
    }

    private static void DeleteOldFiles()
    {
        if (!Directory.Exists(AppPaths.Logs))
            return;
        foreach (var file in Directory.GetFiles(AppPaths.Logs, "log-*.txt"))
        {
            try
            {
                if (File.GetLastWriteTime(file) < DateTime.Now.AddDays(-KeepDays))
                    File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Open in another program: deleted at a later start.
            }
        }
    }

    [Conditional("DEBUG")]
    public static void SelfCheck()
    {
        var at = new DateTime(2026, 1, 2, 3, 4, 5);
        Debug.Assert(Entry(at, "INFO ", "GET /companies/RO123/products Bearer tok", ["tok", "RO123"])
            == "2026-01-02 03:04:05 INFO  GET /companies/***/products Bearer ***" + Environment.NewLine, "secrets are hidden");
        Debug.Assert(Entry(at, "ERROR", "a\nb\n", []).EndsWith("a" + Environment.NewLine + "    b" + Environment.NewLine),
            "later lines are indented");
        var error = new HttpRequestException(HttpRequestError.ConnectionError, "refused", new Win32Exception(5, "denied"));
        Debug.Assert(Causes(error) == ": HttpRequestException ConnectionError: refused <- Win32Exception 5: denied");
        Debug.Assert(Causes(null).Length == 0);
    }
}
