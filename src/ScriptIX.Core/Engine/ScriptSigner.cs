using System.Security.Cryptography;
using System.Text;

namespace ScriptIX;

/// <summary>
/// Detached RSA-SHA256 signatures for generated scripts. The signature covers the WHOLE file as it is on disk
/// (header and body) and lives in SCRIPT.sig, outside the script, so editing the script and recomputing the
/// hash stored inside it can no longer make a script look authentic. The server checks it with
/// <c>openssl dgst -sha256 -verify KEY.pem -signature SIG SCRIPT</c> (PKCS#1 v1.5), against a public key
/// that the administrator installed in /etc/scriptix/trusted_keys/. The private key never leaves the signer.
/// </summary>
public static class ScriptSigner
{
    /// <summary>Creates a key pair. The private key is PKCS#8 PEM (encrypted when a password is given), the public key SPKI PEM.</summary>
    public static string GenerateKeyPair(string privatePemPath, string publicPemPath, string? password = null, int bits = 3072)
    {
        if (bits < 2048 || bits > 8192) throw new ArgumentOutOfRangeException(nameof(bits), "use 2048 to 8192 bits");
        if (File.Exists(privatePemPath)) throw new IOException("will not overwrite an existing private key: " + privatePemPath);
        using var rsa = RSA.Create(bits);
        var priv = string.IsNullOrEmpty(password)
            ? rsa.ExportPkcs8PrivateKeyPem()
            : rsa.ExportEncryptedPkcs8PrivateKeyPem(password, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 200_000));
        File.WriteAllText(privatePemPath, priv.Replace("\r\n", "\n") + "\n", new UTF8Encoding(false));
        TryRestrict(privatePemPath);
        File.WriteAllText(publicPemPath, rsa.ExportSubjectPublicKeyInfoPem().Replace("\r\n", "\n") + "\n", new UTF8Encoding(false));
        return KeyId(rsa);
    }

    /// <summary>First 16 hex characters of the SHA-256 of the DER public key; the server prints the same value.</summary>
    public static string KeyId(RSA rsa) => Convert.ToHexString(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo())).ToLowerInvariant().Substring(0, 16);

    public static string KeyIdFromPublicPem(string publicPemPath)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(publicPemPath));
        return KeyId(rsa);
    }

    /// <summary>Signs the file's bytes and writes FILE.sig (base64, 64 columns, LF). Returns the signature path and key id.</summary>
    public static (string SigPath, string KeyId) Sign(string scriptPath, string privatePemPath, string? password = null, string signer = "")
    {
        var data = File.ReadAllBytes(scriptPath);   // the exact bytes on disk, never a re-encoded copy
        using var rsa = RSA.Create();
        var pem = File.ReadAllText(privatePemPath);
        if (pem.Contains("ENCRYPTED PRIVATE KEY", StringComparison.Ordinal))
        {
            if (string.IsNullOrEmpty(password)) throw new CryptographicException("the private key is encrypted: a password is needed");
            rsa.ImportFromEncryptedPem(pem, password);
        }
        else rsa.ImportFromPem(pem);
        var sig = rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var b64 = Convert.ToBase64String(sig);
        var sb = new StringBuilder();
        // Informational header: NOT covered by the signature. The server shows the key id it actually verified with,
        // and uses the claimed one only to explain a failure (for example, "unknown key id").
        var who = new string(signer.Where(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '@' or '-' or ' ').ToArray());
        sb.Append("# scriptix-signature 1\n")
          .Append("# alg=rsa-sha256-pkcs1\n")
          .Append("# keyid=").Append(KeyId(rsa)).Append('\n')
          .Append("# signer=").Append(who).Append('\n')
          .Append("# scriptix_version=").Append(AppInfo.Version).Append('\n')
          .Append("# generated=").Append(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture)).Append('\n')
          .Append("# artifact_sha256=").Append(Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant()).Append('\n');
        for (var i = 0; i < b64.Length; i += 64) sb.Append(b64, i, Math.Min(64, b64.Length - i)).Append('\n');
        var sigPath = scriptPath + ".sig";
        File.WriteAllText(sigPath, sb.ToString(), new UTF8Encoding(false));
        return (sigPath, KeyId(rsa));
    }

    /// <summary>True when SCRIPT.sig verifies against the public key.</summary>
    public static bool Verify(string scriptPath, string publicPemPath, string? sigPath = null)
    {
        sigPath ??= scriptPath + ".sig";
        if (!File.Exists(sigPath)) return false;
        try
        {
            var raw = Convert.FromBase64String(string.Concat(File.ReadAllLines(sigPath).Where(l => !l.StartsWith('#')).SelectMany(l => l).Where(c => !char.IsWhiteSpace(c))));
            using var rsa = RSA.Create();
            rsa.ImportFromPem(File.ReadAllText(publicPemPath));
            return rsa.VerifyData(File.ReadAllBytes(scriptPath), raw, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        catch (Exception e) when (e is FormatException or CryptographicException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Where the app finds the signing key: %LOCALAPPDATA%\ScriptIX\signing.json with {"KeyPath":"...","Signer":"...","PasswordEnv":"VAR"}.
    /// The password is never stored: PasswordEnv only names an environment variable. No file means "do not sign".
    /// </summary>
    public static string ConfigPath => Path.Combine(global::ScriptIX.AppPaths.DataDir, "signing.json");

    sealed record SigningConfig(string KeyPath = "", string Signer = "", string PasswordEnv = "");

    /// <summary>Signs the script file when a signing key is configured; returns the one-line base64 signature, or "" when not configured.</summary>
    public static string SignIfConfigured(string scriptPath)
    {
        if (!File.Exists(ConfigPath)) return "";
        var cfg = System.Text.Json.JsonSerializer.Deserialize<SigningConfig>(File.ReadAllText(ConfigPath));
        if (cfg == null || cfg.KeyPath.Length == 0) return "";
        var pw = cfg.PasswordEnv.Length > 0 ? Environment.GetEnvironmentVariable(cfg.PasswordEnv) : null;
        var (sigPath, _) = Sign(scriptPath, cfg.KeyPath, pw, cfg.Signer.Length > 0 ? cfg.Signer : Environment.UserName);
        // the one-line body only: the informational # lines stay in the .sig file next to the script on this PC
        return string.Concat(File.ReadAllLines(sigPath).Where(l => !l.StartsWith('#')).SelectMany(l => l).Where(c => !char.IsWhiteSpace(c)));
    }

    static void TryRestrict(string path)
    {
        try
        {
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { }
    }
}
