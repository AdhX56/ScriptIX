using System.Text;
using System.Text.RegularExpressions;

namespace ScriptIX;

/// <summary>How the script file gets onto a server.</summary>
public enum SshTransfer
{
    /// <summary>Best fit: one login (pipe) when no sudo and no questions, else scp, retried with the old scp protocol and then sftp.</summary>
    Auto,
    /// <summary>The file travels inside the ssh session itself (cat). Needs nothing but ssh on both sides.</summary>
    Pipe,
    /// <summary>scp (OpenSSH 9 and later speak SFTP underneath).</summary>
    Scp,
    /// <summary>scp -O: the old scp protocol, for old servers, AIX and appliances that have no SFTP subsystem.</summary>
    ScpLegacy,
    /// <summary>sftp, for servers where scp is disabled or the login shell prints text.</summary>
    Sftp,
    /// <summary>rsync over ssh. Needs rsync on this PC and on the server.</summary>
    Rsync,
}

public static class SshTransfers
{
    public static readonly IReadOnlyList<(SshTransfer Method, string Name, string Help)> All = new[]
    {
        (SshTransfer.Auto,      "Automatic",       "One login when it can, else scp; if scp fails it tries the old scp protocol and then sftp."),
        (SshTransfer.Pipe,      "Over the ssh login", "The file goes through the ssh session. Works wherever you can log in, even if scp and sftp are blocked."),
        (SshTransfer.Scp,       "scp",             "The usual copy command. Needs the scp or sftp service on the server."),
        (SshTransfer.ScpLegacy, "scp (old protocol)", "scp -O. For older servers, AIX and firewalls or appliances that have no SFTP service."),
        (SshTransfer.Sftp,      "sftp",            "For servers where scp is turned off. Needs the SFTP subsystem."),
        (SshTransfer.Rsync,     "rsync",           "Needs rsync installed on this PC and on the server."),
    };
    public static string Name(SshTransfer m) => All.First(x => x.Method == m).Name;

    /// <summary>Asks how the file should get onto the server(s). null = cancelled.</summary>
    public static (SshTransfer Method, bool Remember)? Ask(IDialogService dialogs, int servers, bool canRemember)
    {
        var options = All.Select(x => new ChoiceOption(x.Name, x.Help)).ToList();
        var text = (servers > 1 ? $"How should the script be copied to the {servers} servers?" : "How should the script be copied to the server?") +
                   "\n\nIf you are not sure, keep Automatic. If a copy fails, run it again and pick another one. No connection from this PC at all (air-gapped)? Cancel and use Without SSH on the Script page.";
        var r = dialogs.Pick("Copy method", text, options, 0, canRemember ? "Remember this choice for these servers (the list then does not ask again)" : null);
        return r is { } p ? (All[p.Index].Method, p.Remember) : null;
    }
}

/// <summary>Which program on this PC makes the connection.</summary>
public enum SshClient
{
    /// <summary>Windows' own OpenSSH (ssh, scp, sftp). Supports jump hosts and extra options.</summary>
    OpenSsh,
    /// <summary>PuTTY's plink, pscp and psftp, for PCs that have PuTTY but no OpenSSH. No jump host or extra options here.</summary>
    Putty,
}

/// <param name="Jump">bastion hosts to go through, e.g. "ops@bastion:2222" or "hop1,hop2"; "" = direct</param>
/// <param name="Options">extra ssh options for old servers, e.g. "HostKeyAlgorithms=+ssh-rsa KexAlgorithms=+diffie-hellman-group14-sha1"; "" = none</param>
public sealed record SshTarget(string Hosts, string User, int Port, string KeyFile, bool Sudo, SshTransfer Transfer = SshTransfer.Auto,
                               string Jump = "", string Options = "", SshClient Client = SshClient.OpenSsh);

/// <summary>What to run on every server of one batch. The parts may have no quotes, % or line breaks.</summary>
/// <param name="Payload">a file next to the batch file that is copied to the server, or ""</param>
/// <param name="Prepare">must work, or nothing else runs; or ""</param>
/// <param name="Run">the work. {sudo} stands for "sudo " or nothing</param>
/// <param name="Results">what prints the results file, whatever Run's exit code was; or ""</param>
/// <param name="Cleanup">remove the folder on the server afterwards</param>
/// <param name="Questions">Run asks something, so it needs the keyboard</param>
/// <param name="Signature">single-line base64 of the detached signature (SCRIPT.sig) of Payload; it is written next to the script on the server so that --prod can verify it, or ""</param>
public sealed record SshJob(string Payload, string Prepare, string Run, string Results, bool Cleanup, bool Questions = false, string Signature = "");

/// <summary>
/// Builds a console batch file that works on servers with Windows' own ssh. ssh itself asks for the
/// password in that window: ScriptIX never sees it, and nothing is stored.
/// </summary>
public static class SshRun
{
    static readonly Regex HostOk = new(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,252}$", RegexOptions.Compiled);
    static readonly Regex UserOk = new(@"^[A-Za-z_][A-Za-z0-9._-]{0,63}$", RegexOptions.Compiled);

    static readonly Regex HopOk = new(@"^([A-Za-z_][A-Za-z0-9._-]{0,63}@)?[A-Za-z0-9][A-Za-z0-9._-]{0,252}(:[0-9]{1,5})?$", RegexOptions.Compiled);
    static readonly Regex OptValueOk = new(@"^[A-Za-z0-9+,._@:/-]*$", RegexOptions.Compiled);
    /// only options that change how the connection is made; nothing that can run a command
    static readonly HashSet<string> AllowedOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "HostKeyAlgorithms", "PubkeyAcceptedAlgorithms", "PubkeyAcceptedKeyTypes", "KexAlgorithms", "Ciphers", "MACs",
        "StrictHostKeyChecking", "UserKnownHostsFile", "GlobalKnownHostsFile", "HostKeyAlias", "CheckHostIP", "VerifyHostKeyDNS",
        "PreferredAuthentications", "IdentitiesOnly", "AddressFamily", "NumberOfPasswordPrompts", "ConnectTimeout",
        "ServerAliveInterval", "ServerAliveCountMax", "ForwardAgent",
    };

    /// <summary>"a@h1:22, h2" gives the hops; throws FormatException when one can't be used safely on a command line.</summary>
    public static List<string> ParseJump(string text)
    {
        var l = new List<string>();
        foreach (var hop in (text ?? "").Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!HopOk.IsMatch(hop)) throw new FormatException($"\"{hop}\" isn't a jump host. Write it like user@bastion or user@bastion:2222; several hops are separated by commas.");
            var c = hop.LastIndexOf(':');
            if (c > 0 && (!int.TryParse(hop[(c + 1)..], out var port) || port is < 1 or > 65535)) throw new FormatException($"The port of the jump host \"{hop}\" must be between 1 and 65535.");
            l.Add(hop);
        }
        return l;
    }

    /// <summary>"-o A=b -o C=d" or "A=b C=d" gives ["A=b","C=d"]; throws FormatException for anything else.</summary>
    public static List<string> ParseOptions(string text)
    {
        var l = new List<string>();
        var tok = (text ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < tok.Length; i++)
        {
            var t = tok[i];
            if (t == "-o") { if (++i >= tok.Length) throw new FormatException("-o needs an option after it, like -o HostKeyAlgorithms=+ssh-rsa."); t = tok[i]; }
            else if (t.StartsWith("-o", StringComparison.Ordinal)) t = t[2..];
            var eq = t.IndexOf('=');
            if (eq <= 0) throw new FormatException($"\"{t}\" isn't an ssh option. Write it like HostKeyAlgorithms=+ssh-rsa.");
            var k = t[..eq]; var v = t[(eq + 1)..];
            if (!AllowedOptions.Contains(k)) throw new FormatException($"The ssh option {k} can't be used here. Allowed: {string.Join(", ", AllowedOptions.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))}.");
            if (!OptValueOk.IsMatch(v)) throw new FormatException($"The value of {k} has characters that can't be used here (use letters, digits and + , . _ @ : / -).");
            l.Add(k + "=" + v);
        }
        return l;
    }

    public static List<string> Hosts(string text) =>
        text.Split(new[] { ',', ';', ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// Throws FormatException with a message for the user when something can't be used safely on a command line.
    public static void Check(SshTarget t)
    {
        var hosts = Hosts(t.Hosts);
        if (hosts.Count == 0) throw new FormatException("Type the server name or IP address.");
        if (hosts.FirstOrDefault(h => !HostOk.IsMatch(h)) is { } bad) throw new FormatException($"\"{bad}\" isn't a server name or IPv4 address.");
        if (!UserOk.IsMatch(t.User)) throw new FormatException("Type the user name to log in with (letters, digits, . _ -).");
        if (t.Port is < 1 or > 65535) throw new FormatException("The port must be between 1 and 65535.");
        if (t.KeyFile.Length > 0 && (t.KeyFile.IndexOfAny(new[] { '"', '%', '!', '^', '&', '<', '>', '|', '\r', '\n' }) >= 0))
            throw new FormatException("The key file's path has characters that can't be used here. Copy the key to a simpler folder.");
        ParseJump(t.Jump);
        ParseOptions(t.Options);
        if (t.Client == SshClient.Putty)
        {
            if (t.Jump.Trim().Length > 0 || t.Options.Trim().Length > 0)
                throw new FormatException("PuTTY mode has no jump host or extra ssh options here. Use OpenSSH for those, or clear the fields.");
            if (t.Transfer is SshTransfer.Pipe or SshTransfer.Rsync)
                throw new FormatException("PuTTY copies with pscp or psftp. Pick Automatic, scp or sftp.");
        }
    }

    /// <summary>The key file, jump hosts and options of a server, as they go after the port on every command line.</summary>
    static string Conn(SshTarget t)
    {
        var s = new StringBuilder();
        if (t.KeyFile.Length > 0) s.Append($" -i \"{t.KeyFile}\"");
        if (t.Client == SshClient.Putty) return s.ToString();
        var jump = ParseJump(t.Jump);
        if (jump.Count > 0) s.Append($" -o \"ProxyJump={string.Join(',', jump)}\"");
        foreach (var o in ParseOptions(t.Options)) s.Append($" -o \"{o}\"");   // before the defaults: the first value wins in ssh
        s.Append(" -o ConnectTimeout=15 -o ServerAliveInterval=30");
        return s.ToString();
    }

    // ---------- the jobs ----------

    /// <summary>
    /// Parse a deliberately small, shell-safe subset of runtime arguments. The app must never
    /// turn a free-form text box into a remote shell command.
    /// </summary>
    public static string ParseScriptArguments(string text)
    {
        var tokens = (text ?? "").Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        var result = new List<string>();
        static bool IdList(string value) => Regex.IsMatch(value, @"^[A-Za-z0-9_.-]+(,[A-Za-z0-9_.-]+)*$");
        static bool Timeout(string value) => int.TryParse(value, out var n) && n is >= 0 and <= 86400;
        for (int i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            if (token is "--dry-run" or "--stop-on-fail" or "-y" or "--yes" or "--no-snapshot" or "-v" or "--verbose" or "-q" or "--quiet" or "--no-syslog" or "--preflight" or "--debug" or "--allow-unsigned" or "--require-signature" or "--require-approval" or "--verify-signature")
            {
                result.Add(token);
                continue;
            }
            if (token is "--only" or "--skip")
            {
                if (++i >= tokens.Length || !IdList(tokens[i]))
                    throw new FormatException($"{token} needs a comma-separated list of safe rule IDs (letters, digits, dot, underscore and hyphen). Use {token}=ID1,ID2.");
                result.Add(token + "=" + tokens[i]);
                continue;
            }
            if (token.StartsWith("--only=", StringComparison.Ordinal) || token.StartsWith("--skip=", StringComparison.Ordinal))
            {
                var eq = token.IndexOf('=');
                if (!IdList(token[(eq + 1)..])) throw new FormatException($"Invalid rule ID list in {token}.");
                result.Add(token);
                continue;
            }
            if (token == "--timeout")
            {
                if (++i >= tokens.Length || !Timeout(tokens[i]))
                    throw new FormatException("--timeout must be a whole number from 0 to 86400 seconds. Use --timeout=60.");
                result.Add("--timeout=" + tokens[i]);
                continue;
            }
            if (token.StartsWith("--timeout=", StringComparison.Ordinal))
            {
                if (!Timeout(token[10..])) throw new FormatException("--timeout must be a whole number from 0 to 86400 seconds.");
                result.Add(token);
                continue;
            }
            if (token == "--ticket" || token.StartsWith("--ticket=", StringComparison.Ordinal))
            {
                var value = token == "--ticket" ? (++i < tokens.Length ? tokens[i] : "") : token[9..];
                if (!Regex.IsMatch(value, @"^[A-Za-z0-9._/-]{1,64}$"))
                    throw new FormatException("--ticket needs a change reference of up to 64 letters, digits, dot, underscore, slash or hyphen. Use --ticket=CHG0012345.");
                result.Add("--ticket=" + value);
                continue;
            }
            if (token == "--window" || token.StartsWith("--window=", StringComparison.Ordinal))
            {
                var value = token == "--window" ? (++i < tokens.Length ? tokens[i] : "") : token[9..];
                if (!Regex.IsMatch(value, @"^[0-2][0-9]:[0-5][0-9]-[0-2][0-9]:[0-5][0-9]$"))
                    throw new FormatException("--window needs a time range like 22:00-04:00. Use --window=22:00-04:00.");
                result.Add("--window=" + value);
                continue;
            }
            if (token is "--ship" or "--ship-key" or "--ship-port" or "--ship-when" || token.StartsWith("--ship=", StringComparison.Ordinal))
            {
                var name = token.Contains('=') ? token[..token.IndexOf('=')] : token;
                var value = token.Contains('=') ? token[(token.IndexOf('=') + 1)..] : (++i < tokens.Length ? tokens[i] : "");
                var pattern = name switch
                {
                    "--ship-port" => @"^[0-9]{1,5}$",
                    "--ship-when" => @"^(always|fail)$",
                    "--ship-key" => @"^[A-Za-z0-9._/~-]{1,200}$",
                    _ => @"^(/[A-Za-z0-9._/~-]{1,200}|[A-Za-z0-9_][A-Za-z0-9@._-]{0,100}:[A-Za-z0-9._/~-]{1,200})$",
                };
                if (value.Contains("..") || !Regex.IsMatch(value, pattern))
                    throw new FormatException(name + " has a value that is not allowed. Use --ship=USER@HOST:/folder or --ship=/folder.");
                result.Add(name + "=" + value);
                continue;
            }
            if (token is "--collect" or "--collect-files" or "--collect-dir" or "--collect-group" or "--collect-key" or "--collect-port" or "--collect-known-hosts" or "--collect-when")
            {
                if (++i >= tokens.Length) throw new FormatException(token + " needs a value.");
                var value = tokens[i];
                if (!DeliveryProfile.ValueAllowed(token, value))
                    throw new FormatException(token + " has a value that is not allowed: " + value);
                result.Add(token);
                result.Add(value);
                continue;
            }
            if (token == "--collect-allow-unverified")
            {
                result.Add(token);
                continue;
            }
            if (token == "--rollback")
            {
                if (++i >= tokens.Length || tokens[i] is not ("off" or "fail" or "health"))
                    throw new FormatException("--rollback needs off, fail or health. Disabling rollback requires exact YES twice on the target; -y cannot bypass it.");
                result.Add("--rollback=" + tokens[i]);
                continue;
            }
            if (token.StartsWith("--rollback=", StringComparison.Ordinal))
            {
                var mode = token[11..];
                if (mode is not ("off" or "fail" or "health")) throw new FormatException("--rollback must be off, fail or health.");
                result.Add(token);
                continue;
            }
            throw new FormatException($"Unsupported SSH script argument '{token}'. Allowed: --dry-run, --stop-on-fail, --allow-unsigned, --require-signature, --require-approval, --verify-signature, --verbose/-v, --quiet/-q, --ticket REF, --no-syslog, --preflight, --debug, --window HH:MM-HH:MM, --no-snapshot (requires two exact YES confirmations on target), --rollback fail|health|off, --collect DEST (with --collect-files, --collect-dir, --collect-group, --collect-key, --collect-port, --collect-known-hosts, --collect-when, --collect-allow-unverified), -y/--yes, --only IDs, --skip IDs and --timeout seconds.");
        }
        return string.Join(" ", result);
    }

    /// <param name="check">check scripts run without questions; others show their own "Apply? [y/N]" question</param>
    public static SshJob Script(string script, bool check, string scriptArguments = "", string signature = "")
    {
        if (!Regex.IsMatch(signature, "^[A-Za-z0-9+/=]{0,4000}$")) throw new FormatException("Bad signature.");
        var args = ParseScriptArguments(scriptArguments);
        if (check) args = string.Join(" ", args.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(x => x is not ("-y" or "--yes")));
        return new SshJob(script, $"sh {script} --verify 1>&2",
            $"{{sudo}}sh {script}{(check ? " -y" : "")}{(args.Length > 0 ? " " + args : "")} 1>&2",
            "cat scriptix_*/results_*.csv", false, !check, signature);
    }

    public const string BundleName = "scriptix_packages.tar";
    public static SshJob Install() => new(BundleName, $"tar -xf {BundleName}", "{sudo}sh ./install.sh 1>&2", "", true);

    public const int NotInstalled = 97;
    const string Installed = "(test -x /usr/bin/scriptix || exit 97)";
    public static SshJob ScanInstalled() => new("", Installed, "{sudo}/usr/bin/scriptix scan 1>&2; {sudo}/usr/bin/scriptix export --stamp > out.csv", "cat out.csv", true);
    public static SshJob Collect() => new("", Installed, "{sudo}/usr/bin/scriptix export --stamp > out.csv", "cat out.csv", true);

    /// <param name="time">HH:MM, or "" for off</param>
    public static SshJob Schedule(string time) => new("", Installed, $"{{sudo}}/usr/bin/scriptix schedule {(time.Length == 0 ? "off" : "daily " + time)} 1>&2", "", true);

    public const string RemoveName = "remove.sh";
    public static SshJob Remove() => new(RemoveName, "", $"{{sudo}}sh ./{RemoveName} 1>&2", "", true);
    public static string RemoveScript => """
        #!/bin/sh
        # removes the scriptix package; the results in /var/lib/scriptix stay
        PATH=/usr/bin:/bin:/usr/sbin:/sbin; export PATH
        case "`uname -s`" in
          AIX) installp -u scriptix.rte ;;
          *) if [ -f /etc/debian_version ] && [ -x /usr/bin/dpkg ]; then dpkg -r scriptix; else rpm -e scriptix; fi ;;
        esac

        """.Replace("\r\n", "\n");

    /// <summary>The results file of server number k (1, 2, ...) and its exit code, as the batch file writes them.</summary>
    public static string CsvName(string host, string stamp) => $"results_{host}_{stamp}.csv";
    public static string StatusName(int k) => $"status_{k}.txt";
    public const string DoneName = "done.txt";

    // ---------- the batch file ----------

    public static string Batch(SshTarget t, string script, bool check, string stamp, string scriptArguments = "", string signature = "")
    {
        Check(t);
        return Batch(Hosts(t.Hosts).Select(h => t with { Hosts = h }).ToList(), Script(script, check, scriptArguments, signature), stamp,
                     "Finished. Go back to ScriptIX and press Open the results.");
    }

    /// <param name="servers">one host in each</param>
    public static string Batch(IReadOnlyList<SshTarget> servers, SshJob job, string stamp, string goodbye)
    {
        foreach (var s in servers) { Check(s); if (Hosts(s.Hosts).Count != 1) throw new FormatException("One server per row."); }
        foreach (var s in servers)
            if (s.Transfer == SshTransfer.Rsync && s.KeyFile.Contains(' ')) throw new FormatException("rsync can't use a key file whose path has a space. Copy the key to a simpler folder or choose another copy method.");
        if (!Regex.IsMatch(job.Payload, "^[A-Za-z0-9._-]*$") || !Regex.IsMatch(stamp, "^[A-Za-z0-9_]+$")) throw new FormatException("Bad script name.");
        if (!Regex.IsMatch(job.Signature, "^[A-Za-z0-9+/=]{0,4000}$")) throw new FormatException("Bad signature.");
        if ((job.Prepare + job.Run + job.Results).IndexOfAny(new[] { '"', '\'', '%', '\r', '\n', '!', '^', '$', '`', '\\' }) >= 0) throw new FormatException("Bad command.");
        var ssh = "\"%SystemRoot%\\System32\\OpenSSH\\ssh.exe\"";
        var scp = "\"%SystemRoot%\\System32\\OpenSSH\\scp.exe\"";
        var sftp = "\"%SystemRoot%\\System32\\OpenSSH\\sftp.exe\"";
        var plink = "\"%PUTTYDIR%plink.exe\"";
        var pscp = "\"%PUTTYDIR%pscp.exe\"";
        var psftp = "\"%PUTTYDIR%psftp.exe\"";
        var sb = new StringBuilder();
        void L(string s) => sb.Append(s).Append("\r\n");
        // puts file p on the server as dir.tmp in the login folder, by the method this server was given
        void Upload(SshTarget t, int k, string key, string dest, string dir, string p)
        {
            if (t.Client == SshClient.Putty)
            {
                switch (t.Transfer)
                {
                    case SshTransfer.ScpLegacy:
                        L($"{pscp} -scp -P {t.Port}{key} {p} {dest}:{dir}.tmp");
                        break;
                    case SshTransfer.Sftp:
                        L($">sftp_{k}.txt echo put {p} {dir}.tmp");
                        L($">>sftp_{k}.txt echo bye");
                        L($"{psftp} -P {t.Port}{key} -b sftp_{k}.txt {dest}");
                        L($"set up=%errorlevel%& del sftp_{k}.txt >nul 2>&1");
                        L("cmd /c exit %up%");
                        break;
                    case SshTransfer.Scp:
                        L($"{pscp} -P {t.Port}{key} {p} {dest}:{dir}.tmp");
                        break;
                    default:   // Auto: pscp, then pscp with the old scp protocol
                        L($"{pscp} -P {t.Port}{key} {p} {dest}:{dir}.tmp");
                        L($"if errorlevel 1 (echo pscp failed, trying the old scp protocol...& {pscp} -scp -P {t.Port}{key} {p} {dest}:{dir}.tmp)");
                        break;
                }
                return;
            }
            switch (t.Transfer)
            {
                case SshTransfer.Pipe:
                    L($"{ssh} -p {t.Port}{key} {dest} \"umask 077; cat > {dir}.tmp\" < {p}");
                    break;
                case SshTransfer.ScpLegacy:
                    L($"{scp} -O -P {t.Port}{key} {p} {dest}:{dir}.tmp");
                    break;
                case SshTransfer.Sftp:
                    // sftp reads its commands from a file on stdin and still asks for the password in this window
                    L($">sftp_{k}.txt echo put {p} {dir}.tmp");
                    L($">>sftp_{k}.txt echo bye");
                    L($"{sftp} -P {t.Port}{key} {dest} < sftp_{k}.txt");
                    L($"set up=%errorlevel%& del sftp_{k}.txt >nul 2>&1");
                    L("cmd /c exit %up%");
                    break;
                case SshTransfer.Rsync:
                    L($"where rsync >nul 2>&1 || (echo rsync is not installed on this PC.& cmd /c exit 1)");
                    L($"if not errorlevel 1 rsync -e \"{ssh.Trim('"')} -p {t.Port}{key.Replace("\"", "")}\" {p} {dest}:{dir}.tmp");
                    break;
                case SshTransfer.Scp:
                    L($"{scp} -P {t.Port}{key} {p} {dest}:{dir}.tmp");
                    break;
                default:   // Auto: scp, then the old protocol, then sftp
                    L($"{scp} -P {t.Port}{key} {p} {dest}:{dir}.tmp");
                    L($"if errorlevel 1 (echo scp failed, trying the old scp protocol...& {scp} -O -P {t.Port}{key} {p} {dest}:{dir}.tmp)");
                    L($"if errorlevel 1 (echo That failed too, trying sftp...& >sftp_{k}.txt echo put {p} {dir}.tmp& >>sftp_{k}.txt echo bye& {sftp} -P {t.Port}{key} {dest} < sftp_{k}.txt& del sftp_{k}.txt >nul 2>&1)");
                    break;
            }
        }
        L("@echo off");
        L("chcp 65001 >nul");
        L("cd /d \"%~dp0\"");
        L("title ScriptIX over SSH");
        if (servers.Any(x => x.Client == SshClient.OpenSsh))
            L($"if not exist {ssh} (echo Windows OpenSSH is not installed: Settings, Optional features, OpenSSH Client. Or choose PuTTY for these servers.& pause & exit /b 1)");
        if (servers.Any(x => x.Client == SshClient.Putty))
        {
            // plink, pscp and psftp: on the PATH, or in the folder the PuTTY installer uses
            L("set \"PUTTYDIR=\"");
            L("for %%P in (plink.exe) do if not \"%%~$PATH:P\"==\"\" set \"PUTTYDIR=%%~dp$PATH:P\"");
            L("if not defined PUTTYDIR if exist \"%ProgramFiles%\\PuTTY\\plink.exe\" set \"PUTTYDIR=%ProgramFiles%\\PuTTY\\\"");
            L("if not defined PUTTYDIR if exist \"%ProgramFiles(x86)%\\PuTTY\\plink.exe\" set \"PUTTYDIR=%ProgramFiles(x86)%\\PuTTY\\\"");
            L("if not defined PUTTYDIR (echo PuTTY is not installed. Install it from putty.org, or choose OpenSSH for these servers.& pause & exit /b 1)");
        }
        for (int k = 1; k <= servers.Count; k++)
        {
            var t = servers[k - 1];
            var putty = t.Client == SshClient.Putty;
            var h = Hosts(t.Hosts)[0];
            var key = Conn(t);
            var dest = $"{t.User}@{h}";
            var dir = $"scriptix_{stamp}_{k}";   // its own folder: several servers may share one home
            var csv = CsvName(h, stamp);
            var run = job.Run.Replace("{sudo}", t.Sudo ? "sudo " : "");
            var prep = job.Prepare.Length > 0 ? " && " + job.Prepare : "";
            var clean = $"; r=$?; cd; rm -rf {dir}; exit $r";
            var p = job.Payload;
            var mk = $"umask 077; mkdir {dir} && cd {dir}";
            // the detached signature travels in the command itself (base64 has no characters the shells treat specially)
            var sg = job.Signature.Length > 0 && p.Length > 0 ? $" && echo {job.Signature} > {p}.sig" : "";
            // the login command up to the user@host part; plink has no ssh-style connection options, and reads the keyboard
            // itself, so it never gets "< nul" and is never used for the one-login mode (a stdin file would answer its prompts)
            string Login(bool tty) => putty ? $"{plink} -ssh{(tty ? " -t" : "")} -P {t.Port}{key}" : $"{ssh}{(tty ? " -t" : "")} -p {t.Port}{key}";
            var noInput = putty ? "" : " < nul";
            L("echo.");
            L($"echo ==== {h} ====" + (servers.Count > 1 ? $"  ({k} of {servers.Count})" : "") + (t.Jump.Trim().Length > 0 ? $"  via {string.Join(", ", ParseJump(t.Jump))}" : ""));
            L($"echo {(putty ? "PuTTY" : "ssh")} asks for the password or key phrase here. ScriptIX does not see or keep it." + (putty ? " It may ask again at each step." : ""));
            L("set rc=255");
            bool single = !putty && !t.Sudo && !job.Questions && t.Transfer is SshTransfer.Auto or SshTransfer.Pipe;
            if (single)
            {
                // one login: the payload goes in on stdin, the log comes back on stderr, the results on stdout
                var all = mk + (p.Length > 0 ? $" && cat > {p}" : "") + sg + prep + $" && {{ {run}{(job.Results.Length > 0 ? "; " + job.Results : "")}; }}" + (job.Cleanup ? clean : "");
                L($"{Login(false)} {dest} \"sh -c '{all}'\"" + (p.Length > 0 ? $" < {p}" : " < nul") + (job.Results.Length > 0 ? $" > {csv}" : ""));
                L("set rc=%errorlevel%");
            }
            else
            {
                int n = 0, steps = (p.Length > 0 ? 1 : 0) + 1 + (job.Results.Length > 0 ? 1 : 0);
                if (p.Length > 0)
                {
                    L($"echo Step {++n} of {steps}: copy the file ({(putty ? "PuTTY " : "")}{SshTransfers.Name(t.Transfer)})");
                    Upload(t, k, key, dest, dir, p);
                    L($"if errorlevel 1 (echo Copy failed. Run again and pick another copy method, or use Hand-carry.& set rc=1& goto next_{k})");
                }
                if (steps > 1) L($"echo Step {++n} of {steps}: run it");
                var own = t.Sudo && job.Results.StartsWith("cat scriptix_", StringComparison.Ordinal) ? $"; sudo chown -R {t.User} scriptix_*" : "";
                var mv = p.Length > 0 ? $" && mv ../{dir}.tmp {p}" : "";
                L($"{Login(true)} {dest} \"sh -c '{mk}{mv}{sg}{prep} && {{ {run.Replace(" 1>&2", "")}{own}; }}{(job.Cleanup && job.Results.Length == 0 ? clean : "")}'\"");
                L("set rc=%errorlevel%");
                L($"if %rc% equ 255 (echo The connection failed.& goto next_{k})");
                if (job.Results.Length > 0)
                {
                    L($"echo Step {++n} of {steps}: bring the results back");
                    L($"{Login(false)} {dest} \"sh -c 'cd {dir} && {job.Results}{(job.Cleanup ? $"; cd; rm -rf {dir}" : "")}'\"{noInput} > {csv}");
                }
            }
            L(":next_" + k);
            if (job.Results.Length > 0)
            {
                L($"if exist {csv} for %%F in ({csv}) do if %%~zF equ 0 del {csv}");
                L($"if exist {csv} echo Results: %CD%\\{csv}");
                L($"if not exist {csv} echo No results from {h}.");
                if (!job.Cleanup) L($"if exist {csv} echo The full log stays on {h} in ~/{dir}");
            }
            else L($"if %rc% equ 0 (echo {h}: done.) else (echo {h}: failed, exit code %rc%.)");
            L($">{StatusName(k)}.tmp echo %rc%");
            L($"move /y {StatusName(k)}.tmp {StatusName(k)} >nul");
        }
        L("echo.");
        L($">{DoneName} echo done");
        L($"echo {goodbye}");
        L("pause");
        return sb.ToString();
    }
}
