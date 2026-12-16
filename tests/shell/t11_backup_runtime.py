#!/usr/bin/env python3
"""Render the standalone backup shell directly from BackupPackageBuilder and exercise it."""
from pathlib import Path
import json
import os
import shutil
import subprocess
import tarfile

ROOT = Path(__file__).resolve().parents[2]
SOURCE = (ROOT / "src/ScriptIX.Core/Engine/BackupPackageBuilder.cs").read_text()
START = SOURCE.index("public static string Build(BackupPlan plan)")
END = SOURCE.index("static string Q(", START)
METHOD = SOURCE[START:END]


def q(value: str) -> str:
    return "'" + value.replace("'", "'\\''") + "'"


def render(profile: str, paths: list[str]) -> str:
    out: list[str] = []
    for lineno, source_line in enumerate(METHOD.splitlines(), 1):
        line = source_line.strip()
        if line.startswith('sb.AppendLine("') and line.endswith(');'):
            if line.startswith('sb.AppendLine("PROFILE='):
                out.append("PROFILE=" + q(profile))
            else:
                import re
                match = re.fullmatch(r'sb\.AppendLine\(("(?:\\.|[^"\\])*")\);', line)
                if not match:
                    raise AssertionError(f"unhandled AppendLine at Build() line {lineno}: {line}")
                out.append(json.loads(match.group(1)))
        elif line.startswith("foreach (var p in paths)"):
            if "if [ -f " in line:
                if "Warning: selected path is absent" in line:
                    for path in paths:
                        out.append(
                            "  if [ -f " + q("/" + path) + " ] || [ -d " + q("/" + path)
                            + " ] || [ -L " + q("/" + path) + " ] || [ -c " + q("/" + path)
                            + " ] || [ -b " + q("/" + path) + " ] || [ -p " + q("/" + path)
                            + " ]; then set -- \"$@\" " + q(path) + "; else echo "
                            + q("Warning: selected path is absent; skipping: /" + path) + " >&2; fi"
                        )
                else:
                    for path in paths:
                        out.append(
                            "  if [ -f " + q("/" + path) + " ] || [ -d " + q("/" + path)
                            + " ] || [ -L " + q("/" + path) + " ] || [ -c " + q("/" + path)
                            + " ] || [ -b " + q("/" + path) + " ] || [ -p " + q("/" + path)
                            + " ]; then set -- \"$@\" " + q("./" + path) + "; fi"
                        )
            else:
                indent = "    " if 'Append("    set --' in line else "  "
                for path in paths:
                    out.append(indent + 'set -- "$@" ' + q(path))
        elif "sb.Append" in line:
            raise AssertionError(f"unknown generated builder expression at Build() line {lineno}: {line}")
    return "\n".join(out) + "\n"


def run(shell_path: Path, *args: object) -> subprocess.CompletedProcess[str]:
    return subprocess.run(["dash", str(shell_path), *map(str, args)], text=True, capture_output=True)


def main() -> int:
    root = Path("/tmp/scriptix_backup_runtime_test")
    if root.exists():
        shutil.rmtree(root)
    config = root / "config dir"
    config.mkdir(parents=True)
    conf = config / "test.conf"
    conf.write_text("original configuration\n")
    outdir = root / "backups"
    outdir.mkdir()
    relative_path = str(config).lstrip("/")

    shell = render("Auto", [relative_path])
    shell_path = root / "scriptix-backup.sh"
    shell_path.write_text(shell)

    for interpreter in ("dash", "bash"):
        result = subprocess.run([interpreter, "-n", str(shell_path)], text=True, capture_output=True)
        assert result.returncode == 0, f"{interpreter} syntax: {result.stderr}"
        print(f"ok   generated backup script parses with {interpreter}")

    result = run(shell_path, "backup", "--dry-run")
    assert result.returncode == 0 and "DRY RUN" in result.stdout, result.stdout + result.stderr
    print("ok   backup dry-run enumerates selected paths")

    result = run(shell_path, "backup", "--output", outdir)
    assert result.returncode == 0, result.stdout + result.stderr
    assert "Files recorded: 1" in result.stdout, result.stdout + result.stderr
    snapshots = list(outdir.glob("scriptix_backup_*"))
    assert len(snapshots) == 1
    snapshot = snapshots[0]
    print("ok   backup archive and file manifest created")

    result = run(shell_path, "verify", snapshot)
    assert result.returncode == 0, result.stdout + result.stderr
    print("ok   snapshot verify checks archive and manifest")

    # Tamper with a regular file inside a copy of the archive, then refresh the
    # non-cryptographic archive checksum. Verification must still compare the
    # extracted file content with the separately checksummed manifest.
    tampered = root / "tampered_snapshot"
    shutil.copytree(snapshot, tampered)
    archive = tampered / "snapshot.tar"
    temp_archive = tampered / "snapshot.new.tar"
    with tarfile.open(archive, "r") as old_tar, tarfile.open(temp_archive, "w") as new_tar:
        for member in old_tar.getmembers():
            content = old_tar.extractfile(member) if member.isfile() else None
            if member.isfile():
                data = content.read()
                if member.name.endswith("/test.conf"):
                    data = b"tampered data\n"
                member.size = len(data)
                import io
                new_tar.addfile(member, io.BytesIO(data))
            else:
                new_tar.addfile(member)
    temp_archive.replace(archive)
    subprocess.run(["sh", "-c", 'cksum < "$1" > "$2"', "sh", str(archive), str(tampered / "archive.cksum")], check=True)
    result = run(shell_path, "verify", tampered)
    assert result.returncode != 0 and "archive content does not match manifest" in result.stderr, result.stdout + result.stderr
    print("ok   verify detects archive-content tampering even when archive cksum is refreshed")

    # Path traversal entries must be rejected before extraction.
    traversal = root / "traversal_snapshot"
    shutil.copytree(snapshot, traversal)
    archive = traversal / "snapshot.tar"
    temp_archive = traversal / "snapshot.new.tar"
    with tarfile.open(archive, "r") as old_tar, tarfile.open(temp_archive, "w") as new_tar:
        for member in old_tar.getmembers():
            content = old_tar.extractfile(member) if member.isfile() else None
            if member.isfile():
                new_tar.addfile(member, content)
            else:
                new_tar.addfile(member)
        import io
        escape = tarfile.TarInfo("../scriptix_backup_path_escape")
        payload = b"must not be extracted\n"
        escape.size = len(payload)
        new_tar.addfile(escape, io.BytesIO(payload))
    temp_archive.replace(archive)
    subprocess.run(["sh", "-c", 'cksum < "$1" > "$2"', "sh", str(archive), str(traversal / "archive.cksum")], check=True)
    escape_path = Path("/tmp/scriptix_backup_path_escape")
    if escape_path.exists():
        escape_path.unlink()
    result = run(shell_path, "verify", traversal)
    assert result.returncode != 0 and "unsafe archive path rejected" in result.stderr, result.stdout + result.stderr
    assert not escape_path.exists(), "archive traversal wrote outside the verification directory"
    print("ok   verify rejects path traversal before archive extraction")

    conf.write_text("changed configuration\n")
    result = run(shell_path, "diff", snapshot)
    assert result.returncode == 0 and "CHANGED: /" + relative_path + "/test.conf" in result.stdout, result.stdout + result.stderr
    report = list(snapshot.glob("diff_*.txt"))
    assert report and "-original configuration" in report[0].read_text() and "+changed configuration" in report[0].read_text()
    print("ok   diff reports the exact changed file and line-level changes")

    result = run(shell_path, "restore", snapshot, "--dry-run")
    assert result.returncode == 0 and "Preview only" in result.stdout, result.stdout + result.stderr
    print("ok   restore defaults to preview-only")

    if os.geteuid() == 0:
        result = run(shell_path, "restore", snapshot, "--apply")
        assert result.returncode == 0, result.stdout + result.stderr
        assert conf.read_text() == "original configuration\n"
        pre_restore = list(outdir.glob("pre_restore_*"))
        assert len(pre_restore) == 1 and list(pre_restore[0].glob("scriptix_backup_*"))
        print("ok   restore requires --apply, creates a pre-restore backup, and restores content")
    else:
        print("skip restore-apply (test runner is not root)")

    result = run(shell_path, "verify", snapshot)
    assert result.returncode == 0, result.stdout + result.stderr
    print("ALL OK")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
