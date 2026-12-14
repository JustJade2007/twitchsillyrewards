using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TwitchSillyRewards.Services;

public sealed class StoredCredentials
{
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
}

public sealed class CredentialStore
{
    private readonly string _credentialPath;
    private readonly object _lock = new();

    public CredentialStore(string? baseDirectory = null)
    {
        var dir = baseDirectory ?? AppDataPaths.GetDefaultDirectory();
        Directory.CreateDirectory(dir);
        _credentialPath = Path.Combine(dir, "credentials.dat");
    }

    public StoredCredentials? Load()
    {
        lock (_lock)
        {
            if (!File.Exists(_credentialPath))
            {
                return null;
            }

            try
            {
                var protectedBytes = File.ReadAllBytes(_credentialPath);
                var rawBytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
                var json = Encoding.UTF8.GetString(rawBytes);
                return JsonSerializer.Deserialize<StoredCredentials>(json);
            }
            catch
            {
                return null;
            }
        }
    }

    public void Save(string clientId, string clientSecret)
    {
        lock (_lock)
        {
            var creds = new StoredCredentials
            {
                ClientId = clientId ?? string.Empty,
                ClientSecret = clientSecret ?? string.Empty
            };
            var json = JsonSerializer.Serialize(creds);
            var rawBytes = Encoding.UTF8.GetBytes(json);
            var protectedBytes = ProtectedData.Protect(rawBytes, null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(_credentialPath, protectedBytes);
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            if (File.Exists(_credentialPath))
            {
                File.Delete(_credentialPath);
            }
        }
    }
}
