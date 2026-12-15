using System.Text.Json;
using System.Text.RegularExpressions;

namespace ScriptIX;

/// <summary>
/// A saved place where the servers send verified copies of a run's reports and logs (see --collect in the generated script).
/// A profile never holds a password: ssh uses key login, and the key is only a path on the machine that runs the script.
/// </summary>
public sealed class DeliveryProfile : System.ComponentModel.INotifyPropertyChanged
{
    bool enabled = true;
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    public static readonly string[] AllCategories = { "reports", "csv", "summary", "logs", "audit", "debug", "changes" };
    public const int MaxPerRun = 5;

    public string Name { get; set; } = "";
    /// <summary>[USER@]HOST[:PORT] (ssh key login) or an absolute folder (for example an NFS share).</summary>
    public string Destination { get; set; } = "";
    /// <summary>Comma separated categories, or "all".</summary>
    public string Categories { get; set; } = "all";
    public string Dir { get; set; } = "";
    public string Group { get; set; } = "";
    public string KeyFile { get; set; } = "";
    public string KnownHostsFile { get; set; } = "";
    public bool OnlyWhenFailed { get; set; }
    public bool AllowUnverified { get; set; }
    public bool Enabled
    {
        get => enabled;
        set { if (enabled == value) return; enabled = value; PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Enabled))); }
    }

    static readonly Regex PathRx = new(@"^[A-Za-z0-9._/~-]{1,200}$", RegexOptions.Compiled);
    static readonly Regex DestFolder = new(@"^/[A-Za-z0-9._/~-]{1,200}$", RegexOptions.Compiled);
    static readonly Regex DestHost = new(@"^([A-Za-z0-9_][A-Za-z0-9._-]{0,60}@)?[A-Za-z0-9][A-Za-z0-9.-]{0,100}(:[0-9]{1,5})?$", RegexOptions.Compiled);
    static readonly Regex GroupRx = new(@"^[A-Za-z0-9_][A-Za-z0-9._-]{0,60}$", RegexOptions.Compiled);

    /// <summary>The same rules the script applies on the server, so a value that passes here is accepted there.</summary>
    public static bool ValueAllowed(string option, string value)
    {
        if (value.Contains("..", StringComparison.Ordinal)) return false;
        return option switch
        {
            "--collect" => DestFolder.IsMatch(value) || (!value.StartsWith('/') && DestHost.IsMatch(value) && PortOk(value)),
            "--collect-files" => CategoriesOk(value),
            "--collect-dir" => PathRx.IsMatch(value),
            "--collect-group" => GroupRx.IsMatch(value),
            "--collect-key" or "--collect-known-hosts" => PathRx.IsMatch(value),
            "--collect-port" => Regex.IsMatch(value, @"^[0-9]{1,5}$") && int.Parse(value, System.Globalization.CultureInfo.InvariantCulture) is >= 1 and <= 65535,
            "--collect-when" => value is "always" or "fail",
            _ => false,
        };
    }

    static bool PortOk(string dest)
    {
        var i = dest.LastIndexOf(':');
        return i < 0 || (int.TryParse(dest[(i + 1)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var p) && p is >= 1 and <= 65535);
    }

    public static bool CategoriesOk(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        foreach (var c in value.Split(','))
            if (c != "all" && Array.IndexOf(AllCategories, c) < 0) return false;
        return true;
    }

    /// <summary>Problems in plain words; empty when the profile can be used.</summary>
    public IReadOnlyList<string> Problems()
    {
        var p = new List<string>();
        if (string.IsNullOrWhiteSpace(Name)) p.Add("Give the destination a name.");
        if (!ValueAllowed("--collect", Destination)) p.Add("The destination must be USER@HOST (or USER@HOST:PORT) with a key login, or an absolute folder such as /mnt/reports. Passwords are never used.");
        if (!CategoriesOk(Categories)) p.Add("Choose what to send: " + string.Join(", ", AllCategories) + " or all.");
        if (Dir.Length > 0 && !ValueAllowed("--collect-dir", Dir)) p.Add("The base folder may only use letters, digits and . _ - /");
        if (Group.Length > 0 && !ValueAllowed("--collect-group", Group)) p.Add("The customer or group name may only use letters, digits and . _ -");
        // Key files are paths on the machine that runs the script (Windows paths with a drive letter or spaces cannot be used there).
        if (KeyFile.Length > 0 && !ValueAllowed("--collect-key", KeyFile)) p.Add("The key file path may only use letters, digits and . _ - / ~ (a path as the server sees it).");
        if (KnownHostsFile.Length > 0 && !ValueAllowed("--collect-known-hosts", KnownHostsFile)) p.Add("The known_hosts path may only use letters, digits and . _ - / ~");
        return p;
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsFolder => Destination.StartsWith('/');

    /// <summary>Script arguments for this destination. Order matters: --collect-files applies to the --collect after it.</summary>
    public IEnumerable<string> ToArguments()
    {
        var bad = Problems();
        if (bad.Count > 0) throw new FormatException(string.Join(" ", bad));
        yield return "--collect-files"; yield return Categories;
        yield return "--collect"; yield return Destination;
        if (Dir.Length > 0) { yield return "--collect-dir"; yield return Dir; }
        if (Group.Length > 0) { yield return "--collect-group"; yield return Group; }
        if (KeyFile.Length > 0 && !IsFolder) { yield return "--collect-key"; yield return KeyFile; }
        if (KnownHostsFile.Length > 0 && !IsFolder) { yield return "--collect-known-hosts"; yield return KnownHostsFile; }
        if (OnlyWhenFailed) { yield return "--collect-when"; yield return "fail"; }
        if (AllowUnverified) yield return "--collect-allow-unverified";
    }

    /// <summary>Arguments for every enabled profile, at most five. The script checks everything again on the server.</summary>
    public static string BuildArguments(IEnumerable<DeliveryProfile> profiles)
    {
        var use = profiles.Where(p => p.Enabled).ToList();
        if (use.Count > MaxPerRun) throw new FormatException($"A run can send to at most {MaxPerRun} destinations; {use.Count} are switched on.");
        return string.Join(" ", use.SelectMany(p => p.ToArguments()));
    }
}

/// <summary>Saved destinations, %LOCALAPPDATA%\ScriptIX\delivery.json. A damaged file means "no destinations", never a crash.</summary>
public sealed class DeliveryProfileStore
{
    readonly IFileService files;
    readonly string path;

    public DeliveryProfileStore(IFileService files, string? path = null)
    {
        this.files = files;
        this.path = path ?? System.IO.Path.Combine(global::ScriptIX.AppPaths.DataDir, "delivery.json");
    }

    public List<DeliveryProfile> Load()
    {
        try
        {
            if (!files.Exists(path)) return new();
            var d = JsonSerializer.Deserialize<DeliveryFile>(files.ReadAllText(path));
            return d?.Profiles?.Where(p => p != null).ToList() ?? new();
        }
        catch (Exception) { return new(); }
    }

    public void Save(IEnumerable<DeliveryProfile> profiles) =>
        files.WriteAllText(path, JsonSerializer.Serialize(new DeliveryFile { Schema = 1, Profiles = profiles.ToList() }, new JsonSerializerOptions { WriteIndented = true }));

    sealed class DeliveryFile
    {
        public int Schema { get; set; } = 1;
        public List<DeliveryProfile>? Profiles { get; set; }
    }
}

/// <summary>One line of delivery_status.txt: time|dest|cats|state|runid|files=N|bytes=N|verified=|detail.</summary>
public sealed record DeliveryRecord(string Time, string Destination, string Categories, string State, string RunId, int Files, long Bytes, string Verified, string Detail)
{
    public bool Delivered => State is "delivered" or "delivered_unverified";

    public string Words => State switch
    {
        "delivered" => "Delivered and verified",
        "delivered_unverified" => "Delivered (size checked only, no SHA-256 tool on the server)",
        "conflict" => "NOT sent: a different copy already exists there (never overwritten)",
        "no_files" => "Nothing to send",
        _ => "Failed",
    };

    /// <summary>The last state of each destination; text that is not in the expected shape is skipped.</summary>
    public static IReadOnlyList<DeliveryRecord> Parse(string text)
    {
        var last = new Dictionary<string, DeliveryRecord>();
        foreach (var line in text.Split('\n'))
        {
            var f = line.TrimEnd('\r').Split('|');
            if (f.Length < 9) continue;
            int.TryParse(f[5].Replace("files=", ""), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n);
            long.TryParse(f[6].Replace("bytes=", ""), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var b);
            last[f[1]] = new DeliveryRecord(f[0], f[1], f[2], f[3], f[4], n, b, f[7].Replace("verified=", ""), string.Join("|", f.Skip(8)));
        }
        return last.Values.ToList();
    }
}
