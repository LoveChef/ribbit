// API key (encrypted with DPAPI for the current Windows user) and preferences.
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ribbit;

class Preferences
{
    public string Model { get; set; } = "claude-opus-5-6";
    public string Effort { get; set; } = "medium";

    static string Folder => Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Ribbit")).FullName;
    static string PrefsFile => Path.Combine(Folder, "settings.json");
    static string KeyFile => Path.Combine(Folder, "key.bin");

    public static Preferences Load()
    {
        try { return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(PrefsFile)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save() => File.WriteAllText(PrefsFile, JsonSerializer.Serialize(this));

    public static string LoadKey()
    {
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(KeyFile), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is IOException or CryptographicException or UnauthorizedAccessException) { return null; }
    }

    public static void DeleteKey() => File.Delete(KeyFile);

    public static void SaveKey(string key) =>
        File.WriteAllBytes(KeyFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser));
}
