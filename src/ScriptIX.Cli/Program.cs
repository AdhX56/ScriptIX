using System.Globalization;
using System.Net;
using System.Text;
using ScriptIX;
using ScriptIX.Packaging;
using ScriptIX.Scap;

// Headless ScriptIX: the same Core as the app, for automation and CI.

bool acceptNonCis = false;
// a file that is not CIS and not ScriptIX's own is only read after a yes: --accept-non-cis, or an answer on the terminal
bool IsNessus(string file)
{
    using var f = File.OpenRead(file);
    var buf = new byte[65536];
    var n = f.Read(buf, 0, buf.Length);
    return Encoding.UTF8.GetString(buf, 0, n).Contains("NessusClientData", StringComparison.Ordinal);
}

bool AcceptNonCis(SourceKind kind, string input)
{
    if (acceptNonCis) return true;
    var what = FormatDetector.Describe(kind);
    if (Console.IsInputRedirected || Console.IsErrorRedirected)
    {
        Console.Error.WriteLine($"{input} is {what}, not a CIS Benchmark. Add --accept-non-cis to read its findings as rules to review.");
        return false;
    }
    Console.Error.Write($"{input} is {what}, not a CIS Benchmark. Read it as findings (rules to review, no fixes invented)? [y/N] ");
    var answer = Console.ReadLine();
    return answer != null && answer.Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase);
}

static int Usage(string? error = null)
{
    if (error != null) Console.Error.WriteLine("Error: " + error);
    Console.Error.WriteLine("""
usage:
  Files that are not CIS (Nessus, Lynis, scanner tables, STIG or vendor PDFs) are asked about first; --accept-non-cis answers yes.
  scriptix-cli generate INPUT [--out DIR] [--profile ID] [--all] [--check | --check-only] [--timeout N] [--stop-on-fail] [--no-redact] [--no-verbose] [--aix-strict] [--max-compat --max-compat-profile PROFILE]
      --aix-strict: AIX-only output; blocks Bash and known non-portable constructs, and refuses execution off AIX.
      --max-compat: conservative POSIX-sh profile; --max-compat-profile Auto|AIX|Ubuntu|Debian|RHEL|CentOS|Rocky Linux|AlmaLinux|Oracle Linux|Amazon Linux|Fedora|Alpine|SUSE Linux Enterprise|openSUSE|Solaris|Illumos|FreeBSD|OpenBSD|NetBSD|Generic POSIX Unix.
      Recovery safety for every modifying apply script: a pre-change configuration snapshot is mandatory and failure rollback defaults to on.
      [--prod] [--rollback fail|health|off] [--confirm-window SEC] [--health-cmd CMD] [--snapshot-paths /a,/b]
      --no-snapshot is runtime-only: pass it to the generated script to request an opt-out; the target requires exact YES twice. -y cannot bypass.
      INPUT: rules .csv/.json, SCAP .xml, CIS benchmark .pdf (experimental), compliance scan report (.pdf, .nessus, .csv), or a command list .txt/.sh
      Rules: the ticked rules are used (--all: every rule with a fix; risky ones too, so be careful).
      --check-only: one script that checks every rule of the profile and changes nothing.
  scriptix-cli patch --os linux --pm dnf|yum|apt|zypper [--scope security|all] [--reboot never|if-needed] [--out DIR]
  scriptix-cli patch --os aix [--source DIR --level 7300-02-02-2420] [--ifix FILE[=LABEL]]... [--alt-disk hdiskN] [--reboot never|if-needed] [--out DIR]
      A patch kit: patch_plan.csv (every command, editable), RUNBOOK.md (waves, approval, rollback) and the scripts:
      scriptix_check.sh (read-only preview: what is pending), scriptix_apply.sh (prechecks, patch, verify; stops at the
      first failure) and scriptix_undo_rules.sh where the platform can undo (dnf/yum history, emgr -r). [--min-free-mb N] [--prod]
  scriptix-cli validate INPUT [--aix-strict]  report status counts, problems and portability notes
  scriptix-cli profiles FILE.xml|.pdf  list the profiles in a SCAP file or CIS PDF

 SCAP (also for generate: --tailoring FILE, --set NAME=VALUE, --benchmark ID)
  scriptix-cli info FILE.xml                                     what is in the file
  scriptix-cli check-content FILE.xml                            find broken references and duplicate ids
  scriptix-cli guide FILE.xml [--profile ID] [--out F.html]      security guide
  scriptix-cli fix FILE.xml --type bash|ansible|puppet|kubernetes|ignition|blueprint|kickstart|bootc [--profile ID] [--results F] [--out F]
  scriptix-cli tailor FILE.xml [--profile ID] [--select A,B] [--unselect C,D] [--title T] [--out F.xml]
  scriptix-cli oscap FILE.xml [--profile ID] [--out DIR]         a script that runs the server's own oscap
  scriptix-cli report RESULTS.csv|.xml [--content FILE.xml] [--profile ID] [--xccdf F] [--arf F] [--html F] [--csv F] [--json F] [--md F] [--docx F] [--xlsx F]
  scriptix-cli compare NOW BEFORE                                what changed between two runs
  scriptix-cli cvss VECTOR                                       CVSS 2.0 / 3.0 / 3.1 score

 Servers
  scriptix-cli keygen [--out DIR] [--name NAME] [--password-env VAR]   make a signing key pair (NAME.key private, NAME.pem public for /etc/scriptix/trusted_keys/)
  scriptix-cli sign SCRIPT.sh... --key NAME.key [--signer NAME] [--password-env VAR]   write SCRIPT.sh.sig. Optional: a server checks it only when signing is turned on (--require-signature or /etc/scriptix/require_signed). Sign the script LAST: any later change breaks it
  scriptix-cli verify-sig SCRIPT.sh --pub NAME.pem                     check SCRIPT.sh.sig against a public key
  scriptix-cli approve SCRIPT.sh --key APPROVER.key [--ticket CHG...] [--approver NAME] [--valid 8h] [--password-env VAR]
      four-eyes: a SECOND person approves this exact (signed) script; writes SCRIPT.sh.approval. Servers with
      /etc/scriptix/require_approval (or runs with --require-approval) refuse to change anything without it.
      Install the approvers' public keys in /etc/scriptix/approver_keys/. --valid: 1m to 90d, default 8h.
  scriptix-cli verify-approval SCRIPT.sh --pub APPROVER.pem            check SCRIPT.sh.approval as a server would
  scriptix-cli package [SCRIPT.sh...] [--content FILE.xml] [--type deb,rpm,aixrpm,aix] [--out DIR]   packages with the scriptix command, these scripts and SCAP files
  scriptix-cli handoff SCRIPT.sh [--check] [--out DIR] [--gzip] [--chunk KB]
      A folder to carry to a server with no connection from this PC: the script, run.sh (checks it, runs it, keeps the results),
      README.txt and paste parts for a console. --check = a check script (runs without questions); --gzip = smaller parts
      (the server needs gzip); --chunk = size of one paste part in KB (default 12).
  scriptix-cli serve DIR [--bind IP] [--port N] [--minutes N]    lets servers download the files of DIR from this PC for a while
                                                                 (prints the curl, wget and perl commands to type on the server)
  scriptix-cli matrix RESULTS... [--out F.csv]                   several servers' results side by side
  scriptix-cli dashboard DIR|RESULTS... [--out F.html] [--json F.json] [--title T] [--stale-days N] [--fail-under PCT]
      Fleet compliance dashboard from every results_*.csv under the folders (for example a --collect folder):
      score per server, trend, rules that changed since the previous run, most common failures, servers not
      scanned recently. One self-contained HTML file; nothing is sent anywhere. --fail-under: exit 1 when the
      fleet score is below PCT (for scheduled jobs and pipelines).
  scriptix-cli version
""");
    return 2;
}

var a = args.ToList();
if (a.Count == 0) return Usage();
string? Opt(string name)
{
    int i = a.IndexOf(name);
    if (i < 0) return null;
    if (i + 1 >= a.Count) throw new ArgumentException($"{name} needs a value");
    var v = a[i + 1]; a.RemoveRange(i, 2); return v;
}
bool Flag(string name) => a.Remove(name);

List<string> Many(string name)
{
    var l = new List<string>();
    while (Opt(name) is { } v) l.Add(v);
    return l;
}

XccdfProfile? FindProfile(XccdfDocument doc, string? name) => name == null ? null
    : doc.Profiles.FirstOrDefault(x => x.Id == name || x.Title.Equals(name, StringComparison.OrdinalIgnoreCase) || x.Id.EndsWith("_profile_" + name, StringComparison.Ordinal))
      ?? throw new ArgumentException($"profile not found: {name}");

XccdfRule FindRule(XccdfDocument doc, string name) => doc.Rules.FirstOrDefault(r => r.Id == name) ?? doc.Rules.FirstOrDefault(r => r.ShortId == name)
      ?? throw new ArgumentException($"rule not found: {name}");

// --tailoring, --set and --benchmark work for every command that reads SCAP content
ImportReport LoadScap(string file)
{
    var tailoring = Opt("--tailoring"); var bench = Opt("--benchmark"); var sets = Many("--set");
    using var st = File.OpenRead(file);
    var rep = XccdfImporter.Load(st, file, default, null, bench);
    var doc = rep.Scap!;
    if (tailoring != null) { using var t = File.OpenRead(tailoring); Tailoring.Load(doc, t); }
    foreach (var pair in sets)
    {
        var i = pair.IndexOf('=');
        if (i <= 0) throw new ArgumentException("--set needs NAME=VALUE");
        var v = doc.Values.Values.FirstOrDefault(x => x.Id == pair[..i] || x.Id.EndsWith("_value_" + pair[..i], StringComparison.Ordinal))
                ?? throw new ArgumentException($"value not found: {pair[..i]}");
        doc.Overrides[v.Id] = pair[(i + 1)..];
    }
    if (doc.Overrides.Count > 0 && doc.Prebuilt == null) { rep.Rules.Clear(); rep.Rules.AddRange(doc.ToRules(null)); }
    return rep;
}

(List<ResultRow> Rows, string Name) LoadResults(string file)
{
    if (!Path.GetExtension(file).Equals(".xml", StringComparison.OrdinalIgnoreCase)) return (ResultsParser.Parse(File.ReadAllText(file)), Path.GetFileName(file));
    using var st = File.OpenRead(file);
    var l = ScapResults.Read(st);
    return (l.Rows, ScapResults.SourceName(l, Path.GetFileName(file)));
}

void Output(string? path, string text)
{
    if (path == null) { Console.OutputEncoding = new UTF8Encoding(false); Console.Write(text); return; }
    File.WriteAllText(path, text, new UTF8Encoding(false));
    Console.Error.WriteLine("Wrote " + path);
}

try
{
    var cmd = a[0]; a.RemoveAt(0);
    switch (cmd)
    {
        case "version":
            Console.WriteLine($"{AppInfo.Name} {AppInfo.Version}");
            return 0;

        case "keygen":
        {
            var dir = Opt("--out") ?? ".";
            var name = Opt("--name") ?? "scriptix-signing";
            var pwEnv = Opt("--password-env");
            var pw = pwEnv == null ? null : Environment.GetEnvironmentVariable(pwEnv);
            if (pwEnv != null && string.IsNullOrEmpty(pw)) return Usage($"environment variable {pwEnv} is empty or not set");
            Directory.CreateDirectory(dir);
            var kid = ScriptSigner.GenerateKeyPair(Path.Combine(dir, name + ".key"), Path.Combine(dir, name + ".pem"), pw);
            Console.WriteLine($"Private key: {Path.Combine(dir, name + ".key")}  (keep it secret; it never goes to a server)");
            Console.WriteLine($"Public key:  {Path.Combine(dir, name + ".pem")}  (copy to /etc/scriptix/trusted_keys/ on each server, owner root, not writable by others)");
            Console.WriteLine($"Key id:      {kid}");
            return 0;
        }

        case "sign":
        {
            var key = Opt("--key");
            var pwEnv = Opt("--password-env");
            var pw = pwEnv == null ? null : Environment.GetEnvironmentVariable(pwEnv);
            if (key == null) return Usage("sign needs --key NAME.key");
            var signer = Opt("--signer") ?? Environment.UserName;
            if (a.Count < 1) return Usage("give at least one script to sign");
            if (a.FirstOrDefault(x => x.StartsWith('-')) is { } badSignOpt) return Usage("unknown option: " + badSignOpt);
            foreach (var f in a.ToList())
            {
                var (sig, kid) = ScriptSigner.Sign(f, key, pw, signer);
                Console.WriteLine($"Signed {f} -> {sig}  (key id {kid})");
            }
            return 0;
        }

        case "approve":
        {
            var key = Opt("--key");
            var pwEnv = Opt("--password-env");
            var pw = pwEnv == null ? null : Environment.GetEnvironmentVariable(pwEnv);
            var ticket = Opt("--ticket") ?? "";
            var approver = Opt("--approver") ?? Environment.UserName;
            var valid = ScriptApproval.ParseValidity(Opt("--valid") ?? "8h");
            if (key == null || a.Count != 1) return Usage("approve SCRIPT.sh --key APPROVER.key [--ticket CHG...]");
            if (a[0].StartsWith('-')) return Usage("unknown option: " + a[0]);
            if (!File.Exists(a[0] + ".sig")) Console.Error.WriteLine($"Note: {a[0]} is not signed. Servers that require approval also require the author's signature (scriptix-cli sign).");
            var (path, info) = ScriptApproval.Approve(a[0], key, ticket, approver, valid, pw);
            Console.WriteLine($"Approved {a[0]} -> {path}");
            Console.WriteLine($"  approver {info.Approver} (key id {info.KeyId}){(info.Ticket.Length > 0 ? ", ticket " + info.Ticket : "")}");
            Console.WriteLine($"  valid until {info.ExpiresUtc:yyyy-MM-dd HH:mm} UTC, for SHA-256 {info.ScriptSha256}");
            return 0;
        }

        case "verify-approval":
        {
            var pub = Opt("--pub");
            if (pub == null || a.Count != 1) return Usage("verify-approval SCRIPT.sh --pub APPROVER.pem");
            try
            {
                var info = ScriptApproval.Verify(a[0], pub);
                Console.WriteLine($"OK: {a[0]} is approved by {info.Approver} (key id {info.KeyId}){(info.Ticket.Length > 0 ? " for " + info.Ticket : "")}, valid until {info.ExpiresUtc:yyyy-MM-dd HH:mm} UTC");
                return 0;
            }
            catch (FormatException e) { Console.WriteLine("FAILED: " + e.Message); return 1; }
        }

        case "verify-sig":
        {
            var pub = Opt("--pub");
            if (pub == null || a.Count != 1) return Usage("verify-sig SCRIPT.sh --pub NAME.pem");
            var ok = ScriptSigner.Verify(a[0], pub);
            Console.WriteLine(ok ? $"OK: {a[0]} is signed by key id {ScriptSigner.KeyIdFromPublicPem(pub)}" : $"FAILED: {a[0]}.sig does not verify against {pub}");
            return ok ? 0 : 1;
        }

        case "profiles":
        {
            if (a.Count < 1) return Usage("profiles needs one .xml or .pdf file");
            ImportReport rep;
            if (Path.GetExtension(a[0]).Equals(".pdf", StringComparison.OrdinalIgnoreCase)) { using var st = File.OpenRead(a[0]); rep = CisPdfImporter.Load(st, a[0]); }
            else rep = LoadScap(a[0]);
            foreach (var p in rep.Scap!.Profiles) Console.WriteLine($"{p.Id}\t{p.Title}\t{p.Selected.Count} rules");
            return 0;
        }

        case "cvss":
        {
            if (a.Count != 1) return Usage("cvss needs one vector");
            var c = Cvss.Score(a[0]);
            string N(double? d) => d?.ToString("0.0", CultureInfo.InvariantCulture) ?? "-";
            Console.WriteLine($"CVSS {c.Version}  base {N(c.Base)}  temporal {N(c.Temporal)}  environmental {N(c.Environmental)}  overall {N(c.Overall)} {c.Rating}");
            return 0;
        }

        case "info":
        {
            if (a.Count < 1) return Usage("info needs one file");
            var f = a[0]; a.RemoveAt(0);
            Output(Opt("--out"), ScapExport.Info(LoadScap(f).Scap!));
            return 0;
        }

        case "check-content":
        {
            if (a.Count != 1) return Usage("check-content needs one file");
            using var st = File.OpenRead(a[0]);
            var dir = Path.GetDirectoryName(Path.GetFullPath(a[0]))!;
            var bad = ScapExport.Validate(st, n => File.Exists(Path.Combine(dir, n)) ? File.OpenRead(Path.Combine(dir, n)) : null);
            foreach (var b in bad) Console.WriteLine(b);
            Console.Error.WriteLine(bad.Count == 0 ? "OK" : $"{bad.Count} problem(s)");
            return bad.Count == 0 ? 0 : 1;
        }

        case "guide":
        case "fix":
        case "tailor":
        case "oscap":
        {
            if (a.Count < 1) return Usage(cmd + " needs one SCAP file");
            var f = a[0]; a.RemoveAt(0);
            var pname = Opt("--profile"); var output = Opt("--out"); var type = Opt("--type") ?? "bash"; var results = Opt("--results");
            var on = Opt("--select"); var off = Opt("--unselect"); var title = Opt("--title");
            var tailored = a.IndexOf("--tailoring") is >= 0 and var ti && ti + 1 < a.Count ? a[ti + 1] : null;
            var doc = LoadScap(f).Scap!;
            if (a.Count > 0) return Usage("unknown option: " + a[0]);
            var p = FindProfile(doc, pname);
            var rules = new HashSet<string>(p?.Selected ?? doc.DefaultSelection(), StringComparer.Ordinal);
            if (cmd == "guide") Output(output, ScapExport.Guide(doc, p, rules, DateTime.Now));
            else if (cmd == "fix")
            {
                if (results != null)
                {
                    var failed = LoadResults(results).Rows.Where(r => r.Result == "FAIL").Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
                    rules.RemoveWhere(id => !failed.Contains(ScriptBuilder.SafeId(id, 0)) && !failed.Contains(ScriptBuilder.SafeId(XccdfImporter.Short(id, "_rule_"), 0)));
                }
                Output(output, ScapExport.Fixes(doc, p, type, rules));
            }
            else if (cmd == "tailor")
            {
                foreach (var id in (on ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)) rules.Add(FindRule(doc, id.Trim()).Id);
                foreach (var id in (off ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)) rules.Remove(FindRule(doc, id.Trim()).Id);
                Output(output, Tailoring.Write(doc, p, title ?? (p != null ? p.Title + " (tailored)" : "Custom profile"), rules, DateTime.Now));
            }
            else
            {
                var item = ScapExport.OscapCommand(doc, p, Path.GetFileName(f), tailored == null ? null : Path.GetFileName(tailored));
                var g = ScriptBuilder.Build(new ScriptJob("scriptix_oscap.sh", "oscap", new[] { item }, true, true), new ScriptOptions("oscap", TimeoutSeconds: 7200, ReadOnly: true));
                Directory.CreateDirectory(output ?? ".");
                var path = Path.Combine(output ?? ".", g.FileName);
                new DiskFileService().WriteAllText(path, g.Content);
                Console.WriteLine(path);
            }
            return 0;
        }

        case "report":
        {
            if (a.Count < 1) return Usage("report needs one results file");
            var f = a[0]; a.RemoveAt(0);
            var content = Opt("--content"); var pname = Opt("--profile");
            var want = new[] { "--xccdf", "--arf", "--html", "--csv", "--json", "--md", "--docx", "--xlsx", "--txt" }.Select(n => (n, Opt(n))).Where(x => x.Item2 != null).ToList();
            var (rows, name) = LoadResults(f);
            var doc = content == null ? null : LoadScap(content).Scap;
            if (a.Count > 0) return Usage("unknown option: " + a[0]);
            if (doc != null && !ScapResults.Fits(rows, doc)) throw new ArgumentException("these results don't belong to this SCAP content");
            var p = doc == null ? null : FindProfile(doc, pname);
            var data = new ReportData(rows, name, DateTime.Now, new ReportDetails());
            foreach (var (n, path) in want)
            {
                if (n is "--docx" or "--xlsx") { File.WriteAllBytes(path!, n == "--docx" ? ReportExport.Docx(data) : ReportExport.Xlsx(data)); Console.Error.WriteLine("Wrote " + path); continue; }
                Output(path, n switch
                {
                    "--xccdf" => ScapResults.Xccdf(rows, doc, p, name, DateTime.Now, null),
                    "--arf" => ScapResults.Arf(rows, doc, p, name, DateTime.Now, null),
                    "--html" => HtmlReport.Build(rows, name, DateTime.Now),
                    "--csv" => ReportExport.CsvText(data),
                    "--json" => ReportExport.Json(data),
                    "--md" => ReportExport.Markdown(data, ""),
                    _ => ReportExport.Text(data)
                });
            }
            var s = ResultsParser.Summarize(rows);
            Console.WriteLine($"{s.Total} rules: {s.Passed} passed, {s.Failed} failed, {s.Skipped} skipped");
            foreach (var sc in ScapResults.Scores(rows, doc, p))
                Console.WriteLine(FormattableString.Invariant($"{sc.System}\t{sc.Score:0.######}/{sc.Maximum:0.######}"));
            return 0;
        }

        case "compare":
        {
            if (a.Count != 2) return Usage("compare needs two results files: NOW BEFORE");
            var now = LoadResults(a[0]).Rows; var before = LoadResults(a[1]).Rows;
            var (better, worse, other) = ResultsCompare.Apply(now, before);
            foreach (var r in now.Where(r => r.Changed)) Console.WriteLine($"{r.Id}\t{r.Before} -> {r.ResultText}");
            foreach (var r in before.Where(b => now.All(n => n.Id != b.Id))) Console.WriteLine($"{r.Id}\t{r.ResultText} -> (gone)");
            Console.Error.WriteLine($"{better} now pass, {worse} now fail, {other} other change(s)");
            return 0;
        }

        case "package":
        {
            var types = (Opt("--type") ?? string.Join(',', Packages.Kinds)).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var dir = Opt("--out") ?? ".";
            var content = new List<(string Name, byte[] Data)>();
            while (Opt("--content") is { } scap) content.AddRange(Packages.ContentFiles(scap, File.OpenRead, File.Exists).Where(x => content.All(c => c.Name != x.Name)));
            if (a.FirstOrDefault(x => x.StartsWith('-')) is { } badOpt) return Usage("unknown option: " + badOpt);
            var pk = new Packages(a.Select(f => (Path.GetFileName(f), File.ReadAllText(f))).ToList(), DateTime.UtcNow, content);
            Directory.CreateDirectory(dir);
            foreach (var (n, data) in pk.Build(types))
            {
                File.WriteAllBytes(Path.Combine(dir, n), data);
                Console.WriteLine(Path.Combine(dir, n));
            }
            return 0;
        }

        case "handoff":
        {
            var outDir = Opt("--out") ?? ".";
            bool check = Flag("--check"), gzip = Flag("--gzip");
            var chunk = int.Parse(Opt("--chunk") ?? "12", CultureInfo.InvariantCulture);
            if (a.Count != 1) return Usage("handoff needs one script file");
            var file = a[0];
            var name = Path.GetFileName(file);
            var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var files = Handoff.Build(SshRun.Script(name, check), File.ReadAllBytes(file), new HandoffOptions(stamp, gzip, chunk));
            var dir = Path.Combine(outDir, "scriptix_handoff_" + stamp);
            foreach (var (n, data) in files)
            {
                var path = Path.Combine(dir, n);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, data);
            }
            Console.WriteLine(dir);
            Console.Error.WriteLine($"{files.Count} files. Start with README.txt.");
            return 0;
        }

        case "serve":
        {
            var bindText = Opt("--bind") ?? "0.0.0.0";
            var port = int.Parse(Opt("--port") ?? "8080", CultureInfo.InvariantCulture);
            var minutes = int.Parse(Opt("--minutes") ?? "30", CultureInfo.InvariantCulture);
            if (a.Count != 1) return Usage("serve needs one folder");
            if (!IPAddress.TryParse(bindText, out var bind)) return Usage("--bind needs an IP address, like 192.168.1.5");
            var served = Directory.GetFiles(a[0]).Where(f => !Path.GetFileName(f).StartsWith('.')).ToList();
            if (served.Count == 0) return Usage("the folder has no files");
            var map = served.ToDictionary(f => Path.GetFileName(f), f => File.ReadAllBytes(f));
            var token = PullServer.NewToken();
            var hosts = bind.Equals(IPAddress.Any) ? PullServer.LocalAddresses() : new List<string> { bind.ToString() };
            if (hosts.Count == 0) hosts.Add("PC_ADDRESS");
            Console.WriteLine($"Serving {map.Count} file(s) on port {port} for {minutes} minutes. Press Ctrl+C to stop.");
            Console.WriteLine("Plain http, no encryption: use it on a network you trust. Windows may ask to allow the firewall: allow it for private networks.");
            Console.WriteLine();
            Console.WriteLine("On the server, in an empty folder (use the first command that works):");
            foreach (var h in hosts) { Console.WriteLine($"  --- from {h} ---"); Console.Write(Handoff.PullCommands(h, port, token, map.Keys.OrderBy(x => x, StringComparer.Ordinal))); }
            if (map.ContainsKey("run.sh")) Console.WriteLine("Then:  sh run.sh   (it checks every file before it runs anything)");
            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
            await PullServer.Serve(bind, port, token, map, TimeSpan.FromMinutes(minutes), line => Console.WriteLine($"{DateTime.Now:HH:mm:ss}  {line}"), cts.Token);
            Console.WriteLine("Stopped.");
            return 0;
        }

        case "matrix":
        {
            var path = Opt("--out");
            if (a.Count < 1) return Usage("matrix needs results files");
            var sets = a.Select(f => { var (rows, _) = LoadResults(f); return new FleetResult(ResultsParser.Describe(Path.GetFileName(f)).Host is { Length: > 0 } h ? h : Path.GetFileNameWithoutExtension(f), rows); }).ToList();
            Output(path, FleetMatrix.Csv(FleetMatrix.Build(sets)));
            return 0;
        }

        case "dashboard":
        {
            var path = Opt("--out") ?? "dashboard.html";
            var json = Opt("--json");
            var title = Opt("--title") ?? "ScriptIX fleet compliance";
            var stale = int.Parse(Opt("--stale-days") ?? "7", CultureInfo.InvariantCulture);
            var under = Opt("--fail-under");
            if (a.Count < 1) return Usage("dashboard needs folders or results files");
            var m = FleetDashboard.Build(a, title, stale);
            Output(path, FleetDashboard.Html(m));
            if (json != null) Output(json, FleetDashboard.Json(m));
            var score = m.FleetScore;
            Console.Error.WriteLine($"{m.Hosts.Count} servers, {m.Hosts.Sum(h => h.Runs.Count)} runs, fleet compliance {(score == null ? "n/a" : score.Value.ToString("0.#", CultureInfo.InvariantCulture) + "%")}, "
                + $"{m.Hosts.Count(h => h.Latest.Failed > 0)} with failures, {m.Drift.Count(d => d.Now == "FAIL")} regressions, {m.Hosts.Count(h => h.Stale)} stale"
                + (m.Skipped.Count > 0 ? $", {m.Skipped.Count} files not read" : ""));
            if (under != null && (score ?? 0) < double.Parse(under, CultureInfo.InvariantCulture))
            {
                Console.Error.WriteLine($"Fleet compliance is below {under}%.");
                return 1;
            }
            return 0;
        }

        case "patch":
        {
            var po = new PatchOptions(Opt("--os") ?? throw new ArgumentException("patch needs --os aix or --os linux"),
                Opt("--pm") ?? "", Opt("--scope") ?? "security", Opt("--source") ?? "", Opt("--level") ?? "", Many("--ifix"),
                Opt("--alt-disk") ?? "", Opt("--reboot") ?? "never", int.Parse(Opt("--min-free-mb") ?? "1024", CultureInfo.InvariantCulture));
            if (po.Os.Equals("linux", StringComparison.OrdinalIgnoreCase) && po.PackageManager.Length == 0) return Usage("patch --os linux needs --pm dnf, yum, apt or zypper");
            var kit = Opt("--out") ?? $"patch_{po.Os.ToLowerInvariant()}{(po.PackageManager.Length > 0 ? "_" + po.PackageManager : "")}";
            var plan = PatchPlanner.Plan(po);
            Directory.CreateDirectory(kit);
            var csv = Path.Combine(kit, "patch_plan.csv");
            File.WriteAllText(csv, PatchPlanner.Csv(plan), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(kit, "RUNBOOK.md"), PatchPlanner.Runbook(po, plan, "patch_plan.csv"), new UTF8Encoding(false));
            Console.WriteLine($"{csv}\t{plan.Count} steps");
            Console.WriteLine($"{Path.Combine(kit, "RUNBOOK.md")}");
            if (a.FirstOrDefault(x => x.StartsWith('-') && x is not ("--prod" or "--aix-strict" or "--no-verbose" or "--timeout")) is { } badPatch) return Usage("unknown option: " + badPatch);
            // the scripts come from the plan exactly as `generate` makes them from any rules file
            var timeoutArg = Opt("--timeout") ?? "3600";
            a.InsertRange(0, new[] { csv, "--all", "--check", "--stop-on-fail", "--out", kit, "--timeout", timeoutArg });
            cmd = "generate";
            goto case "generate";
        }

        case "validate":
        case "generate":
        {
            var outDir = Opt("--out") ?? ".";
            var profile = Opt("--profile");
            var timeout = int.Parse(Opt("--timeout") ?? "60", System.Globalization.CultureInfo.InvariantCulture);
            bool all = Flag("--all"), check = Flag("--check"), checkOnly = Flag("--check-only"), stop = Flag("--stop-on-fail"), noRedact = Flag("--no-redact"), noVerbose = Flag("--no-verbose");
            bool prod = Flag("--prod"), noSnap = Flag("--no-snapshot"), aixStrict = Flag("--aix-strict");
            _ = Flag("--snapshot"); // legacy no-op: modifying scripts always snapshot before changes
            bool maxCompat = Flag("--max-compat");
            var maxProfile = Opt("--max-compat-profile") ?? "Auto";
            acceptNonCis = Flag("--accept-non-cis");
            var rollback = Opt("--rollback") ?? "fail";
            var confirmWindow = int.Parse(Opt("--confirm-window") ?? "0", System.Globalization.CultureInfo.InvariantCulture);
            var healthCmd = Opt("--health-cmd") ?? "";
            var snapPaths = Opt("--snapshot-paths") ?? "";
            if (noSnap) return Usage("--no-snapshot is a runtime-only opt-out. Generate the script with mandatory recovery enabled, then pass --no-snapshot when running it on the target; exact YES is required twice. -y cannot bypass.");
            var safety = new SafetyOptions(true, prod, rollback, confirmWindow, healthCmd, snapPaths);
            if (a.Count < 1) return Usage("give exactly one input file");
            var input = a[0]; a.RemoveAt(0);
            var ext = Path.GetExtension(input).ToLowerInvariant();

            var jobs = new List<ScriptJob>();
            if (ext is ".txt" or ".sh")
            {
                var items = ManualParser.Parse(File.ReadAllText(input));
                jobs.Add(new ScriptJob("scriptix_commands.sh", "manual", items));
            }
            else
            {
                ImportReport rep;
                if (ext == ".xml" && !IsNessus(input)) rep = LoadScap(input);
                else if (ext == ".pdf")
                {
                    using var st = File.OpenRead(input);
                    var lines = CisPdfImporter.ReadText(st);
                    var k = FormatDetector.DetectPdf(lines);
                    if (k is not (SourceKind.CisPdf or SourceKind.ComplianceReport) && !AcceptNonCis(k, input)) return 3;
                    rep = k switch
                    {
                        SourceKind.CisPdf => CisPdfImporter.Parse(lines, input),
                        SourceKind.ComplianceReport => ComplianceImporter.FromPdf(lines, input),
                        _ => ScannerImporters.FromOtherPdf(lines, input),
                    };
                }
                else
                {
                    var text = File.ReadAllText(input);
                    var k = FormatDetector.DetectText(ext, text.Length > 65536 ? text[..65536] : text);
                    if (k is SourceKind.Nessus or SourceKind.Lynis or SourceKind.ScannerCsv or SourceKind.Unknown && !AcceptNonCis(k, input)) return 3;
                    rep = k switch
                    {
                        SourceKind.Nessus => ScannerImporters.FromNessus(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)), input),
                        SourceKind.Lynis => ScannerImporters.FromLynis(text, input),
                        SourceKind.ScannerCsv => ScannerImporters.FromScannerCsv(text, input),
                        _ => ext == ".json" ? RuleImporter.FromJson(text, input) : RuleImporter.FromCsv(text, input),
                    };
                }

                var rules = rep.Rules;
                if (profile != null)
                {
                    var p = rep.Scap?.Profiles.FirstOrDefault(x => x.Id == profile || x.Title.Equals(profile, StringComparison.OrdinalIgnoreCase) || x.Id.EndsWith("_profile_" + profile, StringComparison.Ordinal))
                            ?? throw new ArgumentException($"profile not found: {profile} (run: scriptix-cli profiles {input})");
                    rules = rep.Scap!.ToRules(p);
                }
                if (a.Count > 0) return Usage("unknown option: " + a[0]);
                Console.Error.WriteLine(rep.ToText());
                if (checkOnly)
                {
                    var list = profile != null ? rules.Where(r => r.InProfile) : rules;   // like oscap xccdf eval
                    jobs.Add(new ScriptJob("scriptix_check.sh", "check", ScriptBuilder.CheckItems(list, true), false, true));
                }
                var chosen = checkOnly ? new List<RuleItem>() : all ? rules.Where(r => r.Remediation.Length > 0).ToList() : rules.Where(r => r.Selected).ToList();
                if (chosen.Count == 0 && !checkOnly) throw new ArgumentException("no rules are ticked (use --profile for SCAP files, or --all)");
                if (!checkOnly) jobs.Add(new ScriptJob("scriptix_apply.sh", "apply", ScriptBuilder.ApplyItems(chosen)));
                var checks = ScriptBuilder.CheckItems(chosen);
                if (check && checks.Count > 0) jobs.Add(new ScriptJob("scriptix_check.sh", "check", checks, false, true));
                var undo = ScriptBuilder.UndoItems(chosen);
                if (undo.Count > 0) jobs.Add(new ScriptJob("scriptix_undo_rules.sh", "undo-rules", undo));
            }

            int problems = 0;
            foreach (var j in jobs)
            {
                foreach (var b in Validator.Blocking(j.Items)) { Console.Error.WriteLine("BLOCKING " + b); problems++; }
                foreach (var w in Validator.Warnings(j.Items)) Console.Error.WriteLine("warning  " + w);
                foreach (var p in Validator.Portability(j.Items, 1000)) Console.Error.WriteLine("portable " + p);
                if (aixStrict)
                    foreach (var e in Validator.AixStrictErrors(j.Items)) { Console.Error.WriteLine("AIX-STRICT " + e); problems++; }
                if (maxCompat)
                    foreach (var e in Validator.MaxCompatibilityErrors(j.Items, maxProfile)) { Console.Error.WriteLine("MAX-COMPAT " + e); problems++; }
            }
            if (problems > 0) return 1;
            if (cmd == "validate") { Console.Error.WriteLine("OK"); return 0; }

            Directory.CreateDirectory(outDir);
            foreach (var j in jobs)
            {
                var g = ScriptBuilder.Build(j, new ScriptOptions(j.Kind, stop || prod, j.RequireRoot, timeout, !noRedact, j.ReadOnly, aixStrict, maxCompat, maxProfile, !noVerbose), safety);
                var path = Path.Combine(outDir, g.FileName);
                new DiskFileService().WriteAllText(path, g.Content);
                Console.WriteLine($"{path}\t{g.Count} commands\tsha256 {g.Sha256}");
            }
            return 0;
        }
        default:
            return Usage($"unknown command: {cmd}");
    }
}
catch (Exception ex) when (ex is ArgumentException or FormatException or IOException or UnauthorizedAccessException
                              or System.Xml.XmlException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine("Error: " + ex.Message);
    return 1;
}
