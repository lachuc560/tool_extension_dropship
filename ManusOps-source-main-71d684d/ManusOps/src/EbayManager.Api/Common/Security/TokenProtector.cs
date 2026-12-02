using System.Security.Cryptography;
using System.Text;

namespace EbayManager.Api.Common.Security;

public interface ITokenProtector
{
    string Protect(string plaintext);
    string Unprotect(string protectedText);
}

public class TokenProtector : ITokenProtector
{
    private readonly byte[] _key;

    public TokenProtector(byte[] key)
    {
        if (key.Length is not 16 and not 24 and not 32)
        {
            throw new InvalidOperationException("TOKEN_ENCRYPTION_KEY must decode to 16, 24, or 32 bytes.");
        }

        _key = key;
    }

    public string Protect(string plaintext)
    {
        ArgumentException.ThrowIfNullOrEmpty(plaintext);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var cipher = new byte[plainBytes.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(_key, 16);
        aes.Encrypt(nonce, plainBytes, cipher, tag);
        return $"v1.{Convert.ToBase64String(nonce)}.{Convert.ToBase64String(cipher)}.{Convert.ToBase64String(tag)}";
    }

    public string Unprotect(string protectedText)
    {
        ArgumentException.ThrowIfNullOrEmpty(protectedText);
        var parts = protectedText.Split('.');
        if (parts.Length != 4 || parts[0] != "v1")
        {
            throw new CryptographicException("Encrypted token format is invalid.");
        }

        var nonce = Convert.FromBase64String(parts[1]);
        var cipher = Convert.FromBase64String(parts[2]);
        var tag = Convert.FromBase64String(parts[3]);
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(_key, 16);
        aes.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }
}

public static class TokenEncryptionKey
{
    public static byte[] LoadAndPersist(IConfiguration configuration, IHostEnvironment environment)
    {
        var configured = configuration["TOKEN_ENCRYPTION_KEY"];
        var keyPath = ResolveKeyPath(configuration, environment);

        if (!string.IsNullOrWhiteSpace(configured))
        {
            var bytes = Decode(configured);
            PersistIfNeeded(keyPath, configured, environment);
            return bytes;
        }

        if (File.Exists(keyPath))
        {
            return Decode(File.ReadAllText(keyPath).Trim());
        }

        if (environment.IsEnvironment("Testing"))
        {
            return Encoding.UTF8.GetBytes("TEST_TOKEN_ENCRYPTION_KEY_32B!!!");
        }

        throw new InvalidOperationException(
            "TOKEN_ENCRYPTION_KEY is missing. Add it to .env and keep a backup in the keys folder.");
    }

    private static string ResolveKeyPath(IConfiguration configuration, IHostEnvironment environment)
    {
        var configured = configuration["TOKEN_ENCRYPTION_KEY_PATH"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(configured);
        }

        var contentKeys = Path.Combine(environment.ContentRootPath, "keys", "token-encryption.key");
        var repoKeys = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", "..", "keys", "token-encryption.key"));
        if (File.Exists(contentKeys))
        {
            return contentKeys;
        }

        if (File.Exists(repoKeys))
        {
            return repoKeys;
        }

        return Directory.Exists(Path.GetDirectoryName(repoKeys)!) ? repoKeys : contentKeys;
    }

    private static void PersistIfNeeded(string keyPath, string value, IHostEnvironment environment)
    {
        if (environment.IsEnvironment("Testing"))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(keyPath)!);
        if (!File.Exists(keyPath))
        {
            File.WriteAllText(keyPath, value.Trim());
        }
    }

    private static byte[] Decode(string value)
    {
        try
        {
            var bytes = Convert.FromBase64String(value.Trim());
            if (bytes.Length is 16 or 24 or 32)
            {
                return bytes;
            }
        }
        catch (FormatException)
        {
            // Fall through to UTF-8 for local test keys.
        }

        var utf8 = Encoding.UTF8.GetBytes(value.Trim());
        if (utf8.Length is 16 or 24 or 32)
        {
            return utf8;
        }

        throw new InvalidOperationException("TOKEN_ENCRYPTION_KEY must be 16, 24, or 32 bytes.");
    }
}
