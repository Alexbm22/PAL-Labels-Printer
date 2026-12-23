using System.Text.Json;
using PAL_Labels_Printer.Logging;

namespace PAL_Labels_Printer.Settings;

/// <summary>Locations of the app's writable data. Nothing is ever written next to the exe.</summary>
internal static class AppPaths
{
    /// <summary>%LocalAppData%\PAL Labels Printer\</summary>
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PAL Labels Printer");

    /// <summary>%LocalAppData%\PAL Labels Printer\Cache\ (SmartBill data).</summary>
    public static string Cache { get; } = Path.Combine(Root, "Cache");

    /// <summary>%LocalAppData%\PAL Labels Printer\Templates\ (the label template).</summary>
    public static string Templates { get; } = Path.Combine(Root, "Templates");

    /// <summary>%LocalAppData%\PAL Labels Printer\Logs\ (one file per day, written by <see cref="Log"/>).</summary>
    public static string Logs { get; } = Path.Combine(Root, "Logs");

    /// <summary>
    /// Reads the JSON file at <paramref name="path"/>. Null when nothing was saved there yet, and also when the file is
    /// damaged or cannot be read; the log then says why.
    /// </summary>
    public static async Task<T?> ReadJsonAsync<T>(string path, JsonSerializerOptions? options = null) where T : class
    {
        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<T>(stream, options).ConfigureAwait(false);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warning($"{Path.GetFileName(path)} is damaged or cannot be read, so the app starts without it", e);
            return null;
        }
    }

    /// <summary>Writes <paramref name="path"/>.tmp, then swaps it in, so a crash never leaves a half-written file.</summary>
    public static async Task WriteAtomicAsync(string path, byte[] bytes)
    {
        var tmp = path + ".tmp";
        await File.WriteAllBytesAsync(tmp, bytes);
        if (File.Exists(path))
            File.Replace(tmp, path, null);
        else
            File.Move(tmp, path);
    }
}
