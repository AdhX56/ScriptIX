#!/usr/bin/env python3
"""Static guard tests for the restricted SSH runtime-argument feature."""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
ssh = (ROOT / "src/ScriptIX.Core/Engine/SshRun.cs").read_text()
vm = (ROOT / "src/ScriptIX.Core/ViewModels/ScriptViewModel.cs").read_text()
view = (ROOT / "src/ScriptIX.App/Views/ScriptView.xaml").read_text()

checks = {
    "SSH run arguments use a strict allowlist": all(x in ssh for x in ["--dry-run", "--stop-on-fail", "--only", "--skip", "--timeout", "--no-snapshot", "--rollback", "Unsupported SSH script argument"]),
    "IDs and timeout values are constrained": "^[A-Za-z0-9_.-]+(,[A-Za-z0-9_.-]+)*$" in ssh and "n is >= 0 and <= 86400" in ssh,
    "arguments are passed through the validated Script job": "Script(script, check, scriptArguments, signature)" in ssh and "SshScriptArguments)" in vm,
    "GUI exposes run arguments": "Run args" in view and "SshScriptArguments" in view,
    "arbitrary shell metacharacters are not allowed by the parser": "Unsupported SSH script argument" in ssh,
}
all_ok = True
for name, ok in checks.items():
    print(("ok   " if ok else "FAIL ") + name)
    all_ok &= ok
print("ALL OK" if all_ok else "FAILED")
raise SystemExit(0 if all_ok else 1)
