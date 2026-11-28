using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DiscordBouyomiTray.Models;

namespace DiscordBouyomiTray.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public string SettingsFilePath { get; }

    public SettingsService(string? baseDirectory = null)
    {
        string dir = baseDirectory ?? AppContext.BaseDirectory;
        SettingsFilePath = Path.Combine(dir, "settings.json");
    }

    public AppSettings Load()
    {
        if (!File.Exists(SettingsFilePath))
        {
            return new AppSettings();
        }

        try
        {
            string json = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        string json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(SettingsFilePath, json, Encoding.UTF8);
    }

    public string GetDecryptedToken(AppSettings settings)
    {
        // 環境変数が設定されていれば優先フォールバックとして利用可能
        string? envToken = Environment.GetEnvironmentVariable("DISCORD_BOUYOMI_TOKEN");
        if (!string.IsNullOrWhiteSpace(envToken) && string.IsNullOrWhiteSpace(settings.EncryptedBotToken))
        {
            return envToken.Trim();
        }

        if (string.IsNullOrWhiteSpace(settings.EncryptedBotToken))
        {
            return string.Empty;
        }

        try
        {
            byte[] encryptedBytes = Convert.FromBase64String(settings.EncryptedBotToken);
            byte[] plainBytes = ProtectedData.Unprotect(encryptedBytes, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch
        {
            return string.Empty;
        }
    }

    public void SetEncryptedToken(AppSettings settings, string plainToken)
    {
        if (string.IsNullOrWhiteSpace(plainToken))
        {
            settings.EncryptedBotToken = string.Empty;
            return;
        }

        byte[] plainBytes = Encoding.UTF8.GetBytes(plainToken.Trim());
        byte[] encryptedBytes = ProtectedData.Protect(plainBytes, null, DataProtectionScope.CurrentUser);
        settings.EncryptedBotToken = Convert.ToBase64String(encryptedBytes);
    }
}