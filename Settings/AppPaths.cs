namespace PAL_Labels_Printer.Settings;

/// <summary>Locations of the app's writable data. Nothing is ever written next to the exe.</summary>
internal static class AppPaths
{
    /// <summary>%LocalAppData%\PAL Labels Printer\</summary>
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PAL Labels Printer");
}
