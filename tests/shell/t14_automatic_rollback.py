#!/usr/bin/env python3
"""Exercise default pre-change snapshot and automatic rollback end to end."""
from pathlib import Path
import os
import subprocess
import tempfile

from render import render


def main() -> int:
    if os.geteuid() != 0:
        print("skip automatic rollback filesystem test (run as root to verify ownership and mode restoration)")
        return 0

    with tempfile.TemporaryDirectory(prefix="scriptix-auto-rollback-") as td:
        root = Path(td)
        config = root / "config-root"
        config.mkdir()
        baseline = config / "baseline.conf"
        baseline.write_text("before\n")
        sub = config / "sub"
        sub.mkdir()
        sub.chmod(0o750)
        empty = config / "empty-directory"
        empty.mkdir()
        empty.chmod(0o710)
        link = config / "config-link"
        link.symlink_to("sub", target_is_directory=True)
        added = config / "created-during-run.conf"
        added_dir = config / "created-during-run-empty-dir"
        script = root / "apply.sh"
        later = root / "must-not-run.txt"
        command = (
            f"printf 'after\\n' > '{baseline}'; "
            f"rm -f '{link}'; ln -s changed-target '{link}'; "
            f"chmod 700 '{sub}'; "
            f"rmdir '{empty}'; "
            f"mkdir '{added_dir}'; "
            f"printf 'created concurrently\\n' > '{added}'; "
            "false"
        )
        # An embedded SNAPSHOT=0 and STOP=0 emulate old/unchecked settings.
        # Default rollback=fail must still stop at the first failed command.
        render([("FORCE-FAIL", command), ("SHOULD-NOT-RUN", f"printf 'bad\\n' > '{later}'")],
               str(script), snapshot=0, stop=0, snapshot_roots=[str(config)])

        result = subprocess.run(["/bin/sh", str(script), "-y"], cwd=root,
                                stdin=subprocess.DEVNULL, text=True, capture_output=True)
        output = result.stdout + result.stderr
        assert result.returncode == 5, f"expected rollback exit 5, got {result.returncode}\n{output}"
        assert "Taking a config snapshot before the first change (mandatory)" in output, output
        assert "ROLLING BACK" in output and "Rollback completed" in output, output
        assert baseline.read_text() == "before\n", "baseline file content was not restored"
        assert link.is_symlink() and os.readlink(link) == "sub", "symlink to directory was not restored"
        assert (sub.stat().st_mode & 0o7777) == 0o750, "directory mode was not restored"
        assert empty.is_dir(), "deleted empty directory was not recreated"
        assert (empty.stat().st_mode & 0o7777) == 0o710, "recreated empty directory mode was not restored"
        assert added.exists(), "automatic rollback should not delete untracked new files"
        assert added_dir.is_dir(), "automatic rollback should not delete untracked new directories"
        assert not later.exists(), "default fail-and-rollback policy should stop subsequent commands"

        reports = list(root.glob("scriptix_apply_*/CONFIG_CHANGES_AFTER_ROLLBACK.tsv"))
        assert reports, "post-rollback change report is missing"
        report = reports[0].read_text()
        assert f"ADDED\t{added}\t" in report, report
        assert f"ADDED_DIR\t{added_dir}\t" in report, report
        assert f"CHANGED\t{baseline}\t" not in report, report
        print("ok   default mandatory snapshot overrides an embedded SNAPSHOT=0")
        print("ok   first failed command stops subsequent mutating commands by default")
        print("ok   failed modifying command triggers automatic rollback")
        print("ok   rollback restores original file contents")
        print("ok   rollback restores symlinks that point to directories")
        print("ok   rollback restores directory mode metadata")
        print("ok   rollback recreates deleted empty directories with their original mode")
        print("ok   new untracked files and directories are preserved and reported, not silently deleted")

    # The fail-fast default is a production-change safeguard, not a behavior change
    # for read-only checks: a read-only scan should continue to collect results.
    with tempfile.TemporaryDirectory(prefix="scriptix-readonly-continue-") as td:
        root = Path(td)
        later = root / "later-check-ran.txt"
        script = root / "check.sh"
        render([("FIRST-FAIL", "false"), ("SECOND-CHECK", f"printf 'ran\\n' > '{later}'")],
               str(script), readonly=1, stop=0)
        result = subprocess.run(["/bin/sh", str(script), "-y"], cwd=root,
                                stdin=subprocess.DEVNULL, text=True, capture_output=True)
        output = result.stdout + result.stderr
        assert result.returncode == 1, output
        assert later.exists(), "read-only scan stopped at the first failure without being asked"
        assert "Taking a config snapshot" not in output, output
        print("ok   read-only checks keep collecting results and do not snapshot")

    # POSIX newline-delimited find output cannot represent a filename containing
    # a line break. The mandatory snapshot must fail closed rather than skip it.
    with tempfile.TemporaryDirectory(prefix="scriptix-newline-path-") as td:
        root = Path(td)
        config = root / "config-root"
        config.mkdir()
        (config / "odd\nname.conf").write_text("ambiguous path\n")
        (config / "odd\tname.conf").write_text("tab path\n")
        marker = root / "must-not-change.txt"
        script = root / "apply.sh"
        render([("WRITE-MARKER", f"printf 'bad\\n' > '{marker}'")], str(script),
               snapshot=1, snapshot_roots=[str(config)])
        result = subprocess.run(["/bin/sh", str(script), "-y"], cwd=root,
                                stdin=subprocess.DEVNULL, text=True, capture_output=True)
        output = result.stdout + result.stderr
        assert result.returncode == 3, output
        assert "snapshot failed" in output.lower() or "snapshot:" in output.lower(), output
        assert not marker.exists(), "runtime changed the host after an unsafe filename made snapshot incomplete"
        print("ok   snapshot fails closed on newline/tab filenames it cannot represent safely")
        print("ALL OK")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
