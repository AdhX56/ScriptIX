#!/usr/bin/env python3
"""Static safety and UI wiring checks for the independent Backup workspace."""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
read = lambda p: (ROOT / p).read_text()

builder = read("src/ScriptIX.Core/Engine/BackupPackageBuilder.cs")
viewmodel = read("src/ScriptIX.Core/ViewModels/BackupViewModel.cs")
view = read("src/ScriptIX.App/Views/BackupView.xaml")
script_builder = read("src/ScriptIX.Core/Engine/ScriptBuilder.cs")
models = read("src/ScriptIX.Core/Domain/Models.cs")
script_vm = read("src/ScriptIX.Core/ViewModels/ScriptViewModel.cs")
cli = read("src/ScriptIX.Cli/Program.cs")
scap_generator = read("src/ScriptIX.Core/Packaging/scap.pl")
runtime = read("src/ScriptIX.Core/Engine/runtime.sh")

checks = {
    "standalone backup builder exposes backup/verify/diff/restore": all(x in builder for x in ["backup [--output", "verify SNAPSHOT_DIRECTORY", "diff SNAPSHOT_DIRECTORY", "restore SNAPSHOT_DIRECTORY", "--prune-new"]),
    "manifest and archive checksums are both recorded and checked": all(x in builder for x in ["manifest.cksum", "archive.cksum", "snapshot manifest checksum mismatch"]),
    "missing platform paths are skipped rather than aborting": "selected path is absent; skipping" in builder,
    "backup script can be saved alone or as a kit": all(x in viewmodel for x in ["SaveScriptOnlyCommand", "CreateKitCommand", "SaveScriptOnly"]),
    "backup view exposes dry-run, verify, diff and restore actions": all(x in view for x in ["Save script only", "Copy dry-run", "Copy verify", "Copy diff", "Copy restore preview", "Copy restore apply"]),
    "backup workspace is not called from normal script builder": "BackupPackageBuilder" not in script_builder and "scriptix-backup.sh" not in script_builder,
    "normal modifying runs always snapshot; read-only runs do not": "SafetyOptions(bool Snapshot = true" in models and "SnapshotOn => true" in script_vm and "new SafetyOptions(true" in script_builder,
    "CLI cannot disable mandatory snapshot at generation time": '_ = Flag("--snapshot")' in cli and 'Flag("--no-snapshot")' in cli and "new SafetyOptions(true, prod" in cli,
    "SCAP-generated remediation scripts use fail rollback": "ROLLBACK => \"'fail'\"" in scap_generator,
    "default failure rollback is fail-fast for modifying scripts": '[ "$READONLY" = 0 ] && [ "$ROLLBACK" = fail ]' in runtime and 'STOPPED=1' in runtime,
    "MAX profiles include major supported distro families": all(x in builder and x in script_vm for x in ["AIX", "Ubuntu", "Debian", "RHEL", "CentOS", "Rocky Linux", "AlmaLinux", "Oracle Linux", "Amazon Linux", "Fedora", "Alpine", "SUSE Linux Enterprise", "openSUSE", "Solaris", "Illumos", "FreeBSD", "OpenBSD", "NetBSD", "Generic POSIX Unix"]),
}

all_ok = True
for name, ok in checks.items():
    print(("ok   " if ok else "FAIL ") + name)
    all_ok &= ok
print("ALL OK" if all_ok else "FAILED")
raise SystemExit(0 if all_ok else 1)
