using System.IO;
using System.Text.Json;
using TwitchSillyRewards.Models;

namespace TwitchSillyRewards.Services;

public sealed class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _configPath;
    private readonly object _lock = new();

    public AppConfig Current { get; private set; }

    public ConfigService(string? baseDirectory = null)
    {
        var dir = baseDirectory ?? AppContext.BaseDirectory;
        _configPath = Path.Combine(dir, "config.json");
        Current = LoadOrCreate();
    }

    public string ConfigPath => _configPath;

    private AppConfig LoadOrCreate()
    {
        lock (_lock)
        {
            if (File.Exists(_configPath))
            {
                try
                {
                    var json = File.ReadAllText(_configPath);
                    var loaded = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                    if (loaded != null)
                    {
                        EnsureAllEffectsPresent(loaded);
                        return loaded;
                    }
                }
                catch
                {
                    // Fall back to fresh defaults if corrupted
                }
            }

            var fresh = new AppConfig();
            Save(fresh);
            return fresh;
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
    }
}
