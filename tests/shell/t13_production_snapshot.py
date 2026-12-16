#!/usr/bin/env python3
"""Production safety regression: mandatory snapshots, rollback and exact double-YES opt-outs."""
from pathlib import Path
import os
import pty
import select
import subprocess
import tempfile
import time
from render import render


def pty_run(script: Path, cwd: Path, replies: bytes, args=None, timeout: float = 20):
    pid, fd = pty.fork()
    if pid == 0:
        os.chdir(cwd)
        run_args = args if args is not None else ['--no-snapshot', '-y']
        os.execv('/bin/sh', ['/bin/sh', str(script), *run_args])
    output = bytearray()
    sent = False
    deadline = time.time() + timeout
    status = None
    while time.time() < deadline:
        done, candidate = os.waitpid(pid, os.WNOHANG)
        if done:
            status = candidate
            break
        ready, _, _ = select.select([fd], [], [], 0.2)
        if ready:
            try:
                chunk = os.read(fd, 4096)
            except OSError:
                # Linux PTY master returns EIO after the slave closes.
                _, status = os.waitpid(pid, 0)
                break
            if not chunk:
                _, status = os.waitpid(pid, 0)
                break
            output.extend(chunk)
            if not sent and (b'confirmation 1 of 2' in output or b'EXTREMELY DANGEROUS' in output):
                os.write(fd, replies)
                sent = True
    if status is None:
        try:
            os.kill(pid, 9)
        except ProcessLookupError:
            pass
        _, status = os.waitpid(pid, 0)
        raise AssertionError('interactive test timed out\n' + output.decode(errors='replace'))
    return os.waitstatus_to_exitcode(status), output.decode(errors='replace')


def make_config_root(root: Path) -> Path:
    config = root / 'config-root'
    config.mkdir()
    (config / 'baseline.conf').write_text('before\n')
    (config / 'alias.conf').symlink_to('baseline.conf')
    return config


def main():
    runtime_source = Path('../../src/ScriptIX.Core/Engine/runtime.sh').read_text()
    assert "printf '%s\\n' /etc" in runtime_source, 'default snapshot no longer includes the full /etc tree'
    assert "rollback='fail'" in Path('render.py').read_text(), 'test renderer must match the safe generated rollback default'
    print('ok   production snapshot includes the full /etc configuration tree')
    if os.geteuid() != 0:
        print('skip runtime snapshot filesystem tests (run as root to read protected system configuration)')
        return 0

    with tempfile.TemporaryDirectory(prefix='scriptix-prod-snapshot-') as td:
        root = Path(td)
        marker = root / 'mutated.txt'
        script = root / 'apply.sh'
        config = make_config_root(root)
        command = (f"printf 'after\\n' > '{config / 'baseline.conf'}'; "
                   f"printf 'new file\\n' > '{config / 'new.conf'}'; "
                   f"printf 'changed\\n' > '{marker}'; rm -f '{config / 'alias.conf'}'; ln -s new.conf '{config / 'alias.conf'}'")
        # Deliberately embed SNAPSHOT=0 to prove runtime safety overrides old or unchecked settings.
        render([('WRITE-MARKER', command)], str(script), snapshot=0, snapshot_roots=[str(config)])

        no_tty = subprocess.run(['/bin/sh', str(script), '--no-snapshot', '-y'], cwd=root,
                                stdin=subprocess.DEVNULL, text=True, capture_output=True)
        assert no_tty.returncode == 0, no_tty.stdout + no_tty.stderr
        assert 'No interactive terminal is available' in no_tty.stderr
        assert 'Taking a config snapshot before the first change' in no_tty.stdout
        assert marker.exists()
        snapshots = list(root.glob('scriptix_apply_*/snapshot/INDEX'))
        assert snapshots
        index_text = snapshots[0].read_text()
        assert f'LINK\t' in index_text and f'\t{config / "alias.conf"}' in index_text, index_text
        reports = list(root.glob('scriptix_apply_*/CONFIG_CHANGES.tsv'))
        assert reports, 'run did not write the configuration change report'
        report = reports[0].read_text()
        assert f'CHANGED\t{config / "baseline.conf"}\tcontent' in report, report
        assert f'ADDED\t{config / "new.conf"}' in report, report
        assert f'CHANGED\t{config / "alias.conf"}\tsymlink target' in report, report
        diff_files = list(root.glob('scriptix_apply_*/config_diffs/**/baseline.conf.diff'))
        assert diff_files, 'line-level diff for the changed config file was not written'
        diff_text = diff_files[0].read_text()
        assert 'before' in diff_text and 'after' in diff_text, diff_text
        print('ok   --no-snapshot and -y cannot bypass without an interactive TTY')
        print('ok   run report lists changed/added configuration files with line-level diffs')

    with tempfile.TemporaryDirectory(prefix='scriptix-prod-optout-') as td:
        root = Path(td)
        marker = root / 'mutated.txt'
        script = root / 'apply.sh'
        config = make_config_root(root)
        render([('WRITE-MARKER', f"printf 'changed\\n' > '{marker}'")], str(script), snapshot=0, snapshot_roots=[str(config)])
        rc, output = pty_run(script, root, b'YES\nYES\n')
        assert rc == 0, output
        assert 'WARNING OVERRIDE ACCEPTED' in output, output
        assert marker.exists(), output
        assert not list(root.glob('scriptix_apply_*/snapshot/INDEX')), output
        print('ok   exact YES twice on target TTY is required and accepted for snapshot opt-out')

    with tempfile.TemporaryDirectory(prefix='scriptix-prod-optout-denied-') as td:
        root = Path(td)
        marker = root / 'mutated.txt'
        script = root / 'apply.sh'
        config = make_config_root(root)
        render([('WRITE-MARKER', f"printf 'changed\\n' > '{marker}'")], str(script), snapshot=0, snapshot_roots=[str(config)])
        rc, output = pty_run(script, root, b'YES\nNO\n')
        assert rc == 0, output
        assert 'Second confirmation did not match' in output, output
        assert 'Taking a config snapshot before the first change' in output, output
        assert list(root.glob('scriptix_apply_*/snapshot/INDEX')), output
        print('ok   wrong second snapshot answer keeps the snapshot enabled')

    with tempfile.TemporaryDirectory(prefix='scriptix-rollback-no-tty-') as td:
        root = Path(td)
        marker = root / 'mutated.txt'
        script = root / 'apply.sh'
        config = make_config_root(root)
        render([('WRITE-MARKER', f"printf 'changed\\n' > '{marker}'")], str(script), snapshot=0,
               rollback='off', snapshot_roots=[str(config)])
        result = subprocess.run(['/bin/sh', str(script), '--rollback', 'off', '-y'], cwd=root,
                                stdin=subprocess.DEVNULL, text=True, capture_output=True)
        assert result.returncode == 0, result.stdout + result.stderr
        assert 'No interactive terminal is available. Automatic rollback will remain enabled' in result.stderr
        assert 'Keeping automatic rollback enabled (mode: fail)' in result.stdout
        assert list(root.glob('scriptix_apply_*/snapshot/INDEX')), result.stdout
        print('ok   --rollback off and -y cannot bypass without an interactive TTY')

    with tempfile.TemporaryDirectory(prefix='scriptix-rollback-optout-') as td:
        root = Path(td)
        marker = root / 'mutated.txt'
        script = root / 'apply.sh'
        config = make_config_root(root)
        render([('WRITE-MARKER', f"printf 'changed\\n' > '{marker}'")], str(script), snapshot=0,
               rollback='off', snapshot_roots=[str(config)])
        rc, output = pty_run(script, root, b'YES\nYES\n', args=['--rollback', 'off', '-y'])
        assert rc == 0, output
        assert 'WARNING OVERRIDE ACCEPTED: automatic rollback is disabled' in output, output
        assert marker.exists(), output
        assert list(root.glob('scriptix_apply_*/snapshot/INDEX')), output
        print('ok   disabling rollback needs exact YES twice and leaves snapshot enabled')

    with tempfile.TemporaryDirectory(prefix='scriptix-rollback-denied-') as td:
        root = Path(td)
        marker = root / 'mutated.txt'
        script = root / 'apply.sh'
        config = make_config_root(root)
        render([('WRITE-MARKER', f"printf 'changed\\n' > '{marker}'")], str(script), snapshot=0,
               rollback='off', snapshot_roots=[str(config)])
        rc, output = pty_run(script, root, b'YES\nNO\n', args=['--rollback', 'off', '-y'])
        assert rc == 0, output
        assert 'Second confirmation did not match' in output, output
        assert 'Keeping automatic rollback enabled (mode: fail)' in output, output
        assert list(root.glob('scriptix_apply_*/snapshot/INDEX')), output
        print('ok   wrong second rollback answer preserves rollback and snapshot')


    with tempfile.TemporaryDirectory(prefix='scriptix-pre-undo-snapshot-') as td:
        root = Path(td)
        config = make_config_root(root)
        target = config / 'baseline.conf'
        target.write_text('current before undo\n')
        backup = root / 'backup-baseline.conf'
        backup.write_text('previous content\n')
        manifest = root / 'changes.tsv'
        manifest.write_text(f'ITEM\tTEST-RULE\nFILE\t{target}\t{backup}\n')
        script = root / 'undo.sh'
        render([], str(script), snapshot=0, snapshot_roots=[str(config)])
        result = subprocess.run(['/bin/sh', str(script), '--undo', str(manifest), '-y'], cwd=root,
                                stdin=subprocess.DEVNULL, text=True, capture_output=True)
        assert result.returncode == 0, result.stdout + result.stderr
        assert target.read_text() == 'previous content\n', result.stdout + result.stderr
        indexes = list(root.glob('scriptix_undo_*/snapshot/INDEX'))
        assert indexes, result.stdout + result.stderr
        assert any((idx.parent / 'files' / str(target).lstrip('/')).read_text() == 'current before undo\n' for idx in indexes)
        assert 'Pre-undo snapshot:' in result.stdout
        print('ok   explicit undo takes and verifies a pre-undo snapshot before restoring files')

    with tempfile.TemporaryDirectory(prefix='scriptix-pre-restore-snapshot-') as td:
        root = Path(td)
        config = make_config_root(root)
        target = config / 'baseline.conf'
        script = root / 'restore.sh'
        render([], str(script), snapshot=0, snapshot_roots=[str(config)])
        created = subprocess.run(['/bin/sh', str(script), '--snapshot-only'], cwd=root,
                                 stdin=subprocess.DEVNULL, text=True, capture_output=True)
        assert created.returncode == 0, created.stdout + created.stderr
        import re
        match = re.search(r'^Snapshot: (.+?) \(', created.stdout, re.M)
        assert match, created.stdout
        source_snapshot = Path(match.group(1))
        target.write_text('current before restore\n')
        restored = subprocess.run(['/bin/sh', str(script), '--restore-snapshot', str(source_snapshot), '-y'], cwd=root,
                                  stdin=subprocess.DEVNULL, text=True, capture_output=True)
        assert restored.returncode == 0, restored.stdout + restored.stderr
        assert target.read_text() == 'before\n', restored.stdout + restored.stderr
        indexes = list(root.glob('scriptix_restore_*/snapshot/INDEX')) + list(root.glob('scriptix_apply_*/snapshot/INDEX'))
        assert indexes, restored.stdout + restored.stderr
        assert any((idx.parent / 'files' / str(target).lstrip('/')).read_text() == 'current before restore\n' for idx in indexes)
        assert 'Pre-restore snapshot:' in restored.stdout
        print('ok   explicit restore takes and verifies a pre-restore snapshot before replacing files')

    with tempfile.TemporaryDirectory(prefix='scriptix-prod-readonly-') as td:
        root = Path(td)
        script = root / 'check.sh'
        config = make_config_root(root)
        render([('READ-ONLY', 'true')], str(script), readonly=1, snapshot=1, snapshot_roots=[str(config)])
        result = subprocess.run(['/bin/sh', str(script), '--no-snapshot', '--dry-run'], cwd=root,
                                stdin=subprocess.DEVNULL, text=True, capture_output=True)
        assert result.returncode == 0, result.stdout + result.stderr
        assert 'No interactive terminal' not in result.stderr
        assert not list(root.glob('scriptix_*/snapshot/INDEX'))
        print('ok   read-only dry-run does not create a snapshot or prompt')

    print('ALL OK')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
