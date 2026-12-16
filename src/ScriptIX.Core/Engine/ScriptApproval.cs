using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ScriptIX;

/// <summary>What a valid approval says.</summary>
public sealed record ApprovalInfo(string KeyId, string Approver, string Ticket, DateTime ExpiresUtc, string ScriptSha256);

/// <summary>
/// Four-eyes approval. A second person approves one exact script with their own key: SCRIPT.approval holds a
/// signed statement of the script's SHA-256, a change ticket, an expiry and the approver's name. Servers that
/// require approval (/etc/scriptix/require_approval or --require-approval) check it against the keys in
/// /etc/scriptix/approver_keys/ and refuse when the approver's key is the key that signed the script.
/// Only the statement lines are signed; the # lines are notes for people.
/// </summary>
public static class ScriptApproval
{
    public const string Begin = "-----BEGIN SIGNATURE-----", End = "-----END SIGNATURE-----";

    /// <summary>Same characters the script accepts for --ticket.</summary>
    public static string CleanTicket(string s) => Clean(s, c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '#' or '/' or '-');
    public static string CleanName(string s) => Clean(s, c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '@' or '-' or ' ').Trim();
    static string Clean(string s, Func<char, bool> ok) { var t = new string(s.Where(ok).ToArray()); return t.Length > 64 ? t[..64] : t; }

    static string Statement(string sha, string ticket, string approver, DateTime expiresUtc) =>
        "scriptix-approval 1\n" +
        "script-sha256 " + sha + "\n" +
        "ticket " + ticket + "\n" +
        "approver " + approver + "\n" +
        "expires " + expiresUtc.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture) + "\n";

    /// <summary>Writes SCRIPT.approval. Refuses when the script's own signature was made with this same key.</summary>
    public static (string Path, ApprovalInfo Info) Approve(string scriptPath, string privatePemPath, string ticket, string approver,
                                                         TimeSpan validFor, string? password = null)
    {
        if (validFor <= TimeSpan.Zero || validFor > TimeSpan.FromDays(90)) throw new ArgumentOutOfRangeException(nameof(validFor), "an approval is valid for 1 minute to 90 days");
        var t = CleanTicket(ticket);
        if (ticket.Length > 0 && t != ticket) throw new ArgumentException("the ticket may only contain letters, digits and . _ # / - (at most 64 characters)");
        var who = CleanName(approver);
        using var rsa = LoadPrivate(privatePemPath, password);
        var kid = ScriptSigner.KeyId(rsa);
        var sigFile = scriptPath + ".sig";
        if (File.Exists(sigFile))
        {
            var author = File.ReadLines(sigFile).Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("# keyid=", StringComparison.Ordinal))?[8..];
            if (author == kid) throw new InvalidOperationException($"this key ({kid}) signed the script: the approval must come from a second person with their own key");
        }
        var data = File.ReadAllBytes(scriptPath);
        var sha = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
        var exp = DateTime.UtcNow.Add(validFor);
        exp = new DateTime(exp.Year, exp.Month, exp.Day, exp.Hour, exp.Minute, 0, DateTimeKind.Utc);
        var stmt = Statement(sha, t, who, exp);
        var sig = Convert.ToBase64String(rsa.SignData(Encoding.ASCII.GetBytes(stmt), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        var sb = new StringBuilder()
            .Append("# ScriptIX approval: lets this exact script run where a second person's approval is required.\n")
            .Append("# keyid=").Append(kid).Append('\n')
            .Append("# approved=").Append(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))
            .Append(" for ").Append(Path.GetFileName(scriptPath)).Append('\n')
            .Append(stmt).Append(Begin).Append('\n');
        for (var i = 0; i < sig.Length; i += 64) sb.Append(sig, i, Math.Min(64, sig.Length - i)).Append('\n');
        sb.Append(End).Append('\n');
        var path = scriptPath + ".approval";
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        return (path, new ApprovalInfo(kid, who, t, exp, sha));
    }

    /// <summary>Checks SCRIPT.approval as a server would. Returns the approval, or throws FormatException with the reason.</summary>
    public static ApprovalInfo Verify(string scriptPath, string approverPublicPem, string? approvalPath = null, DateTime? nowUtc = null)
    {
        approvalPath ??= scriptPath + ".approval";
        if (!File.Exists(approvalPath)) throw new FormatException("no approval file: " + approvalPath);
        var lines = File.ReadAllText(approvalPath).Replace("\r", "").Split('\n');
        int b = Array.IndexOf(lines, Begin), e = Array.IndexOf(lines, End);
        if (b < 0 || e < b) throw new FormatException("the approval has no signature block");
        var stmt = string.Concat(lines.Take(b).Where(l => !l.StartsWith('#')).Select(l => l + "\n"));
        if (!stmt.StartsWith("scriptix-approval 1\n", StringComparison.Ordinal)) throw new FormatException("not a ScriptIX approval (version 1)");
        byte[] raw;
        try { raw = Convert.FromBase64String(string.Concat(lines[(b + 1)..e]).Replace(" ", "")); }
        catch (FormatException) { throw new FormatException("the approval's signature is not valid base64"); }
        using var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(approverPublicPem));
        if (!rsa.VerifyData(Encoding.ASCII.GetBytes(stmt), raw, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
            throw new FormatException("the approval is not signed by this key (it was changed, or made with another key)");
        string V(string k) => stmt.Split('\n').FirstOrDefault(l => l.StartsWith(k + " ", StringComparison.Ordinal))?[(k.Length + 1)..] ?? "";
        var sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(scriptPath))).ToLowerInvariant();
        if (V("script-sha256") != sha) throw new FormatException("the approval is for another script (the script was changed after it was approved)");
        if (!DateTime.TryParseExact(V("expires"), "yyyyMMddHHmm", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var exp))
            throw new FormatException("the approval has no valid expiry");
        if ((nowUtc ?? DateTime.UtcNow) > exp.AddSeconds(59)) throw new FormatException($"the approval expired at {exp:yyyy-MM-dd HH:mm} UTC");
        return new ApprovalInfo(ScriptSigner.KeyId(rsa), V("approver"), V("ticket"), exp, sha);
    }

    static RSA LoadPrivate(string path, string? password)
    {
        var rsa = RSA.Create();
        var pem = File.ReadAllText(path);
        if (pem.Contains("ENCRYPTED PRIVATE KEY", StringComparison.Ordinal))
        {
            if (string.IsNullOrEmpty(password)) throw new CryptographicException("the private key is encrypted: a password is needed");
            rsa.ImportFromEncryptedPem(pem, password);
        }
        else rsa.ImportFromPem(pem);
        return rsa;
    }

    /// <summary>"8h", "3d", "90m" or a number of hours.</summary>
    public static TimeSpan ParseValidity(string s)
    {
        s = s.Trim().ToLowerInvariant();
        if (s.Length == 0) throw new FormatException("empty validity");
        var unit = char.IsLetter(s[^1]) ? s[^1] : 'h';
        var n = double.Parse(char.IsLetter(s[^1]) ? s[..^1] : s, CultureInfo.InvariantCulture);
        return unit switch { 'm' => TimeSpan.FromMinutes(n), 'h' => TimeSpan.FromHours(n), 'd' => TimeSpan.FromDays(n), _ => throw new FormatException("use m, h or d, for example 8h") };
    }
}
