using System.Security.Cryptography;
using System.Text.Json;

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

    /// <summary>Returns defaults for any file that is missing, unreadable or corrupt.</summary>
    public static async Task<AppSettings> LoadAsync()
    {
        var settings = new AppSettings();

        try
        {
            await using var stream = File.OpenRead(PlainPath);
            var plain = await JsonSerializer.DeserializeAsync<PlainFile>(stream);
            if (plain != null)
            {
                settings.PrinterName = plain.PrinterName;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        try
        {
            var bytes = ProtectedData.Unprotect(
                await File.ReadAllBytesAsync(SecretPath), null, DataProtectionScope.CurrentUser);
            var secret = JsonSerializer.Deserialize<SecretFile>(bytes);
            if (secret != null)
            {
                settings.SmartBillToken = secret.Token;
                settings.SmartBillCif = secret.Cif;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
                                      or CryptographicException or JsonException)
        {
            // An unreadable secrets file (another Windows user, corruption) means "no credentials".
        }

        return settings;
    }

    public static async Task SaveAsync(AppSettings settings)
    {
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
