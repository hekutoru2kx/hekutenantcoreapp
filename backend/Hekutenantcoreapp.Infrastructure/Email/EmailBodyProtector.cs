using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace Hekutenantcoreapp.Infrastructure.Email;

// Encrypts queued email bodies (AES-256-GCM). The key is derived from Jwt:Key, which every
// environment already has and which survives restarts and deploys. After changing Jwt:Key, emails
// still waiting can't be read; they are marked as failed after EmailOutboxProcessor.MaxAge.
public class EmailBodyProtector
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] _key;

    public EmailBodyProtector(IConfiguration configuration)
    {
        var secret = configuration["Jwt:Key"];
        if (string.IsNullOrEmpty(secret))
            throw new InvalidOperationException("Jwt:Key is required to encrypt queued emails.");

        var secretBytes = Encoding.UTF8.GetBytes(secret);
        _key = Derive(secretBytes, "email-outbox-body-v1", 32);
        KeyId = Convert.ToHexString(Derive(secretBytes, "email-outbox-key-id-v1", 8));
    }

    // Identifies the key without revealing it.
    public string KeyId { get; }

    public string Protect(string body)
    {
        var plain = Encoding.UTF8.GetBytes(body);
        var output = new byte[NonceSize + TagSize + plain.Length];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plain, output.AsSpan(NonceSize + TagSize), output.AsSpan(NonceSize, TagSize));
        return Convert.ToBase64String(output);
    }

    public string Unprotect(string protectedBody)
    {
        var input = Convert.FromBase64String(protectedBody);
        var plain = new byte[input.Length - NonceSize - TagSize];

        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(input.AsSpan(0, NonceSize), input.AsSpan(NonceSize + TagSize), input.AsSpan(NonceSize, TagSize), plain);
        return Encoding.UTF8.GetString(plain);
    }

    private static byte[] Derive(byte[] secret, string purpose, int length) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, length, info: Encoding.UTF8.GetBytes(purpose));
}
