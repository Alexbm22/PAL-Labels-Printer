using System.Security.Cryptography;
using System.Text.Json;

namespace PAL_Labels_Printer.Settings;

/// <summary>
/// Reads and writes <see cref="AppSettings"/> under <see cref="AppPaths.Root"/>:
/// settings.json holds non-secret values; secrets.bin holds the SmartBill email, token and CIF,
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
                settings.SyncIntervalMinutes = Math.Clamp(
                    plain.SyncIntervalMinutes, AppSettings.MinSyncMinutes, AppSettings.MaxSyncMinutes);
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
                settings.SmartBillEmail = secret.Email;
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

        await WriteAtomicAsync(PlainPath, JsonSerializer.SerializeToUtf8Bytes(
            new PlainFile(settings.SyncIntervalMinutes, settings.PrinterName), Indented));

        if (settings.HasSmartBillCredentials)
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(
                new SecretFile(settings.SmartBillEmail, settings.SmartBillToken, settings.SmartBillCif));
            await WriteAtomicAsync(SecretPath, ProtectedData.Protect(json, null, DataProtectionScope.CurrentUser));
        }
        else
        {
            File.Delete(SecretPath);
        }
    }

    private static async Task WriteAtomicAsync(string path, byte[] bytes)
    {
        var tmp = path + ".tmp";
        await File.WriteAllBytesAsync(tmp, bytes);
        if (File.Exists(path))
            File.Replace(tmp, path, null);
        else
            File.Move(tmp, path);
    }

    private sealed record PlainFile(int SyncIntervalMinutes, string? PrinterName);

    private sealed record SecretFile(string Email, string Token, string Cif);
}
