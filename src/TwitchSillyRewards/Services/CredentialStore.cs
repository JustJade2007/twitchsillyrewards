using System.IO;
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
    private readonly string _baseDirectory;
    private readonly string _credentialPath;
    private readonly object _lock = new();

    public CredentialStore(string? baseDirectory = null)
    {
        _baseDirectory = baseDirectory ?? AppDataPaths.GetDefaultDirectory();
        Directory.CreateDirectory(_baseDirectory);
        _credentialPath = Path.Combine(_baseDirectory, "credentials.dat");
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
                var rawBytes = SecretProtector.Unprotect(protectedBytes, _baseDirectory);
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
            var protectedBytes = SecretProtector.Protect(rawBytes, _baseDirectory);
            File.WriteAllBytes(_credentialPath, protectedBytes);
            SecretProtector.RestrictFilePermissions(_credentialPath);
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
