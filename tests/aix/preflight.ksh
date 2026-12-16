#!/usr/bin/ksh
# Read-only preflight for ScriptIX on AIX. Run from the repository root:
#   /usr/bin/ksh tests/aix/preflight.ksh
# This checks ksh88 parsing and required native utilities; it does not change
# the machine and is not a substitute for remediation/rollback testing.

PATH=/usr/bin:/bin:/usr/sbin:/sbin:/usr/xpg4/bin
export PATH
LC_ALL=C
LANG=C
export LC_ALL LANG
unset CDPATH ENV BASH_ENV

fail=0
warn=0
TMPD="${TMPDIR:-/tmp}/scriptix_aix_preflight_$$"
umask 077
mkdir "$TMPD" || { printf '%s\n' "Cannot create $TMPD" >&2; exit 3; }
trap 'rm -rf "$TMPD"' 0
trap 'rm -rf "$TMPD"; exit 4' 1 2 15

say() { printf '%s\n' "$*"; }
fail_check() { say "FAIL  $1"; fail=$((fail + 1)); }
ok_check() { say "OK    $1"; }
warn_check() { say "WARN  $1"; warn=$((warn + 1)); }

[ "$(uname -s 2>/dev/null)" = AIX ] || {
    say "This preflight must run on AIX."
    exit 77
}

say "ScriptIX AIX preflight"
AIX_LEVEL=''
if [ -x /usr/bin/oslevel ]; then
    AIX_LEVEL=$(/usr/bin/oslevel -s 2>/dev/null)
    [ -n "$AIX_LEVEL" ] || AIX_LEVEL=$(/usr/bin/oslevel -r 2>/dev/null)
fi
if [ -n "$AIX_LEVEL" ]; then
    say "AIX level: $AIX_LEVEL"
    AIX_CODE=$(printf '%s\n' "$AIX_LEVEL" | awk -F- '{ print $1 }')
    AIX_MAJOR=$(printf '%s\n' "$AIX_CODE" | awk '{ n = length($0); print substr($0,1,n-3) }')
    AIX_MINOR=$(printf '%s\n' "$AIX_CODE" | awk '{ n = length($0); print substr($0,n-2,1) }')
else
    AIX_MAJOR=$(uname -v 2>/dev/null | tr -cd '0-9')
    AIX_MINOR=$(uname -r 2>/dev/null | tr -cd '0-9')
    warn_check "oslevel unavailable; using uname -v/-r fallback (${AIX_MAJOR:-?}.${AIX_MINOR:-?})"
fi
case "$AIX_MAJOR:$AIX_MINOR" in
    *[!0-9:]*|:*|*:) warn_check "AIX release could not be parsed; check release manually" ;;
    *)
        if [ "$AIX_MAJOR" -lt 4 ] || { [ "$AIX_MAJOR" -eq 4 ] && [ "$AIX_MINOR" -lt 1 ]; }; then
            fail_check "AIX before 4.1 is outside the ScriptIX runtime baseline (AIX 4.1+)"
        elif [ "$AIX_MAJOR" -lt 7 ]; then
            say "Compatibility tier: LEGACY / BEST-EFFORT (AIX $AIX_MAJOR.$AIX_MINOR)"
        else
            say "Compatibility tier: MODERN (AIX $AIX_MAJOR.$AIX_MINOR)"
        fi
        ;;
esac

# These are core utilities used throughout the POSIX runtime.
for c in awk basename cat chmod chown cp cksum cut date dirname find grep head id ls mkdir mv ps pwd rm sed sort tail tr uname wc; do
    found=0
    oldifs=$IFS
    IFS=:
    for d in $PATH; do
        [ -x "$d/$c" ] && { found=1; break; }
    done
    IFS=$oldifs
    if [ "$found" = 1 ]; then ok_check "$c"; else fail_check "required utility missing: $c"; fi
done

# Native AIX utilities required for specific optional features.
for c in lssrc lsitab rmitab mkitab startsrc stopsrc no chsec chuser lssec; do
    found=0
    oldifs=$IFS
    IFS=:
    for d in $PATH; do
        [ -x "$d/$c" ] && { found=1; break; }
    done
    IFS=$oldifs
    if [ "$found" = 1 ]; then ok_check "AIX utility $c"; else warn_check "AIX utility missing: $c"; fi
done

# AIX package-build utilities are not needed by the runtime itself.
for c in backup restore ar installp lslpp; do
    found=0
    oldifs=$IFS
    IFS=:
    for d in $PATH; do
        [ -x "$d/$c" ] && { found=1; break; }
    done
    IFS=$oldifs
    if [ "$found" = 1 ]; then ok_check "package utility $c"; else warn_check "package utility missing: $c"; fi
done

# Render shell templates to syntactically valid placeholders, then run the
# *target's* KornShell parser. This is stronger than parsing raw templates.
ROOT=$(cd "$(dirname "$0")/../.." && pwd) || exit 2
KSH=/usr/bin/ksh
[ -x "$KSH" ] || KSH=/bin/ksh
if [ ! -x "$KSH" ]; then
    fail_check "AIX Korn shell missing (/usr/bin/ksh or /bin/ksh)"
else
    ok_check "AIX Korn shell present: $KSH"
    sed \
      -e 's/{{KIND}}/audit/g' -e 's/{{VERSION}}/2.10.0/g' \
      -e 's/{{TOTAL}}/0/g' -e 's/{{RISKY}}/0/g' \
      -e 's/{{STOP}}/0/g' -e 's/{{NEEDROOT}}/1/g' \
      -e 's/{{TIMEOUT}}/60/g' -e 's/{{VERBOSE}}/1/g' -e 's/{{REDACT}}/1/g' \
      -e 's/{{READONLY}}/1/g' -e 's/{{AIXSTRICT}}/1/g' \
      -e 's/{{SNAPSHOT}}/0/g' -e 's/{{PROD}}/0/g' \
      -e "s/{{ROLLBACK}}/'off'/g" -e 's/{{CONFIRM}}/0/g' \
      -e "s/{{HEALTH}}/''/g" -e "s/{{SNAPPATHS}}/''/g" \
      -e '/^{{ITEMS}}$/d' -e '/^{{OVAL}}$/d' \
      "$ROOT/src/ScriptIX.Core/Engine/runtime.sh" > "$TMPD/runtime.sh"
    if "$KSH" -n "$TMPD/runtime.sh"; then ok_check "ksh syntax: rendered runtime.sh"; else fail_check "ksh syntax: rendered runtime.sh"; fi

    sed -e 's/{{PKGVERSION}}/2.10.0/g' \
      "$ROOT/src/ScriptIX.Core/Packaging/scriptix.sh" > "$TMPD/scriptix.sh"
    if "$KSH" -n "$TMPD/scriptix.sh"; then ok_check "ksh syntax: rendered scriptix.sh"; else fail_check "ksh syntax: rendered scriptix.sh"; fi

    sed -e 's/{{VERSION}}/2.10.0/g' -e 's/{{FILESET}}/scriptix.rte/g' \
      -e 's/{{BFF}}/scriptix.rte.bff/g' -e 's/{{NAME}}/scriptix/g' \
      -e 's/{{VRMF}}/2.10.0.0/g' -e 's/{{PAYLOAD}}//g' \
      "$ROOT/src/ScriptIX.Core/Packaging/aix.sh" > "$TMPD/aix.sh"
    if "$KSH" -n "$TMPD/aix.sh"; then ok_check "ksh syntax: rendered aix.sh"; else fail_check "ksh syntax: rendered aix.sh"; fi
fi

# Read-only probes: do not modify SRC or /etc/inittab.
if [ -x /usr/bin/lssrc ]; then
    /usr/bin/lssrc -a >/dev/null 2>&1 && ok_check "lssrc -a read" || warn_check "lssrc -a could not be queried (RBAC/permission/environment)"
fi
if [ -x /usr/sbin/lsitab ]; then
    /usr/sbin/lsitab -a >/dev/null 2>&1 && ok_check "lsitab -a read" || warn_check "lsitab -a could not be queried (RBAC/permission/environment)"
elif [ -x /usr/bin/lsitab ]; then
    /usr/bin/lsitab -a >/dev/null 2>&1 && ok_check "lsitab -a read" || warn_check "lsitab -a could not be queried (RBAC/permission/environment)"
fi

say ""
say "Summary: $fail failure(s), $warn warning(s)."
say "Run a generated ScriptIX check with --selftest, then test apply/undo on a disposable LPAR."
[ "$fail" -eq 0 ]
