using System.IO;
using System.Text;
using System.Text.Json;

namespace TwitchSillyRewards.Services;

public sealed class StoredTokens
{
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public List<string> Scopes { get; set; } = [];
}

public sealed class TokenStore
{
    private readonly string _baseDirectory;
    private readonly string _tokenPath;
    private readonly object _lock = new();

    public TokenStore(string? baseDirectory = null)
    {
        _baseDirectory = baseDirectory ?? AppDataPaths.GetDefaultDirectory();
        Directory.CreateDirectory(_baseDirectory);
        _tokenPath = Path.Combine(_baseDirectory, "tokens.json");
        if (baseDirectory == null)
        {
            AppDataPaths.MigrateLegacyFileIfNeeded("tokens.json", _tokenPath);
        }
    }

    public StoredTokens? Load()
    {
        lock (_lock)
        {
            if (!File.Exists(_tokenPath))
            {
                return null;
            }

            try
            {
                var protectedBytes = File.ReadAllBytes(_tokenPath);
                var rawBytes = SecretProtector.Unprotect(protectedBytes, _baseDirectory);
                var json = Encoding.UTF8.GetString(rawBytes);
                return JsonSerializer.Deserialize<StoredTokens>(json);
            }
            catch
            {
                return null;
            }
        }
    }

    public void Save(StoredTokens tokens)
    {
        lock (_lock)
        {
            var json = JsonSerializer.Serialize(tokens);
            var rawBytes = Encoding.UTF8.GetBytes(json);
            var protectedBytes = SecretProtector.Protect(rawBytes, _baseDirectory);
            File.WriteAllBytes(_tokenPath, protectedBytes);
            SecretProtector.RestrictFilePermissions(_tokenPath);
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            if (File.Exists(_tokenPath))
            {
                File.Delete(_tokenPath);
            }
        }
    }
}
