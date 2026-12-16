#!/usr/bin/env python3
"""The patterns the importers write (CIS PDF expected lines, scanner audits translated from PCRE) must
behave in grep -E the way the benchmark means them. The strings are the ones tests/ScriptIX.ImportTests
asserts the C# translation produces; here they run through the real grep -E under dash, as the runtime does."""
import subprocess
import sys

# (ERE, lines that must match, lines that must not)
CASES = [
    # "should yield: default minlen=14" (CisPdfImporter.LooseLine)
    ("^[[:space:]]*default[[:space:]]+minlen=14[[:space:]]*$",
     ["default minlen=14", "default   minlen=14  "], ["default minlen=8", "default minlen=140", "#default minlen=14"]),
    # AIX "wc -l" pads the number
    ("^[[:space:]]*0[[:space:]]*$", ["0", "       0"], ["       1", "10"]),
    # ^\h*0\b
    ("^[[:blank:]]*0([^[:alnum:]_]|$)", ["0", "  0 x"], ["01", "10", "0_"]),
    # (?i)^\h*mac\h*=\h*([^#\n\r]+)?-128\b
    ("^[[:blank:]]*[mM][aA][cC][[:blank:]]*=[[:blank:]]*([^#]+)?-128([^[:alnum:]_]|$)",
     ["mac = AEAD HMAC-SHA2-256 UMAC-128 HMAC-SHA1", "MAC=UMAC-128"],
     ["mac = HMAC-SHA2-256", "# mac = UMAC-128", "mac = UMAC-1280"]),
    # ^[\s]*\*[\s]+hard[\s]+core[\s]+0[\s]*$
    (r"^[[:space:]]*\*[[:space:]]+hard[[:space:]]+core[[:space:]]+0[[:space:]]*$",
     ["* hard core 0", "*  hard  core  0  "], ["* soft core 0", "* hard core 0 x"]),
    # ^\d{2,}\s
    ("^[0-9]{2,}[[:space:]]", ["10 x", "123 y"], ["1 x", "ab 1"]),
    # \bword\b
    ("(^|[^[:alnum:]_])word([^[:alnum:]_]|$)", ["word", "a word here", "(word)"], ["words", "sword", "word_x"]),
    # [^\]x]
    ("[^]x]", ["xa", "a"], ["x]", "xx"]),
    # (?i)[a-c]x
    ("[a-cA-C][xX]", ["Bx", "ax", "CX"], ["dx", "x"]),
    # ^permitrootlogin\s+no$
    ("^permitrootlogin[[:space:]]+no$", ["permitrootlogin no"], ["permitrootlogin yes", "permitrootlogin no #"]),
    # (?i)^\h*install\h+cramfs\h+/bin/(true|false)\b
    ("^[[:blank:]]*[iI][nN][sS][tT][aA][lL][lL][[:blank:]]+[cC][rR][aA][mM][fF][sS][[:blank:]]+/[bB][iI][nN]/([tT][rR][uU][eE]|[fF][aA][lL][sS][eE])([^[:alnum:]_]|$)",
     ["install cramfs /bin/true", "INSTALL cramfs /bin/False"], ["install cramfs /bin/truex", "blacklist cramfs"]),
]

SH = 'printf "%s\\n" "$2" | grep -E -e "$1" >/dev/null 2>&1'
bad = 0
for ere, good, wrong in CASES:
    for line, want in [(g, True) for g in good] + [(w, False) for w in wrong]:
        got = subprocess.run(["dash", "-c", SH, "sh", ere, line]).returncode == 0
        if got != want:
            bad += 1
            print(f"FAIL {ere!r} on {line!r}: matched={got}, expected {want}")
if bad:
    sys.exit(1)
print(f"ok   {len(CASES)} imported patterns behave as the benchmark means them in grep -E (dash)")
