using System.Text;
using System.Text.RegularExpressions;

namespace ScriptIX;

public sealed record BackupPlan(
    string Profile,
    bool IncludeEtc,
    bool IncludeSecurity,
    bool IncludeNetwork,
    bool IncludeServices,
    bool IncludeCron,
    bool IncludePackageState,
    bool FullConfig,
    string CustomPaths);

/// <summary>Builds a standalone, POSIX-sh backup/diff/restore kit. It is never inserted into normal apply scripts.</summary>
public static class BackupPackageBuilder
{
    static readonly string[] Profiles = {
        "Auto", "AIX", "Ubuntu", "Debian", "RHEL", "CentOS", "Rocky Linux", "AlmaLinux", "Oracle Linux", "Amazon Linux", "Fedora", "Alpine",
        "SUSE Linux Enterprise", "openSUSE", "Solaris", "Illumos", "FreeBSD", "OpenBSD", "NetBSD", "Generic POSIX Unix"
    };

    public static IReadOnlyList<string> TargetProfiles => Profiles;

    public static IReadOnlyList<string> ResolvePaths(BackupPlan plan)
    {
        var paths = new List<string>();
        bool full = plan.FullConfig;
        if (full || plan.IncludeEtc) paths.Add("/etc");
        if (!plan.IncludeEtc || full)
        {
            if (plan.IncludeSecurity || full) paths.AddRange(new[] { "/etc/security", "/etc/pam.d", "/etc/pam.conf", "/etc/sudoers", "/etc/sudoers.d" });
            if (plan.IncludeNetwork || full)
            {
                paths.AddRange(new[] { "/etc/hosts", "/etc/hostname", "/etc/resolv.conf", "/etc/network", "/etc/netplan", "/etc/sysconfig/network", "/etc/sysconfig/network-scripts", "/etc/NetworkManager/system-connections" });
                if (plan.Profile == "AIX") paths.AddRange(new[] { "/etc/rc.tcpip", "/etc/services", "/etc/inetd.conf" });
                if (plan.Profile is "Solaris" or "Illumos") paths.AddRange(new[] { "/etc/inet/hosts", "/etc/inet/ipnodes", "/etc/defaultrouter", "/etc/nsswitch.conf" });
                if (plan.Profile is "FreeBSD" or "OpenBSD" or "NetBSD") paths.AddRange(new[] { "/etc/rc.conf", "/etc/rc.conf.local", "/etc/hostname.if", "/etc/pf.conf" });
            }
            if (plan.IncludeServices || full)
            {
                paths.AddRange(new[] { "/etc/inittab", "/etc/init.d", "/etc/rc.d", "/etc/rc.config.d", "/etc/systemd/system" });
                if (plan.Profile == "AIX") paths.AddRange(new[] { "/etc/rc.tcpip", "/etc/rc.d/rc2.d", "/etc/rc.d/rc3.d" });
                if (plan.Profile is "Solaris" or "Illumos") paths.AddRange(new[] { "/etc/rc0.d", "/etc/rc1.d", "/etc/rc2.d", "/etc/rc3.d", "/etc/rcS.d", "/etc/system" });
                if (plan.Profile is "FreeBSD" or "OpenBSD" or "NetBSD") paths.AddRange(new[] { "/etc/rc.conf", "/etc/rc.conf.local", "/etc/rc.d", "/etc/rc.local", "/etc/rc.shutdown" });
            }
        }
        if (plan.IncludeCron || full) paths.AddRange(new[] { "/var/spool/cron", "/var/spool/cron/crontabs", "/var/cron", "/var/adm/cron" });
        if (plan.IncludePackageState || full)
        {
            switch (plan.Profile)
            {
                case "AIX": paths.AddRange(new[] { "/etc/objrepos", "/usr/lib/objrepos" }); break;
                case "Ubuntu": case "Debian": paths.AddRange(new[] { "/var/lib/dpkg/status", "/var/lib/apt/extended_states", "/var/lib/ucf" }); break;
                case "RHEL": case "CentOS": case "Rocky Linux": case "AlmaLinux": case "Oracle Linux": case "Amazon Linux": case "Fedora":
                    paths.AddRange(new[] { "/var/lib/rpm", "/usr/lib/sysimage/rpm" }); break;
                case "Alpine": paths.AddRange(new[] { "/lib/apk/db", "/etc/apk" }); break;
                case "SUSE Linux Enterprise": case "openSUSE": paths.AddRange(new[] { "/var/lib/rpm", "/var/lib/zypp" }); break;
                case "Solaris": case "Illumos": paths.AddRange(new[] { "/var/sadm/install/contents", "/var/sadm/pkg", "/var/pkg" }); break;
                case "FreeBSD": paths.AddRange(new[] { "/var/db/pkg", "/usr/local/etc/pkg" }); break;
                case "OpenBSD": paths.AddRange(new[] { "/var/db/pkg", "/etc/installurl" }); break;
                case "NetBSD": paths.AddRange(new[] { "/usr/pkg/pkgdb", "/var/db/pkg", "/etc/pkg" }); break;
                case "Generic POSIX Unix": paths.AddRange(new[] { "/var/db/pkg", "/var/lib/pkg", "/var/sadm/pkg" }); break;
                default: paths.AddRange(new[] { "/etc/objrepos", "/usr/lib/objrepos", "/var/lib/pkg", "/var/lib/rpm", "/usr/lib/sysimage/rpm", "/var/lib/dpkg/status", "/var/lib/apt/extended_states", "/var/lib/ucf", "/var/lib/zypp", "/lib/apk/db", "/etc/apk", "/var/db/pkg", "/usr/local/etc/pkg", "/usr/pkg/pkgdb", "/etc/pkg", "/etc/installurl", "/var/sadm/install/contents", "/var/sadm/pkg", "/var/pkg" }); break;
            }
        }
        foreach (var raw in (plan.CustomPaths ?? "").Split(new[] { '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            paths.Add(raw.Trim());

        var normalized = new List<string>();
        foreach (var raw in paths)
        {
            var p = NormalizePath(raw);
            if (p.Length > 0 && !normalized.Contains(p, StringComparer.Ordinal)) normalized.Add(p);
        }
        // A parent directory already captures every selected descendant.
        return normalized.Where(p => !normalized.Any(parent => parent != p && p.StartsWith(parent.TrimEnd('/') + "/", StringComparison.Ordinal)))
                         .OrderBy(p => p, StringComparer.Ordinal).ToList();
    }

    static string NormalizePath(string path)
    {
        var p = (path ?? "").Trim();
        if (p.Length == 0) return "";
        if (!p.StartsWith('/')) throw new FormatException($"Backup path must be absolute: {p}");
        if (p == "/") throw new FormatException("Backing up the entire root filesystem is not supported by the configuration-backup tool.");
        if (p.Contains('\t') || p.Contains('\n') || p.Contains('\r')) throw new FormatException("Backup paths cannot contain tab or newline characters.");
        if (p.Contains('*') || p.Contains('?') || p.Contains('[') || p.Contains(']')) throw new FormatException($"Wildcards are not supported in backup paths: {p}");
        var parts = p.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(x => x is "." or "..")) throw new FormatException($"Backup path cannot contain . or .. segments: {p}");
        return string.Join('/', parts);
    }

    public static string Build(BackupPlan plan)
    {
        if (!Profiles.Contains(plan.Profile, StringComparer.Ordinal)) throw new FormatException("Choose a supported backup target profile.");
        var paths = ResolvePaths(plan);
        if (paths.Count == 0) throw new FormatException("Select at least one configuration category or add a custom absolute path.");

        var sb = new StringBuilder();
        sb.AppendLine("#!/bin/sh");
        sb.AppendLine("# ScriptIX standalone configuration backup tool");
        sb.AppendLine("# POSIX sh; no Bash, GNU tar flags, Python, Perl or package-manager dependency.");
        sb.AppendLine("# A backup is only created when the operator runs the 'backup' action.");
        sb.AppendLine("set -f");
        sb.AppendLine("umask 077");
        sb.AppendLine("LC_ALL=C; LANG=C; export LC_ALL LANG");
        sb.AppendLine("PATH=/usr/bin:/bin:/usr/sbin:/sbin; export PATH");
        sb.AppendLine("PROFILE=" + Q(plan.Profile));
        sb.AppendLine("TAB=$(printf '\\t')");
        sb.AppendLine("usage() {");
        sb.AppendLine("  cat <<'SX_HELP'");
        sb.AppendLine("ScriptIX configuration backup tool");
        sb.AppendLine("Usage:");
        sb.AppendLine("  sh scriptix-backup.sh backup [--output DIRECTORY] [--dry-run]");
        sb.AppendLine("  sh scriptix-backup.sh verify SNAPSHOT_DIRECTORY");
        sb.AppendLine("  sh scriptix-backup.sh diff SNAPSHOT_DIRECTORY");
        sb.AppendLine("  sh scriptix-backup.sh restore SNAPSHOT_DIRECTORY [--dry-run] [--apply] [--prune-new]");
        sb.AppendLine("");
        sb.AppendLine("Restore previews by default. Add --apply to write files back.");
        sb.AppendLine("An explicit restore first creates a pre-restore backup. --prune-new is opt-in");
        sb.AppendLine("and deletes files in selected paths that were not in the snapshot.");
        sb.AppendLine("Diff reports added, removed and changed paths and displays line diffs where possible.");
        sb.AppendLine("No backup, snapshot or restore occurs unless that action is explicitly requested.");
        sb.AppendLine("SX_HELP");
        sb.AppendLine("}");
        sb.AppendLine("fail() { echo \"ScriptIX backup: $*\" >&2; exit 2; }");
        sb.AppendLine("have() { command -v \"$1\" >/dev/null 2>&1; }");
        sb.AppendLine("timestamp() { date '+%Y%m%d_%H%M%S' 2>/dev/null || date; }");
        sb.AppendLine("step() { echo \"[$(date '+%H:%M:%S' 2>/dev/null)] $*\"; }   # progress line, so a long step is not mistaken for a hang");
        sb.AppendLine("host_name() { hostname 2>/dev/null || uname -n 2>/dev/null || echo unknown; }");
        sb.AppendLine("checksum() { cksum < \"$1\" 2>/dev/null; }");
        sb.AppendLine("clean_tmp() { [ -z \"${TMP_WORK:-}\" ] || rm -rf \"$TMP_WORK\"; }");
        sb.AppendLine("trap 'clean_tmp' 0 1 2 3 15");
        sb.AppendLine("set_paths() {");
        sb.AppendLine("  set --");
        foreach (var p in paths) sb.Append("  set -- \"$@\" ").Append(Q(p)).AppendLine();
        sb.AppendLine("  BACKUP_PATHS=\"$*\"");
        sb.AppendLine("}");
        sb.AppendLine("# Keep the selected path list as positional parameters; quoting preserves spaces.");
        sb.AppendLine("set_selected_paths() {");
        sb.AppendLine("  set --");
        foreach (var p in paths) sb.Append("  set -- \"$@\" ").Append(Q(p)).AppendLine();
        sb.AppendLine("  SELECTED_PATHS=\"$@\"");
        sb.AppendLine("}");
        sb.AppendLine("manifest_for_paths() {");
        sb.AppendLine("  mf_out=$1; shift; : > \"$mf_out\" || return 1");
        sb.AppendLine("  for mf_p do");
        sb.AppendLine("    if [ -f \"/$mf_p\" ] && [ ! -L \"/$mf_p\" ]; then");
        sb.AppendLine("      mf_sum=$(checksum \"/$mf_p\") || continue; set -- $mf_sum");
        sb.AppendLine("      printf '%s\\t%s\\t%s\\n' \"$1\" \"$2\" \"$mf_p\" >> \"$mf_out\"");
        sb.AppendLine("    elif [ -d \"/$mf_p\" ]; then");
        sb.AppendLine("      find \"/$mf_p\" -type f -print 2>/dev/null | while IFS= read -r mf_f; do");
        sb.AppendLine("        [ -f \"$mf_f\" ] || continue");
        sb.AppendLine("        mf_rel=${mf_f#/}; mf_sum=$(checksum \"$mf_f\") || continue; set -- $mf_sum");
        sb.AppendLine("        printf '%s\\t%s\\t%s\\n' \"$1\" \"$2\" \"$mf_rel\" >> \"$mf_out\"");
        sb.AppendLine("      done");
        sb.AppendLine("    else echo \"Warning: path missing or unreadable: /$mf_p\" >&2; fi");
        sb.AppendLine("  done");
        sb.AppendLine("  sort \"$mf_out\" > \"$mf_out.sorted\" || return 1");
        sb.AppendLine("  mv \"$mf_out.sorted\" \"$mf_out\" || return 1");
        sb.AppendLine("}");
        sb.AppendLine("read_snapshot() {");
        sb.AppendLine("  SNAP=$1");
        sb.AppendLine("  [ -d \"$SNAP\" ] || fail \"snapshot directory not found: $SNAP\"");
        sb.AppendLine("  [ -f \"$SNAP/snapshot.tar\" ] && [ -f \"$SNAP/manifest.tsv\" ] && [ -f \"$SNAP/manifest.cksum\" ] && [ -f \"$SNAP/archive.cksum\" ] || fail 'snapshot is incomplete'");
        sb.AppendLine("  set -- $(checksum \"$SNAP/snapshot.tar\")");
        sb.AppendLine("  read snap_crc snap_bytes < \"$SNAP/archive.cksum\"");
        sb.AppendLine("  [ \"$1\" = \"$snap_crc\" ] && [ \"$2\" = \"$snap_bytes\" ] || fail 'snapshot archive checksum mismatch'");
        sb.AppendLine("  set -- $(checksum \"$SNAP/manifest.tsv\")");
        sb.AppendLine("  read manifest_crc manifest_bytes < \"$SNAP/manifest.cksum\"");
        sb.AppendLine("  [ \"$1\" = \"$manifest_crc\" ] && [ \"$2\" = \"$manifest_bytes\" ] || fail 'snapshot manifest checksum mismatch'");
        sb.AppendLine("}");
        sb.AppendLine("check_archive_paths() {");
        sb.AppendLine("  tar -tf \"$SNAP/snapshot.tar\" | while IFS= read -r ent; do");
        sb.AppendLine("    case $ent in /*|../*|*/../*|*/..|.|..|./..|./../*) echo \"unsafe archive path rejected: $ent\" >&2; exit 1 ;; esac");
        sb.AppendLine("  done || fail 'unsafe archive path'");
        sb.AppendLine("}");
        sb.AppendLine("do_backup() {");
        sb.AppendLine("  for utility in tar find cksum sort awk tr wc; do have \"$utility\" || fail \"required utility is missing: $utility\"; done");
        sb.AppendLine("  OUTBASE=.; DRY=0");
        sb.AppendLine("  while [ $# -gt 0 ]; do case $1 in --output) [ $# -ge 2 ] || fail '--output needs a directory'; OUTBASE=$2; shift ;; --dry-run) DRY=1 ;; *) fail \"unknown backup option: $1\" ;; esac; shift; done");
        sb.AppendLine("  [ \"$(id -u 2>/dev/null)\" = 0 ] || echo 'Warning: not running as root; protected files may be skipped.' >&2");
        sb.AppendLine("  set --");
        foreach (var p in paths) sb.Append("  if [ -f ").Append(Q("/" + p)).Append(" ] || [ -d ").Append(Q("/" + p)).Append(" ] || [ -L ").Append(Q("/" + p)).Append(" ] || [ -c ").Append(Q("/" + p)).Append(" ] || [ -b ").Append(Q("/" + p)).Append(" ] || [ -p ").Append(Q("/" + p)).Append(" ]; then set -- \"$@\" ").Append(Q(p)).Append("; else echo ").Append(Q("Warning: selected path is absent; skipping: /" + p)).AppendLine(" >&2; fi");
        sb.AppendLine("  [ \"$#\" -gt 0 ] || fail 'none of the selected paths exist or are accessible'");
        sb.AppendLine("  if [ \"$DRY\" = 1 ]; then echo 'DRY RUN: existing selected backup paths:'; for p do echo \"  /$p\"; done; return 0; fi");
        sb.AppendLine("  mkdir -p \"$OUTBASE\" || fail \"cannot create output directory: $OUTBASE\"");
        sb.AppendLine("  OUTBASE=$(cd \"$OUTBASE\" 2>/dev/null && pwd) || fail 'cannot resolve output directory'");
        sb.AppendLine("  for p do case \"$OUTBASE/\" in \"/$p/\"*) fail \"backup output cannot be inside a selected path: /$p\" ;; esac; done");
        sb.AppendLine("  SNAP=\"$OUTBASE/scriptix_backup_$(host_name | tr -c 'A-Za-z0-9._-' '_')_$(timestamp)_$$\"");
        sb.AppendLine("  mkdir \"$SNAP\" || fail \"cannot create $SNAP\"");
        sb.AppendLine("  set --");
        foreach (var p in paths) sb.Append("  if [ -f ").Append(Q("/" + p)).Append(" ] || [ -d ").Append(Q("/" + p)).Append(" ] || [ -L ").Append(Q("/" + p)).Append(" ] || [ -c ").Append(Q("/" + p)).Append(" ] || [ -b ").Append(Q("/" + p)).Append(" ] || [ -p ").Append(Q("/" + p)).Append(" ]; then set -- \"$@\" ").Append(Q("./" + p)).AppendLine("; fi");
        sb.AppendLine("  step \"Archiving $# selected path(s) with tar; a large tree can take a while and prints nothing until it ends...\"");
        sb.AppendLine("  (cd / && tar -cf \"$SNAP/snapshot.tar\" \"$@\") || { rm -rf \"$SNAP\"; fail 'tar backup failed'; }");
        sb.AppendLine("  step \"Archive written ($(wc -c < \"$SNAP/snapshot.tar\" | tr -d ' ') bytes). Recording a checksum of every file...\"");
        sb.AppendLine("  set --");
        foreach (var p in paths) sb.Append("  set -- \"$@\" ").Append(Q(p)).AppendLine();
        sb.AppendLine("  manifest_for_paths \"$SNAP/manifest.tsv\" \"$@\" || fail 'manifest generation failed'");
        sb.AppendLine("  step \"Checksumming the manifest and the archive...\"");
        sb.AppendLine("  checksum \"$SNAP/manifest.tsv\" > \"$SNAP/manifest.cksum\" || fail 'cannot checksum manifest'");
        sb.AppendLine("  checksum \"$SNAP/snapshot.tar\" > \"$SNAP/archive.cksum\" || fail 'cannot checksum archive'");
        sb.AppendLine("  { echo \"ScriptIX configuration snapshot\"; echo \"Created: $(date)\"; echo \"Host: $(host_name)\"; echo \"OS: $(uname -s 2>/dev/null) $(uname -r 2>/dev/null)\"; echo \"Profile: $PROFILE\"; echo 'Selected paths:'; for p do echo \"/$p\"; done; } > \"$SNAP/metadata.txt\"");
        sb.AppendLine("  step \"Finished.\"");
        sb.AppendLine("  echo \"Backup created: $SNAP\"");
        sb.AppendLine("  echo \"Files recorded: $(wc -l < \"$SNAP/manifest.tsv\" | tr -d ' ')\"");
        sb.AppendLine("}");
        sb.AppendLine("do_verify() {");
        sb.AppendLine("  read_snapshot \"$1\"");
        sb.AppendLine("  check_archive_paths");
        sb.AppendLine("  step \"Verifying: listing the archive...\"");
        sb.AppendLine("  tar -tf \"$SNAP/snapshot.tar\" >/dev/null 2>&1 || fail 'archive cannot be listed'");
        sb.AppendLine("  TMP_WORK=\"${TMPDIR:-/tmp}/scriptix_verify.$$\"; (umask 077 && mkdir \"$TMP_WORK\") || fail 'cannot create verification directory'");
        sb.AppendLine("  mkdir \"$TMP_WORK/base\" || fail 'cannot create verification extraction directory'");
        sb.AppendLine("  step \"Verifying: extracting to a temporary folder, then comparing $(wc -l < \"$SNAP/manifest.tsv\" | tr -d ' ') file(s) against the manifest...\"");
        sb.AppendLine("  (cd \"$TMP_WORK/base\" && tar -xf \"$SNAP/snapshot.tar\") || fail 'cannot extract archive during verification'");
        sb.AppendLine("  while IFS=\"$TAB\" read -r want_crc want_size want_path; do");
        sb.AppendLine("    [ -n \"$want_path\" ] || continue; verify_file=\"$TMP_WORK/base/$want_path\"");
        sb.AppendLine("    [ -f \"$verify_file\" ] && [ ! -L \"$verify_file\" ] || fail \"manifest file is missing or not a regular file: /$want_path\"");
        sb.AppendLine("    verify_sum=$(checksum \"$verify_file\") || fail \"cannot checksum archived file: /$want_path\"; set -- $verify_sum");
        sb.AppendLine("    [ \"$1\" = \"$want_crc\" ] && [ \"$2\" = \"$want_size\" ] || fail \"archive content does not match manifest: /$want_path\"");
        sb.AppendLine("  done < \"$SNAP/manifest.tsv\"");
        sb.AppendLine("  rm -rf \"$TMP_WORK\"; TMP_WORK=''");
        sb.AppendLine("  echo 'Snapshot checksums, archive structure and regular-file contents: OK'");
        sb.AppendLine("}");
        sb.AppendLine("do_diff() {");
        sb.AppendLine("  read_snapshot \"$1\"");
        sb.AppendLine("  check_archive_paths");
        sb.AppendLine("  TMP_WORK=\"${TMPDIR:-/tmp}/scriptix_diff.$$\"; (umask 077 && mkdir \"$TMP_WORK\") || fail 'cannot create temporary directory'");
        sb.AppendLine("  mkdir \"$TMP_WORK/base\" || fail 'cannot create extraction directory'");
        sb.AppendLine("  step \"Diff: extracting the snapshot to a temporary folder...\"");
        sb.AppendLine("  (cd \"$TMP_WORK/base\" && tar -xf \"$SNAP/snapshot.tar\") || fail 'cannot extract snapshot for comparison'");
        sb.AppendLine("  set --");
        foreach (var p in paths) sb.Append("  set -- \"$@\" ").Append(Q(p)).AppendLine();
        sb.AppendLine("  step \"Diff: reading the current files on this host...\"");
        sb.AppendLine("  manifest_for_paths \"$TMP_WORK/current.tsv\" \"$@\" || fail 'cannot build current manifest'");
        sb.AppendLine("  step \"Diff: comparing the snapshot with the current files (changes are listed as they are found)...\"");
        sb.AppendLine("  REPORT=\"$SNAP/diff_$(timestamp).txt\"; : > \"$REPORT\"");
        sb.AppendLine("  echo 'ScriptIX file-level configuration diff' >> \"$REPORT\"; echo \"Snapshot: $SNAP\" >> \"$REPORT\"; echo >> \"$REPORT\"");
        sb.AppendLine("  while IFS=\"$TAB\" read -r old_crc old_size old_path; do");
        sb.AppendLine("    [ -n \"$old_path\" ] || continue; live=\"/$old_path\"; base=\"$TMP_WORK/base/$old_path\"");
        sb.AppendLine("    if [ ! -f \"$live\" ]; then echo \"REMOVED: /$old_path\" | tee -a \"$REPORT\"; continue; fi");
        sb.AppendLine("    live_sum=$(checksum \"$live\") || live_sum=; set -- $live_sum; live_crc=$1; live_size=$2");
        sb.AppendLine("    if [ \"$old_crc\" = \"$live_crc\" ] && [ \"$old_size\" = \"$live_size\" ]; then continue; fi");
        sb.AppendLine("    echo \"CHANGED: /$old_path\" | tee -a \"$REPORT\"");
        sb.AppendLine("    if have diff && [ -f \"$base\" ]; then");
        sb.AppendLine("      diff -u \"$base\" \"$live\" > \"$TMP_WORK/one.diff\" 2>&1; diff_rc=$?");
        sb.AppendLine("      if [ \"$diff_rc\" -le 1 ]; then cat \"$TMP_WORK/one.diff\" >> \"$REPORT\"; else diff \"$base\" \"$live\" >> \"$REPORT\" 2>&1 || :; fi");
        sb.AppendLine("    else echo '  (diff utility unavailable; checksum/size comparison only)' >> \"$REPORT\"; fi");
        sb.AppendLine("  done < \"$SNAP/manifest.tsv\"");
        sb.AppendLine("  while IFS=\"$TAB\" read -r new_crc new_size new_path; do");
        sb.AppendLine("    [ -n \"$new_path\" ] || continue");
        sb.AppendLine("    if ! awk -F '\\t' -v p=\"$new_path\" '$3 == p { found=1 } END { exit !found }' \"$SNAP/manifest.tsv\"; then echo \"ADDED: /$new_path\" | tee -a \"$REPORT\"; fi");
        sb.AppendLine("  done < \"$TMP_WORK/current.tsv\"");
        sb.AppendLine("  echo \"Report: $REPORT\"");
        sb.AppendLine("}");
        sb.AppendLine("do_restore() {");
        sb.AppendLine("  SNAP=$1; APPLY=0; PRUNE=0; shift");
        sb.AppendLine("  while [ $# -gt 0 ]; do case $1 in --dry-run) APPLY=0 ;; --apply) APPLY=1 ;; --prune-new) PRUNE=1 ;; *) fail \"unknown restore option: $1\" ;; esac; shift; done");
        sb.AppendLine("  read_snapshot \"$SNAP\"");
        sb.AppendLine("  check_archive_paths");
        sb.AppendLine("  echo 'Archive entries to restore:'; tar -tf \"$SNAP/snapshot.tar\"");
        sb.AppendLine("  if [ \"$APPLY\" != 1 ]; then echo 'Preview only. Add --apply to write these files back.'; return 0; fi");
        sb.AppendLine("  [ \"$(id -u 2>/dev/null)\" = 0 ] || fail 'restore must run as root'");
        sb.AppendLine("  echo 'Creating a pre-restore safety backup...'");
        sb.AppendLine("  SOURCE_SNAP=$SNAP");
        sb.AppendLine("  do_backup --output \"$(dirname \"$SOURCE_SNAP\")/pre_restore_$(timestamp)_$$\" >/dev/null || fail 'pre-restore backup failed; nothing restored'");
        sb.AppendLine("  SNAP=$SOURCE_SNAP");
        sb.AppendLine("  step \"Restoring files from the archive; this writes to the live system...\"");
        sb.AppendLine("  (cd / && tar -xf \"$SNAP/snapshot.tar\") || fail 'restore failed; review the pre-restore backup'");
        sb.AppendLine("  step \"Restore finished.\"");
        sb.AppendLine("  if [ \"$PRUNE\" = 1 ]; then");
        sb.AppendLine("    echo 'Pruning files not present in snapshot (explicit --prune-new requested).'");
        sb.AppendLine("    TMP_WORK=\"${TMPDIR:-/tmp}/scriptix_prune.$$\"; (umask 077 && mkdir \"$TMP_WORK\") || fail 'cannot create prune temp dir'");
        sb.AppendLine("    set --");
        foreach (var p in paths) sb.Append("    set -- \"$@\" ").Append(Q(p)).AppendLine();
        sb.AppendLine("    manifest_for_paths \"$TMP_WORK/current.tsv\" \"$@\" || fail 'cannot enumerate current files'");
        sb.AppendLine("    while IFS=\"$TAB\" read -r cur_crc cur_size cur_path; do");
        sb.AppendLine("      [ -n \"$cur_path\" ] || continue");
        sb.AppendLine("      if ! awk -F '\\t' -v p=\"$cur_path\" '$3 == p { found=1 } END { exit !found }' \"$SNAP/manifest.tsv\"; then rm -f \"/$cur_path\" || echo \"Warning: couldn't remove /$cur_path\" >&2; fi");
        sb.AppendLine("    done < \"$TMP_WORK/current.tsv\"");
        sb.AppendLine("  fi");
        sb.AppendLine("  echo 'Restore completed. Review service state and application health; this restores files, not running processes or package transactions.'");
        sb.AppendLine("}");
        sb.AppendLine("[ $# -gt 0 ] || { usage; exit 2; }");
        sb.AppendLine("ACTION=$1; shift");
        sb.AppendLine("case $ACTION in");
        sb.AppendLine("  help|-h|--help) usage ;; ");
        sb.AppendLine("  backup) do_backup \"$@\" ;; ");
        sb.AppendLine("  verify) [ $# -eq 1 ] || fail 'verify needs one snapshot directory'; do_verify \"$1\" ;; ");
        sb.AppendLine("  diff) [ $# -eq 1 ] || fail 'diff needs one snapshot directory'; do_diff \"$1\" ;; ");
        sb.AppendLine("  restore) [ $# -ge 1 ] || fail 'restore needs a snapshot directory'; do_restore \"$@\" ;; ");
        sb.AppendLine("  *) usage; fail \"unknown action: $ACTION\" ;; ");
        sb.AppendLine("esac");
        return sb.ToString();
    }

    static string Q(string value) => "'" + value.Replace("'", "'\\''") + "'";

    public static string Readme(BackupPlan plan, IReadOnlyList<string> paths) => $"""
ScriptIX Configuration Backup Kit
=================================
Target profile: {plan.Profile}

This is an independent backup utility. Normal ScriptIX scan/apply scripts do NOT
run it, create snapshots, or roll back unless their separate production-safety
options are explicitly enabled.

Files
-----
scriptix-backup.sh : POSIX shell backup, verify, diff and restore utility.

Run on the target server
-----------------------
  chmod 700 scriptix-backup.sh
  sh scriptix-backup.sh backup --dry-run
  sh scriptix-backup.sh backup
  sh scriptix-backup.sh verify ./scriptix_backup_HOST_TIMESTAMP
  sh scriptix-backup.sh diff ./scriptix_backup_HOST_TIMESTAMP
  sh scriptix-backup.sh restore ./scriptix_backup_HOST_TIMESTAMP
  sh scriptix-backup.sh restore ./scriptix_backup_HOST_TIMESTAMP --apply

Restore previews by default. --apply writes files back and first creates a
pre-restore backup. --prune-new is an additional destructive option that removes
files in selected paths that did not exist in the snapshot. Use it only after
reviewing the diff and ensuring you have a separate recovery route.

Selected paths
--------------
{string.Join("\n", paths.Select(p => "  " + p))}

Compatibility and limitations
-----------------------------
The utility uses POSIX shell, find, tar, cksum, sort, awk and standard file tools.
It avoids GNU-only tar flags and external language runtimes. Run it on the target
OS first with 'backup --dry-run'. Actual utility availability and archive format
behavior must still be validated on each target release.

The manifest identifies changed files using POSIX cksum and byte counts. This is
for change detection, not cryptographic authenticity. The archive checksum is
not a digital signature. Store backup directories on protected media and copy
important backups off-host.

Backups contain configuration and package state only as selected. They do not
capture live memory, running processes, databases in a transactionally consistent
state, attached storage, user data outside the selected paths, or application
quiescence. Use application-native/database backup tools where required.

File names containing tab or newline characters are not supported by the diff
manifest. Tar archives include symbolic links, but the file manifest and line-level
diffs compare regular files only. Ownership/mode restoration depends on the target
tar implementation. Verify permissions, ownership and links after restore. Only
restore snapshots from storage you trust; POSIX cksum is not tamper-proof.
""";
}
