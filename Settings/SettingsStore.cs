using System.Security.Cryptography;
using System.Text.Json;
using PAL_Labels_Printer.Logging;

namespace PAL_Labels_Printer.Settings;

/// <summary>
/// Reads and writes <see cref="AppSettings"/> under <see cref="AppPaths.Root"/>:
/// settings.json holds non-secret values; secrets.bin holds the SmartBill token and CIF,
/// encrypted with DPAPI for the current Windows user.
/// </summary>
internal static class SettingsStore
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private static string PlainPath => Path.Combine(AppPaths.Root, "settings.json");
    private static string SecretPath => Path.Combine(AppPaths.Root, "secrets.bin");

    /// <summary>Returns defaults for any file that is missing, unreadable or corrupt (the last two are logged).</summary>
    public static async Task<AppSettings> LoadAsync()
    {
        var settings = new AppSettings { PrinterName = (await AppPaths.ReadJsonAsync<PlainFile>(PlainPath))?.PrinterName };

        try
        {
            var bytes = ProtectedData.Unprotect(
                await File.ReadAllBytesAsync(SecretPath), null, DataProtectionScope.CurrentUser);
            if (JsonSerializer.Deserialize<SecretFile>(bytes) is { Token: { } token, Cif: { } cif })
            {
                Log.Hide(token, cif);
                settings.SmartBillToken = token;
                settings.SmartBillCif = cif;
            }
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            // No credentials saved yet.
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
                                      or CryptographicException or JsonException)
        {
            // Saved by another Windows user, or damaged.
            Log.Warning("secrets.bin cannot be read, so the app starts without the SmartBill token and CIF", e);
        }

        return settings;
    }

    public static async Task SaveAsync(AppSettings settings)
    {
        Log.Hide(settings.SmartBillToken, settings.SmartBillCif);
        Directory.CreateDirectory(AppPaths.Root);

        await AppPaths.WriteAtomicAsync(PlainPath, JsonSerializer.SerializeToUtf8Bytes(
            new PlainFile(settings.PrinterName), Indented));

        if (settings.HasSmartBillCredentials)
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(
                new SecretFile(settings.SmartBillToken, settings.SmartBillCif));
            await AppPaths.WriteAtomicAsync(SecretPath, ProtectedData.Protect(json, null, DataProtectionScope.CurrentUser));
        }
        else
        {
            File.Delete(SecretPath);
        }
    }

    // Files saved by older versions also hold a SyncIntervalMinutes field, which is ignored.
    private sealed record PlainFile(string? PrinterName);

    // Files saved by older versions also hold an Email field, which is ignored.
    private sealed record SecretFile(string Token, string Cif);
}
