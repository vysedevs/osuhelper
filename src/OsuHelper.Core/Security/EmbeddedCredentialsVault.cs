using System.Security.Cryptography;
using System.Text;

namespace OsuHelper.Core.Security;

/// <summary>
/// Stores OAuth 2.0 Client ID and Client Secret in AES-256-CBC encrypted chunks
/// with XOR-masked key material so no plaintext secret appears in compiled IL or binary strings.
/// Generate your local gitignored vault via tools/Seal-ClientSecret.ps1.
/// </summary>
public static class EmbeddedCredentialsVault
{
    private static readonly byte[] Salt = [0x3F, 0x0C, 0xE8, 0xB2, 0x98, 0x42, 0x5B, 0x6C];
    private static readonly byte[] MaskedKey = [0x45, 0x58, 0xF8, 0x5E, 0xE3, 0xB8, 0xE7, 0xCB, 0x57, 0x6F, 0x2B, 0xBC, 0x2B, 0xF5, 0x48, 0xD3, 0x4D, 0x95, 0x82, 0x7E, 0x3F, 0x5D, 0x96, 0xAB, 0x59, 0xE2, 0x76, 0x54, 0x8F, 0x9E, 0x3B, 0x9C];
    private static readonly byte[] MaskedIv = [0x71, 0xD6, 0xF2, 0xD0, 0x1B, 0x8F, 0x5F, 0x78, 0x6A, 0x42, 0x01, 0x4E, 0x40, 0x64, 0xBA, 0xB8];
    private static readonly byte[] EncryptedClientId = [0x83, 0xCF, 0x5E, 0x90, 0x39, 0x89, 0x40, 0x6D, 0xAE, 0xE6, 0x8E, 0xB6, 0x98, 0xD0, 0x33, 0xD9];

    private static readonly byte[] SecretChunk0 = [0xB6, 0xE9, 0x87, 0x66, 0xE8, 0xD3, 0x09, 0xA3, 0x42, 0xC5, 0x0E, 0x63, 0x55, 0xAD, 0x25, 0x7B];
    private static readonly byte[] SecretChunk1 = [0xCD, 0x88, 0xFA, 0xE1, 0xCB, 0xB5, 0xE7, 0x72, 0xD8, 0xBD, 0xE9, 0x3F, 0xB3, 0x55, 0x22, 0x2A];
    private static readonly byte[] SecretChunk2 = [0xA6, 0x34, 0xF4, 0x86, 0x2D, 0xAD, 0x82, 0x14, 0x63, 0xAC, 0x59, 0x52, 0xCF, 0x56, 0x1A, 0xB6];

    private static readonly byte[] PlaceholderSha256 = [0x46, 0xE6, 0x00, 0xDB, 0xD3, 0xD7, 0x72, 0xAF, 0x3E, 0xB3, 0x72, 0x7D, 0x29, 0x28, 0xD0, 0x21, 0xAE, 0x14, 0xA8, 0x9F, 0x2E, 0x26, 0xF7, 0x27, 0x42, 0x34, 0xCD, 0x97, 0xA5, 0x35, 0x79, 0xEA];

    public static async Task<T> UseCredentialsAsync<T>(Func<string, string, Task<T>> action)
    {
        var key = new byte[32];
        var iv = new byte[16];
        byte[]? cipherSecret = null;
        byte[]? idBytes = null;
        byte[]? secretBytes = null;

        try
        {
            for (int i = 0; i < 32; i++)
                key[i] = (byte)(MaskedKey[i] ^ Salt[i % 8] ^ (byte)((i * 37 + 19) & 0xFF));

            for (int i = 0; i < 16; i++)
                iv[i] = (byte)(MaskedIv[i] ^ Salt[7 - (i % 8)] ^ (byte)((i * 53 + 11) & 0xFF));

            cipherSecret = new byte[SecretChunk0.Length + SecretChunk1.Length + SecretChunk2.Length];
            Buffer.BlockCopy(SecretChunk0, 0, cipherSecret, 0, SecretChunk0.Length);
            Buffer.BlockCopy(SecretChunk1, 0, cipherSecret, SecretChunk0.Length, SecretChunk1.Length);
            Buffer.BlockCopy(SecretChunk2, 0, cipherSecret, SecretChunk0.Length + SecretChunk1.Length, SecretChunk2.Length);

            using var aes = Aes.Create();
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;
            aes.Key = key;
            aes.IV = iv;

            using var decryptor = aes.CreateDecryptor();
            idBytes = decryptor.TransformFinalBlock(EncryptedClientId, 0, EncryptedClientId.Length);
            secretBytes = decryptor.TransformFinalBlock(cipherSecret, 0, cipherSecret.Length);

            var secretHash = SHA256.HashData(secretBytes);
            if (CryptographicOperations.FixedTimeEquals(secretHash, PlaceholderSha256))
            {
                throw new InvalidOperationException(
                    "Placeholder Client Secret detected. Run tools/Seal-ClientSecret.ps1 with your osu! API v2 credentials and rebuild.");
            }

            string clientId = Encoding.UTF8.GetString(idBytes);
            string clientSecret = Encoding.UTF8.GetString(secretBytes);
            return await action(clientId, clientSecret);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(iv);
            if (cipherSecret is not null) CryptographicOperations.ZeroMemory(cipherSecret);
            if (idBytes is not null) CryptographicOperations.ZeroMemory(idBytes);
            if (secretBytes is not null) CryptographicOperations.ZeroMemory(secretBytes);
        }
    }
}
