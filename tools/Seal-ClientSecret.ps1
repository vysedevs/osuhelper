param(
    [Parameter(Mandatory = $true)]
    [string]$ClientId,
    [Parameter(Mandatory = $true)]
    [string]$ClientSecret,
    [string]$OutputPath = ""
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $targetPath = Join-Path $repoRoot "src\OsuHelper.Core\Security\EmbeddedCredentialsVault.Local.cs"
} else {
    $targetPath = $OutputPath
}

$targetDir = Split-Path -Parent $targetPath
if (-not (Test-Path $targetDir)) {
    New-Item -ItemType Directory -Force -Path $targetDir | Out-Null
}

function ConvertTo-CSharpByteLiteral([byte[]]$Bytes) {
    return ($Bytes | ForEach-Object { "0x{0:X2}" -f $_ }) -join ", "
}

$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$key = New-Object byte[] 32
$iv = New-Object byte[] 16
$salt = New-Object byte[] 8
$rng.GetBytes($key)
$rng.GetBytes($iv)
$rng.GetBytes($salt)

$plainIdBytes = [System.Text.Encoding]::UTF8.GetBytes($ClientId.Trim())
$plainSecretBytes = [System.Text.Encoding]::UTF8.GetBytes($ClientSecret.Trim())

$aes = [System.Security.Cryptography.Aes]::Create()
$aes.Mode = [System.Security.Cryptography.CipherMode]::CBC
$aes.Padding = [System.Security.Cryptography.PaddingMode]::PKCS7
$aes.Key = $key
$aes.IV = $iv

$encryptor = $aes.CreateEncryptor()
$cipherSecret = $encryptor.TransformFinalBlock($plainSecretBytes, 0, $plainSecretBytes.Length)
$cipherId = $encryptor.TransformFinalBlock($plainIdBytes, 0, $plainIdBytes.Length)

# Mask key and IV with XOR + position-dependent rotation
$maskedKey = New-Object byte[] 32
for ($i = 0; $i -lt 32; $i++) {
    $maskedKey[$i] = $key[$i] -bxor $salt[$i % 8] -bxor [byte]((($i * 37) + 19) -band 0xFF)
}

$maskedIv = New-Object byte[] 16
for ($i = 0; $i -lt 16; $i++) {
    $maskedIv[$i] = $iv[$i] -bxor $salt[(7 - ($i % 8))] -bxor [byte]((($i * 53) + 11) -band 0xFF)
}

# Split encrypted secret into 3 chunks so it never sits contiguously in PE .rdata
$len = $cipherSecret.Length
$c1End = [Math]::Max(1, [int][Math]::Floor($len / 3))
$c2End = [Math]::Max($c1End + 1, [int][Math]::Floor(($len * 2) / 3))
$chunk0 = $cipherSecret[0..($c1End - 1)]
$chunk1 = $cipherSecret[$c1End..($c2End - 1)]
$chunk2 = $cipherSecret[$c2End..($len - 1)]

$sha = [System.Security.Cryptography.SHA256]::Create()
$placeholderHash = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes("REPLACE_WITH_YOUR_OSU_CLIENT_SECRET"))

$code = @"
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
    private static readonly byte[] Salt = [$(ConvertTo-CSharpByteLiteral $salt)];
    private static readonly byte[] MaskedKey = [$(ConvertTo-CSharpByteLiteral $maskedKey)];
    private static readonly byte[] MaskedIv = [$(ConvertTo-CSharpByteLiteral $maskedIv)];
    private static readonly byte[] EncryptedClientId = [$(ConvertTo-CSharpByteLiteral $cipherId)];

    private static readonly byte[] SecretChunk0 = [$(ConvertTo-CSharpByteLiteral $chunk0)];
    private static readonly byte[] SecretChunk1 = [$(ConvertTo-CSharpByteLiteral $chunk1)];
    private static readonly byte[] SecretChunk2 = [$(ConvertTo-CSharpByteLiteral $chunk2)];

    private static readonly byte[] PlaceholderSha256 = [$(ConvertTo-CSharpByteLiteral $placeholderHash)];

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
"@

Set-Content -Path $targetPath -Value $code -Encoding UTF8
Write-Host "Sealed obfuscated OAuth credentials into $targetPath"
