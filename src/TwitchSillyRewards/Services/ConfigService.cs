using System.IO;
using System.Text.Json;
using TwitchSillyRewards.Models;

namespace TwitchSillyRewards.Services;

public static class AppDataPaths
{
    public static string GetDefaultDirectory()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TwitchSillyRewards");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static void MigrateLegacyFileIfNeeded(string fileName, string targetPath)
    {
        if (File.Exists(targetPath))
        {
            return;
        }

        var legacyPath = Path.Combine(AppContext.BaseDirectory, fileName);
        if (File.Exists(legacyPath) && !string.Equals(legacyPath, targetPath, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                File.Copy(legacyPath, targetPath, overwrite: false);
            }
            catch
            {
                // Best effort migration
            }
        }
    }
}

public sealed class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _configPath;
    private readonly CredentialStore _credentialStore;
    private readonly object _lock = new();

    public AppConfig Current { get; private set; }

    public ConfigService(string? baseDirectory = null)
    {
        var dir = baseDirectory ?? AppDataPaths.GetDefaultDirectory();
        Directory.CreateDirectory(dir);
        _configPath = Path.Combine(dir, "config.json");
        if (baseDirectory == null)
        {
            AppDataPaths.MigrateLegacyFileIfNeeded("config.json", _configPath);
        }

        _credentialStore = new CredentialStore(dir);
        Current = LoadOrCreate();
    }

    public string ConfigPath => _configPath;

    private AppConfig LoadOrCreate()
    {
        lock (_lock)
        {
            AppConfig? loaded = null;
            string? legacyClientId = null;
            string? legacyClientSecret = null;

            if (File.Exists(_configPath))
            {
                try
                {
                    var json = File.ReadAllText(_configPath);
                    loaded = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);

                    // Migrate any plaintext ClientId/ClientSecret from older config.json into DPAPI store
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("ClientId", out var cid))
                    {
                        legacyClientId = cid.GetString();
                    }
                    if (doc.RootElement.TryGetProperty("ClientSecret", out var csec))
                    {
                        legacyClientSecret = csec.GetString();
                    }
                }
                catch
                {
                    loaded = null;
                }
            }

            if (loaded == null)
            {
                loaded = new AppConfig();
                LoadEncryptedCredentialsInto(loaded, legacyClientId, legacyClientSecret);
                Save(loaded);
                return loaded;
            }

            EnsureAllEffectsPresent(loaded);
            LoadEncryptedCredentialsInto(loaded, legacyClientId, legacyClientSecret);

            if (!string.IsNullOrEmpty(legacyClientId) || !string.IsNullOrEmpty(legacyClientSecret))
            {
                // Re-save to strip legacy plaintext secrets from config.json and persist DPAPI credentials
                Save(loaded);
            }

            return loaded;
        }
    }

    private void LoadEncryptedCredentialsInto(AppConfig config, string? legacyClientId, string? legacyClientSecret)
    {
        var creds = _credentialStore.Load();
        if (creds != null)
        {
            config.ClientId = creds.ClientId;
            config.ClientSecret = creds.ClientSecret;
            return;
        }

        if (!string.IsNullOrEmpty(legacyClientId) || !string.IsNullOrEmpty(legacyClientSecret))
        {
            config.ClientId = legacyClientId ?? string.Empty;
            config.ClientSecret = legacyClientSecret ?? string.Empty;
            _credentialStore.Save(config.ClientId, config.ClientSecret);
        }
    }

    public void Save(AppConfig? config = null)
    {
        lock (_lock)
        {
            if (config != null)
            {
                Current = config;
            }

            EnsureAllEffectsPresent(Current);
            _credentialStore.Save(Current.ClientId, Current.ClientSecret);
            var json = JsonSerializer.Serialize(Current, JsonOptions);
            File.WriteAllText(_configPath, json);
        }
    }

    private static void EnsureAllEffectsPresent(AppConfig config)
    {
        config.Effects ??= new Dictionary<string, EffectConfig>(StringComparer.OrdinalIgnoreCase);
        var defaults = EffectDefaults.CreateDefaultEffects();
        foreach (var (id, def) in defaults)
        {
            if (!config.Effects.ContainsKey(id))
            {
                config.Effects[id] = def;
            }
        }

        if (!OperatingSystem.IsWindows())
        {
            if (config.Effects.TryGetValue(EffectIds.BlurScreen, out var blur))
            {
                blur.Enabled = false;
            }
            if (config.Effects.TryGetValue(EffectIds.FakePopupOrGoose, out var popup))
            {
                popup.PopupMode = PopupMode.FakeError;
            }
        }
    }
}
