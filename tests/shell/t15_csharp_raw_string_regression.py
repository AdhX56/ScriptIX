#!/usr/bin/env python3
"""Regression guard for malformed C# multiline raw-string openers."""
from pathlib import Path
import re

ROOT = Path('../../src')
source = ROOT / 'ScriptIX.Core/Engine/BackupPackageBuilder.cs'
text = source.read_text(encoding='utf-8')
lines = text.splitlines()

signature = 'public static string Readme(BackupPlan plan, IReadOnlyList<string> paths) => $"""'
try:
    index = lines.index(next(line for line in lines if line.strip() == signature))
except (StopIteration, ValueError):
    raise AssertionError('Readme must use a multiline interpolated raw-string opener on its own line')

assert index + 1 < len(lines), 'raw string has no content line'
assert lines[index + 1] == 'ScriptIX Configuration Backup Kit', (
    'multiline raw-string content must begin on the line after the opening delimiter'
)
assert lines[-1].strip() != '""";', 'unexpected raw-string closing delimiter at end of file'
assert any(line == '""";' for line in lines[index + 1:]), 'Readme raw string is not closed'
assert '{plan.Profile}' in text and '{string.Join("\\n", paths.Select(p => "  " + p))}' in text, (
    'expected Readme interpolations were lost'
)

for path in ROOT.rglob('*.cs'):
    content = path.read_text(encoding='utf-8', errors='replace')
    for marker in ('<<<<<<< ', '>>>>>>> '):
        assert marker not in content, f'unresolved merge marker {marker!r} in {path}'

# A raw-string opener followed by same-line content is invalid when it is intended
# to be a multiline literal; specifically guard the broken form seen in 2.9.3.
assert '=> $"""ScriptIX Configuration Backup Kit' not in text
print('ok   BackupPackageBuilder.Readme uses a valid multiline raw-string opener')
print('ok   interpolation placeholders retained and no unresolved merge markers remain')
