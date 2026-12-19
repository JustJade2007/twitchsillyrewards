using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace TwitchSillyRewards.Services;

public static class SecretProtector
{
    private static readonly byte[] LinuxMagic = Encoding.ASCII.GetBytes("TSR1");
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public static byte[] Protect(byte[] plaintext, string baseDir)
    {
#if WINDOWS
        return ProtectedData.Protect(plaintext, null, DataProtectionScope.CurrentUser);
#else
        var key = GetOrCreateLinuxKey(baseDir);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);

        var output = new byte[LinuxMagic.Length + NonceSize + TagSize + ciphertext.Length];
        Buffer.BlockCopy(LinuxMagic, 0, output, 0, LinuxMagic.Length);
        Buffer.BlockCopy(nonce, 0, output, LinuxMagic.Length, NonceSize);
        Buffer.BlockCopy(tag, 0, output, LinuxMagic.Length + NonceSize, TagSize);
        Buffer.BlockCopy(ciphertext, 0, output, LinuxMagic.Length + NonceSize + TagSize, ciphertext.Length);
        return output;
#endif
    }

    public static byte[] Unprotect(byte[] protectedBytes, string baseDir)
    {
#if WINDOWS
        return ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
#else
        int headerLen = LinuxMagic.Length + NonceSize + TagSize;
        if (protectedBytes.Length < headerLen ||
            !protectedBytes.AsSpan(0, LinuxMagic.Length).SequenceEqual(LinuxMagic))
        {
            throw new CryptographicException("Invalid encrypted secret format.");
        }

        var key = GetOrCreateLinuxKey(baseDir);
        var nonce = protectedBytes.AsSpan(LinuxMagic.Length, NonceSize);
        var tag = protectedBytes.AsSpan(LinuxMagic.Length + NonceSize, TagSize);
        var ciphertext = protectedBytes.AsSpan(headerLen);
        var plaintext = new byte[ciphertext.Length];

        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(nonce, ciphertext, tag, plaintext);
        return plaintext;
#endif
    }

    public static void RestrictFilePermissions(string path)
    {
        if (!OperatingSystem.IsWindows() && File.Exists(path))
        {
            try
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            catch
            {
                // Best effort on filesystems without POSIX mode support
            }
        }
    }

#if !WINDOWS
    private static byte[] GetOrCreateLinuxKey(string baseDir)
    {
        Directory.CreateDirectory(baseDir);
        var keyPath = Path.Combine(baseDir, ".key");
        if (File.Exists(keyPath))
        {
            var existing = File.ReadAllBytes(keyPath);
            if (existing.Length == 32)
            {
                RestrictFilePermissions(keyPath);
                return existing;
            }
        }

        var key = RandomNumberGenerator.GetBytes(32);
        File.WriteAllBytes(keyPath, key);
        RestrictFilePermissions(keyPath);
        return key;
    }
#endif
}
