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
