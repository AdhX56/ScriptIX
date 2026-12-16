using System.Text;
using System.Text.RegularExpressions;

namespace ScriptIX;

/// <param name="Os">"aix" or "linux"</param>
/// <param name="PackageManager">Linux: dnf, yum, apt or zypper</param>
/// <param name="Scope">Linux: "security" (security fixes only) or "all"</param>
/// <param name="Source">AIX: directory (lpp_source, NFS mount) with the TL/SP update filesets, or ""</param>
/// <param name="Level">AIX: the oslevel -s the server must reach with Source, for example 7300-02-02-2420</param>
/// <param name="Ifixes">AIX: interim fixes, each "FILE" or "FILE=LABEL" (label: the emgr label; default the file name up to its first dot)</param>
/// <param name="AltDisk">AIX: a free disk for an alt_disk_copy clone of rootvg before patching (the rollback), or ""</param>
/// <param name="Reboot">"never" (report only) or "if-needed" (reboot in one minute when patching needs it)</param>
/// <param name="MinFreeMb">free space needed in /var (Linux) or /usr (AIX)</param>
public sealed record PatchOptions(string Os, string PackageManager = "", string Scope = "security", string Source = "", string Level = "",
                                  IReadOnlyList<string>? Ifixes = null, string AltDisk = "", string Reboot = "never", int MinFreeMb = 1024);

/// <summary>
/// Turns a patch request into ScriptIX rules (prechecks, the patch itself, verification and the reboot decision), written as a
/// rules CSV that people can read, edit and load in the app. Generated like any other rules, the scripts get the usual
/// protection: preview (check script), stop at the first failed precheck, audit trail, signatures, four-eyes approval, change
/// windows, and an undo script where the platform can undo (dnf/yum history, emgr -r). Everything the server runs is visible in
/// the CSV: there is no hidden logic.
/// </summary>
public static class PatchPlanner
{
    static readonly Regex SafePath = new(@"^[A-Za-z0-9._/+-]+$", RegexOptions.Compiled);
    static readonly Regex SafeLabel = new(@"^[A-Za-z0-9._-]+$", RegexOptions.Compiled);

    public sealed record PatchRule(string Id, string Title, string Os, string Severity, string Check, string Compare, string Expected,
                                   string Fix, string Undo, string Notes);

    public static List<PatchRule> Plan(PatchOptions o)
    {
        var os = o.Os.Trim().ToLowerInvariant();
        if (o.MinFreeMb is < 100 or > 1_000_000) throw new ArgumentException("--min-free-mb must be 100 to 1000000");
        if (o.Reboot is not ("never" or "if-needed")) throw new ArgumentException("--reboot must be never or if-needed");
        return os switch
        {
            "linux" => Linux(o),
            "aix" => Aix(o),
            _ => throw new ArgumentException("--os must be aix or linux"),
        };
    }

    static string Path(string v, string what)
    {
        if (!SafePath.IsMatch(v)) throw new ArgumentException($"{what} may only contain letters, digits and . _ / + - ({v})");
        return v;
    }

    static List<PatchRule> Linux(PatchOptions o)
    {
        var pm = o.PackageManager.Trim().ToLowerInvariant();
        var sec = o.Scope.Trim().ToLowerInvariant() switch { "security" => true, "all" => false, _ => throw new ArgumentException("--scope must be security or all") };
        if (o.Source.Length > 0 || o.Level.Length > 0 || (o.Ifixes?.Count ?? 0) > 0 || o.AltDisk.Length > 0)
            throw new ArgumentException("--source, --level, --ifix and --alt-disk are for --os aix");
        var kb = o.MinFreeMb * 1024L;
        var l = new List<PatchRule>
        {
            new("PATCH-LNX-01", $"Precheck: {pm} is the package manager here", "Linux", "high",
                $"command -v {pm}", "ExitCode", "0", $"command -v {pm}", "",
                "Stops the run on a server that uses another package manager: make one patch kit per package manager."),
            new("PATCH-LNX-02", $"Precheck: at least {o.MinFreeMb} MB free in /var", "Linux", "high",
                $"df -Pk /var | awk 'NR==2 {{ exit ($4 < {kb}) }}'", "ExitCode", "0", $"df -Pk /var | awk 'NR==2 {{ exit ($4 < {kb}) }}'", "",
                "Package downloads and the package database live in /var."),
        };
        const string txn = "/var/lib/scriptix/patch_txn";
        string Hist(string m) => $"{m} history list 2>/dev/null | awk '$1 ~ /^[0-9]+$/ {{ print $1; exit }}'";
        string Recorded(string m, string upgrade) =>
            $"mkdir -p /var/lib/scriptix && b=$({Hist(m)}) && {upgrade} && a=$({Hist(m)}) && if [ \"$a\" != \"$b\" ]; then echo \"$a\" > {txn}; else rm -f {txn}; fi";
        var what = sec ? "security updates" : "all updates";
        switch (pm)
        {
            case "dnf":
            case "yum":
            {
                var flag = sec ? " --security" : "";
                l.Add(new("PATCH-LNX-10", $"No {what} pending", "Linux", "high",
                    $"{pm} -q -y check-update{flag} >/dev/null 2>&1; [ $? -ne 100 ]", "ExitCode", "0",
                    Recorded(pm, $"{pm} -y {(pm == "dnf" ? "upgrade" : "update")}{flag}"),
                    $"[ ! -s {txn} ] || {{ {pm} -y history undo \"$(cat {txn})\" && rm -f {txn}; }}",
                    $"The check script lists what is pending (check-update exit 100). Undo rolls back exactly the {pm} transaction this run made ({pm} history undo); a kernel stays installed next to the old one."));
                l.Add(new("PATCH-LNX-20", "Reboot needed after patching?", "Linux", "medium",
                    "needs-restarting -r >/dev/null 2>&1", "ExitCode", "0",
                    Reboot(o, "needs-restarting -r >/dev/null 2>&1"), "",
                    "needs-restarting comes with dnf-utils / yum-utils; without it the check fails and says so."));
                break;
            }
            case "apt":
            {
                var sel = sec ? " | grep -i security" : "";
                l.Add(new("PATCH-LNX-10", $"No {what} pending", "Linux", "high",
                    $"! apt-get -s -o Debug::NoLocking=1 upgrade 2>/dev/null | grep '^Inst '{sel} | grep -q .", "ExitCode", "0",
                    sec ? "apt-get update -qq && unattended-upgrade -v"
                        : "apt-get update -qq && DEBIAN_FRONTEND=noninteractive apt-get -y -o Dpkg::Options::=--force-confold upgrade",
                    "",
                    sec ? "Security-only on Debian and Ubuntu uses unattended-upgrade (package unattended-upgrades). apt has no transaction undo: keep a snapshot or backup."
                        : "Keeps local configuration files (--force-confold). apt has no transaction undo: keep a snapshot or backup."));
                l.Add(new("PATCH-LNX-20", "Reboot needed after patching?", "Linux", "medium",
                    "[ ! -f /var/run/reboot-required ]", "ExitCode", "0", Reboot(o, "[ ! -f /var/run/reboot-required ]"), "", ""));
                break;
            }
            case "zypper":
            {
                l.Add(new("PATCH-LNX-10", $"No {what} pending", "Linux", "high",
                    sec ? "! zypper -n -q list-patches --category security 2>/dev/null | grep -q '| needed'"
                        : "! zypper -n -q list-updates 2>/dev/null | grep -q '^v '",
                    "ExitCode", "0",
                    sec ? "zypper -n patch --category security" : "zypper -n update",
                    "",
                    "zypper has no transaction undo here: on Btrfs root, snapper rollback is the way back."));
                l.Add(new("PATCH-LNX-20", "Reboot needed after patching?", "Linux", "medium",
                    "zypper -n needs-rebooting >/dev/null 2>&1", "ExitCode", "0", Reboot(o, "zypper -n needs-rebooting >/dev/null 2>&1"), "", ""));
                break;
            }
            default:
                throw new ArgumentException("--pm must be dnf, yum, apt or zypper");
        }
        return l;
    }

    static List<PatchRule> Aix(PatchOptions o)
    {
        if (o.PackageManager.Length > 0) throw new ArgumentException("--pm is for --os linux");
        var ifixes = o.Ifixes ?? Array.Empty<string>();
        if (o.Source.Length == 0 && ifixes.Count == 0) throw new ArgumentException("--os aix needs --source DIR (TL/SP updates) or --ifix FILE (interim fixes), or both");
        if (o.Source.Length > 0 && o.Level.Length == 0) throw new ArgumentException("--source needs --level, the oslevel -s to reach (for example 7300-02-02-2420)");
        if (o.Level.Length > 0 && !Regex.IsMatch(o.Level, @"^\d{4}-\d{2}-\d{2}(-\d{4})?$")) throw new ArgumentException("--level looks like 7300-02-02-2420");
        var kb = o.MinFreeMb * 1024L;
        var l = new List<PatchRule>
        {
            new("PATCH-AIX-01", "Precheck: installed software is consistent", "AIX", "high",
                "lppchk -v", "ExitCode", "0", "lppchk -v", "",
                "lppchk -v reports broken or missing requisites; patching on top of them fails halfway."),
            new("PATCH-AIX-02", $"Precheck: at least {o.MinFreeMb} MB free in /usr", "AIX", "high",
                $"df -k /usr | awk 'NR==2 {{ exit ($3 < {kb}) }}'", "ExitCode", "0", $"df -k /usr | awk 'NR==2 {{ exit ($3 < {kb}) }}'", "",
                "Grow it first with chfs -a size=+1G /usr if needed."),
        };
        if (o.AltDisk.Length > 0)
        {
            if (!Regex.IsMatch(o.AltDisk, @"^hdisk\d+$")) throw new ArgumentException("--alt-disk is a disk name such as hdisk1");
            var d = o.AltDisk;
            l.Add(new("PATCH-AIX-05", $"Rollback copy: rootvg cloned to {d}", "AIX", "high",
                $"lspv | awk '$1 == \"{d}\" {{ print $3 }}'", "Equals", "altinst_rootvg",
                $"lspv | awk '$1 == \"{d}\" {{ print $3 }}' | grep -qx None && alt_disk_copy -d {d} -B", "",
                $"Clones rootvg to {d} before patching (-B: the boot list is not changed). To go back: bootlist -m normal {d} && shutdown -Fr. The disk must be free (volume group None): an old clone stops the run, remove it first with alt_rootvg_op -X altinst_rootvg."));
        }
        if (o.Source.Length > 0)
        {
            var src = Path(o.Source, "--source");
            l.Add(new("PATCH-AIX-10", $"Precheck: update source {src} is readable", "AIX", "high",
                $"test -d {src} && ls {src} | grep -q .", "ExitCode", "0", $"test -d {src} && ls {src} | grep -q .", "", "Mount the NFS export or copy the lpp_source first."));
            l.Add(new("PATCH-AIX-11", $"Technology level / service pack {o.Level}", "AIX", "high",
                "oslevel -s", "Regex", "^" + o.Level,
                $"oslevel -s | grep -q '^{o.Level}' || {{ install_all_updates -d {src} -Y && oslevel -s; }}",
                "",
                "install_all_updates also updates the installp and RSCT base first. Rollback: boot the alt_disk_copy clone (--alt-disk), or reject updates that are still APPLIED with installp -r."));
        }
        foreach (var f in ifixes)
        {
            var parts = f.Split('=', 2);
            var file = Path(parts[0].Trim(), "--ifix");
            var label = parts.Length == 2 ? parts[1].Trim() : System.IO.Path.GetFileName(file).Split('.')[0];
            if (!SafeLabel.IsMatch(label)) throw new ArgumentException($"interim fix label may only contain letters, digits and . _ - ({label})");
            l.Add(new($"PATCH-AIX-IF-{label}", $"Interim fix {label} installed", "AIX", "high",
                $"emgr -l -L {label} >/dev/null 2>&1", "ExitCode", "0",
                $"emgr -l -L {label} >/dev/null 2>&1 || {{ emgr -p -e {file} && emgr -X -e {file}; }}",
                $"emgr -r -L {label}",
                "emgr -p previews the fix (and stops on a locked file or a missing requisite) before emgr -X installs it; the undo script removes it with emgr -r. If the label is not the file name up to its first dot, write FILE=LABEL."));
        }
        l.Add(new("PATCH-AIX-90", "After patching: installed software is consistent", "AIX", "high",
            "lppchk -v", "ExitCode", "0", "lppchk -v", "", ""));
        // emgr marks an interim fix that waits for a reboot with state Q; a TL/SP always needs one
        var pending = "! emgr -l 2>/dev/null | awk '$2 == \"Q\"' | grep -q .";
        l.Add(new("PATCH-AIX-95", "Reboot needed after patching?", "AIX", "medium",
            pending, "ExitCode", "0",
            o.Reboot == "if-needed"
                ? (o.Source.Length > 0 ? "echo 'Rebooting in one minute to finish the TL/SP.'; shutdown -r +1"
                                       : $"{pending} || {{ echo 'Rebooting in one minute to finish the interim fixes.'; shutdown -r +1; }}")
                : (o.Source.Length > 0 ? "echo 'A TL/SP update needs a reboot: plan shutdown -Fr in the maintenance window.'"
                                       : $"{pending} || echo 'An interim fix waits for a reboot (emgr state Q): plan it in the maintenance window.'"),
            "", "An interim fix that needs a reboot shows state Q in emgr -l. A technology level or service pack always needs a reboot."));
        return l;
    }

    static string Reboot(PatchOptions o, string check) => o.Reboot == "if-needed"
        ? $"{check} || {{ echo 'Rebooting in one minute to finish patching.'; shutdown -r +1; }}"
        : $"{check} || echo 'A reboot is needed to finish patching: plan it in the maintenance window.'";

    public static string Csv(IEnumerable<PatchRule> rules)
    {
        static string C(string v) => v.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0 && v.Trim() == v ? v : "\"" + v.Replace("\"", "\"\"") + "\"";
        var sb = new StringBuilder("id,title,os,severity,check,compare,expected,fix,undo,notes\n");
        foreach (var r in rules)
            sb.Append(string.Join(",", new[] { r.Id, r.Title, r.Os, r.Severity, r.Check, r.Compare, r.Expected, r.Fix, r.Undo, r.Notes }.Select(C))).Append('\n');
        return sb.ToString();
    }

    /// <summary>The runbook that goes with a patch kit: waves, approval, rollback.</summary>
    public static string Runbook(PatchOptions o, IReadOnlyList<PatchRule> rules, string csvName)
    {
        var aix = o.Os.Equals("aix", StringComparison.OrdinalIgnoreCase);
        var sb = new StringBuilder();
        sb.Append("# Patch runbook\n\n")
          .Append($"Generated by ScriptIX {AppInfo.Version} for {(aix ? "AIX" : "Linux (" + o.PackageManager + ", " + o.Scope + " updates)")}. ")
          .Append($"The plan is `{csvName}`: every command the servers will run is in it. Edit it and run `scriptix-cli generate {csvName} --all --check --stop-on-fail` again if needed.\n\n")
          .Append("## Steps\n\n")
          .Append("| Rule | What it does | Undo |\n|---|---|---|\n");
        foreach (var r in rules) sb.Append($"| `{r.Id}` | {r.Title} | {(r.Undo.Length > 0 ? "yes" : "no")} |\n");
        sb.Append("\n## Waves\n\n")
          .Append("1. **Preview.** Run `scriptix_check.sh` on every server (read-only). A FAIL on the patch rule means updates are pending: that is the list of servers to patch.\n")
          .Append("2. **Sign and approve.** `scriptix-cli sign scriptix_apply.sh --key you.key`, then a second person runs `scriptix-cli approve scriptix_apply.sh --key them.key --ticket CHG...` (servers with `/etc/scriptix/require_approval` insist on it).\n")
          .Append("3. **Wave 1: one canary server** of each kind. `sh scriptix_apply.sh --prod --ticket CHG...`. Check the application, then the results.\n")
          .Append("4. **Wave 2: about a tenth of the fleet**, then **wave 3: the rest**, each in its change window (`--window 22:00-02:00`). Never all members of one cluster in the same wave.\n")
          .Append("5. **Confirm.** Collect the results (`--collect`) and run `scriptix-cli dashboard DIR`: the patch rule turns from FAIL to PASS; regressions are listed.\n\n")
          .Append("The apply script stops at the first failed step (`--stop-on-fail`), so a failed precheck patches nothing.\n\n")
          .Append("## Rollback\n\n");
        if (aix)
            sb.Append("- Interim fixes: `scriptix_undo_rules.sh` removes them (`emgr -r -L LABEL`).\n")
              .Append(o.AltDisk.Length > 0 ? $"- TL/SP: boot the clone made before patching: `bootlist -m normal {o.AltDisk} && shutdown -Fr`.\n" : "- TL/SP: no clone was requested (`--alt-disk`). Updates still APPLIED (not COMMITTED) can be rejected with `installp -r`; otherwise restore from mksysb.\n");
        else if (o.PackageManager is "dnf" or "yum")
            sb.Append($"- `scriptix_undo_rules.sh` runs `{o.PackageManager} history undo` for the transaction this run recorded in /var/lib/scriptix/patch_txn.\n");
        else
            sb.Append($"- {o.PackageManager} has no transaction undo: take a VM snapshot or backup before wave 1.\n");
        sb.Append("\n## Status\n\n")
          .Append(aix ? "The AIX commands (lppchk, install_all_updates, emgr, alt_disk_copy, bootinfo) follow IBM's documented usage but have not been run on a real AIX server by the ScriptIX project yet: try the kit on a test LPAR first.\n"
                      : "The check commands were tested on Ubuntu; try the kit on a test server of each distribution first.\n");
        return sb.ToString();
    }
}
