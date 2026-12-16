# ============================================================================
# ScriptIX runtime. POSIX sh: dash, bash, ksh93, AIX ksh88, busybox ash.
# Everything below the BODY marker is covered by SX_SHA256 (see --verify): damage detection only.
# Authenticity comes from the detached SCRIPT.sig over the whole file (see --verify-signature).
# ============================================================================

# ---- safe environment -------------------------------------------------------
unset CDPATH ENV BASH_ENV IFS TMPDIR LIBPATH LD_LIBRARY_PATH LD_PRELOAD LD_AUDIT DYLD_LIBRARY_PATH DYLD_INSERT_LIBRARIES
LC_ALL=C; LANG=C; export LC_ALL LANG
PATH=/usr/bin:/bin:/usr/sbin:/sbin
[ -d /usr/xpg4/bin ] && PATH=/usr/xpg4/bin:$PATH
# AIX Toolbox is optional. Add it only when every path component is a real,
# root-owned directory that is not group- or world-writable. Never inherit PATH.
if [ "$(uname -s 2>/dev/null)" = AIX ]; then
  sx_opt_ok=1
  for sx_d in /opt /opt/freeware /opt/freeware/bin; do
    [ -d "$sx_d" ] && [ ! -h "$sx_d" ] || { sx_opt_ok=0; break; }
    sx_meta=$(ls -ld "$sx_d" 2>/dev/null) || { sx_opt_ok=0; break; }
    sx_owner=$(printf '%s\n' "$sx_meta" | awk '{ print $3 }')
    sx_mode=$(printf '%s\n' "$sx_meta" | awk '{ print $1 }')
    sx_write=$(printf '%s\n' "$sx_mode" | cut -c6,9)
    case "$sx_mode" in *+*|*@*) sx_opt_ok=0; break ;; esac  # fail closed on extended ACLs
    [ "$sx_owner" = root ] && [ "$sx_write" = -- ] || { sx_opt_ok=0; break; }
  done
  [ "$sx_opt_ok" = 1 ] && PATH="$PATH:/opt/freeware/bin"
fi
export PATH
IFS=$(printf ' \t\n.'); IFS=${IFS%.}
SX_IFS=$IFS
umask 077
TAB=$(printf '\t')
SX_SELF=$0   # $0 inside functions is not reliable on old ksh88

# ---- settings baked in by the app ------------------------------------------
SX_KIND='{{KIND}}'
SX_VERSION='{{VERSION}}'
SX_TOTAL={{TOTAL}}
SX_RISKY={{RISKY}}
SX_SCHEMA=3
STOP={{STOP}}
NEEDROOT={{NEEDROOT}}
TIMEOUT={{TIMEOUT}}
VERBOSE={{VERBOSE}}
REDACT={{REDACT}}
READONLY={{READONLY}}
AIXSTRICT={{AIXSTRICT}}
MAXCOMPAT={{MAXCOMPAT}}
MAXPROFILE={{MAXPROFILE}}
SNAPSHOT={{SNAPSHOT}}
PROD={{PROD}}
ROLLBACK={{ROLLBACK}}
CONFIRM={{CONFIRM}}
HEALTH={{HEALTH}}
SNAPPATHS={{SNAPPATHS}}

# ---- state ------------------------------------------------------------------
DRY=0; YES=0; ONLY=''; SKIP=''; UNDO=''; UNDOONLY=''; ACTION=run
NOSNAP=0; RESTORE=''; CONFHOST=''; ROLLED=0; ROLLBAD=0; SNAPDONE=0; MAN_ID=''; NOSCREEN=0; CW_SIG=0; HEALTHBAD=0
STOPPED=0; INTERRUPTED=0; FINISHED=0; LOCKED=0; INITEM=0
SHIP=''; SHIP_N=0; SHIP_KEY=''; SHIP_PORT=''; SHIP_WHEN=always; WINDOW=''; EXARG=''; EXFILE=''; EXDEFAULT=/etc/scriptix/exceptions.conf; NEXC=0; NEXCEXP=0; DEBUG=0; DEBUGF=''; SX_STEP='starting'; SX_STARTED=0; TICKET=''; NOSYSLOG=0; AUDIT=''; SUMMARY=''; T_START=''; MINFREE_MB=100; SIGARG=''; PUBARG=''; ALLOWUNSIGNED=0; REQSIGFLAG=0; SIGDIR=/etc/scriptix/trusted_keys; SIG_STATE=not_checked; REQSIG=/etc/scriptix/require_signed; SIG_SIGNER=''; SIG_CLAIM=''; SIG_DIGEST=''; SIG_KEYID=''; SIG_WHY=''
APPRARG=''; APPRDIRARG=''; REQAPPRFLAG=0; APPRDIR=/etc/scriptix/approver_keys; REQAPPR=/etc/scriptix/require_approval; APPR_STATE=not_required; APPR_KEYID=''; APPR_NAME=''; APPR_TICKET=''; APPR_WHY=''
HC_PRE_FAILED=0; HC_PRE_LISTEN=0; HC_PRE_SSHD=0; HC_PRE_SUDO=0; HC_PORT=22; LOCKDIR=''
CPID=''; WPID=''; HPID=''; RC_T0=0; N=0; NPASS=0; NFAIL=0; NSKIP=0
OS=$(uname -s 2>/dev/null)
HOST=$( (hostname || uname -n) 2>/dev/null | tr -c 'A-Za-z0-9._\012-' '_')
[ -n "$HOST" ] || HOST=unknown
STAMP=$(date +%Y%m%d_%H%M%S)
# seconds between the progress lines of a running command (SX_HEARTBEAT=2 sh SCRIPT ... to change it)
VB_EVERY=5
case "${SX_HEARTBEAT:-}" in ''|*[!0-9]*|0) ;; *) VB_EVERY=$SX_HEARTBEAT ;; esac

case "${SX_MINFREE_MB:-}" in ''|*[!0-9]*) ;; *) MINFREE_MB=$SX_MINFREE_MB ;; esac

# ship_dest_ok DEST : [USER@]HOST:DIR (DIR relative to the login folder, or absolute) or an absolute local folder
ship_dest_ok() {
  case "$1" in ''|*[!A-Za-z0-9@._:/~-]*|*..*) return 1 ;; esac
  case "$1" in /*) return 0 ;; esac
  case "$1" in [A-Za-z0-9_]*:?*) ;; *) return 1 ;; esac
  return 0
}
COLL_REC=''; COLL_CUR=all; COLL_DIR=ScriptIX-Collection; COLL_GROUP=''; COLL_KEY=''; COLL_PORT=''; COLL_KH=''; COLL_UNVERIFIED=0; COLL_WHEN=always; COLL_N=0; COLL_RUN=''
COLL_CATS_ALL=reports,csv,summary,logs,audit,debug,changes
# coll_cats_ok LIST : comma list of known categories (or all)
coll_cats_ok() {
  case "$1" in ''|*[!a-z,]*) return 1 ;; esac
  cc_ifs=$IFS; IFS=,; set -f; set -- $1; set +f; IFS=$cc_ifs
  for cc_c in "$@"; do
    case "$cc_c" in all|reports|csv|summary|logs|audit|debug|changes) ;; *) return 1 ;; esac
  done
  return 0
}
# coll_dest_ok DEST : [USER@]HOST[:PORT] or an absolute folder
coll_dest_ok() {
  case "$1" in ''|*[!A-Za-z0-9@._:/~-]*|*..*) return 1 ;; esac
  case "$1" in /*) return 0 ;; esac
  case "$1" in [A-Za-z0-9_]*) ;; *) return 1 ;; esac
  case "${1#*:}" in "$1") return 0 ;; *[!0-9]*|'') return 1 ;; esac
  return 0
}
# have CMD : is CMD available? (command -v can be missing in old ksh88, so scan PATH too)
have() {
  command -v "$1" >/dev/null 2>&1 && return 0
  hv_ifs=$IFS; IFS=:
  for hv_d in $PATH; do
    if [ -f "$hv_d/$1" ] && [ -x "$hv_d/$1" ]; then IFS=$hv_ifs; return 0; fi
  done
  IFS=$hv_ifs
  return 1
}

# link_target PATH : print a symlink target. Prefer readlink; use the POSIX ls form
# on older hosts where readlink is not installed. Callers treat failure as unsafe.
link_target() {
  lt_p=$1
  if have readlink; then readlink "$lt_p" 2>/dev/null && return 0; fi
  lt_desc=$(ls -ld "$lt_p" 2>/dev/null) || return 1
  case "$lt_desc" in
    *" -> "*) printf '%s\n' "${lt_desc##* -> }" ;;
    *) return 1 ;;
  esac
}

# ---- AIX release and capability detection -------------------------------------
# AIX 4.x and later expose the standard Korn shell by default. On installations
# where /usr/bin/sh was changed to bsh, the launcher below re-execs under ksh.
# oslevel is preferred when present; uname -v/-r is the fallback for older AIX.
AIX_MAJOR=''; AIX_MINOR=''; AIX_VERSION=''; AIX_OSLEVEL=''; AIX_TL=''; AIX_SP=''
AIX_PROFILE=not-aix; AIX_SUPPORTED=0

aix_detect() {
  [ "$OS" = AIX ] || return 0
  AIX_MAJOR=$(uname -v 2>/dev/null | tr -cd '0-9')
  AIX_MINOR=$(uname -r 2>/dev/null | tr -cd '0-9')
  if have oslevel; then
    AIX_OSLEVEL=$(oslevel -s 2>/dev/null)
    [ -n "$AIX_OSLEVEL" ] || AIX_OSLEVEL=$(oslevel -r 2>/dev/null)
    case "$AIX_OSLEVEL" in
      [0-9][0-9][0-9][0-9]*-*)
        AIX_MAJOR=$(printf '%s\n' "$AIX_OSLEVEL" | awk -F- '{ n = length($1); print substr($1,1,n-3) }')
        AIX_MINOR=$(printf '%s\n' "$AIX_OSLEVEL" | awk -F- '{ n = length($1); print substr($1,n-2,1) }')
        AIX_TL=$(printf '%s\n' "$AIX_OSLEVEL" | awk -F- '{ print $2 }')
        AIX_SP=$(printf '%s\n' "$AIX_OSLEVEL" | awk -F- '{ print $3 }')
        ;;
    esac
  fi
  case "$AIX_MAJOR:$AIX_MINOR" in
    *[!0-9:]*|:*|*:)
      AIX_VERSION=unknown; AIX_PROFILE=unknown; AIX_SUPPORTED=0
      return 0
      ;;
    *) AIX_VERSION="$AIX_MAJOR.$AIX_MINOR" ;;
  esac
  if [ "$AIX_MAJOR" -lt 4 ] || { [ "$AIX_MAJOR" -eq 4 ] && [ "$AIX_MINOR" -lt 1 ]; }; then
    AIX_PROFILE=unsupported; AIX_SUPPORTED=0
  elif [ "$AIX_MAJOR" -lt 7 ]; then
    AIX_PROFILE=legacy; AIX_SUPPORTED=1
  else
    AIX_PROFILE=modern; AIX_SUPPORTED=1
  fi
}

aix_detect

# ---- MAX Compatibility target detection -------------------------------------
# MAX Compatibility intentionally uses POSIX shell and conservative base-system
# utilities. Profile selection verifies the target family; it cannot guarantee
# arbitrary user-supplied commands or locally installed package capabilities.
OS_ID=unknown; OS_ID_LIKE=''
if [ "$OS" = Linux ]; then
  if [ -r /etc/os-release ]; then
    while IFS= read -r mx_line; do
      case "$mx_line" in
        ID=*) OS_ID=$(printf '%s\n' "${mx_line#ID=}" | tr -d '"' | tr 'ABCDEFGHIJKLMNOPQRSTUVWXYZ' 'abcdefghijklmnopqrstuvwxyz') ;;
        ID_LIKE=*) OS_ID_LIKE=$(printf '%s\n' "${mx_line#ID_LIKE=}" | tr -d '"' | tr 'ABCDEFGHIJKLMNOPQRSTUVWXYZ' 'abcdefghijklmnopqrstuvwxyz') ;;
      esac
    done < /etc/os-release
  elif [ -f /etc/debian_version ]; then OS_ID=debian
  elif [ -f /etc/SuSE-release ] || [ -f /etc/SUSE-brand ]; then OS_ID=suse
  elif [ -f /etc/redhat-release ]; then OS_ID=rhel
  fi
fi

max_profile_matches() {
  case "$MAXPROFILE" in
    Auto) return 0 ;;
    AIX) [ "$OS" = AIX ] && [ "$AIX_SUPPORTED" = 1 ] ;;
    Ubuntu) [ "$OS" = Linux ] && { case "$OS_ID" in ubuntu) return 0 ;; esac; return 1; } ;;
    Debian) [ "$OS" = Linux ] && { case "$OS_ID" in debian) return 0 ;; esac; return 1; } ;;
    RHEL) [ "$OS" = Linux ] && { case "$OS_ID" in rhel|redhat) return 0 ;; esac; return 1; } ;;
    CentOS) [ "$OS" = Linux ] && { case "$OS_ID" in centos) return 0 ;; esac; return 1; } ;;
    'Rocky Linux') [ "$OS" = Linux ] && { case "$OS_ID" in rocky|rockylinux) return 0 ;; esac; return 1; } ;;
    AlmaLinux) [ "$OS" = Linux ] && { case "$OS_ID" in almalinux|alma) return 0 ;; esac; return 1; } ;;
    'Oracle Linux') [ "$OS" = Linux ] && { case "$OS_ID" in ol|oracle|oraclelinux) return 0 ;; esac; return 1; } ;;
    'Amazon Linux') [ "$OS" = Linux ] && { case "$OS_ID" in amzn|amazon) return 0 ;; esac; return 1; } ;;
    Fedora) [ "$OS" = Linux ] && { case "$OS_ID" in fedora) return 0 ;; esac; return 1; } ;;
    Alpine) [ "$OS" = Linux ] && [ "$OS_ID" = alpine ] ;;
    'SUSE Linux Enterprise') [ "$OS" = Linux ] && { case "$OS_ID" in sles|sles_sap|suse|sle_hpc|sle_micro) return 0 ;; esac; return 1; } ;;
    openSUSE) [ "$OS" = Linux ] && { case "$OS_ID" in opensuse*|opensuse-leap|opensuse-tumbleweed) return 0 ;; esac; return 1; } ;;
    Solaris) [ "$OS" = SunOS ] && [ "$OS_ID" != illumos ] ;;
    Illumos) [ "$OS" = SunOS ] && { [ "$OS_ID" = illumos ] || [ -f /etc/illumos-release ]; } ;;
    FreeBSD) [ "$OS" = FreeBSD ] ;;
    OpenBSD) [ "$OS" = OpenBSD ] ;;
    NetBSD) [ "$OS" = NetBSD ] ;;
    'Generic POSIX Unix')
      case "$OS" in AIX|Linux|SunOS|HP-UX|FreeBSD|OpenBSD|NetBSD|DragonFly|Darwin|OSF1) return 0 ;; esac
      return 1 ;;
    # Compatibility aliases retained for old autosave data and older generated scripts.
    Ubuntu/Debian)
      [ "$OS" = Linux ] || return 1
      case "$OS_ID $OS_ID_LIKE" in *ubuntu*|*debian*) return 0 ;; esac
      return 1 ;;
    'Red Hat family')
      [ "$OS" = Linux ] || return 1
      case "$OS_ID $OS_ID_LIKE" in *rhel*|*redhat*|*centos*|*rocky*|*alma*|*fedora*|*oracle*) return 0 ;; esac
      return 1 ;;
    SUSE)
      [ "$OS" = Linux ] || return 1
      case "$OS_ID $OS_ID_LIKE" in *suse*|*sles*|*opensuse*) return 0 ;; esac
      return 1 ;;
    Solaris/Illumos) [ "$OS" = SunOS ] ;;
    BSD/Unix\ generic) is_bsd ;;
    *) return 1 ;;
  esac
}
# AIX permits /usr/bin/sh to be changed to the Bourne shell. ScriptIX requires
# POSIX/Korn syntax, so transparently re-exec through the base-system ksh when
# the current interpreter is not KornShell. This works on legacy AIX without
# requiring a separately installed shell.
if [ "$OS" = AIX ] && [ -z "${SX_KSH_REEXEC:-}" ]; then
  if ! ( typeset sx_ksh_probe=1 ) 2>/dev/null; then
    sx_ksh=''
    for sx_try_ksh in /usr/bin/ksh /bin/ksh; do
      if [ -x "$sx_try_ksh" ]; then sx_ksh=$sx_try_ksh; break; fi
    done
    if [ -n "$sx_ksh" ]; then
      case "$SX_SELF" in /*) ;; *) [ -f "$SX_SELF" ] && SX_SELF="$(pwd)/$SX_SELF" ;; esac
      SX_KSH_REEXEC=1; export SX_KSH_REEXEC
      exec "$sx_ksh" "$SX_SELF" "$@"
    fi
    printf '%s\n' 'Error: ScriptIX on AIX requires the base AIX Korn shell (/usr/bin/ksh or /bin/ksh); this host has no usable Korn shell.' >&2
    exit 2
  fi
fi

# exists PATH : file, directory, link or device (avoids [ -e ], which old shells lack)
exists() { [ -f "$1" ] || [ -d "$1" ] || [ -h "$1" ] || [ -c "$1" ] || [ -b "$1" ] || [ -p "$1" ]; }
# is_bsd : FreeBSD, OpenBSD, NetBSD, DragonFly
is_bsd() { case "$OS" in *BSD|DragonFly) return 0 ;; esac; return 1; }
# os_match TARGET : any, Linux, AIX, SunOS, HP-UX, BSD, Unix (= not Linux)
os_match() {
  case "$1" in
    any) return 0 ;;
    BSD) is_bsd; return $? ;;
    Unix) [ "$OS" != Linux ]; return $? ;;
  esac
  [ "$1" = "$OS" ]
}
msg() { printf '%s\n' "$*"; }
err() { printf '%s\n' "$1" >&2; }
die_usage() { err "Error: $1"; err "Run: sh $SX_SELF --help"; exit 2; }

usage() {
  cat <<'EOF'
ScriptIX script: runs its commands on AIX, Linux and other Unix servers,
checks or changes them safely, and logs everything. Plain POSIX sh: AIX 4.1+ ksh88, bash, dash, ksh93,
busybox ash, Solaris (re-runs under /usr/xpg4/bin/sh), HP-UX, BSD.

Usage: sh SCRIPT [options]
  --selftest         check tools and shell features on this server (read-only)
  --aix-info         show detected AIX release and optional native capabilities
  (no options)       explain what will happen, then ask "Apply? [y/N]"
  --dry-run          change nothing; ScriptIX helpers show what they would change
  -y, --yes          do not ask for confirmation
  --stop-on-fail     stop at the first failed command (the rest are SKIPPED)
  --only ID[,ID]     run only these IDs
  --skip ID[,ID]     skip these IDs
  --timeout SEC      time limit per command in seconds (0 = no limit)
  -v, --verbose      live progress for every command: when it starts, a line every few seconds
                     while it runs (time, output so far, last line, so a slow command can be told
                     from a stuck one) and how it ended. On by default in scripts made by ScriptIX.
  -q, --quiet        only the result of each command, no progress lines
  --list             list the commands in this script and exit
  --verify           check the script was not changed after it was generated (corruption check only:
                     the hash is stored inside the script, so it cannot prove who made the script)
  --verify-signature check the detached signature (SCRIPT.sig) against a trusted public key. This is
                     the authenticity check (exit 0 verified, 1 invalid, 3 cannot tell). Optional: only enforced with --require-signature or
                     /etc/scriptix/require_signed
  --sig FILE         signature file (default: the script path plus .sig)
  --pubkey FILE      trusted public key, PEM (default: every *.pem in /etc/scriptix/trusted_keys/)
  --require-signature  (off by default) refuse to change anything unless SCRIPT.sig verifies against a trusted key.
                     Servers can require it for every run by creating /etc/scriptix/require_signed.
  --allow-unsigned   with --require-signature: run although no signature can be checked (missing .sig, no openssl,
                     no trusted key, piped script). Recorded in the audit trail. A signature that is
                     present but WRONG is never overridden. If /etc/scriptix/require_signed exists,
                     EVERY modifying run needs a valid signature and this option is ignored.
  --require-approval (off by default) four-eyes: refuse to change anything unless SCRIPT.approval, made by a
                     SECOND person with scriptix-cli approve, matches this exact script, has not expired and
                     verifies against a key in /etc/scriptix/approver_keys/ other than the key that signed the
                     script. Implies --require-signature. Servers require it for every run by creating
                     /etc/scriptix/require_approval; nothing on the command line can turn it off.
  --approval FILE    approval file (default: the script path plus .approval)
  --approver-keys DIR approver public keys (default /etc/scriptix/approver_keys; ignored when the server requires approval)
  --undo MANIFEST    restore files and settings recorded in a changes manifest
                     (add --dry-run to preview it, --undo-only ID[,ID] for some rules only)
  --undo-only ID,..  with --undo: put back only the changes made by these rule IDs
  --preflight        read-only readiness report for THIS server: privileges, script integrity,
                     disk space, lock, tools, audit logging (exit 0 ready, 3 not ready)
  --ticket REF       change ticket or reference, recorded in the log, the audit trail and syslog
  --debug            write debug_*.txt: settings, every decision (gates, lock, snapshot, each command's
                     result and timing, rollback). Attach it to a bug report. No command output in it.
  --window HH:MM-HH:MM  change window: a modifying run refuses (exit 3, nothing changed) outside it.
                     Local time; 22:00-04:00 crosses midnight.
  --exceptions FILE  accepted-risk list (default /etc/scriptix/exceptions.conf when present). One line per
                     rule:  ID|until YYYY-MM-DD|owner|reason|ticket  . A rule with a valid exception is
                     SKIPPED (EXCEPTION), logged and counted; after its date it runs again. The file must
                     be owned by root and not writable by group or others.
  --ship DEST        also send the reports and logs to another server or folder when the run ends (the
                     originals stay here). DEST is [USER@]HOST:DIR (needs ssh key login from this server,
                     no password) or an absolute folder such as an NFS share. Repeat for up to 5 places.
                     Sent: run log, history, results csv, summary json, audit trail, debug, html/xml, change
                     list. Never sent: snapshots and backups of configuration files.
  --ship-when WHEN   always (default) or fail (send only when a command failed or the run rolled back)
  --collect DEST     copy selected reports and logs to a collector, VERIFIED (size and SHA-256 are checked at
                     the collector before the copy is accepted). DEST is [USER@]HOST[:PORT] or /absolute/folder.
                     Up to 5; the originals stay here; an existing different collection is never overwritten.
                     Layout: BASE/[GROUP/]HOST/YYYY/MM/DD/RUN-ID/ with a manifest.json. Failed and interrupted
                     runs are collected too. Host keys are always verified (an unknown or changed key stops it).
  --collect-files CATS  categories for the --collect destinations given AFTER it: reports,csv,summary,logs,
                     audit,debug,changes (or all, the default). Snapshots and backups are never sent.
  --collect-dir D    base folder at the collector (default ScriptIX-Collection)   --collect-group NAME  customer/environment folder
  --collect-key FILE ssh key   --collect-port N   --collect-known-hosts FILE   --collect-when always|fail
  --collect-allow-unverified  accept a size-only check when no SHA-256 tool exists (otherwise it is refused)
  --collect-run DIR  deliver or RETRY an existing run folder without running anything (exit 0 delivered, 6 not)
  --ship-key FILE    ssh key for --ship        --ship-port N   ssh port for --ship
  --no-syslog        do not send audit events to syslog (the audit file is always written)
  --help, --version

Safety for production servers (every modifying run snapshots configuration first):
  --snapshot-only    take a config snapshot now and stop (no change is made)
  --no-snapshot      request a snapshot opt-out (exact YES twice on the target TTY; -y cannot bypass)
  --snapshot-paths A,B  also snapshot these files or folders (absolute paths)
  --restore-snapshot DIR|FILE.tar
                     put every snapshot file back as it was (preview with --dry-run)
  --rollback MODE    fail (default), health = only on failed health check, off = disable automatic rollback
                     (off requires exact YES twice on the target TTY; -y cannot bypass)
  --health-cmd CMD   an extra health check: it must exit 0 after the changes
  --confirm-window S after the changes, wait S seconds for you to run
                     "sh SCRIPT --keep" from ANOTHER login; if you do not, or this
                     session drops, everything is rolled back (a lock-out guard)
  --keep, --revert   answer a waiting safety window from a second session
  --prod             production guard: mandatory snapshot, stop at the first failure,
                     roll back when the health check fails, and you must type the
                     host name to start (with -y: --confirm-host NAME)

Exit codes: 0 all passed, 1 at least one failed, 2 usage error,
            3 precondition failed (not root, lock held, low disk space, script changed in --prod, or a required signature missing),
            4 interrupted, 5 rolled back automatically,
            6 collection not fully delivered (only with --collect-run).
Output goes to ./scriptix_<kind>_<host>_<time>/ (folder mode 0700):
  run_*.txt (full log), history_*.txt, results_*.csv, summary_*.json (for automation),
  audit_*.txt (who ran what and when; the same events go to syslog),
  changes_*.manifest and backup/ (only when something was changed),
  snapshot/ (config files and system state from before the first change).
EOF
}

# ---- arguments ----------------------------------------------------------------
while [ $# -gt 0 ]; do
  case "$1" in
    --dry-run) DRY=1 ;;
    -y|--yes) YES=1 ;;
    --stop-on-fail) STOP=1 ;;
    -v|--verbose) VERBOSE=1 ;;
    -q|--quiet) VERBOSE=0 ;;
    --only) [ $# -ge 2 ] || die_usage "--only needs a list of IDs"; ONLY=$2; shift ;;
    --only=*) ONLY=${1#--only=} ;;
    --skip) [ $# -ge 2 ] || die_usage "--skip needs a list of IDs"; SKIP=$2; shift ;;
    --skip=*) SKIP=${1#--skip=} ;;
    --timeout) [ $# -ge 2 ] || die_usage "--timeout needs a number of seconds"; TIMEOUT=$2; shift ;;
    --timeout=*) TIMEOUT=${1#--timeout=} ;;
    --list) ACTION=list ;;
    --selftest) ACTION=selftest ;;
    --aix-info) ACTION=aixinfo ;;
    --verify) ACTION=verify ;;
    --undo) [ $# -ge 2 ] || die_usage "--undo needs the path of a changes manifest"; ACTION=undo; UNDO=$2; shift ;;
    --undo-only) [ $# -ge 2 ] || die_usage "--undo-only needs a list of IDs"; UNDOONLY=$2; shift ;;
    --undo-only=*) UNDOONLY=${1#--undo-only=} ;;
    --snapshot-only) ACTION=snapshot ;;
    --no-snapshot) NOSNAP=1 ;;
    --snapshot-paths) [ $# -ge 2 ] || die_usage "--snapshot-paths needs a comma-separated list of paths"; SNAPPATHS="$SNAPPATHS,$2"; shift ;;
    --restore-snapshot) [ $# -ge 2 ] || die_usage "--restore-snapshot needs a snapshot folder or .tar file"; ACTION=restore; RESTORE=$2; shift ;;
    --rollback) [ $# -ge 2 ] || die_usage "--rollback needs off, fail or health"; ROLLBACK=$2; shift ;;
    --rollback=*) ROLLBACK=${1#--rollback=} ;;
    --health-cmd) [ $# -ge 2 ] || die_usage "--health-cmd needs a command"; HEALTH=$2; shift ;;
    --confirm-window) [ $# -ge 2 ] || die_usage "--confirm-window needs a number of seconds"; CONFIRM=$2; shift ;;
    --confirm-window=*) CONFIRM=${1#--confirm-window=} ;;
    --prod) PROD=1 ;;
    --verify-signature) ACTION=verifysig ;;
    --sig) [ $# -ge 2 ] || die_usage "--sig needs a signature file"; SIGARG=$2; shift ;;
    --sig=*) SIGARG=${1#--sig=} ;;
    --pubkey) [ $# -ge 2 ] || die_usage "--pubkey needs a public key file (PEM)"; PUBARG=$2; shift ;;
    --pubkey=*) PUBARG=${1#--pubkey=} ;;
    --allow-unsigned) ALLOWUNSIGNED=1 ;;
    --require-signature) REQSIGFLAG=1 ;;
    --require-approval) REQAPPRFLAG=1 ;;
    --approval) [ $# -ge 2 ] || die_usage "--approval needs an approval file"; APPRARG=$2; shift ;;
    --approval=*) APPRARG=${1#--approval=} ;;
    --approver-keys) [ $# -ge 2 ] || die_usage "--approver-keys needs a folder"; APPRDIRARG=$2; shift ;;
    --approver-keys=*) APPRDIRARG=${1#--approver-keys=} ;;
    --confirm-host) [ $# -ge 2 ] || die_usage "--confirm-host needs the host name"; CONFHOST=$2; shift ;;
    --preflight) ACTION=preflight ;;
    --ticket) [ $# -ge 2 ] || die_usage "--ticket needs a change ticket reference"; TICKET=$2; shift ;;
    --no-syslog) NOSYSLOG=1 ;;
    --debug) DEBUG=1 ;;
    --ship) [ $# -ge 2 ] || die_usage "--ship needs a destination"; SHIP="$SHIP $2"; SHIP_N=$((SHIP_N + 1)); shift ;;
    --ship=*) SHIP="$SHIP ${1#--ship=}"; SHIP_N=$((SHIP_N + 1)) ;;
    --ship-key) [ $# -ge 2 ] || die_usage "--ship-key needs a file"; SHIP_KEY=$2; shift ;;
    --ship-key=*) SHIP_KEY=${1#--ship-key=} ;;
    --ship-port) [ $# -ge 2 ] || die_usage "--ship-port needs a number"; SHIP_PORT=$2; shift ;;
    --ship-port=*) SHIP_PORT=${1#--ship-port=} ;;
    --ship-when) [ $# -ge 2 ] || die_usage "--ship-when needs always or fail"; SHIP_WHEN=$2; shift ;;
    --collect) [ $# -ge 2 ] || die_usage "--collect needs a destination"; coll_dest_ok "$2" || die_usage "bad --collect destination: $2 (use [USER@]HOST[:PORT] or /absolute/folder)"
      COLL_REC="$COLL_REC
$2|$COLL_CUR"; COLL_N=$((COLL_N + 1)); shift ;;
    --collect-files) [ $# -ge 2 ] || die_usage "--collect-files needs categories"; coll_cats_ok "$2" || die_usage "--collect-files: use $COLL_CATS_ALL or all"; COLL_CUR=$2; shift ;;
    --collect-dir) [ $# -ge 2 ] || die_usage "--collect-dir needs a folder"; COLL_DIR=$2; shift ;;
    --collect-group) [ $# -ge 2 ] || die_usage "--collect-group needs a name"; COLL_GROUP=$2; shift ;;
    --collect-key) [ $# -ge 2 ] || die_usage "--collect-key needs a file"; COLL_KEY=$2; shift ;;
    --collect-port) [ $# -ge 2 ] || die_usage "--collect-port needs a number"; COLL_PORT=$2; shift ;;
    --collect-known-hosts) [ $# -ge 2 ] || die_usage "--collect-known-hosts needs a file"; COLL_KH=$2; shift ;;
    --collect-allow-unverified) COLL_UNVERIFIED=1 ;;
    --collect-when) [ $# -ge 2 ] || die_usage "--collect-when needs always or fail"; COLL_WHEN=$2; shift ;;
    --collect-run) [ $# -ge 2 ] || die_usage "--collect-run needs a run folder"; ACTION=collectrun; COLL_RUN=$2; shift ;;
    --ship-when=*) SHIP_WHEN=${1#--ship-when=} ;;
    --window) [ $# -ge 2 ] || die_usage "--window needs HH:MM-HH:MM"; WINDOW=$2; shift ;;
    --window=*) WINDOW=${1#--window=} ;;
    --exceptions) [ $# -ge 2 ] || die_usage "--exceptions needs a file"; EXARG=$2; shift ;;
    --exceptions=*) EXARG=${1#--exceptions=} ;;
    --ticket=*) TICKET=${1#--ticket=} ;;
    --keep) ACTION=keep ;;
    --revert) ACTION=revert ;;
    -h|--help) usage; exit 0 ;;
    --version) printf 'ScriptIX %s (%s script)\n' "$SX_VERSION" "$SX_KIND"; exit 0 ;;
    *) die_usage "unknown option: $1" ;;
  esac
  shift
done
case "$TIMEOUT" in ''|*[!0-9]*) die_usage "--timeout needs a whole number of seconds" ;; esac
if [ -n "$COLL_REC" ] || [ "$ACTION" = collectrun ]; then
  [ "$COLL_N" -le 5 ] || die_usage "--collect can be given up to 5 times"
  case "$COLL_WHEN" in always|fail) ;; *) die_usage "--collect-when must be always or fail" ;; esac
  case "$COLL_PORT" in *[!0-9]*) die_usage "--collect-port must be a number" ;; esac
  case "$COLL_KEY" in *[!A-Za-z0-9._/~-]*) die_usage "--collect-key has characters that are not allowed" ;; esac
  case "$COLL_KH" in *[!A-Za-z0-9._/~-]*) die_usage "--collect-known-hosts has characters that are not allowed" ;; esac
  case "$COLL_DIR" in ''|*[!A-Za-z0-9._/~-]*|*..*) die_usage "--collect-dir has characters that are not allowed" ;; esac
  case "$COLL_GROUP" in *[!A-Za-z0-9._-]*|.*) die_usage "--collect-group may only contain letters, digits, . _ -" ;; esac
fi
if [ -n "$SHIP" ]; then
  [ "$SHIP_N" -le 5 ] || die_usage "--ship can be given up to 5 times"
  case "$SHIP_WHEN" in always|fail) ;; *) die_usage "--ship-when must be always or fail" ;; esac
  case "$SHIP_PORT" in *[!0-9]*) die_usage "--ship-port must be a number" ;; esac
  case "$SHIP_KEY" in *[!A-Za-z0-9._/~-]*) die_usage "--ship-key has characters that are not allowed" ;; esac
  for sx_sd in $SHIP; do ship_dest_ok "$sx_sd" || die_usage "bad --ship destination: $sx_sd (use [USER@]HOST:DIR or /absolute/folder)"; done
fi
if [ -n "$WINDOW" ]; then
  case "$WINDOW" in
    [0-2][0-9]:[0-5][0-9]-[0-2][0-9]:[0-5][0-9]) ;;
    *) die_usage "--window must look like 22:00-04:00" ;;
  esac
  sx_ws=${WINDOW%-*}; sx_we=${WINDOW#*-}
  [ "${sx_ws%:*}" -le 23 ] && [ "${sx_we%:*}" -le 23 ] || die_usage "--window hours go from 00 to 23"
  [ "$sx_ws" != "$sx_we" ] || die_usage "--window start and end must differ"
fi
if [ -n "$TICKET" ]; then
  case "$TICKET" in *[!A-Za-z0-9._#/-]*) die_usage "--ticket may only contain letters, digits and . _ # / -" ;; esac
  [ "${#TICKET}" -le 64 ] || die_usage "--ticket is limited to 64 characters"
fi
case "$CONFIRM" in ''|*[!0-9]*) die_usage "--confirm-window needs a whole number of seconds" ;; esac
case "$ROLLBACK" in off|fail|health) ;; *) die_usage "--rollback must be off, fail or health" ;; esac
[ -z "$UNDOONLY" ] || [ "$ACTION" = undo ] || die_usage "--undo-only goes together with --undo MANIFEST"
# Snapshot settings embedded in older generated files are not trusted for mutating runs.
# The target-side confirmation below is the only way to disable the recovery snapshot.
if [ "$PROD" = 1 ]; then STOP=1; fi
if [ "$READONLY" = 1 ]; then SNAPSHOT=0; else SNAPSHOT=1; fi
if [ "$MAXCOMPAT" = 1 ]; then
  case "$ACTION" in
    verify|verifysig|collectrun|list|aixinfo|preflight) : ;;
    *)
      max_profile_matches || { printf '%s\n' "Error: MAX Compatibility profile '$MAXPROFILE' does not match this host ($OS / $OS_ID $OS_ID_LIKE)." >&2; exit 2; }
      [ -z "${BASH_VERSION:-}" ] || { printf '%s\n' 'Error: MAX Compatibility requires POSIX sh; Bash-specific execution is disabled.' >&2; exit 2; }
      [ -z "${ZSH_VERSION:-}${FISH_VERSION:-}" ] || { printf '%s\n' 'Error: MAX Compatibility requires POSIX sh; use /bin/sh or the target base Korn/POSIX shell.' >&2; exit 2; }
      ;;
  esac
fi
if [ "$AIXSTRICT" = 1 ]; then
  case "$ACTION" in
    verify|verifysig|collectrun|list|aixinfo|preflight) : ;;  # non-executing inspection is permitted off AIX
    *)
      [ "$OS" = AIX ] || { printf '%s\n' "Error: this script was generated in AIX Strict mode and can only execute on AIX (detected: $OS)." >&2; exit 2; }
      [ "$AIX_SUPPORTED" = 1 ] || { printf '%s\n' "Error: AIX Strict supports AIX 4.1 and later; detected release '${AIX_VERSION:-unknown}'. AIX 3.x and unknown releases are not certified." >&2; exit 2; }
      [ -z "${BASH_VERSION:-}" ] || { printf '%s\n' "Error: AIX Strict does not permit Bash; use the base AIX Korn shell." >&2; exit 2; }
      ( typeset sx_ksh_probe=1 ) 2>/dev/null || { printf '%s\n' "Error: AIX Strict requires AIX KornShell; automatic re-execution under /usr/bin/ksh failed." >&2; exit 2; }
      ;;
  esac
fi

# ---- output files -----------------------------------------------------------------
OUT="$(pwd)/scriptix_${SX_KIND}_${HOST}_${STAMP}"
[ "$ACTION" = undo ] && OUT="$(pwd)/scriptix_undo_${HOST}_${STAMP}"
[ "$ACTION" = restore ] && OUT="$(pwd)/scriptix_restore_${HOST}_${STAMP}"
[ "$ACTION" = snapshot ] && OUT="$(pwd)/scriptix_snapshot_${HOST}_${STAMP}"
LOG="$OUT/run_${HOST}_${STAMP}.txt"
HIST="$OUT/history_${HOST}_${STAMP}.txt"
SUMMARY="$OUT/summary_${HOST}_${STAMP}.json"
AUDITF="$OUT/audit_${HOST}_${STAMP}.txt"
DEBUGF="$OUT/debug_${HOST}_${STAMP}.txt"
CSV="$OUT/results_${HOST}_${STAMP}.csv"
MAN="$OUT/changes_${HOST}_${STAMP}.manifest"
BAK="$OUT/backup"
SNAP="$OUT/snapshot"
WORK="$OUT/.work"
OF="$WORK/out"
HTMP="$WORK/history"

# ---- audit trail, summary and readiness checks ------------------------------------
# sx_oper : the human behind the session. SUDO_USER and logname survive "sudo sh script".
sx_oper() {
  so_u=${SUDO_USER:-}
  [ -n "$so_u" ] || so_u=$(logname 2>/dev/null)
  [ -n "$so_u" ] || so_u=$(who am i 2>/dev/null | awk '{ print $1 }')
  [ -n "$so_u" ] || so_u=$(id -un 2>/dev/null)
  printf '%s' "${so_u:-unknown}" | tr -c 'A-Za-z0-9._-' '_'
}
SX_OPER=$(sx_oper)
T_START=$(date '+%Y-%m-%dT%H:%M:%S')
SX_EFF=$(id -un 2>/dev/null | tr -c 'A-Za-z0-9._\012-' '_')
[ -n "$SX_EFF" ] || SX_EFF=unknown
# json_s TEXT : TEXT as the inside of a JSON string
json_s() { printf '%s' "$1" | tr -d '\000-\010\013\014\016-\037' | tr '\012\015\011' '   ' | sed -e 's/\\/\\\\/g' -e 's/"/\\"/g'; }
# audit EVENT : one line per significant event, to the audit file and to syslog.
# It never carries command text or output, only who, where, when and what happened.
audit() {
  au_line="$(date '+%Y-%m-%dT%H:%M:%S') host=$HOST user=$SX_EFF operator=$SX_OPER ticket=${TICKET:--} pid=$$ version=$SX_VERSION kind=$SX_KIND sha256=${SX_SHA256:-unknown} event=$1"
  [ -z "$AUDITF" ] || [ ! -d "$OUT" ] || printf '%s\n' "$au_line" >> "$AUDITF" 2>/dev/null
  if [ "$NOSYSLOG" = 0 ] && [ "$DRY" = 0 ]; then
    have logger && logger -p auth.notice -t scriptix "$au_line" >/dev/null 2>&1
  fi
  return 0
}
# step NAME : remember the phase, so an unexpected stop says where it happened
step() { SX_STEP=$1; dbg "step $1"; }
# dbg TEXT : a debug line (--debug only). Settings and decisions, never command output.
dbg() {
  [ "$DEBUG" = 1 ] && [ -d "$OUT" ] || return 0
  printf '%s %s\n' "$(date '+%H:%M:%S')" "$1" >> "$DEBUGF" 2>/dev/null
  return 0
}
# free_mb PATH : free megabytes on the file system holding PATH, empty when unknown
free_mb() { df -Pk "$1" 2>/dev/null | awk 'NR == 2 && $4 ~ /^[0-9]+$/ { print int($4 / 1024) }'; }
# integrity_check : 0 matches SHA-256, 1 changed, 2 only the weak cksum matches, 3 cannot tell
integrity_check() {
  [ -f "$SX_SELF" ] && [ -r "$SX_SELF" ] && [ -n "${SX_SHA256:-}" ] || return 3
  ic_d="/tmp/scriptix_integrity.$$"
  (umask 077 && mkdir "$ic_d") 2>/dev/null || return 3
  sed '1,/^#__SCRIPTIX_BODY__$/d' "$SX_SELF" > "$ic_d/body" 2>/dev/null || { rm -rf "$ic_d"; return 3; }
  ic_got=$(sha_of "$ic_d/body" 2>/dev/null | tr 'ABCDEF' 'abcdef')
  if [ -n "$ic_got" ]; then
    rm -rf "$ic_d"
    [ "$ic_got" = "$SX_SHA256" ] && return 0
    return 1
  fi
  if have cksum && [ -n "${SX_CKSUM:-}" ]; then
    ic_got=$(cksum "$ic_d/body" 2>/dev/null | awk '{ print $1 " " $2 }')
    rm -rf "$ic_d"
    [ "$ic_got" = "$SX_CKSUM" ] && return 2
    return 1
  fi
  rm -rf "$ic_d"
  return 3
}
# trust_problem PATH : prints why a trust anchor (key file or key folder) cannot be trusted, nothing when it can
trust_problem() {
  [ -e "$1" ] || { printf 'not found'; return 0; }
  [ ! -h "$1" ] || { printf 'it is a symbolic link'; return 0; }
  [ "$(id -u 2>/dev/null)" = 0 ] || return 0
  tp_meta=$(ls -ld "$1" 2>/dev/null)
  tp_owner=$(printf '%s\n' "$tp_meta" | awk '{ print $3 }')
  tp_w=$(printf '%s\n' "$tp_meta" | awk '{ print $1 }' | cut -c6,9)
  [ "$tp_owner" = root ] || { printf 'not owned by root (owner %s)' "$tp_owner"; return 0; }
  [ "$tp_w" = -- ] || printf 'writable by group or others (chmod go-w)'
  return 0
}
# sig_keyid KEY : first 16 hex characters of the SHA-256 of the DER public key
sig_keyid() {
  sk_d=$1; sk_t="$sg_d/key.der"
  openssl pkey -pubin -in "$sk_d" -outform DER -out "$sk_t" 2>/dev/null || openssl rsa -pubin -in "$sk_d" -outform DER -out "$sk_t" 2>/dev/null || return 1
  sha_of "$sk_t" 2>/dev/null | cut -c1-16
}
# sig_check : verifies the WHOLE script file (header and body) against SCRIPT.sig with a trusted public key
#   0 verified (SIG_KEYID set)   1 signature present but wrong   2 no signature file
#   3 cannot verify here (piped script, no openssl)   4 no trusted key   5 trusted key or folder not trustworthy
# SIG_WHY holds the reason in words.
sig_check() {
  SIG_KEYID=''; SIG_WHY=''
  if [ ! -f "$SX_SELF" ] || [ ! -r "$SX_SELF" ]; then SIG_WHY='the script was piped in, so there is no file to check'; return 3; fi
  sg_f=${SIGARG:-$SX_SELF.sig}
  if [ ! -f "$sg_f" ]; then SIG_WHY="no signature file ($sg_f)"; return 2; fi
  have openssl || { SIG_WHY='openssl is not installed on this server'; return 3; }
  if [ -n "$PUBARG" ]; then
    sg_keys=$PUBARG
  else
    sg_keys=''
    if [ -d "$SIGDIR" ]; then
      sg_p=$(trust_problem "$SIGDIR")
      [ -z "$sg_p" ] || { SIG_WHY="key folder $SIGDIR: $sg_p"; return 5; }
      for sg_k in "$SIGDIR"/*.pem; do [ -f "$sg_k" ] && sg_keys="$sg_keys
$sg_k"; done
    fi
  fi
  sg_keys=$(printf '%s\n' "$sg_keys" | sed '/^$/d')
  [ -n "$sg_keys" ] || { SIG_WHY="no trusted public key (put the key in $SIGDIR/ or use --pubkey FILE)"; return 4; }
  sg_d="/tmp/scriptix_sig.$$"
  (umask 077 && mkdir "$sg_d") 2>/dev/null || { SIG_WHY="cannot create $sg_d"; return 3; }
  # normalise the base64 (any line length, CR/LF) and decode it
  # lines starting with # are informational (signer, key id, ...) and are NOT covered by the signature
  SIG_CLAIM=$(sed -n 's/^# *keyid=//p' "$sg_f" | head -n 1 | tr -cd '0-9a-f')
  SIG_SIGNER=$(sed -n 's/^# *signer=//p' "$sg_f" | head -n 1 | tr -cd 'A-Za-z0-9._@ -' | cut -c1-64)
  sed '/^#/d' "$sg_f" | tr -d ' \t\r\n' | fold -w 64 > "$sg_d/sig.b64" 2>/dev/null
  echo >> "$sg_d/sig.b64"
  if ! openssl base64 -d -in "$sg_d/sig.b64" -out "$sg_d/sig.bin" 2>/dev/null || [ ! -s "$sg_d/sig.bin" ]; then
    rm -rf "$sg_d"; SIG_WHY="the signature file $sg_f is not valid base64"; return 1
  fi
  sg_bad=''
  sg_ifs=$IFS; IFS='
'
  for sg_k in $sg_keys; do
    IFS=$sg_ifs
    sg_p=$(trust_problem "$sg_k")
    if [ -n "$sg_p" ]; then sg_bad="$sg_k: $sg_p"; IFS='
'; continue; fi
    if openssl dgst -sha256 -verify "$sg_k" -signature "$sg_d/sig.bin" "$SX_SELF" >/dev/null 2>&1; then
      SIG_KEYID=$(sig_keyid "$sg_k")
      SIG_DIGEST=$(sha_of "$SX_SELF" 2>/dev/null)
      rm -rf "$sg_d"
      return 0
    fi
    IFS='
'
  done
  IFS=$sg_ifs
  # name the likely cause: a key id this server does not trust, or a trusted key whose signature fails
  sg_known=''
  if [ -n "$SIG_CLAIM" ]; then
    for sg_k in $sg_keys; do
      [ "$(sig_keyid "$sg_k")" = "$SIG_CLAIM" ] && sg_known=1
    done
  fi
  rm -rf "$sg_d"
  if [ -n "$sg_bad" ]; then SIG_WHY="trusted key not trustworthy: $sg_bad"; return 5; fi
  if [ -n "$SIG_CLAIM" ] && [ -z "$sg_known" ]; then
    SIG_WHY="the signature was made with key id $SIG_CLAIM, which is not a trusted key on this server (unknown key id)"
  elif [ -n "$sg_known" ]; then
    SIG_WHY="key id $SIG_CLAIM is trusted but the signature does not match this script: the script or the signature was changed"
  else
    SIG_WHY="the signature does not match this script and any trusted key: the script (or its signature) was changed, or it was signed by another key"
  fi
  return 1
}
# approval_check : four-eyes control. A second person approves THIS exact script with their own key
# (scriptix-cli approve), which writes SCRIPT.approval: a signed statement of the script's SHA-256, a ticket,
# an expiry and the approver's name. Approver keys live in their own folder ($APPRDIR), apart from the
# authors' keys, and the approver's key must differ from the key that signed the script.
#   0 approved (APPR_KEYID APPR_NAME APPR_TICKET set)   1 present but invalid, expired or for another script
#   2 no approval file   3 cannot check here   4 no approver key   5 approver key or folder not trustworthy
# APPR_WHY holds the reason in words.
approval_check() {
  APPR_KEYID=''; APPR_NAME=''; APPR_TICKET=''; APPR_WHY=''
  if [ ! -f "$SX_SELF" ] || [ ! -r "$SX_SELF" ]; then APPR_WHY='the script was piped in, so there is no file to check'; return 3; fi
  ap_f=${APPRARG:-$SX_SELF.approval}
  if [ ! -f "$ap_f" ]; then APPR_WHY="no approval file ($ap_f)"; return 2; fi
  have openssl || { APPR_WHY='openssl is not installed on this server'; return 3; }
  ap_dir=$APPRDIR
  if [ -n "$APPRDIRARG" ]; then
    if [ -e "$REQAPPR" ] || [ -h "$REQAPPR" ]; then
      printf '%s\n' "Warning: --approver-keys is ignored because $REQAPPR exists (the server decides who may approve)." >&2
    else ap_dir=$APPRDIRARG; fi
  fi
  [ -d "$ap_dir" ] || { APPR_WHY="no approver key folder ($ap_dir)"; return 4; }
  ap_p=$(trust_problem "$ap_dir")
  [ -z "$ap_p" ] || { APPR_WHY="approver key folder $ap_dir: $ap_p"; return 5; }
  ap_d="${TMPDIR:-/tmp}/scriptix_appr.$$"
  (umask 077 && mkdir "$ap_d") 2>/dev/null || { APPR_WHY="cannot create $ap_d"; return 3; }
  # the statement is every line before the signature block that does not start with # ; it alone is signed
  tr -d '\r' < "$ap_f" | sed -n '/^-----BEGIN SIGNATURE-----$/q; /^#/d; p' > "$ap_d/stmt"
  tr -d '\r' < "$ap_f" | sed -n '/^-----BEGIN SIGNATURE-----$/,/^-----END SIGNATURE-----$/p' | sed '/^-----/d' | tr -d ' \t\n' | fold -w 64 > "$ap_d/sig.b64"
  echo >> "$ap_d/sig.b64"
  ap_v() { sed -n "s/^$1 //p" "$ap_d/stmt" | head -n 1; }
  if [ "$(head -n 1 "$ap_d/stmt")" != "scriptix-approval 1" ]; then rm -rf "$ap_d"; APPR_WHY="$ap_f is not a ScriptIX approval (version 1)"; return 1; fi
  if ! openssl base64 -d -in "$ap_d/sig.b64" -out "$ap_d/sig.bin" 2>/dev/null || [ ! -s "$ap_d/sig.bin" ]; then
    rm -rf "$ap_d"; APPR_WHY="the signature in $ap_f is missing or not valid base64"; return 1
  fi
  ap_ok=''; ap_bad=''
  for ap_k in "$ap_dir"/*.pem; do
    [ -f "$ap_k" ] || continue
    ap_p=$(trust_problem "$ap_k")
    if [ -n "$ap_p" ]; then ap_bad="$ap_k: $ap_p"; continue; fi
    if openssl dgst -sha256 -verify "$ap_k" -signature "$ap_d/sig.bin" "$ap_d/stmt" >/dev/null 2>&1; then ap_ok=$ap_k; break; fi
  done
  if [ -z "$ap_ok" ]; then
    rm -rf "$ap_d"
    if [ -n "$ap_bad" ]; then APPR_WHY="approver key not trustworthy: $ap_bad"; return 5; fi
    ls "$ap_dir"/*.pem >/dev/null 2>&1 || { APPR_WHY="no approver public key in $ap_dir/"; return 4; }
    APPR_WHY="the approval is not signed by any approver key in $ap_dir (it was changed, or made with another key)"; return 1
  fi
  sg_d=$ap_d; APPR_KEYID=$(sig_keyid "$ap_ok")
  APPR_NAME=$(ap_v approver | tr -cd 'A-Za-z0-9._@ -' | cut -c1-64)
  APPR_TICKET=$(ap_v ticket | tr -cd 'A-Za-z0-9._#/-' | cut -c1-64)
  ap_sha=$(ap_v script-sha256 | tr -cd '0-9a-f')
  ap_exp=$(ap_v expires | tr -cd '0-9')
  rm -rf "$ap_d"
  ap_now=$(sha_of "$SX_SELF" 2>/dev/null)
  [ -n "$ap_now" ] || { APPR_WHY='no SHA-256 tool on this server, so the approved script cannot be matched'; return 3; }
  [ "$ap_sha" = "$ap_now" ] || { APPR_WHY="the approval is for another script (approved SHA-256 ${ap_sha:-none}, this script $ap_now)"; return 1; }
  case "$ap_exp" in
    ????????????)
      # compared as date and time apart: 12 digits do not fit the 32-bit numbers of older shells
      ap_n=$(date -u '+%Y%m%d%H%M'); ap_nd=$(printf '%s' "$ap_n" | cut -c1-8); ap_nt=$(printf '%s' "$ap_n" | cut -c9-12)
      ap_ed=$(printf '%s' "$ap_exp" | cut -c1-8); ap_et=$(printf '%s' "$ap_exp" | cut -c9-12)
      if [ "$ap_nd" -gt "$ap_ed" ] || { [ "$ap_nd" -eq "$ap_ed" ] && [ "$ap_nt" -gt "$ap_et" ]; }; then
        APPR_WHY="the approval expired at $(printf '%s' "$ap_exp" | sed 's/^\(....\)\(..\)\(..\)\(..\)\(..\)$/\1-\2-\3 \4:\5/') UTC"; return 1
      fi ;;
    *) APPR_WHY='the approval has no valid expiry'; return 1 ;;
  esac
  return 0
}
do_verifysig() {
  sig_check; vs_rc=$?
  case "$vs_rc" in
    0) msg "OK: the script is signed by a trusted key."
       msg "  key id      $SIG_KEYID"
       msg "  signer      ${SIG_SIGNER:-not stated} (claimed in the .sig file, not verified)"
       msg "  algorithm   RSA with SHA-256, PKCS#1 v1.5 (openssl dgst -sha256 -verify)"
       msg "  script      ScriptIX $SX_VERSION, SHA-256 of the whole file ${SIG_DIGEST:-unknown}"
       exit 0 ;;
    1) msg "FAILED: $SIG_WHY."; exit 1 ;;
    *) msg "CANNOT VERIFY: $SIG_WHY."; exit 3 ;;
  esac
}
# final_rc : the exit code of this run
final_rc() {
  [ "$INTERRUPTED" = 1 ] && { printf 4; return 0; }
  [ "$ROLLED" = 1 ] && { printf 5; return 0; }
  [ "$NFAIL" -gt 0 ] && { printf 1; return 0; }
  printf 0
}
# write_summary STATE : summary_*.json, one small file a pipeline or a ticket system can read
write_summary() {
  ws_rc=$(final_rc)
  ws_dry=false; [ "$DRY" = 1 ] && ws_dry=true
  ws_rb=false; [ "$ROLLED" = 1 ] && ws_rb=true
  ws_snap=''; [ "$SNAPDONE" = 1 ] && ws_snap=$SNAP
  {
    printf '{\n'
    printf '  "schema": 1,\n'
    printf '  "tool": "ScriptIX",\n'
    printf '  "version": "%s",\n' "$(json_s "$SX_VERSION")"
    printf '  "kind": "%s",\n' "$(json_s "$SX_KIND")"
    printf '  "script_sha256": "%s",\n' "$(json_s "${SX_SHA256:-}")"
    printf '  "signature": "%s",\n' "$(json_s "$SIG_STATE")"
    printf '  "signature_key_id": "%s",\n' "$(json_s "$SIG_KEYID")"
    printf '  "run_id": "RUN-%s",\n' "$STAMP"
    printf '  "host": "%s",\n' "$(json_s "$HOST")"
    printf '  "os": "%s",\n' "$(json_s "$OS")"
    printf '  "operator": "%s",\n' "$(json_s "$SX_OPER")"
    printf '  "effective_user": "%s",\n' "$(json_s "$SX_EFF")"
    printf '  "ticket": "%s",\n' "$(json_s "$TICKET")"
    printf '  "started": "%s",\n' "$(json_s "$T_START")"
    printf '  "finished": "%s",\n' "$(date '+%Y-%m-%dT%H:%M:%S')"
    printf '  "state": "%s",\n' "$(json_s "$1")"
    printf '  "exit_code": %s,\n' "$ws_rc"
    printf '  "dry_run": %s,\n' "$ws_dry"
    printf '  "rolled_back": %s,\n' "$ws_rb"
    printf '  "window": "%s",\n' "$(json_s "$WINDOW")"
    printf '  "ship_to": "%s",\n' "$(json_s "$SHIP")"
    printf '  "exceptions_file": "%s",\n' "$(json_s "$EXFILE")"
    printf '  "exceptions_applied": %s,\n' "$NEXC"
    printf '  "exceptions_expired": %s,\n' "$NEXCEXP"
    printf '  "planned": %s,\n' "$SX_TOTAL"
    printf '  "passed": %s,\n' "$NPASS"
    printf '  "failed": %s,\n' "$NFAIL"
    printf '  "skipped": %s,\n' "$NSKIP"
    printf '  "output_dir": "%s",\n' "$(json_s "$OUT")"
    printf '  "snapshot": "%s"\n' "$(json_s "$ws_snap")"
    printf '}\n'
  } > "$SUMMARY" 2>/dev/null
  return 0
}
# window_ok : is the time now inside --window?
window_ok() {
  wo_s=${WINDOW%-*}; wo_e=${WINDOW#*-}
  wo_s=${wo_s%:*}${wo_s#*:}; wo_e=${wo_e%:*}${wo_e#*:}
  wo_n=$(date +%H%M)
  if [ "$wo_s" -le "$wo_e" ]; then [ "$wo_n" -ge "$wo_s" ] && [ "$wo_n" -lt "$wo_e" ]
  else [ "$wo_n" -ge "$wo_s" ] || [ "$wo_n" -lt "$wo_e" ]; fi
}
# exfile_problem FILE : prints why the exceptions file cannot be trusted, nothing when it can
exfile_problem() {
  [ -f "$1" ] || { printf 'not found'; return 0; }
  [ ! -h "$1" ] || { printf 'it is a symbolic link'; return 0; }
  [ "$(id -u 2>/dev/null)" = 0 ] || return 0
  ep_meta=$(ls -ld "$1" 2>/dev/null)
  ep_owner=$(printf '%s\n' "$ep_meta" | awk '{ print $3 }')
  ep_w=$(printf '%s\n' "$ep_meta" | awk '{ print $1 }' | cut -c6,9)
  [ "$ep_owner" = root ] || { printf 'not owned by root (owner %s)' "$ep_owner"; return 0; }
  [ "$ep_w" = -- ] || printf 'writable by group or others (chmod go-w)'
  return 0
}
# exception_check ID : sets EX_UNTIL EX_OWNER EX_REASON EX_TICKET EX_STATE (active, expired). Fails when none applies.
exception_check() {
  ec_line=$(awk -F'|' -v id="$1" '/^[ \t]*#/ { next } { k = $1; gsub(/^[ \t]+|[ \t]+$/, "", k); if (k == id) { print; exit } }' "$EXFILE" 2>/dev/null)
  [ -n "$ec_line" ] || return 1
  ec_old=$IFS; IFS='|'; set -f; set -- $ec_line; set +f; IFS=$ec_old
  EX_UNTIL=$(printf '%s' "${2:-}" | tr -d ' \t')
  EX_OWNER=$(printf '%s' "${3:-unknown}" | tr -c 'A-Za-z0-9._ \012-' '_' | sed -e 's/^[[:space:]]*//' -e 's/[[:space:]]*$//')
  EX_REASON=$(printf '%s' "${4:-}" | tr '\015\011' '  ' | sed -e 's/^[[:space:]]*//' -e 's/[[:space:]]*$//')
  EX_TICKET=$(printf '%s' "${5:-}" | tr -d ' \t')
  [ -n "$EX_OWNER" ] || EX_OWNER=unknown
  case "$EX_UNTIL" in
    [0-9][0-9][0-9][0-9]-[0-1][0-9]-[0-3][0-9]) ;;
    *) say "   WARNING: the exception for this rule has no valid date (YYYY-MM-DD). It is ignored."; return 1 ;;
  esac
  ec_u=$(printf '%s' "$EX_UNTIL" | tr -d '-'); ec_t=$(date +%Y%m%d)
  if [ "$ec_u" -ge "$ec_t" ]; then EX_STATE=active; else EX_STATE=expired; fi
  return 0
}
# ---- shipping reports to another server or folder ---------------------------------
# ship_ssh_opts : the ssh and scp options for --ship. Never a password question, never a hung session.
ship_ssh_opts() {
  SHIP_OPTS="-o BatchMode=yes -o ConnectTimeout=15 -o ServerAliveInterval=10 -o ServerAliveCountMax=3"
  [ -z "$SHIP_KEY" ] || SHIP_OPTS="$SHIP_OPTS -i $SHIP_KEY"
  SHIP_SSHP=''; SHIP_SCPP=''
  [ -z "$SHIP_PORT" ] || { SHIP_SSHP="-p $SHIP_PORT"; SHIP_SCPP="-P $SHIP_PORT"; }
}
# ship_one ARCHIVE SIDECAR DEST : copy to one destination. Prints the reason on failure.
ship_one() {
  so_a=$1; so_c=$2; so_d=$3
  case "$so_d" in
    /*) mkdir -p "$so_d" 2>/dev/null && cp "$so_a" "$so_c" "$so_d"/ 2>&1 || { printf 'cannot write to %s' "$so_d"; return 1; } ;;
    *)
      have ssh && have scp || { printf 'ssh or scp is not installed here'; return 1; }
      ship_ssh_opts
      so_h=${so_d%%:*}; so_p=${so_d#*:}
      so_e=$(ssh $SHIP_OPTS $SHIP_SSHP "$so_h" "mkdir -p $so_p" 2>&1 < /dev/null) || { printf '%s' "$so_e" | tail -n 1; return 1; }
      so_e=$(scp -q $SHIP_OPTS $SHIP_SCPP "$so_a" "$so_c" "$so_h:$so_p/" 2>&1 < /dev/null) || { printf '%s' "$so_e" | tail -n 1; return 1; } ;;
  esac
  return 0
}
# ship_results : at the end of a run. A failed shipment is reported and audited; it never changes the result of the run.
ship_results() {
  [ -n "$SHIP" ] || return 0
  if [ "$SHIP_WHEN" = fail ] && [ "$NFAIL" = 0 ] && [ "$ROLLED" = 0 ]; then
    say "Shipping: nothing failed, so nothing was sent (--ship-when fail)."; return 0
  fi
  sp_t="/tmp/scriptix_ship.$$"
  (umask 077 && mkdir "$sp_t") 2>/dev/null || { say "WARNING: shipping skipped, cannot create a temporary folder"; return 0; }
  sp_files=$(cd "$OUT" && for sp_f in run_*.txt history_*.txt results_*.csv summary_*.json audit_*.txt debug_*.txt *.html *.xml *.manifest; do
    [ -f "$sp_f" ] && printf '%s ' "$sp_f"
  done)
  [ -n "$sp_files" ] || { say "WARNING: shipping skipped, there are no report files to send"; rm -rf "$sp_t"; return 0; }
  sp_n="scriptix_${HOST}_${STAMP}"
  if have gzip; then sp_a="$sp_t/$sp_n.tgz"; ( cd "$OUT" && tar cf - $sp_files ) | gzip -c > "$sp_a" 2>/dev/null
  else sp_a="$sp_t/$sp_n.tar"; ( cd "$OUT" && tar cf - $sp_files ) > "$sp_a" 2>/dev/null; fi
  if [ ! -s "$sp_a" ]; then say "WARNING: shipping skipped, the archive could not be made"; rm -rf "$sp_t"; return 0; fi
  sp_c="$sp_a.sha256"
  printf '%s  %s\n' "$(sha_of "$sp_a" 2>/dev/null | tr 'ABCDEF' 'abcdef')" "${sp_a##*/}" > "$sp_c"
  for sp_d in $SHIP; do
    sp_r=$(ship_one "$sp_a" "$sp_c" "$sp_d"); sp_rc=$?
    if [ "$sp_rc" = 0 ]; then
      say "Shipped ${sp_a##*/} to $sp_d"; audit "ship_ok dest=$sp_d file=${sp_a##*/}"
    else
      say "WARNING: could not ship to $sp_d: ${sp_r:-unknown error}. The files are still here in $OUT/"
      audit "ship_failed dest=$sp_d"
    fi
  done
  rm -rf "$sp_t"
  return 0
}
# ---- central collection: verified, never overwriting copies of a run's evidence --------------------------
# One COPY of selected files goes to one or more collectors; the originals never move. Layout at the collector:
#   BASE/[GROUP/]HOST/YYYY/MM/DD/RUN-YYYYMMDD_HHMMSS/  files and manifest.json
# Files go into a staging folder first; size and SHA-256 are checked AT the collector; only then is the folder renamed
# into place. A run path that already holds different content is never overwritten (CONFLICT).
# coll_files RUNDIR CATS : the file names (one per line) of the run folder that belong to the categories.
# Snapshots and backups of configuration files are never included: they can hold secrets.
coll_files() {
  cf_d=$1; cf_c=$2
  case ",$cf_c," in *,all,*) cf_c=$COLL_CATS_ALL ;; esac
  cf_ifs=$IFS; IFS=,; set -f; set -- $cf_c; set +f; IFS=$cf_ifs
  for cf_k in "$@"; do
    case "$cf_k" in
      reports) cf_g='*.html *.xml *.pdf' ;;
      csv) cf_g='results_*.csv' ;;
      summary) cf_g='summary_*.json' ;;
      logs) cf_g='run_*.txt history_*.txt' ;;
      audit) cf_g='audit_*.txt' ;;
      debug) cf_g='debug_*.txt' ;;
      changes) cf_g='*.manifest CONFIG_CHANGES.tsv' ;;
      *) cf_g='' ;;
    esac
    ( cd "$cf_d" 2>/dev/null && for cf_p in $cf_g; do
        [ -f "$cf_p" ] && [ ! -h "$cf_p" ] || continue
        case "$cf_p" in *[!A-Za-z0-9._-]*|.*) continue ;; esac
        printf '%s\n' "$cf_p"
      done )
  done | sort -u
}
# coll_fail_reason TEXT : a short, honest reason from an ssh error text
coll_fail_reason() {
  case "$1" in
    *"Host key verification failed"*|*"REMOTE HOST IDENTIFICATION HAS CHANGED"*) printf 'host key not trusted or CHANGED: nothing was sent. Check the server, then fix known_hosts (ssh-keygen -R HOST) or give --collect-known-hosts FILE' ;;
    *"Permission denied"*) printf 'login refused (permission denied): check the user and the key (--collect-key)' ;;
    *"No space left"*|*"Disk quota"*) printf 'the collector is out of disk space' ;;
    *"Connection refused"*|*"timed out"*|*"Could not resolve"*|*"No route"*|*"Connection reset"*|*"closed by remote"*) printf 'the collector could not be reached: %s' "$(printf '%s' "$1" | tail -n 1)" ;;
    *) printf '%s' "$(printf '%s' "$1" | tail -n 1)" ;;
  esac
}
# coll_ssh_opts PORT : BatchMode (never a password question), host keys are verified and never auto-accepted
coll_ssh_opts() {
  CO_OPTS="-o BatchMode=yes -o StrictHostKeyChecking=yes -o ConnectTimeout=15 -o ServerAliveInterval=10 -o ServerAliveCountMax=3"
  [ -z "$COLL_KEY" ] || CO_OPTS="$CO_OPTS -i $COLL_KEY"
  [ -z "$COLL_KH" ] || CO_OPTS="$CO_OPTS -o UserKnownHostsFile=$COLL_KH"
  [ -z "$1" ] || CO_OPTS="$CO_OPTS -p $1"
}
# coll_exec DEST PORT COMMAND : run COMMAND at the collector (a folder: here; a server: over ssh). stdin passes through.
coll_exec() {
  case "$1" in
    /*) sh -c "$3" ;;
    *) coll_ssh_opts "$2"; ssh $CO_OPTS "${1%%:*}" "$3" ;;
  esac
}
# coll_verify_script MODE PARENT STG FINAL EXPECT_MANIFEST_SHA SIZEONLY FILELINES : the script that runs AT the collector
coll_verify_script() {
  cat <<VEOF
PATH=/usr/bin:/bin:/usr/sbin:/sbin; export PATH
umask 077
MODE='$1'; PARENT='$2'; STG='$3'; FINAL='$4'; EXPECT='$5'; SIZEONLY='$6'
hashof() {
  if command -v sha256sum >/dev/null 2>&1; then sha256sum "\$1" 2>/dev/null | awk '{ print \$1 }'
  elif command -v shasum >/dev/null 2>&1; then shasum -a 256 "\$1" 2>/dev/null | awk '{ print \$1 }'
  elif command -v openssl >/dev/null 2>&1; then openssl dgst -sha256 "\$1" 2>/dev/null | awk '{ print \$NF }'
  elif command -v digest >/dev/null 2>&1; then digest -a sha256 "\$1" 2>/dev/null
  elif command -v csum >/dev/null 2>&1; then csum -h SHA256 "\$1" 2>/dev/null | awk '{ print \$1 }'
  fi
}
# bad : first problem found in folder \$1 (size, then SHA-256), empty when all files are as expected
bad=''
chk() {
  [ -z "\$bad" ] || return
  [ -f "\$1/\$2" ] || { bad="\$2 missing"; return; }
  # the audit trail and run log legitimately grow after delivery (they record the delivery itself), so a
  # repeat check only requires them to exist; the first delivery verified them completely
  case "\$2" in audit_*|run_*) if [ "\$MODE" = check ]; then GROW=1; return; fi ;; esac
  s=\`wc -c < "\$1/\$2" | tr -d ' '\`
  [ "\$s" = "\$3" ] || { bad="\$2 size \$s, expected \$3"; return; }
  [ "\$SIZEONLY" = 1 ] && return
  h=\`hashof "\$1/\$2" | tr 'ABCDEF' 'abcdef'\`
  [ -n "\$h" ] || { bad='NOHASH'; return; }
  [ "\$h" = "\$4" ] || bad="\$2 SHA-256 differs"
}
verify_dir() {
  bad=''; GROW=0
$7
  if [ -z "\$bad" ] && [ "\$SIZEONLY" != 1 ] && [ "\$GROW" != 1 ]; then
    h=\`hashof "\$1/manifest.json" | tr 'ABCDEF' 'abcdef'\`
    [ "\$h" = "\$EXPECT" ] || bad='manifest.json differs'
  fi
}
if [ -d "\$FINAL" ]; then
  verify_dir "\$FINAL"
  [ "\$MODE" = check ] || rm -rf "\$STG"
  if [ -z "\$bad" ]; then echo 'RESULT ALREADY'; exit 0; fi
  echo "RESULT CONFLICT \$bad"; exit 20
fi
if [ "\$MODE" = check ]; then echo 'RESULT ABSENT'; exit 0; fi
verify_dir "\$STG"
if [ -n "\$bad" ]; then
  rm -rf "\$STG"
  if [ "\$bad" = NOHASH ]; then echo 'RESULT NOHASH'; exit 22; fi
  echo "RESULT MISMATCH \$bad"; exit 21
fi
mv "\$STG" "\$FINAL" || { rm -rf "\$STG"; echo 'RESULT MOVEFAILED'; exit 23; }
echo 'RESULT OK'
exit 0
VEOF
}
# coll_one RUNDIR DEST CATS PORT : deliver one run folder to one destination. Sets CD_STATE and CD_DETAIL.
coll_one() {
  co_d=$1; co_dest=$2; co_cats=$3; co_port=$4
  CD_STATE=failed; CD_DETAIL=''; CD_FILES=0; CD_BYTES=0; CD_VER=no
  co_files=$(coll_files "$co_d" "$co_cats")
  if [ -z "$co_files" ]; then CD_STATE=no_files; CD_DETAIL="no file in this run matches: $co_cats"; return 1; fi
  co_t="/tmp/scriptix_coll.$$.$COLL_I"
  rm -rf "$co_t"; (umask 077 && mkdir "$co_t") 2>/dev/null || { CD_DETAIL='cannot create a temporary folder'; return 1; }
  # Copy first, then describe the copies: the run log keeps growing while we deliver, and the manifest must
  # match exactly the bytes that are sent.
  co_up=$( { mkdir "$co_t/pack" && for co_f in $co_files; do cp "$co_d/$co_f" "$co_t/pack/$co_f"; done; } 2>&1 ) || { rm -rf "$co_t"; CD_DETAIL="cannot prepare the files: $co_up"; return 1; }
  # manifest: relative names, sizes and SHA-256
  co_lines=''; co_ml=''; co_nohash=0
  co_sep=''
  for co_f in $co_files; do
    co_sz=$(wc -c < "$co_t/pack/$co_f" | tr -d ' ')
    co_h=$(sha_of "$co_t/pack/$co_f" 2>/dev/null | tr 'ABCDEF' 'abcdef')
    [ -n "$co_h" ] || co_nohash=1
    CD_FILES=$((CD_FILES + 1)); CD_BYTES=$((CD_BYTES + co_sz))
    co_lines="$co_lines  chk \"\$1\" '$co_f' '$co_sz' '$co_h'
"
    co_ml="$co_ml$co_sep
    {\"path\": \"$co_f\", \"size\": $co_sz, \"sha256\": \"$co_h\"}"
    co_sep=','
  done
  if [ "$co_nohash" = 1 ] && [ "$COLL_UNVERIFIED" = 0 ]; then
    rm -rf "$co_t"; CD_DETAIL='no SHA-256 tool on this server, so the copy cannot be verified (--collect-allow-unverified accepts a size-only check)'; return 1
  fi
  {
    printf '{\n  "schema": 1,\n  "tool": "ScriptIX",\n  "version": "%s",\n  "run_id": "%s",\n  "host": "%s",\n  "os": "%s",\n  "target_id": "%s",\n' \
      "$(json_s "$SX_VERSION")" "$CO_RUNID" "$(json_s "$CO_HOST")" "$(json_s "$OS")" "$(json_s "$CO_TID")"
    printf '  "group": "%s",\n  "ticket": "%s",\n  "operator": "%s",\n  "categories": "%s",\n  "files": [%s\n  ]\n}\n' \
      "$(json_s "$COLL_GROUP")" "$(json_s "$TICKET")" "$(json_s "$SX_OPER")" "$(json_s "$co_cats")" "$co_ml"
  } > "$co_t/manifest.json"
  co_ms=$(sha_of "$co_t/manifest.json" 2>/dev/null | tr 'ABCDEF' 'abcdef')
  [ -n "$co_ms" ] || co_ms=nohash
  co_rel="${COLL_DIR}/${COLL_GROUP:+$COLL_GROUP/}${CO_HOST}/${CO_Y}/${CO_M}/${CO_DAY}"
  case "$co_dest" in /*) co_rel="${co_dest}/${COLL_GROUP:+$COLL_GROUP/}${CO_HOST}/${CO_Y}/${CO_M}/${CO_DAY}" ;; esac
  co_stg="$co_rel/.staging-$CO_RUNID"; co_fin="$co_rel/$CO_RUNID"
  co_sz1=0; [ "$COLL_UNVERIFIED" = 1 ] && [ "$co_nohash" = 1 ] && co_sz1=1
  coll_verify_script check "$co_rel" "$co_stg" "$co_fin" "$co_ms" "$co_sz1" "$co_lines" > "$co_t/check.sh"
  coll_verify_script finalize "$co_rel" "$co_stg" "$co_fin" "$co_ms" "$co_sz1" "$co_lines" > "$co_t/final.sh"
  have tar || { rm -rf "$co_t"; CD_DETAIL='tar is not installed here'; return 1; }
  case "$co_dest" in /*) ;; *) have ssh || { rm -rf "$co_t"; CD_DETAIL='ssh is not installed here'; return 1; } ;; esac
  say "   [Connecting] $co_dest"
  co_e=$(coll_exec "$co_dest" "$co_port" "sh -s" < "$co_t/check.sh" 2>&1); co_rc=$?
  co_r=$(printf '%s\n' "$co_e" | sed -n 's/^RESULT //p' | tail -n 1)
  if [ -z "$co_r" ]; then rm -rf "$co_t"; CD_DETAIL=$(coll_fail_reason "$co_e"); [ -n "$CD_DETAIL" ] || CD_DETAIL="no answer from the collector (exit $co_rc)"; return 1; fi
  case "$co_r" in
    ALREADY) rm -rf "$co_t"; CD_STATE=delivered; CD_VER=yes; CD_DETAIL="already there and identical (nothing sent again): $co_fin"; return 0 ;;
    CONFLICT*) rm -rf "$co_t"; CD_STATE=conflict; CD_DETAIL="a DIFFERENT or damaged collection already exists at $co_fin (${co_r#CONFLICT }); it was not overwritten"; return 1 ;;
  esac
  say "   [Transferring] $CD_FILES file(s), $CD_BYTES byte(s)"
  # the files and manifest.json go into a staging folder; stderr is kept for the reason
  cp "$co_t/manifest.json" "$co_t/pack/manifest.json" 2>/dev/null || { rm -rf "$co_t"; CD_DETAIL='cannot prepare the manifest'; return 1; }
  co_e=$( (cd "$co_t/pack" && tar cf - .) | coll_exec "$co_dest" "$co_port" "umask 077; mkdir -p $co_rel && rm -rf $co_stg && mkdir $co_stg && cd $co_stg && tar xf -" 2>&1 ); co_rc=$?
  if [ "$co_rc" != 0 ]; then rm -rf "$co_t"; CD_STATE=failed; CD_DETAIL=$(coll_fail_reason "$co_e"); [ -n "$CD_DETAIL" ] || CD_DETAIL="the transfer failed (exit $co_rc)"; return 1; fi
  say "   [Verifying] size and SHA-256 at the collector"
  co_e=$(coll_exec "$co_dest" "$co_port" "sh -s" < "$co_t/final.sh" 2>&1); co_rc=$?
  co_r=$(printf '%s\n' "$co_e" | sed -n 's/^RESULT //p' | tail -n 1)
  rm -rf "$co_t"
  case "$co_r" in
    OK) CD_STATE=delivered; CD_VER=yes; CD_DETAIL="verified at the collector: $co_fin"
        [ "$co_sz1" = 1 ] && { CD_STATE=delivered_unverified; CD_VER=size-only; CD_DETAIL="copied, sizes match but SHA-256 could not be checked: $co_fin"; }
        return 0 ;;
    ALREADY) CD_STATE=delivered; CD_VER=yes; CD_DETAIL="already there and identical: $co_fin"; return 0 ;;
    NOHASH) CD_DETAIL='the collector has no SHA-256 tool, so the copy was NOT accepted (nothing was finalised; --collect-allow-unverified accepts a size-only check)'; return 1 ;;
    MISMATCH*) CD_DETAIL="the copy at the collector is damaged (${co_r#MISMATCH }); it was removed, retry"; return 1 ;;
    CONFLICT*) CD_STATE=conflict; CD_DETAIL="a different collection appeared at $co_fin; it was not overwritten"; return 1 ;;
    *) CD_DETAIL=$(coll_fail_reason "$co_e"); [ -n "$CD_DETAIL" ] || CD_DETAIL="verification at the collector gave no answer (exit $co_rc)"; return 1 ;;
  esac
}
# collect_run RUNDIR : deliver (or retry) a run folder to every configured destination. Never changes the run's result.
# Records: $RUNDIR/delivery_status.txt (one line per attempt) and the audit trail. The originals are never touched.
collect_run() {
  cr_d=$1
  CO_HOST=$(sed -n 's/^  "host": "\(.*\)",$/\1/p' "$cr_d"/summary_*.json 2>/dev/null | head -n 1)
  [ -n "$CO_HOST" ] || CO_HOST=$HOST
  case "$CO_HOST" in ''|*[!A-Za-z0-9._-]*) CO_HOST=$(printf '%s' "$CO_HOST" | tr -c 'A-Za-z0-9._\012-' '_') ;; esac
  cr_s=$(printf '%s\n' "${cr_d%/}" | sed -n 's/^.*_\([0-9]\{8\}_[0-9]\{6\}\)$/\1/p')
  [ -n "$cr_s" ] || cr_s=$STAMP
  CO_RUNID="RUN-$cr_s"
  CO_Y=$(printf '%s' "$cr_s" | cut -c1-4); CO_M=$(printf '%s' "$cr_s" | cut -c5-6); CO_DAY=$(printf '%s' "$cr_s" | cut -c7-8)
  CO_TID=''; [ "$OS" != AIX ] || CO_TID=$(uname -u 2>/dev/null | tr -cd 'A-Za-z0-9')
  cr_st="$cr_d/delivery_status.txt"; cr_tg="$cr_d/delivery_targets.txt"
  cr_ok=0; cr_bad=0; cr_n=0; COLL_I=0
  : >> "$cr_st" 2>/dev/null; : >> "$cr_tg" 2>/dev/null
  cr_recs=$COLL_REC
  if [ -z "$cr_recs" ]; then
    # a retry: the destinations of earlier attempts whose last state is not delivered
    cr_recs=$(awk -F'|' 'FNR == NR { last[$2] = $4; next } { if (last[$1] != "delivered" && last[$1] != "delivered_unverified") print }' "$cr_st" "$cr_tg" 2>/dev/null)
  fi
  [ -n "$cr_recs" ] || { say "Collection: nothing to send (no destination, or every destination is already delivered)."; CR_STATE=delivered; return 0; }
  say ""
  say "Collection $CO_RUNID of $CO_HOST (copies; the originals stay in $cr_d)"
  cr_ifs=$IFS; IFS='
'
  for cr_r in $cr_recs; do
    IFS=$cr_ifs
    [ -n "$cr_r" ] || continue
    COLL_I=$((COLL_I + 1)); cr_n=$((cr_n + 1))
    cr_full=${cr_r%%|*}; cr_cats=${cr_r#*|}
    cr_dest=$cr_full; cr_port=''
    case "$cr_dest" in /*) ;; *:*) cr_port=${cr_dest#*:}; cr_dest=${cr_dest%%:*} ;; esac
    [ -n "$cr_port" ] || cr_port=$COLL_PORT
    grep -Fx "$cr_r" "$cr_tg" >/dev/null 2>&1 || printf '%s\n' "$cr_r" >> "$cr_tg" 2>/dev/null
    say "-> $cr_full  [${cr_cats}]"
    audit "collect_started run=$CO_RUNID dest=$cr_full categories=$cr_cats"
    coll_one "$cr_d" "$cr_dest" "$cr_cats" "$cr_port"; cr_rc=$?
    printf '%s|%s|%s|%s|%s|files=%s|bytes=%s|verified=%s|%s\n' "$(date '+%Y-%m-%dT%H:%M:%S')" "$cr_full" "$cr_cats" "$CD_STATE" "$CO_RUNID" "$CD_FILES" "$CD_BYTES" "$CD_VER" "$(printf '%s' "$CD_DETAIL" | tr '\012\015|' '   ')" >> "$cr_st" 2>/dev/null
    if [ "$cr_rc" = 0 ]; then
      cr_ok=$((cr_ok + 1)); say "   [Delivered] $CD_DETAIL"
      audit "collect_ok run=$CO_RUNID dest=$cr_full state=$CD_STATE files=$CD_FILES bytes=$CD_BYTES verified=$CD_VER"
    else
      cr_bad=$((cr_bad + 1)); say "   [Failed] $CD_DETAIL"
      say "   The files are still here in $cr_d. Retry later without scanning again:  sh $SX_SELF --collect-run $cr_d"
      audit "collect_failed run=$CO_RUNID dest=$cr_full state=$CD_STATE reason=\"$(printf '%s' "$CD_DETAIL" | tr -d '"' | cut -c1-120)\""
    fi
    IFS='
'
  done
  IFS=$cr_ifs
  if [ "$cr_bad" = 0 ]; then CR_STATE=delivered
  elif [ "$cr_ok" = 0 ]; then CR_STATE=failed
  else CR_STATE=partial; fi
  say "Collection result: $CR_STATE ($cr_ok of $cr_n destination(s)); status file $cr_st"
  [ "$CR_STATE" = delivered ] || say "Retry pending for the destinations that failed."
  return 0
}

# collect_results : at the end of a run, deliver to the --collect destinations. Never changes the run's exit code.
collect_results() {
  [ -n "$COLL_REC" ] || return 0
  if [ "$COLL_WHEN" = fail ] && [ "$NFAIL" = 0 ] && [ "$ROLLED" = 0 ] && [ "$INTERRUPTED" = 0 ]; then
    say "Collection: nothing failed, so nothing was sent (--collect-when fail)."; return 0
  fi
  collect_run "$OUT"
  return 0
}
# do_collectrun : --collect-run RUNFOLDER : (re)deliver an existing run without scanning again
do_collectrun() {
  [ -d "$COLL_RUN" ] || { err "No such run folder: $COLL_RUN"; exit 2; }
  OUT=${COLL_RUN%/}; LOG=/dev/null; AUDITF=$(ls "$OUT"/audit_*.txt 2>/dev/null | tail -n 1)
  [ -n "$AUDITF" ] || AUDITF="$OUT/audit_collect.txt"
  collect_run "$OUT"
  [ "${CR_STATE:-failed}" = delivered ] && exit 0
  exit 6
}
# pf_line LEVEL NAME DETAIL : one readiness line (PASS, WARN or FAIL)
PF_FAIL=0; PF_WARN=0
pf_line() {
  case "$1" in FAIL) PF_FAIL=$((PF_FAIL + 1)) ;; WARN) PF_WARN=$((PF_WARN + 1)) ;; esac
  printf '  %-5s %-22s %s\n' "$1" "$2" "$3"
}
do_preflight() {
  printf 'ScriptIX %s readiness check  |  %s script  |  host %s (%s)\n\n' "$SX_VERSION" "$SX_KIND" "$HOST" "$OS"
  printf 'This changes nothing on the server.\n\n'
  if [ "$(id -u 2>/dev/null)" = 0 ]; then pf_line PASS privileges "running as root"
  elif [ "$READONLY" = 1 ]; then pf_line WARN privileges "not root; some checks may report less"
  else pf_line FAIL privileges "not root: a modifying run needs root for the snapshot (use sudo, or --dry-run)"; fi
  integrity_check; pf_i=$?
  case "$pf_i" in
    0) pf_line PASS "script integrity" "matches the SHA-256 stored in the script (detects damage, not forgery; see script signature)" ;;
    1) pf_line FAIL "script integrity" "this script was CHANGED after generation: do not run it" ;;
    2) pf_line WARN "script integrity" "only the weak POSIX cksum matches; no SHA-256 tool on this server" ;;
    *) pf_line WARN "script integrity" "cannot be checked here (script piped in, or no checksum tool)" ;;
  esac
  if [ -e "$REQAPPR" ] || [ -h "$REQAPPR" ] || [ "$REQAPPRFLAG" = 1 ]; then REQSIGFLAG=1; fi   # four-eyes needs the author's signature
  if [ "$gate_req" = 1 ] || [ "$REQSIGFLAG" = 1 ]; then sig_check; pf_s=$?; else pf_s=9; fi
  case "$pf_s" in
    9) pf_line PASS "script signature" "not required (off by default; --require-signature or $REQSIG turns it on)" ;;
    0) pf_line PASS "script signature" "signed by a trusted key (key id $SIG_KEYID)" ;;
    1|5) pf_line FAIL "script signature" "$SIG_WHY: do not run it" ;;
    *) if [ "$ALLOWUNSIGNED" = 0 ]; then pf_line FAIL "script signature" "$SIG_WHY: a signature is required here and this run would be refused (or add --allow-unsigned, which is audited)"
       else pf_line WARN "script signature" "$SIG_WHY: origin of this script cannot be proven"; fi ;;
  esac
  if [ -e "$REQAPPR" ] || [ -h "$REQAPPR" ] || [ "$REQAPPRFLAG" = 1 ]; then
    approval_check; pf_a=$?
    if [ "$pf_a" = 0 ] && [ -n "$SIG_KEYID" ] && [ "$APPR_KEYID" = "$SIG_KEYID" ]; then pf_a=1; APPR_WHY="approved with the author's own key ($SIG_KEYID)"; fi
    if [ "$pf_a" = 0 ]; then pf_line PASS "approval" "approved by ${APPR_NAME:-unknown} (key id $APPR_KEYID)${APPR_TICKET:+ for $APPR_TICKET}"
    else pf_line FAIL "approval" "$APPR_WHY: a second person's approval is required here and this run would be refused"; fi
  else
    pf_line PASS "approval" "not required (off by default; --require-approval or $REQAPPR turns it on)"
  fi
  pf_d=$(pwd)
  if [ -w "$pf_d" ]; then pf_line PASS "output folder" "$pf_d is writable"; else pf_line FAIL "output folder" "$pf_d is not writable; cd somewhere you can write"; fi
  pf_m=$(free_mb "$pf_d")
  if [ -z "$pf_m" ]; then pf_line WARN "disk space" "cannot be measured with df -P"
  elif [ "$pf_m" -lt "$MINFREE_MB" ]; then pf_line FAIL "disk space" "${pf_m} MB free in $pf_d, at least ${MINFREE_MB} MB needed for the log and snapshot"
  else pf_line PASS "disk space" "${pf_m} MB free in $pf_d"; fi
  # collectors given with --collect: read-only checks (a harmless `true` over ssh, nothing is written there)
  if [ -n "$COLL_REC" ]; then
    pf_cs=$COLL_REC
    while [ -n "$pf_cs" ]; do
      pf_c1=${pf_cs%%
*}; case "$pf_cs" in *'
'*) pf_cs=${pf_cs#*
} ;; *) pf_cs='' ;; esac
      [ -n "$pf_c1" ] || continue
      pf_cd=${pf_c1%%|*}; pf_cc=${pf_c1#*|}
      case "$pf_cd" in
        /*) if [ -d "$pf_cd" ] && [ -w "$pf_cd" ]; then pf_line PASS "collector $pf_cd" "folder exists and is writable ($pf_cc)"
            elif [ -d "$pf_cd" ]; then pf_line FAIL "collector $pf_cd" "folder is not writable by this user"
            else pf_p1=${pf_cd%/*}; [ -n "$pf_p1" ] || pf_p1=/
              if [ -w "$pf_p1" ]; then pf_line PASS "collector $pf_cd" "will be created ($pf_cc)"; else pf_line FAIL "collector $pf_cd" "does not exist and $pf_p1 is not writable"; fi; fi ;;
        *) if ! have ssh; then pf_line FAIL "collector $pf_cd" "no ssh command on this server"
           else
             case "$pf_cd" in *:*) pf_pt=${pf_cd##*:} ;; *) pf_pt='' ;; esac
             coll_ssh_opts "$pf_pt"
             pf_r=$(ssh $CO_OPTS "${pf_cd%%:*}" true 2>&1 </dev/null); pf_rc=$?
             if [ "$pf_rc" = 0 ]; then pf_line PASS "collector $pf_cd" "ssh key login works and the host key is known ($pf_cc)"
             else pf_line FAIL "collector $pf_cd" "$(coll_fail_reason "$pf_r")"; fi
           fi ;;
      esac
    done
  fi
  lock_dir
  pf_p=$(cat "$LOCKDIR/pid" 2>/dev/null)
  if [ -d "$LOCKDIR" ] && [ -n "$pf_p" ] && kill -0 "$pf_p" 2>/dev/null; then pf_line FAIL "run lock" "another ScriptIX run is active (pid $pf_p)"
  elif [ -d "$LOCKDIR" ]; then pf_line WARN "run lock" "stale lock $LOCKDIR; it is cleared at the next run"
  else pf_line PASS "run lock" "no other run is active"; fi
  if [ -n "$WINDOW" ]; then
    if window_ok; then pf_line PASS "change window" "now $(date +%H:%M) is inside $WINDOW"; else pf_line FAIL "change window" "now $(date +%H:%M) is outside $WINDOW: a modifying run would be refused"; fi
  fi
  pf_x=${EXARG:-$EXDEFAULT}
  if [ -n "$EXARG" ] || [ -f "$pf_x" ]; then
    pf_p=$(exfile_problem "$pf_x")
    if [ -z "$pf_p" ]; then pf_line PASS "exceptions file" "$pf_x ($(grep -v '^[[:space:]]*#' "$pf_x" | grep -c '[^[:space:]]') entries)"; else pf_line FAIL "exceptions file" "$pf_x: $pf_p"; fi
  fi
  for pf_x in $SHIP; do
    case "$pf_x" in
      /*) if [ -d "$pf_x" ] && [ -w "$pf_x" ]; then pf_line PASS "collector" "$pf_x is a writable folder"; else pf_line FAIL "collector" "$pf_x is not a writable folder"; fi ;;
      *) ship_ssh_opts
         pf_e=$(ssh $SHIP_OPTS $SHIP_SSHP "${pf_x%%:*}" true 2>&1 < /dev/null) && pf_line PASS "collector" "${pf_x%%:*} accepts key login" \
           || pf_line FAIL "collector" "${pf_x%%:*}: $(printf '%s' "$pf_e" | tail -n 1) (reports cannot be sent there)" ;;
    esac
  done
  pf_t=''
  for pf_x in tar awk sed df; do have "$pf_x" || pf_t="$pf_t $pf_x"; done
  if [ -z "$pf_t" ]; then pf_line PASS "required tools" "tar awk sed df present"; else pf_line FAIL "required tools" "missing:$pf_t"; fi
  if have logger; then pf_line PASS "audit logging" "syslog (logger) and the audit file"; else pf_line WARN "audit logging" "no logger: only the audit file is written"; fi
  [ "$HOST" != unknown ] && pf_line PASS "host name" "$HOST" || pf_line WARN "host name" "could not be read; --prod needs it"
  if [ "$READONLY" = 1 ]; then pf_line PASS "script type" "checks only: it changes nothing"
  else pf_line PASS "script type" "modifying: snapshot first, rollback mode $ROLLBACK"; fi
  printf '\n'
  if [ "$PF_FAIL" -gt 0 ]; then
    printf 'NOT READY: %s problem(s), %s warning(s). Fix the FAIL lines first.\n' "$PF_FAIL" "$PF_WARN"; exit 3
  fi
  printf 'READY: no problems, %s warning(s).\n' "$PF_WARN"
  printf 'Next: sh %s --dry-run   then   sh %s --prod --ticket CHG0000000\n' "$SX_SELF" "$SX_SELF"
  exit 0
}

# ---- text helpers ------------------------------------------------------------------
redact() {
  if [ "$REDACT" = 1 ]; then
    sed -e 's/\([Pp][Aa][Ss][Ss][Ww][Oo]*[Rr]*[Dd][[:space:]]*[=:][[:space:]]*\)[^[:space:]]*/\1*****/g' \
        -e 's/\([Tt][Oo][Kk][Ee][Nn][[:space:]]*[=:][[:space:]]*\)[^[:space:]]*/\1*****/g' \
        -e 's/\([Ss][Ee][Cc][Rr][Ee][Tt][[:space:]]*[=:][[:space:]]*\)[^[:space:]]*/\1*****/g'
  else
    cat
  fi
}
say() {
  if [ "$REDACT" = 1 ]; then sx_l=$(printf '%s\n' "$1" | redact); else sx_l=$1; fi
  [ "$NOSCREEN" = 1 ] || printf '%s\n' "$sx_l"
  printf '%s\n' "$sx_l" >> "$LOG"
}
csvq() { printf '%s' "$1" | tr '\012\015\011' '   ' | redact | sed -e 's/"/""/g' -e 's/^\([=+@-]\)/'"'"'\1/' | cut -c1-"${2:-300}"; }
short() { printf '%s' "$1" | tr '\012\015\011' '   ' | redact | cut -c1-80; }
now_s() { date '+%H %M %S' | awk '{ print $1 * 3600 + $2 * 60 + $3 }'; }
show_output() {
  [ -s "$1" ] || return 0
  redact < "$1" | awk '{ print "   | " $0 }' >> "$LOG"
  so_n=$(wc -l < "$1" | tr -d ' ')
  so_max=15
  if [ "$VERBOSE" = 1 ]; then so_max=200; fi
  redact < "$1" | awk -v M="$so_max" 'NR <= M { print "   | " $0 }'
  [ "${so_n:-0}" -gt "$so_max" ] && printf '   | ... %s more line(s) in the log\n' "$((so_n - so_max))"
  return 0
}
in_list() { case ",$2," in *",$1,"*) return 0 ;; esac; return 1; }

# ---- process control (portable timeout: AIX has no timeout command) ----------------
# ps_list : "PID PPID" for every process (the ps options differ per OS)
ps_list() {
  case "$OS" in
    *BSD|DragonFly|Darwin) ps -ax -o pid= -o ppid= 2>/dev/null ;;
    HP-UX) UNIX95=1 ps -e -o pid= -o ppid= 2>/dev/null ;;
    *) ps -e -o pid= -o ppid= 2>/dev/null || ps -ef 2>/dev/null | awk '{ print $2, $3 }' ;;
  esac | awk '$1 ~ /^[0-9]+$/ && $2 ~ /^[0-9]+$/ { print $1, $2 }'
}
kill_tree() {
  for kt_c in $(ps_list | awk -v p="$1" '$2 == p { print $1 }'); do
    kill_tree "$kt_c" "$2"
  done
  kill -"$2" "$1" 2>/dev/null
}
# The limit is measured on the wall clock (a loop of "sleep 1" drifts late on a busy server). A clock that
# jumps far from the count of one-second ticks is not trusted: the tick count is used instead, so a
# time change never ends a command early.
watchdog() {
  wd_i=0; wd_t0=$(now_s)
  while :; do
    sleep 1 2>/dev/null || exit 0   # no sleep: no timeout, rather than a false one
    kill -0 "$1" 2>/dev/null || exit 0
    wd_i=$((wd_i + 1))
    wd_e=$wd_i
    wd_n=$(now_s)
    case "$wd_n$wd_t0" in
      ''|*[!0-9]*) ;;
      *) if [ -n "$wd_n" ] && [ -n "$wd_t0" ]; then
           wd_w=$((wd_n - wd_t0)); [ "$wd_w" -lt 0 ] && wd_w=$((wd_w + 86400))
           [ "$wd_w" -ge "$wd_i" ] && [ "$wd_w" -le $((wd_i + 5)) ] && wd_e=$wd_w
         fi ;;
    esac
    [ "$wd_e" -ge "$2" ] && break
  done
  : > "$WORK/timedout"
  kill_tree "$1" TERM
  sleep 2
  kill_tree "$1" KILL
  exit 0
}
# heartbeat PID LIMIT : with --verbose, a proof-of-life line every VB_EVERY seconds while PID runs. Screen only
# (not the log). It shows the time spent, the bytes written so far and the last output line, and says when
# the command has been silent for a while, so a slow command can be told from a stuck one.
heartbeat() {
  hb_prev=-1; hb_quiet=0
  while :; do
    # sleep gets /dev/null so a leftover sleep never holds an ssh session open after the script ends
    sleep "$VB_EVERY" > /dev/null 2>&1 < /dev/null || exit 0   # no sleep: no progress lines, rather than a busy loop
    kill -0 "$1" 2>/dev/null || exit 0
    hb_t=$(now_s); hb_s=$((hb_t - RC_T0)); [ "$hb_s" -lt 0 ] && hb_s=$((hb_s + 86400))
    hb_b=$(wc -c < "$OF" 2>/dev/null | tr -d ' '); hb_b=${hb_b:-0}
    if [ "$hb_b" = "$hb_prev" ]; then hb_quiet=$((hb_quiet + VB_EVERY)); else hb_quiet=0; fi
    hb_prev=$hb_b
    if [ "$2" -gt 0 ]; then hb_lim="limit ${2}s"; else hb_lim="no time limit"; fi
    hb_x="${hb_b} byte(s) of output"
    if [ "$hb_quiet" -ge "$VB_EVERY" ]; then hb_x="no new output for ${hb_quiet}s"; fi
    hb_l=''
    if [ "$hb_b" -gt 0 ]; then
      hb_l=$(tail -1 "$OF" 2>/dev/null | tr '\012\015\011' '   ' | redact | cut -c1-60)
      [ -z "$hb_l" ] || hb_l=" | last: $hb_l"
    fi
    printf '   .. still running: %ss (%s), %s, pid %s%s\n' "$hb_s" "$hb_lim" "$hb_x" "$1" "$hb_l"
  done
}
# vb_start : verbose line before a command runs (screen and log)
vb_start() {
  [ "$VERBOSE" = 1 ] || return 0
  if [ "$tmo" -gt 0 ]; then vs_l="${tmo}s"; else vs_l="none"; fi
  say "   >> started $(date +%H:%M:%S)  shell=$sh_kind  time limit=$vs_l  so far: $NPASS pass, $NFAIL fail, $NSKIP skipped"
  return 0
}
# vb_done : verbose line after it ended (needs t0 from now_s, and rc/TIMEDOUT from run_cmd)
vb_done() {
  [ "$VERBOSE" = 1 ] || return 0
  vd_t=$(now_s); vd_s=$((vd_t - t0)); [ "$vd_s" -lt 0 ] && vd_s=$((vd_s + 86400))
  vd_b=$(wc -c < "$OF" 2>/dev/null | tr -d ' ')
  if [ "$TIMEDOUT" = 1 ]; then
    say "   << stopped: it reached the ${tmo}s time limit and was killed (ran ${vd_s}s), ${vd_b:-0} byte(s) of output"
  else
    say "   << finished in ${vd_s}s, exit code ${rc:--}, ${vd_b:-0} byte(s) of output"
  fi
  return 0
}

# run_cmd SHELL TIMEOUT COMMAND : output in $OF, exit code in $rc, TIMEDOUT=1 on timeout
run_cmd() {
  rm -f "$WORK/timedout"
  if [ "$1" = bash ]; then
    bash -c "$3" > "$OF" 2>&1 < /dev/null &
  else
    ( eval "$3" ) > "$OF" 2>&1 < /dev/null &
  fi
  CPID=$!
  WPID=''
  if [ "$2" -gt 0 ]; then watchdog "$CPID" "$2" > /dev/null 2>&1 & WPID=$!; fi
  HPID=''
  if [ "$VERBOSE" = 1 ] && [ "$INITEM" = 1 ]; then RC_T0=$(now_s); heartbeat "$CPID" "$2" & HPID=$!; fi
  wait "$CPID" 2>/dev/null; rc=$?   # stderr off: the shell would print "Terminated" for a command killed at its time limit
  # -9: ksh-like shells act on TERM only after the watchdog's sleep, one second per command
  if [ -n "$WPID" ]; then kill -9 "$WPID" 2>/dev/null; wait "$WPID" 2>/dev/null; fi
  if [ -n "$HPID" ]; then kill -9 "$HPID" 2>/dev/null; wait "$HPID" 2>/dev/null; fi
  CPID=''; WPID=''; HPID=''
  TIMEDOUT=0
  [ -f "$WORK/timedout" ] && TIMEDOUT=1
  return 0
}

# ---- change tracking: backups + manifest (used by the helpers) ----------------------
man_add() {
  # an ITEM line says which rule made the changes that follow (used by --undo-only)
  [ "$MAN_ID" = "$id" ] || { printf 'ITEM%s%s\n' "$TAB" "$id" >> "$MAN"; MAN_ID=$id; }
  printf '%s\n' "$1" >> "$MAN"
}
# backup_file PATH : keeps the original once per run (mode, owner and times preserved)
backup_file() {
  bf_f=$1
  [ "$DRY" = 1 ] && return 0
  if exists "$bf_f"; then
    grep -F "FILE${TAB}${bf_f}${TAB}" "$MAN" >/dev/null 2>&1 && return 0
    bf_b="$BAK$bf_f"
    mkdir -p "$(dirname "$bf_b")" && cp -p "$bf_f" "$bf_b" || { msg "cannot back up $bf_f, nothing changed"; return 1; }
    man_add "FILE${TAB}${bf_f}${TAB}${bf_b}"
  else
    grep -x -F "NEWFILE${TAB}${bf_f}" "$MAN" >/dev/null 2>&1 || man_add "NEWFILE${TAB}${bf_f}"
  fi
  return 0
}
# replace_file TARGET NEWCONTENT : write in place, keeping inode, owner and mode
replace_file() { cat "$2" > "$1" && rm -f "$2"; }
fmode() {
  ls -ld "$1" 2>/dev/null | awk '{
    s = substr($1, 2, 9); o = ""; sp = 0
    for (i = 0; i < 3; i++) {
      c = substr(s, i * 3 + 1, 3); d = 0
      if (substr(c, 1, 1) == "r") d += 4
      if (substr(c, 2, 1) == "w") d += 2
      x = substr(c, 3, 1)
      if (x == "x" || x == "s" || x == "t") d += 1
      if ((x == "s" || x == "S") && i == 0) sp += 4
      if ((x == "s" || x == "S") && i == 1) sp += 2
      if ((x == "t" || x == "T") && i == 2) sp += 1
      o = o d
    }
    print sp o }'
}
fowner_of() { ls -ld "$1" 2>/dev/null | awk '{ print $3 ":" $4 }'; }

# ============================================================================
# Helpers. Each one: idempotent, backs up before changing, records undo info,
# previews in --dry-run, returns 254 = "not supported on this OS" (SKIPPED).
# ============================================================================

# setcfg FILE KEY VALUE [SEP] : set "KEY<SEP>VALUE" (sshd_config, login.defs, ...)
# Keys match case-insensitively. Lines inside sshd "Match" blocks are left alone;
# a new line goes before the first Match block. sshd_config is tested with sshd -t.
setcfg() {
  sc_f=$1; sc_k=$2; sc_v=$3; sc_sep=${4:- }
  if [ -z "$sc_f" ] || [ -z "$sc_k" ]; then msg "usage: setcfg FILE KEY VALUE [SEP]"; return 2; fi
  sc_new="$WORK/setcfg.new"
  if [ -f "$sc_f" ]; then
    SX_K=$sc_k SX_L="$sc_k$sc_sep$sc_v" awk '
      BEGIN { k = tolower(ENVIRON["SX_K"]); line = ENVIRON["SX_L"]; done = 0; inmatch = 0 }
      {
        t = $0; sub(/^[ \t]+/, "", t)
        if (tolower(substr(t, 1, 6)) == "match " || tolower(substr(t, 1, 6)) == "match\t") {
          if (!done) { print line; done = 1 }
          inmatch = 1
        }
        if (!inmatch && tolower(substr(t, 1, length(k))) == k) {
          nx = substr(t, length(k) + 1, 1)
          if (nx == " " || nx == "\t" || nx == "=" || nx == "") {
            if (!done) { print line; done = 1 }
            next
          }
        }
        print
      }
      END { if (!done) print line }' "$sc_f" > "$sc_new" || return 1
    if cmp -s "$sc_f" "$sc_new"; then rm -f "$sc_new"; msg "already set: $sc_k$sc_sep$sc_v in $sc_f"; return 0; fi
  else
    printf '%s\n' "$sc_k$sc_sep$sc_v" > "$sc_new" || return 1
  fi
  case "$sc_f" in
    */sshd_config)
      # sshd -t reads the host keys, so it only works as root.
      if ! have sshd; then
        msg "note: sshd not found, the new $sc_f was not syntax-checked"
      elif [ "$(id -u 2>/dev/null)" != 0 ]; then
        msg "note: sshd -t needs root, the new $sc_f was not syntax-checked in this preview"
      elif ! sshd -t -f "$sc_new" > "$WORK/sshd_t" 2>&1; then
        if grep -i 'privilege separation' "$WORK/sshd_t" >/dev/null 2>&1; then
          # sshd is not running (no /run/sshd or /var/empty): sshd -t cannot test anything
          msg "note: sshd -t cannot run here ($(cat "$WORK/sshd_t")), the new $sc_f was not syntax-checked"
        else
          msg "sshd -t rejected the new $sc_f, nothing changed:"; cat "$WORK/sshd_t"; rm -f "$sc_new"; return 1
        fi
      else
        # first value wins in sshd: an Include (sshd_config.d) earlier in the file can override this line
        sc_eff=$(sshd -T -f "$sc_new" 2>/dev/null | SX_K=$sc_k awk 'tolower($1) == tolower(ENVIRON["SX_K"]) { $1 = ""; sub(/^ /, ""); print; exit }')
        if [ -n "$sc_eff" ] && [ "$(printf '%s' "$sc_eff" | tr 'A-Z' 'a-z')" != "$(printf '%s' "$sc_v" | tr 'A-Z' 'a-z')" ]; then
          msg "WARNING: sshd will still use '$sc_k $sc_eff': an earlier line or an Include file (sshd_config.d) sets it first."
        fi
      fi ;;
  esac
  if [ "$DRY" = 1 ]; then
    if [ -f "$sc_f" ]; then msg "WOULD change $sc_f:"; if have diff; then diff "$sc_f" "$sc_new"; else msg "(no diff tool; new content:)"; cat "$sc_new"; fi; else msg "WOULD create $sc_f with: $sc_k$sc_sep$sc_v"; fi
    rm -f "$sc_new"; return 0
  fi
  backup_file "$sc_f" || { rm -f "$sc_new"; return 1; }
  replace_file "$sc_f" "$sc_new" || return 1
  msg "changed $sc_f: $sc_k$sc_sep$sc_v"
  case "$sc_f" in */sshd_config) msg "note: reload sshd for this to take effect (keep a second session open)" ;; esac
  return 0
}

# sysctl_set KEY VALUE : apply now and persist it
#   Linux: /etc/sysctl.d/99-scriptix.conf   BSD: /etc/sysctl.conf   (AIX: use aix_no)
sysctl_set() {
  ss_k=$1; ss_v=$2
  if [ -z "$ss_k" ] || [ -z "$ss_v" ]; then msg "usage: sysctl_set KEY VALUE"; return 2; fi
  if [ "$OS" = Linux ]; then
    ss_conf=/etc/sysctl.d/99-scriptix.conf; ss_line="$ss_k = $ss_v"
  elif is_bsd; then
    ss_conf=/etc/sysctl.conf; ss_line="$ss_k=$ss_v"
  else
    msg "sysctl_set supports Linux and BSD (this is $OS; on AIX use aix_no)"; return 254
  fi
  ss_live=$(sysctl -n "$ss_k" 2>/dev/null | tr '\011' ' ' | tr -s ' ')
  ss_want=$(printf '%s' "$ss_v" | tr '\011' ' ' | tr -s ' ')
  if [ "$ss_live" = "$ss_want" ] && grep -x -F "$ss_line" "$ss_conf" >/dev/null 2>&1; then
    msg "already set: $ss_line"; return 0
  fi
  if [ "$DRY" = 1 ]; then msg "WOULD set $ss_k from '$ss_live' to '$ss_v' and persist it in $ss_conf"; return 0; fi
  mkdir -p "$(dirname "$ss_conf")" || return 1
  backup_file "$ss_conf" || return 1
  { grep -v "^[[:space:]]*$ss_k[[:space:]]*=" "$ss_conf" 2>/dev/null; printf '%s\n' "$ss_line"; } > "$WORK/sysctl.new" || return 1
  replace_file "$ss_conf" "$WORK/sysctl.new" || return 1
  man_add "SYSCTL${TAB}${ss_k}${TAB}${ss_live}"
  if [ "$OS" = Linux ]; then sysctl -w "$ss_k=$ss_v" >/dev/null; else sysctl "$ss_k=$ss_v" >/dev/null; fi ||
    { msg "setting $ss_k=$ss_v live failed (it is persisted for the next boot)"; return 1; }
  msg "set $ss_line (was '$ss_live')"
}

# fperm MODE FILE : set an octal mode (e.g. 0600)
fperm() {
  fp_m=$1; fp_f=$2
  case "$fp_m" in [0-7][0-7][0-7]) fp_m="0$fp_m" ;; [0-7][0-7][0-7][0-7]) ;; *) msg "fperm needs an octal mode like 0600"; return 2 ;; esac
  exists "$fp_f" || { msg "not found: $fp_f"; return 1; }
  fp_cur=$(fmode "$fp_f")
  [ "$fp_cur" = "$fp_m" ] && { msg "already $fp_m: $fp_f"; return 0; }
  [ "$DRY" = 1 ] && { msg "WOULD chmod $fp_f from $fp_cur to $fp_m"; return 0; }
  man_add "MODE${TAB}${fp_f}${TAB}${fp_cur}"
  chmod "$fp_m" "$fp_f" || return 1
  msg "chmod $fp_f: $fp_cur -> $fp_m"
}

# fowner OWNER[:GROUP] FILE
fowner() {
  fo_o=$1; fo_f=$2
  exists "$fo_f" || { msg "not found: $fo_f"; return 1; }
  fo_cur=$(fowner_of "$fo_f")
  case "$fo_o" in *:*) fo_cmp=$fo_cur ;; *) fo_cmp=${fo_cur%%:*} ;; esac
  [ "$fo_cmp" = "$fo_o" ] && { msg "already owned by $fo_o: $fo_f"; return 0; }
  [ "$DRY" = 1 ] && { msg "WOULD chown $fo_f from $fo_cur to $fo_o"; return 0; }
  man_add "OWNER${TAB}${fo_f}${TAB}${fo_cur}"
  chown "$fo_o" "$fo_f" || return 1
  msg "chown $fo_f: $fo_cur -> $fo_o"
}

# line_add FILE LINE : make sure an exact line is present
line_add() {
  la_f=$1; la_l=$2
  grep -x -F -e "$la_l" "$la_f" >/dev/null 2>&1 && { msg "already present in $la_f"; return 0; }
  [ "$DRY" = 1 ] && { msg "WOULD add to $la_f: $la_l"; return 0; }
  mkdir -p "$(dirname "$la_f")" || return 1
  backup_file "$la_f" || return 1
  printf '%s\n' "$la_l" >> "$la_f" || return 1
  msg "added to $la_f: $la_l"
}

# line_del FILE ERE : remove the lines that match an extended regex
line_del() {
  ld_f=$1; ld_re=$2
  [ -f "$ld_f" ] || { msg "not found: $ld_f (nothing to do)"; return 0; }
  grep -E -e "$ld_re" "$ld_f" >/dev/null 2>&1 || { msg "no matching lines in $ld_f"; return 0; }
  if [ "$DRY" = 1 ]; then msg "WOULD remove from $ld_f:"; grep -n -E -e "$ld_re" "$ld_f"; return 0; fi
  backup_file "$ld_f" || return 1
  grep -v -E -e "$ld_re" "$ld_f" > "$WORK/linedel.new"
  replace_file "$ld_f" "$WORK/linedel.new" || return 1
  msg "removed matching lines from $ld_f"
}

# svc_disable NAME : stop and disable a service (systemd / SysV on Linux, SRC + rc.tcpip on AIX)
svc_disable() {
  sv_n=$1
  [ -n "$sv_n" ] || { msg "usage: svc_disable SERVICE"; return 2; }
  case "$OS" in
    Linux)
      if have systemctl; then
        systemctl cat "$sv_n" >/dev/null 2>&1 || { msg "not installed: $sv_n (nothing to do)"; return 0; }
        sv_en=$(systemctl is-enabled "$sv_n" 2>/dev/null); sv_ac=$(systemctl is-active "$sv_n" 2>/dev/null)
        sv_need=0
        case "$sv_en" in enabled|enabled-runtime) sv_need=1 ;; esac
        [ "$sv_ac" = active ] && sv_need=1
        [ "$sv_need" = 0 ] && { msg "already off: $sv_n ($sv_en, $sv_ac)"; return 0; }
        [ "$DRY" = 1 ] && { msg "WOULD disable and stop $sv_n (now $sv_en, $sv_ac)"; return 0; }
        man_add "SVC${TAB}${sv_n}${TAB}systemd/${sv_en}/${sv_ac}"
        systemctl disable "$sv_n" || return 1
        systemctl stop "$sv_n" || return 1
        msg "disabled and stopped $sv_n (was $sv_en, $sv_ac)"
      elif have chkconfig; then
        chkconfig --list "$sv_n" >/dev/null 2>&1 || { msg "not installed: $sv_n (nothing to do)"; return 0; }
        chkconfig --list "$sv_n" 2>/dev/null | grep ':on' >/dev/null || { msg "already off: $sv_n"; return 0; }
        [ "$DRY" = 1 ] && { msg "WOULD chkconfig $sv_n off and stop it"; return 0; }
        man_add "SVC${TAB}${sv_n}${TAB}sysv/on/unknown"
        chkconfig "$sv_n" off || return 1
        service "$sv_n" stop >/dev/null 2>&1
        msg "disabled $sv_n"
      else
        msg "no systemctl or chkconfig found"; return 254
      fi ;;
    AIX)
      # Subsystem names are used in SRC and startup-file matching. Keep them
      # conservative so no value can become an awk expression or command.
      case "$sv_n" in ''|*[!A-Za-z0-9_.-]*) msg "invalid AIX SRC subsystem name: $sv_n"; return 2 ;; esac
      have lssrc || { msg "SRC inspection is unavailable: lssrc is missing"; return 254; }
      have stopsrc || { msg "SRC stop is unavailable: stopsrc is missing"; return 254; }
      lssrc -s "$sv_n" >/dev/null 2>&1 || { msg "no SRC subsystem named $sv_n (nothing to do)"; return 0; }
      sv_ac=$(lssrc -s "$sv_n" 2>/dev/null | awk 'NR > 1 { print $NF; exit }')
      [ -n "$sv_ac" ] || { msg "cannot determine SRC state for $sv_n"; return 1; }

      # Find only direct inittab startsrc entries for this exact subsystem.
      # IBM documents rmitab/mkitab as the supported inittab management tools.
      sv_itab="$WORK/aix.inittab.matches"
      : > "$sv_itab"
      if have lsitab && lsitab -a > "$WORK/aix.inittab.all" 2>/dev/null; then
        awk -F: -v n="$sv_n" '
          NF >= 4 {
            cmd = $4
            for (i = 5; i <= NF; i++) cmd = cmd ":" $i
            gsub(/["\047]/, "", cmd)
            count = split(cmd, a, /[ \t]+/)
            for (j = 1; j <= count; j++) {
              base = a[j]; sub(/^.*\//, "", base)
              if (base == "startsrc" && a[j+1] == "-s" && a[j+2] == n) {
                print $0
                break
              }
            }
          }' "$WORK/aix.inittab.all" > "$sv_itab" || return 1
      fi
      sv_itab_count=$(wc -l < "$sv_itab" | tr -d ' ')

      # /etc/rc.tcpip is a common AIX boot source. Comment only a start line
      # whose executable basename exactly matches this SRC subsystem.
      sv_rc=0
      if [ -f /etc/rc.tcpip ]; then
        awk -v n="$sv_n" '
          {
            line = $0
            t = line
            sub(/^[ \t]*/, "", t)
            if (t !~ /^#/ && t ~ /^start[ \t]+/) {
              sub(/^start[ \t]+/, "", t)
              gsub(/["\047]/, "", t)
              split(t, a, /[ \t]+/)
              base = a[1]
              sub(/^.*\//, "", base)
              if (base == n) {
                print "# SCRIPTIX_DISABLED " line
                found++
                next
              }
            }
            print line
          }
          END { if (found == 0) exit 3 }' /etc/rc.tcpip > "$WORK/rctcpip.new"
        if [ $? -eq 0 ] && grep '^# SCRIPTIX_DISABLED ' "$WORK/rctcpip.new" >/dev/null 2>&1; then sv_rc=1; fi
      fi

      if [ "$sv_ac" != active ] && [ "$sv_itab_count" = 0 ] && [ "$sv_rc" = 0 ]; then
        msg "no active process or recognized persistent startup entry for $sv_n"
        return 0
      fi
      if [ "$sv_itab_count" = 0 ] && [ "$sv_rc" = 0 ] && [ "$sv_ac" = active ]; then
        msg "cannot safely disable startup for $sv_n: no direct inittab startsrc entry or matching /etc/rc.tcpip start line was found"
        return 254
      fi
      if [ "$sv_itab_count" -gt 0 ]; then
        have rmitab || { msg "cannot edit inittab: rmitab is missing"; return 254; }
        have mkitab || { msg "cannot safely restore inittab: mkitab is missing"; return 254; }
      fi
      [ "$DRY" = 1 ] && {
        msg "WOULD stop $sv_n (now $sv_ac); remove $sv_itab_count direct inittab startsrc entr(y/ies)"
        [ "$sv_rc" = 1 ] && msg "WOULD disable its matching /etc/rc.tcpip start line"
        return 0
      }

      # Record the original service state first; undo restores startup records
      # before it restores the service's runtime state.
      man_add "SVC${TAB}${sv_n}${TAB}aix/${sv_ac}"

      while IFS= read -r sv_line; do
        [ -n "$sv_line" ] || continue
        sv_id=${sv_line%%:*}
        sv_rest=${sv_line#*:}
        case "$sv_id" in ''|*[!A-Za-z0-9_.-]*) msg "refusing unsafe inittab identifier: $sv_id"; return 1 ;; esac
        [ ${#sv_id} -le 14 ] || { msg "refusing overlength inittab identifier: $sv_id"; return 1; }
        man_add "AIXITAB${TAB}${sv_id}${TAB}${sv_rest}"
        rmitab "$sv_id" || { msg "could not remove inittab entry $sv_id"; return 1; }
      done < "$sv_itab"

      if [ "$sv_rc" = 1 ]; then
        backup_file /etc/rc.tcpip || return 1
        replace_file /etc/rc.tcpip "$WORK/rctcpip.new" || return 1
      else
        rm -f "$WORK/rctcpip.new"
      fi
      if [ "$sv_ac" = active ]; then stopsrc -s "$sv_n" || return 1; fi
      msg "stopped $sv_n and disabled its recognized AIX startup entr(y/ies)" ;;
    SunOS)
      have svcs || { msg "no svcs (SMF) found"; return 254; }
      sv_st=$(svcs -H -o state "$sv_n" 2>/dev/null)
      [ -n "$sv_st" ] || { msg "no SMF service named $sv_n (nothing to do)"; return 0; }
      [ "$sv_st" = disabled ] && { msg "already off: $sv_n"; return 0; }
      [ "$DRY" = 1 ] && { msg "WOULD svcadm disable $sv_n (now $sv_st)"; return 0; }
      man_add "SVC${TAB}${sv_n}${TAB}smf/${sv_st}/x"
      svcadm disable "$sv_n" || return 1
      msg "disabled $sv_n (was $sv_st)" ;;
    FreeBSD|DragonFly)
      have sysrc || { msg "no sysrc found"; return 254; }
      service "$sv_n" enabled >/dev/null 2>&1 && sv_en=1 || sv_en=0
      service "$sv_n" onestatus >/dev/null 2>&1 && sv_ac=1 || sv_ac=0
      if [ "$sv_en" = 0 ] && [ "$sv_ac" = 0 ]; then msg "already off: $sv_n"; return 0; fi
      [ "$DRY" = 1 ] && { msg "WOULD set ${sv_n}_enable=NO and stop $sv_n"; return 0; }
      backup_file /etc/rc.conf || return 1
      man_add "SVC${TAB}${sv_n}${TAB}bsd/${sv_en}/${sv_ac}"
      sysrc "${sv_n}_enable=NO" >/dev/null || return 1
      [ "$sv_ac" = 1 ] && { service "$sv_n" onestop || return 1; }
      msg "disabled and stopped $sv_n" ;;
    OpenBSD)
      have rcctl || { msg "no rcctl found"; return 254; }
      rcctl get "$sv_n" status >/dev/null 2>&1 && sv_en=1 || sv_en=0
      rcctl check "$sv_n" >/dev/null 2>&1 && sv_ac=1 || sv_ac=0
      if [ "$sv_en" = 0 ] && [ "$sv_ac" = 0 ]; then msg "already off: $sv_n"; return 0; fi
      [ "$DRY" = 1 ] && { msg "WOULD rcctl disable and stop $sv_n"; return 0; }
      man_add "SVC${TAB}${sv_n}${TAB}rcctl/${sv_en}/${sv_ac}"
      rcctl disable "$sv_n" || return 1
      [ "$sv_ac" = 1 ] && { rcctl stop "$sv_n" || return 1; }
      msg "disabled and stopped $sv_n" ;;
    *) msg "svc_disable supports Linux, AIX, Solaris, FreeBSD and OpenBSD (this is $OS)"; return 254 ;;
  esac
}

# aix_no OPTION VALUE : AIX network tunable, now and after reboot (no -p -o)
aix_no() {
  [ "$OS" = AIX ] || { msg "aix_no supports AIX only (this is $OS)"; return 254; }
  [ $# -eq 2 ] || { msg "usage: aix_no OPTION VALUE"; return 2; }
  have no || { msg "AIX network tuning is unavailable: no command is missing"; return 254; }
  an_cur=$(no -o "$1" 2>/dev/null | awk -F= '{ gsub(/[ \t]/, "", $2); print $2 }')
  [ -n "$an_cur" ] || { msg "no such network option: $1"; return 1; }
  [ "$an_cur" = "$2" ] && { msg "already set: $1 = $2"; return 0; }
  [ "$DRY" = 1 ] && { msg "WOULD set network option $1 from '$an_cur' to '$2' (no -p)"; return 0; }
  man_add "AIXNO${TAB}${1}${TAB}${an_cur}"
  no -p -o "$1=$2" >/dev/null || return 1
  msg "set $1 = $2 (was '$an_cur')"
}

# aix_chsec FILE STANZA ATTR VALUE : e.g. aix_chsec /etc/security/user default minlen 8
aix_chsec() {
  [ "$OS" = AIX ] || { msg "aix_chsec supports AIX only (this is $OS)"; return 254; }
  [ $# -eq 4 ] || { msg "usage: aix_chsec FILE STANZA ATTR VALUE"; return 2; }
  have lssec && have chsec || { msg "AIX security stanza editing is unavailable: lssec/chsec is missing"; return 254; }
  ac_cur=$(lssec -f "$1" -s "$2" -a "$3" 2>/dev/null | sed 's/^[^=]*=//')
  [ "$ac_cur" = "$4" ] && { msg "already set: [$2] $3=$4 in $1"; return 0; }
  [ "$DRY" = 1 ] && { msg "WOULD set [$2] $3 in $1 from '$ac_cur' to '$4'"; return 0; }
  backup_file "$1" || return 1
  chsec -f "$1" -s "$2" -a "$3=$4" || return 1
  msg "set [$2] $3=$4 in $1 (was '$ac_cur')"
}

# aix_chuser ATTR=VALUE USER : e.g. aix_chuser rlogin=false root
aix_chuser() {
  [ "$OS" = AIX ] || { msg "aix_chuser supports AIX only (this is $OS)"; return 254; }
  [ $# -eq 2 ] || { msg "usage: aix_chuser ATTR=VALUE USER"; return 2; }
  have lsuser && have chuser || { msg "AIX user editing is unavailable: lsuser/chuser is missing"; return 254; }
  au_a=${1%%=*}; au_v=${1#*=}
  au_cur=$(lsuser -a "$au_a" "$2" 2>/dev/null | sed 's/^[^=]*=//')
  [ "$au_cur" = "$au_v" ] && { msg "already set: $2 $au_a=$au_v"; return 0; }
  [ "$DRY" = 1 ] && { msg "WOULD set $2 $au_a from '$au_cur' to '$au_v'"; return 0; }
  man_add "USERATTR${TAB}${2}${TAB}${au_a}=${au_cur}"
  chuser "$1" "$2" || return 1
  msg "set $2 $au_a=$au_v (was '$au_cur')"
}

# oval ID : evaluates the compiled OVAL check of the current item (see oval.awk)
oval() {
  [ -f "$WORK/ir/$id" ] || { msg "the compiled check of $id is not in this script"; return 252; }
  awk -v W="$WORK" -v SYS="$OS" -v PIDTAG=$$ -f "$WORK/oval.awk" "$WORK/ir/$id"
}

# ============================================================================
# Running items
# ============================================================================
# record RESULT DETAIL : counts, history line, CSV row, screen line
record() {
  case "$1" in
    PASS) NPASS=$((NPASS + 1)) ;;
    FAIL) NFAIL=$((NFAIL + 1)) ;;
    *) NSKIP=$((NSKIP + 1)) ;;
  esac
  if [ "$2" != FILTERED ]; then
    case "$1" in
      PASS) say "   -> PASS" ;;
      FAIL) if [ "$2" = TIMEOUT ]; then say "   -> FAIL (timed out after ${tmo}s)"; else say "   -> FAIL (rc=${rc:--}${2:+, $2})"; fi ;;
      *) say "   -> SKIPPED ($2)" ;;
    esac
  fi
  printf '%-5s %-9s %-8s %-15s %-4s %s\n' "$N" "$tm" "$1" "${2:--}" "${rc:--}" "$(short "$cmd")" >> "$HTMP"
  rc_out=''
  [ -s "$OF" ] && [ "$1" != SKIPPED ] && rc_out=$(dd if="$OF" bs=600 count=1 2>/dev/null)
  printf '"%s","%s","%s","%s","%s","%s","%s","%s","%s","%s","%s","%s","%s","%s","%s","%s","%s"\n' \
    "$SX_SCHEMA" "$N" "$(csvq "$id")" "$(csvq "$title")" "$sev" "$tm" "$1" "$2" "${rc:--}" "$dur" \
    "$(csvq "$cmd")" "$(csvq "$expected")" "$(csvq "$rc_out" 200)" "$mode" "$ros" "$tmo_raw" "$sh_kind" >> "$CSV"
  INITEM=0
  dbg "item $N $id -> $1 ${2:--} rc=${rc:--} ${dur}s"
  # The default rollback policy is fail-fast: do not allow later changes to
  # continue after the first failed command while a rollback is pending.
  [ "$1" = FAIL ] && { [ "$STOP" = 1 ] || { [ "$READONLY" = 0 ] && [ "$ROLLBACK" = fail ]; }; } && STOPPED=1
  return 0
}

# run_item ID TITLE SEVERITY OS MODE EXPECTED TIMEOUT FLAGS COMMAND
#   FLAGS: h = command is a plain helper call (safe to preview in --dry-run), b = needs bash,
#          o = OVAL check, s = SCE check script, m = check by hand
run_item() {
  if [ "$ACTION" = list ]; then printf '%-28s %-6s %-6s %s\n' "$1" "$4" "$3" "$2"; return 0; fi
  [ "$INTERRUPTED" = 1 ] && return 0
  id=$1; title=$2; sev=$3; ros=$4; mode=$5; expected=$6; tmo=$7; flags=$8; cmd=$9; tmo_raw=$7
  case "$tmo" in ''|*[!0-9]*|0) tmo=$TIMEOUT ;; esac
  N=$((N + 1)); tm=$(date +%H:%M:%S); rc=''; dur=0; INITEM=1
  sh_kind=sh; case "$flags" in *b*) sh_kind=bash ;; esac
  : > "$OF"
  if [ -n "$ONLY" ] && ! in_list "$id" "$ONLY"; then record SKIPPED FILTERED; return 0; fi
  if [ -n "$SKIP" ] && in_list "$id" "$SKIP"; then record SKIPPED FILTERED; return 0; fi
  say ""
  say "=== [$N/$SX_TOTAL] $id  $title"
  say "\$ $cmd"
  if [ "$STOPPED" = 1 ]; then record SKIPPED STOPPED; return 0; fi
  if ! os_match "$ros"; then record SKIPPED OTHER-OS; return 0; fi
  if { [ "$AIXSTRICT" = 1 ] || [ "$MAXCOMPAT" = 1 ]; } && [ "$sh_kind" = bash ]; then record SKIPPED MAX-COMPAT-REQUIRES-POSIX-SH; return 0; fi
  if [ "$sh_kind" = bash ] && ! have bash; then record SKIPPED NEEDS-BASH; return 0; fi
  if [ -n "$EXFILE" ] && exception_check "$id"; then
    case "$EX_STATE" in
      active)
        say "   exception: accepted by $EX_OWNER until $EX_UNTIL (ticket ${EX_TICKET:--}): $EX_REASON"
        NEXC=$((NEXC + 1)); audit "exception_applied id=$id until=$EX_UNTIL owner=$EX_OWNER"
        record SKIPPED EXCEPTION; return 0 ;;
      *)
        say "   WARNING: the exception for this rule expired on $EX_UNTIL. The rule runs normally."
        NEXCEXP=$((NEXCEXP + 1)); audit "exception_expired id=$id until=$EX_UNTIL" ;;
    esac
  fi
  case "$flags" in
    *m*)
      [ "$DRY" = 0 ] && [ -f "$WORK/ir/$id" ] && { run_cmd sh "$tmo" oval; [ "$rc" = 250 ] && { record SKIPPED NOT-APPLICABLE; return 0; }; : > "$OF"; }
      rc=''; record SKIPPED MANUAL; return 0 ;;
  esac
  if [ "$DRY" = 1 ]; then
    case "$flags" in
      *h*)
        vb_start; t0=$(now_s)
        run_cmd sh "$tmo" "$cmd"; vb_done; show_output "$OF"
        if [ "$rc" = 254 ]; then record SKIPPED UNSUPPORTED
        elif [ "$rc" = 0 ]; then record SKIPPED DRY-RUN
        else record SKIPPED PREVIEW-FAILED; fi
        return 0 ;;
    esac
    record SKIPPED DRY-RUN; return 0
  fi
  vb_start
  t0=$(now_s)
  run_cmd "$sh_kind" "$tmo" "$cmd"
  t1=$(now_s); dur=$((t1 - t0)); [ "$dur" -lt 0 ] && dur=$((dur + 86400))
  vb_done
  show_output "$OF"
  case "$flags" in
    *[os]*)
      if [ "$TIMEDOUT" = 1 ]; then record SKIPPED TIMEOUT; return 0; fi
      case "$rc" in
        0|101|109) record PASS '' ;;
        1|102) record FAIL '' ;;
        250|105) record SKIPPED NOT-APPLICABLE ;;
        251|106|107) record SKIPPED NOT-CHECKED ;;
        253|104) record SKIPPED UNKNOWN ;;
        108) record SKIPPED INFORMATIONAL ;;
        *) record SKIPPED ERROR ;;
      esac
      return 0 ;;
  esac
  if [ "$TIMEDOUT" = 1 ]; then record FAIL TIMEOUT; return 0; fi
  case "$flags" in *h*) [ "$rc" = 254 ] && { record SKIPPED UNSUPPORTED; return 0; } ;; esac
  ok=0
  case "$mode" in
    rc0) [ "$rc" -eq 0 ] && ok=1 ;;
    rc) [ "$rc" = "$expected" ] && ok=1 ;;
    equals) [ "$(cat "$OF")" = "$expected" ] && ok=1 ;;
    contains) grep -F -e "$expected" "$OF" >/dev/null 2>&1 && ok=1 ;;
    notcontains) grep -F -e "$expected" "$OF" >/dev/null 2>&1 || ok=1 ;;
    regex) grep -E -e "$expected" "$OF" >/dev/null 2>&1 && ok=1 ;;
    atleast) v=$(cat "$OF"); [ "$v" -ge "$expected" ] 2>/dev/null && ok=1 ;;
    atmost) v=$(cat "$OF"); [ "$v" -le "$expected" ] 2>/dev/null && ok=1 ;;
  esac
  if [ "$ok" = 1 ]; then record PASS ''; else record FAIL ''; fi
}

finish() {
  [ "$FINISHED" = 1 ] && return 0
  FINISHED=1
  fi_state=COMPLETE
  [ "$STOPPED" = 1 ] && fi_state="STOPPED AT FIRST FAILURE"
  [ "$INTERRUPTED" = 1 ] && fi_state=INTERRUPTED
  if [ "$ROLLED" = 1 ]; then
    if [ "$ROLLBAD" -eq 0 ]; then fi_state="$fi_state, then ROLLED BACK (the changes were put back)"; else fi_state="$fi_state, then ROLLBACK INCOMPLETE"; fi
  fi
  [ "$DRY" = 1 ] && fi_state="$fi_state (DRY RUN, nothing changed)"
  fi_ran=$((NPASS + NFAIL)); fi_rate=0
  [ "$fi_ran" -gt 0 ] && fi_rate=$((NPASS * 100 / fi_ran))
  {
    printf 'ScriptIX %s  %s script  host %s (%s)  %s\n' "$SX_VERSION" "$SX_KIND" "$HOST" "$OS" "$STAMP"
    printf 'Run state      : %s\n' "$fi_state"
    [ -z "$TICKET" ] || printf 'Change ticket  : %s\n' "$TICKET"
    [ -z "$EXFILE" ] || printf 'Exceptions     : %s applied, %s expired (%s)\n' "$NEXC" "$NEXCEXP" "$EXFILE"
    printf 'Operator       : %s (effective user %s)\n\n' "$SX_OPER" "$SX_EFF"
    printf 'COMMAND HISTORY\n'
    printf '%-5s %-9s %-8s %-15s %-4s %s\n' '#' TIME RESULT DETAIL RC COMMAND
    cat "$HTMP" 2>/dev/null
    printf '\nSUMMARY\n'
    printf 'Planned        : %s\n' "$SX_TOTAL"
    printf 'Recorded       : %s\n' "$N"
    printf 'Passed         : %s\n' "$NPASS"
    printf 'Failed         : %s\n' "$NFAIL"
    printf 'Skipped        : %s\n' "$NSKIP"
    printf 'Pass rate      : %s%% (of the commands that ran)\n' "$fi_rate"
    if [ "$NFAIL" -gt 0 ]; then
      printf '\nFAILED COMMANDS\n'
      awk '$3 == "FAIL"' "$HTMP" 2>/dev/null
    fi
  } > "$HIST"
  printf '\n'; cat "$HIST"; printf '\n' >> "$LOG"; cat "$HIST" >> "$LOG"
  write_summary "$fi_state"
  audit "finished state=\"$fi_state\" passed=$NPASS failed=$NFAIL skipped=$NSKIP exit=$(final_rc)"
  if [ -s "$MAN" ]; then
    fi_ch=$(grep -v '^ITEM' "$MAN" | wc -l | tr -d ' ')
    say ""
    say "Changes recorded: $fi_ch (backups in $BAK)"
    say "To undo them:     sh $SX_SELF --undo $MAN"
    say "Only some rules:  sh $SX_SELF --undo $MAN --undo-only ID[,ID]   (add --dry-run to preview)"
  else
    rm -f "$MAN"
  fi
  if [ "$SNAPDONE" = 1 ]; then
    say "Config snapshot:  $SNAP"
    say "To put every file back: sh $SX_SELF --restore-snapshot $SNAP   (add --dry-run to preview)"
  fi
  say ""
  say "Done: $NPASS passed, $NFAIL failed, $NSKIP skipped. Files are in $OUT/"
  say "Audit trail: $AUDITF   Summary for automation: $SUMMARY"
  ship_results
  collect_results
}

# on_exit : the exit trap. A run that stops without writing its report is a bug or a crash:
# say so, in the log and the audit trail, with the step it was in.
on_exit() {
  sx_rc=$?
  if [ "$SX_STARTED" = 1 ] && [ "$FINISHED" = 0 ] && [ -d "$OUT" ]; then
    printf '\n!!! ScriptIX stopped before it wrote its report (exit %s, last step: %s).\n!!! Details: %s\n' "$sx_rc" "$SX_STEP" "$LOG" >&2
    printf '!!! ScriptIX stopped before it wrote its report (exit %s, last step: %s).\n' "$sx_rc" "$SX_STEP" >> "$LOG" 2>/dev/null
    audit "aborted exit=$sx_rc step=\"$SX_STEP\""
    collect_results   # a run that stopped early is the evidence that matters most: send what exists
    dbg "aborted exit=$sx_rc step=$SX_STEP N=$N pass=$NPASS fail=$NFAIL skip=$NSKIP"
  fi
  cleanup
}

cleanup() {
  rm -rf "$WORK" 2>/dev/null
  [ "$LOCKED" = 1 ] && rm -rf "$LOCKDIR" 2>/dev/null
  LOCKED=0
}

on_signal() {
  trap '' INT TERM HUP
  INTERRUPTED=1
  [ -n "$CPID" ] && kill_tree "$CPID" TERM
  [ -n "$WPID" ] && kill -9 "$WPID" 2>/dev/null
  [ -n "$HPID" ] && kill -9 "$HPID" 2>/dev/null
  say ""
  say "!!! Interrupted. Writing the partial results..."
  [ "$INITEM" = 1 ] && record FAIL INTERRUPTED
  if [ "$ROLLBACK" = fail ] && [ "$SNAPDONE" = 1 ] && [ "$DRY" = 0 ] && [ "$ROLLED" = 0 ]; then
    NOSCREEN=1   # the terminal may be gone
    auto_rollback "the run was interrupted (rollback mode: fail)"
    NOSCREEN=0
  fi
  finish
  cleanup
  trap - 0   # some shells (mksh) let the exit trap overwrite the exit code
  exit 4
}

lock_dir() {
  if [ -d /var/run ] && [ -w /var/run ]; then LOCKDIR=/var/run/scriptix.lock; else LOCKDIR=/tmp/scriptix.lock; fi
}
take_lock() {
  lock_dir
  if mkdir "$LOCKDIR" 2>/dev/null; then msg $$ > "$LOCKDIR/pid"; LOCKED=1; return 0; fi
  lk_pid=$(cat "$LOCKDIR/pid" 2>/dev/null)
  [ -n "$lk_pid" ] || { sleep 1; lk_pid=$(cat "$LOCKDIR/pid" 2>/dev/null); }
  if [ -n "$lk_pid" ] && kill -0 "$lk_pid" 2>/dev/null; then
    err "Another ScriptIX run is active on this host (pid $lk_pid, lock $LOCKDIR)."; return 1
  fi
  rm -rf "$LOCKDIR"
  mkdir "$LOCKDIR" 2>/dev/null || { err "Cannot take the lock $LOCKDIR."; return 1; }
  msg $$ > "$LOCKDIR/pid"; LOCKED=1
  return 0
}

need_root() {
  if [ "$(id -u 2>/dev/null)" != 0 ]; then err "$1"; exit 3; fi
}

confirm() {
  printf '%s [y/N] ' "$1"
  read sx_ans || sx_ans=''
  case "$sx_ans" in y|Y|yes|YES|Yes) return 0 ;; esac
  return 1
}

# confirm_twice : recovery opt-outs need two exact uppercase YES entries on the target.
# -y/--yes never answers this prompt. A missing TTY always keeps protection enabled.
confirm_twice() {
  ct_title=$1
  ct_warning=$2
  ct_no_tty=${3:-"No interactive terminal is available. $ct_title remains enabled."}
  # Probe the controlling terminal in a subshell. Do not use `exec 9<>/dev/tty`:
  # some legacy shells terminate when an exec redirection fails in noninteractive mode.
  ( : </dev/tty ) 2>/dev/null || { err "$ct_no_tty"; return 1; }
  printf '\n!!! EXTREMELY DANGEROUS: %s !!!\n' "$ct_title" > /dev/tty 2>/dev/null
  printf '%s\n' "$ct_warning" > /dev/tty 2>/dev/null
  printf 'Type exact YES (confirmation 1 of 2): ' > /dev/tty 2>/dev/null
  IFS= read -r ct_first < /dev/tty || ct_first=''
  if [ "$ct_first" != YES ]; then
    printf 'Confirmation did not match. Protection remains enabled.\n' > /dev/tty 2>/dev/null
    return 1
  fi
  printf 'Type exact YES again (confirmation 2 of 2): ' > /dev/tty 2>/dev/null
  IFS= read -r ct_second < /dev/tty || ct_second=''
  if [ "$ct_second" != YES ]; then
    err "Second confirmation did not match. Protection remains enabled."
    return 1
  fi
  return 0
}

confirm_recovery_optouts() {
  # Read-only and preview runs do not change the system, so there is nothing to opt out of.
  [ "$DRY" = 0 ] && [ "$READONLY" = 0 ] || return 0
  case "$ACTION" in run|undo|restore) ;; *) return 0 ;; esac

  # SNAPSHOT is always on for a modifying operation, irrespective of old scripts,
  # GUI checkbox state or baked settings. Only --no-snapshot plus two YES entries
  # can disable it for this one run.
  SNAPSHOT=1
  if [ "$NOSNAP" = 1 ]; then
    if confirm_twice "DISABLE THE PRE-CHANGE CONFIGURATION SNAPSHOT" \
      "This removes ScriptIX's configuration-file recovery point. If this operation damages configuration, files may not be recoverable. -y does not bypass these prompts." \
      "No interactive terminal is available. The mandatory configuration snapshot will remain enabled."; then
      SNAPSHOT=0
      msg "WARNING OVERRIDE ACCEPTED: pre-change configuration snapshot disabled for this run."
    else
      SNAPSHOT=1
      msg "Keeping the mandatory pre-change configuration snapshot."
    fi
  fi

  # Automatic rollback is also enabled by default. An old generated setting of
  # 'off' is treated as a request and cannot silently disable recovery.
  if [ "$ACTION" = run ] && [ "$ROLLBACK" = off ]; then
    if confirm_twice "DISABLE AUTOMATIC ROLLBACK" \
      "The configuration snapshot will still be taken, but ScriptIX will not automatically restore it after a failed command or failed health check. You must recover manually. -y does not bypass these prompts." \
      "No interactive terminal is available. Automatic rollback will remain enabled."; then
      msg "WARNING OVERRIDE ACCEPTED: automatic rollback is disabled; the configuration snapshot remains enabled."
    else
      ROLLBACK=fail
      msg "Keeping automatic rollback enabled (mode: fail)."
    fi
  fi
}

setup_out() {
  mkdir -p "$OUT" "$WORK" || { err "Cannot create $OUT"; exit 3; }
  : > "$LOG"; : > "$HTMP"
}

# ---- --verify ----------------------------------------------------------------------
sha_of() {
  if have sha256sum; then sha256sum "$1" | awk '{ print $1 }'
  elif have shasum; then shasum -a 256 "$1" | awk '{ print $1 }'
  elif have openssl; then openssl dgst -sha256 "$1" | awk '{ print $NF }'
  elif have digest; then digest -a sha256 "$1"
  elif have sha256; then sha256 -q "$1"
  elif have csum; then csum -h SHA256 "$1" | awk '{ print $1 }'
  else return 1
  fi
}
do_verify() {
  vd="${TMPDIR:-/tmp}/scriptix_verify.$$"
  (umask 077 && mkdir "$vd") || { err "Cannot create $vd"; exit 3; }
  if ! sed '1,/^#__SCRIPTIX_BODY__$/d' "$SX_SELF" > "$vd/body"; then
    rm -rf "$vd"
    err "Cannot read the generated script body for verification."
    exit 3
  fi
  # Prefer a cryptographic digest. Never downgrade after a SHA-256 mismatch:
  # a mismatch is evidence of a changed script, not a missing capability.
  got=$(sha_of "$vd/body" 2>/dev/null | tr 'ABCDEF' 'abcdef')
  if [ -n "$got" ]; then
    rm -rf "$vd"
    if [ "$got" = "$SX_SHA256" ]; then
      msg "OK: the script matches its SHA-256 ($SX_SHA256)."
      msg "Compare this value with the one shown in the ScriptIX app."
      msg "This proves the file is undamaged, not who made it. Use --verify-signature for that."
      exit 0
    fi
    msg "FAILED: this script was changed after ScriptIX generated it."
    msg "  expected $SX_SHA256"
    msg "  actual   $got"
    exit 1
  fi
  # Older AIX installations may not have a SHA-256 utility. POSIX cksum is
  # the compatibility fallback; it detects accidental damage, not tampering.
  if have cksum && [ -n "${SX_CKSUM:-}" ]; then
    got=$(cksum "$vd/body" 2>/dev/null | awk '{ print $1 " " $2 }')
    rm -rf "$vd"
    if [ "$got" = "$SX_CKSUM" ]; then
      msg "WARNING: verified with POSIX cksum ($SX_CKSUM). This is not cryptographic verification."
      msg "Use a SHA-256-capable target for tamper-resistant verification."
      exit 0
    fi
    msg "FAILED: the script does not match its POSIX cksum."
    msg "  expected $SX_CKSUM"
    msg "  actual   ${got:-unavailable}"
    exit 1
  fi
  rm -rf "$vd"
  msg "Cannot verify: no SHA-256 or POSIX cksum tool is available."
  exit 3
}

# ---- --selftest --------------------------------------------------------------------
# Proves, on THIS server and THIS shell, that every construct and tool the script
# relies on behaves as expected. Changes nothing outside a temp folder; no root.
st_ok=0; st_bad=0; st_warn=0
st() {  # st LABEL STATUS [optional]  (STATUS 0 = ok)
  if [ "$2" = 0 ]; then st_ok=$((st_ok + 1)); printf '  ok    %s\n' "$1"
  elif [ -n "$3" ]; then st_warn=$((st_warn + 1)); printf '  warn  %s\n' "$1"
  else st_bad=$((st_bad + 1)); printf '  FAIL  %s\n' "$1"
  fi
}
aix_info() {
  if [ "$OS" != AIX ]; then
    msg "Host OS: $OS"
    msg "AIX profile: not applicable"
    return 0
  fi
  msg "AIX release : ${AIX_VERSION:-unknown}"
  msg "AIX level   : ${AIX_OSLEVEL:-not reported by oslevel}"
  msg "AIX profile : $AIX_PROFILE"
  msg "Supported   : $([ "$AIX_SUPPORTED" = 1 ] && printf yes || printf no) (runtime baseline: AIX 4.1+)"
  msg "Shell       : $(ps -p $$ -o comm= 2>/dev/null | awk 'NR == 1 { print $1 }')"
  msg ""
  msg "Optional native capabilities (missing commands disable only their feature):"
  for aix_c in lssrc lsitab rmitab mkitab startsrc stopsrc no chsec lssec chuser lsuser lsattr oslevel; do
    if have "$aix_c"; then msg "  available  $aix_c"; else msg "  missing    $aix_c"; fi
  done
  msg ""
  msg "Package builder capabilities (not needed to run scan scripts):"
  for aix_c in backup restore ar installp lslpp; do
    if have "$aix_c"; then msg "  available  $aix_c"; else msg "  missing    $aix_c"; fi
  done
  [ "$AIX_SUPPORTED" = 1 ]
}

do_selftest() {
  WORK="${TMPDIR:-/tmp}/scriptix_selftest_$$"
  OF="$WORK/out"
  mkdir "$WORK" || { err "Cannot create $WORK (the path already exists or is not safe)"; exit 3; }
  trap 'rm -rf "$WORK" 2>/dev/null' 0
  trap 'rm -rf "$WORK" 2>/dev/null; exit 4' INT TERM HUP
  st_sh=$(ps -p $$ -o comm= 2>/dev/null | awk 'NR == 1 { print $1 }')
  msg "ScriptIX $SX_VERSION selftest on $HOST: $OS ${AIX_VERSION:-$(uname -r 2>/dev/null).$(uname -v 2>/dev/null)}, shell ${st_sh:-unknown}, uid $(id -u 2>/dev/null)"
  [ "$OS" != AIX ] || { msg "AIX profile: $AIX_PROFILE; oslevel: ${AIX_OSLEVEL:-unavailable}"; }
  msg ""
  msg "Required tools"
  for st_c in awk sed grep tr cut wc cat cp mv rm mkdir chmod chown ls ps kill sleep date id uname dirname find cksum; do
    have "$st_c"; st "$st_c" $?
  done
  msg ""
  msg "Shell features"
  st "arithmetic \$((...))" "$( [ $((7 * 6 + 1)) = 43 ]; printf '%s' $?)"
  st_x=abc.tar.gz
  [ "${st_x%%.*}" = abc ] && [ "${st_x#*.}" = tar.gz ] && [ "${st_x%.gz}" = abc.tar ] && [ "${#st_x}" = 10 ]; st "parameter expansion" $?
  [ "$(printf '%s-%d|%5s' a 5 b)" = "a-5|    b" ]; st "printf formats" $?
  [ "$(printf 'x\ty' | tr '\011' '_')" = x_y ]; st "printf escapes + tr octal" $?
  st_f() { return 3; }; st_f; [ $? = 3 ]; st "function return codes" $?
  case "a.b" in *.*) st "case patterns" 0 ;; *) st "case patterns" 1 ;; esac
  printf 'a\\b%sc d\n' "$TAB" > "$WORK/r"
  IFS="$TAB" read -r st_a st_b < "$WORK/r"
  IFS=$SX_IFS   # ksh88 may keep an assignment made in front of a builtin
  [ "$st_a" = 'a\b' ] && [ "$st_b" = 'c d' ]; st "read -r with IFS=TAB" $?
  ( exit 7 ) & wait $!; [ $? = 7 ]; st "background job + wait exit code" $?
  if ! false; then st "! negation" 0; else st "! negation" 1; fi
  cat > "$WORK/hd" <<EOF
h$st_x
EOF
  [ "$(cat "$WORK/hd")" = habc.tar.gz ]; st "here-document" $?
  msg ""
  msg "Text tools"
  [ "$(SX_T=MiXed awk 'BEGIN { print tolower(ENVIRON["SX_T"]) }')" = mixed ]; st "awk ENVIRON + tolower" $?
  [ "$(awk -v v='a b' 'BEGIN { n = split(v, p, " "); print n p[2] }')" = 2b ]; st "awk -v + split" $?
  [ "$(printf 'k = 1\n' | awk -F= '{ gsub(/[ \t]/, "", $2); print $2 }')" = 1 ]; st "awk -F + gsub" $?
  printf 'abc\nx-y\nTab\n' > "$WORK/g"
  grep -E '^a(b|z)c$' "$WORK/g" >/dev/null; st "grep -E" $?
  grep -x -F -e 'x-y' "$WORK/g" >/dev/null; st "grep -x -F -e" $?
  grep -i '^tab$' "$WORK/g" >/dev/null; st "grep -i" $?
  [ "$(grep -c '' "$WORK/g" | tr -d ' ')" = 3 ]; st "grep -c" $?
  [ "$(printf 'a \t b\n' | sed 's/[[:space:]][[:space:]]*/_/g')" = a_b ]; st "sed [[:space:]]" $?
  [ "$(printf 'PassWord=xyz\n' | REDACT=1 redact)" = 'PassWord=*****' ]; st "sed redaction" $?
  [ "$(printf 'abcdef\n' | cut -c2-4)" = bcd ]; st "cut -c" $?
  [ "$(wc -l < "$WORK/g" | tr -d ' ')" = 3 ]; st "wc -l" $?
  [ "$(printf '3\n1\n2\n' | sort | awk '{ s = s $0 } END { print s }')" = 123 ]; st "sort" $?
  printf 'a\n#__SCRIPTIX_BODY__\nb\n' > "$WORK/m"
  [ "$(sed '1,/^#__SCRIPTIX_BODY__$/d' "$WORK/m")" = b ]; st "sed address range (used by --verify)" $?
  msg ""
  msg "Files"
  mkdir -p "$WORK/a/b/c"; st "mkdir -p" $?
  mkdir "$WORK/lock" && ! mkdir "$WORK/lock" 2>/dev/null; st "mkdir as a lock" $?
  printf 'one\n' > "$WORK/f1"; chmod 640 "$WORK/f1"
  [ "$(fmode "$WORK/f1")" = 0640 ]; st "chmod + mode read back from ls -ld" $?
  cp -p "$WORK/f1" "$WORK/f2" && [ "$(fmode "$WORK/f2")" = 0640 ]; st "cp -p keeps the mode" $?
  printf 'two\n' > "$WORK/n"; replace_file "$WORK/f1" "$WORK/n"
  [ "$(cat "$WORK/f1")" = two ] && [ "$(fmode "$WORK/f1")" = 0640 ]; st "rewrite in place keeps the mode" $?
  [ -n "$(fowner_of "$WORK/f1")" ]; st "owner read back from ls -ld" $?
  have cmp && cmp -s "$WORK/f2" "$WORK/f2"; st "cmp -s" $? opt
  if have diff; then diff "$WORK/f1" "$WORK/f2" >/dev/null; [ $? = 1 ]; st "diff (dry-run previews)" $? opt; else st "diff (dry-run previews)" 1 opt; fi
  exists "$WORK/f1" && exists "$WORK/a" && ! exists "$WORK/none"; st "file tests" $?
  [ -w "$(pwd)" ]; st "current folder is writable (results go to $(pwd))" $? opt
  if [ -d /var/run ] && [ -w /var/run ]; then st "lock folder /var/run is writable" 0; else [ -w /tmp ]; st "lock folder /tmp is writable" $?; fi
  msg ""
  msg "Processes and time"
  kill -0 $$ 2>/dev/null; st "kill -0" $?
  [ -n "$(ps_list | awk -v p=$$ '$1 == p')" ]; st "ps lists PID + PPID (needed to stop timed-out commands)" $?
  case "$(now_s)" in ''|*[!0-9]*) st "date '+%H %M %S'" 1 ;; *) st "date '+%H %M %S'" 0 ;; esac
  case "$(id -u 2>/dev/null)" in ''|*[!0-9]*) st "id -u" 1 ;; *) st "id -u" 0 ;; esac
  [ "$HOST" != unknown ]; st "host name ($HOST)" $? opt
  run_cmd sh 0 'printf hello; exit 3'
  [ "$rc" = 3 ] && [ "$(cat "$OF")" = hello ] && [ "$TIMEDOUT" = 0 ]; st "run a command, capture output + exit code" $?
  st_t0=$(now_s)
  run_cmd sh 2 'sleep 9; printf late'
  st_t1=$(now_s); st_d=$((st_t1 - st_t0))
  [ "$TIMEDOUT" = 1 ] && [ "$st_d" -lt 8 ] && [ "$(cat "$OF")" != late ]; st "timeout stops a hung command (${st_d}s)" $?
  msg ""
  msg "Optional (only some features need these)"
  st_s=$(printf 'abc' > "$WORK/h"; sha_of "$WORK/h" | tr 'ABCDEF' 'abcdef')
  [ "$st_s" = ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad ]; st "SHA-256 tool (for --verify)" $? opt
  have bash; st "bash (only for rules marked shell: bash)" $? opt
  case "$OS" in
    Linux) have sysctl; st "sysctl" $? opt; { have systemctl || have chkconfig; }; st "systemctl or chkconfig (svc_disable)" $? opt ;;
    AIX)
      [ "$AIX_SUPPORTED" = 1 ]; st "AIX release baseline (4.1+)" $? 
      for st_c in lssrc lsitab rmitab mkitab stopsrc startsrc chsec lssec chuser lsuser no lsattr oslevel; do
        have "$st_c"; st "optional AIX capability: $st_c" $? opt
      done
      for st_c in backup restore ar installp lslpp; do have "$st_c"; st "package builder: $st_c" $? opt; done
      ;;
    SunOS) have svcs; st "svcs/svcadm (svc_disable)" $? opt ;;
    FreeBSD|DragonFly) have sysrc; st "sysrc (svc_disable)" $? opt; have sysctl; st "sysctl" $? opt ;;
    OpenBSD) have rcctl; st "rcctl (svc_disable)" $? opt; have sysctl; st "sysctl" $? opt ;;
  esac
  msg ""
  if [ "$st_bad" = 0 ]; then st_r=PASS; else st_r=FAIL; fi
  msg "SELFTEST os=$OS shell=${st_sh:-unknown} ok=$st_ok warn=$st_warn fail=$st_bad result=$st_r"
  if [ "$st_bad" = 0 ]; then
    msg "This server can run ScriptIX scripts."
    exit 0
  fi
  msg "Fix the FAIL lines first (install the tool, or run with another shell: ksh, bash)."
  exit 1
}

# ============================================================================
# Production safety: config snapshot, health check, rollback, safety window
# ============================================================================
# same_file A B : identical content (cmp where there is one)
same_file() {
  if have cmp; then cmp -s "$1" "$2"; else [ "$(cksum < "$1")" = "$(cksum < "$2")" ]; fi
}

# snap_skip PATH : files that change by themselves or are logs, never part of a snapshot
snap_skip() {
  case "$1" in
    */lastlog|*/failedlogin|*/faillog|*/tallylog|*/wtmp|*/btmp|*/utmp|*/audit/bin[12]|*/audit/stream*|/var/adm/cron/log|*.lock|*.pid) return 0 ;;
  esac
  return 1
}

# snap_paths : the files and folders a snapshot keeps, one absolute path per line
snap_paths() {
  {
    printf '%s\n' /etc
    case "$OS" in
      Linux) printf '%s\n' /var/spool/cron /var/spool/cron/crontabs /var/spool/at ;;
      AIX) printf '%s\n' /var/spool/cron/crontabs /var/spool/cron/atjobs /var/adm/cron ;;
      SunOS) printf '%s\n' /var/spool/cron/crontabs /var/spool/cron ;;
      HP-UX) printf '%s\n' /var/spool/cron /var/adm/cron ;;
      FreeBSD|OpenBSD|NetBSD|DragonFly) printf '%s\n' /var/cron /var/cron/tabs ;;
    esac
    case "$OS" in
      FreeBSD|DragonFly) printf '%s\n' /usr/local/etc ;;
    esac
    printf '%s\n' "$SNAPPATHS" | tr ',' '\012'
  } | awk '
    NF {
      p=$0; covered=0
      for (i=1; i<=n; i++) if (p == roots[i] || index(p, roots[i] "/") == 1) covered=1
      if (!covered) { roots[++n]=p; print p }
    }'
}

# snap_one FILE : copy one regular file into the snapshot and list it in INDEX
snap_one() {
  so_f=$1
  case "$so_f" in /*) ;; *) msg "snapshot: unsafe or malformed path from file enumeration: $so_f"; return 1 ;; esac
  case "$so_f" in *"$TAB"*) msg "snapshot: a tab character in a file name cannot be represented safely: $so_f"; return 1 ;; esac
  if snap_skip "$so_f"; then printf 'SKIP%s%s\n' "$TAB" "$so_f" >> "$SNAP/INDEX"; return 0; fi
  if [ -h "$so_f" ]; then
    so_target=$(link_target "$so_f") || { msg "snapshot: cannot read symlink target for $so_f"; return 1; }
    so_b="$SNAP/links$so_f"
    mkdir -p "$(dirname "$so_b")" && printf '%s\n' "$so_target" > "$so_b" || { msg "snapshot: cannot save symlink target for $so_f"; return 1; }
    so_copy=$(cksum < "$so_b" 2>/dev/null | awk '{ print $1 "_" $2 }')
    [ -n "$so_copy" ] || { msg "snapshot: cannot verify symlink target for $so_f"; return 1; }
    printf 'LINK%s%s%s%s\n' "$TAB" "$so_copy" "$TAB" "$so_f" >> "$SNAP/INDEX"
    sn_files=$((sn_files + 1))
    return 0
  fi
  [ -f "$so_f" ] || { msg "snapshot: an enumerated file is no longer a regular file or its name cannot be represented safely: $so_f"; return 1; }
  so_b="$SNAP/files$so_f"
  so_before=$(cksum < "$so_f" 2>/dev/null | awk '{ print $1 "_" $2 }')
  [ -n "$so_before" ] || { msg "snapshot: cannot read/checksum $so_f"; return 1; }
  mkdir -p "$(dirname "$so_b")" && cp -p "$so_f" "$so_b" || { msg "snapshot: cannot copy $so_f (space or permission problem)"; return 1; }
  so_copy=$(cksum < "$so_b" 2>/dev/null | awk '{ print $1 "_" $2 }')
  so_after=$(cksum < "$so_f" 2>/dev/null | awk '{ print $1 "_" $2 }')
  if [ -z "$so_copy" ] || [ "$so_before" != "$so_copy" ] || [ "$so_before" != "$so_after" ]; then
    rm -f "$so_b"
    msg "snapshot: $so_f changed during copying or failed verification"
    return 1
  fi
  so_mo=$(fmode "$so_f"); so_ow=$(fowner_of "$so_f")
  printf 'FILE%s%s%s%s%s%s%s%s\n' "$TAB" "${so_mo:-0000}" "$TAB" "${so_ow:--}" "$TAB" "$so_copy" "$TAB" "$so_f" >> "$SNAP/INDEX"
  sn_files=$((sn_files + 1))
  return 0
}

# snap_cap NAME COMMAND : keep the output of a command as a record of the system state
snap_cap() {
  run_cmd sh 60 "$2"
  cp "$OF" "$SNAP/state/$1.txt" 2>/dev/null
  return 0
}

# snap_state : what the system looked like before (for the record and for comparing afterwards)
snap_state() {
  snap_cap host 'uname -a; id; date'
  snap_cap root-crontab 'crontab -l 2>/dev/null'
  case "$OS" in
    Linux)
      snap_cap sysctl 'sysctl -a 2>/dev/null | sort'
      snap_cap services 'if have systemctl; then systemctl list-unit-files --no-pager 2>/dev/null; elif have chkconfig; then chkconfig --list 2>/dev/null; fi'
      snap_cap failed-units 'have systemctl && systemctl --failed --no-pager --no-legend 2>/dev/null'
      snap_cap listening 'if have ss; then ss -ltnup 2>/dev/null; elif have netstat; then netstat -tlnp 2>/dev/null; fi'
      snap_cap firewall 'iptables-save 2>/dev/null; ip6tables-save 2>/dev/null; nft list ruleset 2>/dev/null'
      snap_cap sshd-effective 'sshd -T 2>/dev/null | sort'
      snap_cap packages 'if have rpm; then rpm -qa 2>/dev/null | sort; elif have dpkg-query; then dpkg-query -W 2>/dev/null; fi'
      snap_cap mounts 'mount; df -P'
      snap_cap selinux 'getenforce 2>/dev/null; sestatus 2>/dev/null'
      snap_cap accounts 'getent passwd 2>/dev/null | cut -d: -f1,3,4,6,7' ;;
    AIX)
      snap_cap oslevel 'if have oslevel; then oslevel -s; else uname -a; fi'
      snap_cap subsystems 'have lssrc && lssrc -a'
      snap_cap inetd 'have lssrc && lssrc -ls inetd 2>/dev/null'
      snap_cap network-options 'have no && no -a'
      snap_cap listening 'netstat -an 2>/dev/null | grep LISTEN'
      snap_cap packages 'have lslpp && lslpp -Lc'
      snap_cap mounts 'mount; df -k'
      snap_cap accounts 'have lsuser && lsuser -c ALL 2>/dev/null'
      snap_cap sys0 'have lsattr && lsattr -El sys0' ;;
    *)
      snap_cap mounts 'mount; df -k' ;;
  esac
  return 0
}

# snap_dir PATH : retain directory mode and owner/group for recovery.
snap_dir() {
  sd_path=$1
  case "$sd_path" in *"$TAB"*) msg "snapshot: a tab character in a directory name cannot be represented safely: $sd_path"; return 1 ;; esac
  [ -d "$sd_path" ] || { msg "snapshot: an enumerated directory is no longer a directory or its name cannot be represented safely: $sd_path"; return 1; }
  sd_mode=$(fmode "$sd_path")
  sd_owner=$(fowner_of "$sd_path")
  [ -n "$sd_mode" ] || { msg "snapshot: cannot read directory mode: $sd_path"; return 1; }
  printf '%s%s%s%s%s\n' "$sd_mode" "$TAB" "${sd_owner:--}" "$TAB" "$sd_path" >> "$SNAP/DIRS"
}

# take_snapshot : copy config files, symlinks, directory metadata and system state before changes.
take_snapshot() {
  mkdir -p "$SNAP/files" "$SNAP/state" || { err "Cannot create $SNAP"; return 1; }
  printf 'META%s%s%s%s%s%s\n' "$TAB" "$HOST" "$TAB" "$STAMP" "$TAB" "$OS" > "$SNAP/INDEX" || return 1
  : > "$SNAP/DIRS"
  snap_paths > "$WORK/snap.paths"
  sn_files=0; sn_fail=0
  while IFS= read -r sn_p; do
    case "$sn_p" in /*) ;; *) msg "snapshot: invalid non-absolute path: $sn_p"; sn_fail=$((sn_fail + 1)); continue ;; esac
    case "$sn_p" in *"$TAB"*) msg "snapshot: a tab character in a selected path cannot be represented safely: $sn_p"; sn_fail=$((sn_fail + 1)); continue ;; esac
    case "$sn_p" in *"/../"*|*/..|*"/./"*) msg "snapshot: unsafe path rejected: $sn_p"; sn_fail=$((sn_fail + 1)); continue ;; esac
    [ "$VERBOSE" = 1 ] && say "   snapshot: reading $sn_p"
    if [ -h "$sn_p" ]; then
      snap_one "$sn_p" || sn_fail=$((sn_fail + 1))
    elif [ -d "$sn_p" ]; then
      printf 'DIR%s%s\n' "$TAB" "$sn_p" >> "$SNAP/INDEX"
      if ! find "$sn_p" -xdev -type d > "$WORK/snap.dirs" 2>/dev/null; then
        msg "snapshot: cannot enumerate every directory below $sn_p"
        sn_fail=$((sn_fail + 1))
      else
        while IFS= read -r sn_d; do snap_dir "$sn_d" || sn_fail=$((sn_fail + 1)); done < "$WORK/snap.dirs"
      fi
      if ! find "$sn_p" -xdev \( -type f -o -type l \) > "$WORK/snap.list" 2>/dev/null; then
        msg "snapshot: cannot enumerate every file below $sn_p"
        sn_fail=$((sn_fail + 1))
      else
        sn_k=0
        while IFS= read -r sn_f; do
          snap_one "$sn_f" || sn_fail=$((sn_fail + 1))
          sn_k=$((sn_k + 1))
          if [ "$VERBOSE" = 1 ] && [ $((sn_k % 250)) -eq 0 ]; then say "   ... $sn_k files of $sn_p copied so far"; fi
        done < "$WORK/snap.list"
      fi
    elif [ -f "$sn_p" ]; then
      snap_one "$sn_p" || sn_fail=$((sn_fail + 1))
    else
      printf 'ABSENT%s%s\n' "$TAB" "$sn_p" >> "$SNAP/INDEX"
    fi
  done < "$WORK/snap.paths"
  [ "$sn_fail" -eq 0 ] || { err "snapshot: $sn_fail file, symlink or directory item(s) could not be captured"; return 1; }
  [ "$sn_files" -gt 0 ] || { err "snapshot: no configuration files or symlinks were captured; refusing to change the server"; return 1; }
  snap_state
  return 0
}

# prepare_recovery_snapshot : a modifying action must have a verified recovery point.
# The caller must have created OUT/WORK first. A failed snapshot is a hard stop.
prepare_recovery_snapshot() {
  [ "$DRY" = 0 ] && [ "$READONLY" = 0 ] || return 0
  [ "$SNAPSHOT" = 1 ] || return 0
  say ""
  say "Taking a config snapshot before the first change (mandatory)..."
  if take_snapshot; then
    SNAPDONE=1
    say "Snapshot ready: $SNAP ($sn_files files)"
    return 0
  fi
  err "The mandatory snapshot failed. No changes will be made. Resolve the issue and retry."
  return 1
}

# restore_snapshot DIR MODE PLAN : put the snapshot's files back.
#   MODE auto = no questions (an automatic rollback); PLAN 1 = only list what would change
restore_snapshot() {
  rs_dir=$1; rs_mode=$2; rs_plan=$3
  rs_idx="$rs_dir/INDEX"
  [ -f "$rs_idx" ] || { say "No snapshot index in $rs_dir"; return 1; }
  rs_ok=0; rs_bad=0; rs_same=0
  while IFS="$TAB" read -r rs_k rs_mo rs_ow rs_sum rs_f; do
    IFS=$SX_IFS
    if [ "$rs_k" = LINK ]; then
      rs_link_path=$rs_ow; rs_cp="$rs_dir/links$rs_link_path"
      [ -f "$rs_cp" ] || { say "   missing symlink target from snapshot: $rs_link_path"; rs_bad=$((rs_bad + 1)); continue; }
      rs_now=$(cksum < "$rs_cp" 2>/dev/null | awk '{ print $1 "_" $2 }')
      [ "$rs_now" = "$rs_mo" ] || { say "   damaged symlink target in snapshot: $rs_link_path"; rs_bad=$((rs_bad + 1)); continue; }
      rs_target=$(cat "$rs_cp")
      if [ -h "$rs_link_path" ] && [ "$(link_target "$rs_link_path" 2>/dev/null)" = "$rs_target" ]; then rs_same=$((rs_same + 1)); continue; fi
      say "   restore symlink $rs_link_path -> $rs_target"
      if [ "$rs_plan" = 1 ] || [ "$DRY" = 1 ]; then rs_ok=$((rs_ok + 1)); continue; fi
      # A symlink may point to a directory, making -d true. Remove the link
      # itself; never rmdir its target. A real, non-empty directory is not
      # recursively deleted and causes a safe restore failure instead.
      if mkdir -p "$(dirname "$rs_link_path")" && { [ ! -d "$rs_link_path" ] || [ -h "$rs_link_path" ] || rmdir "$rs_link_path" 2>/dev/null; } && rm -f "$rs_link_path" && ln -s "$rs_target" "$rs_link_path"; then
        rs_ok=$((rs_ok + 1))
      else
        say "   -> FAILED"; rs_bad=$((rs_bad + 1))
      fi
      continue
    fi
    [ "$rs_k" = FILE ] || continue
    rs_cp="$rs_dir/files$rs_f"
    if [ ! -f "$rs_cp" ]; then say "   missing from the snapshot: $rs_f"; rs_bad=$((rs_bad + 1)); continue; fi
    rs_now=$(cksum < "$rs_cp" | awk '{ print $1 "_" $2 }')
    if [ "$rs_now" != "$rs_sum" ]; then say "   the snapshot copy is damaged, not restored: $rs_f"; rs_bad=$((rs_bad + 1)); continue; fi
    if [ -h "$rs_f" ]; then
      rs_what="replace current symlink with captured regular file"
    elif exists "$rs_f" && [ ! -f "$rs_f" ]; then
      say "   type conflict at $rs_f (current path is not a regular file); not overwriting it"
      rs_bad=$((rs_bad + 1)); continue
    elif exists "$rs_f" && same_file "$rs_cp" "$rs_f"; then
      if [ "$(fmode "$rs_f")" = "$rs_mo" ] && { [ "$rs_ow" = - ] || [ "$(fowner_of "$rs_f")" = "$rs_ow" ]; }; then
        rs_same=$((rs_same + 1)); continue
      fi
      rs_what="mode or owner"
    else
      rs_what=content
    fi
    say "   restore $rs_f ($rs_what)"
    if [ "$rs_plan" = 1 ] || [ "$DRY" = 1 ]; then rs_ok=$((rs_ok + 1)); continue; fi
    # Remove only a conflicting symlink itself, never follow it into its target.
    if [ -h "$rs_f" ] && ! rm -f "$rs_f"; then
      say "   -> could not safely remove the current symlink"; rs_bad=$((rs_bad + 1)); continue
    fi
    if mkdir -p "$(dirname "$rs_f")" && cp -p "$rs_cp" "$rs_f"; then
      if { [ "$rs_ow" = - ] || chown "$rs_ow" "$rs_f" 2>/dev/null; } && chmod "$rs_mo" "$rs_f" 2>/dev/null; then
        have restorecon && restorecon "$rs_f" >/dev/null 2>&1
        rs_ok=$((rs_ok + 1))
      else
        say "   -> owner/mode restoration failed"; rs_bad=$((rs_bad + 1))
      fi
    else
      say "   -> FAILED"; rs_bad=$((rs_bad + 1))
    fi
  done < "$rs_idx"
  IFS=$SX_IFS

  # Recreate captured directories first, then restore their metadata deepest-first.
  # This also recovers empty directories removed by a failed change.
  if [ -f "$rs_dir/DIRS" ]; then
    if [ "$rs_plan" = 1 ] || [ "$DRY" = 1 ]; then
      while IFS="$TAB" read -r rs_dmode rs_downer rs_dpath; do
        IFS=$SX_IFS
        if [ -h "$rs_dpath" ]; then
          say "   directory type conflict (symlink): $rs_dpath"; rs_bad=$((rs_bad + 1)); continue
        fi
        if [ ! -d "$rs_dpath" ]; then
          say "   recreate directory $rs_dpath (mode $rs_dmode)"; rs_ok=$((rs_ok + 1)); continue
        fi
        if [ "$(fmode "$rs_dpath")" != "$rs_dmode" ] || { [ "$rs_downer" != - ] && [ "$(fowner_of "$rs_dpath")" != "$rs_downer" ]; }; then
          say "   restore directory metadata $rs_dpath (mode/owner)"; rs_ok=$((rs_ok + 1))
        fi
      done < "$rs_dir/DIRS"
    else
      while IFS="$TAB" read -r rs_dmode rs_downer rs_dpath; do
        IFS=$SX_IFS
        if [ -h "$rs_dpath" ]; then
          say "   directory type conflict (symlink), not following it: $rs_dpath"; rs_bad=$((rs_bad + 1))
        elif [ ! -d "$rs_dpath" ]; then
          if mkdir -p "$rs_dpath"; then say "   recreated directory $rs_dpath"; else say "   could not recreate directory $rs_dpath"; rs_bad=$((rs_bad + 1)); fi
        fi
      done < "$rs_dir/DIRS"
      awk '{ lines[NR] = $0 } END { for (i = NR; i > 0; i--) print lines[i] }' "$rs_dir/DIRS" > "$WORK/rs.dirs.rev"
      while IFS="$TAB" read -r rs_dmode rs_downer rs_dpath; do
        IFS=$SX_IFS
        [ -h "$rs_dpath" ] && continue
        [ -d "$rs_dpath" ] || continue
        if [ "$(fmode "$rs_dpath")" != "$rs_dmode" ] || { [ "$rs_downer" != - ] && [ "$(fowner_of "$rs_dpath")" != "$rs_downer" ]; }; then
          say "   restore directory metadata $rs_dpath (mode/owner)"
          if { [ "$rs_downer" = - ] || chown "$rs_downer" "$rs_dpath" 2>/dev/null; } && chmod "$rs_dmode" "$rs_dpath" 2>/dev/null; then
            rs_ok=$((rs_ok + 1))
          else
            say "   -> directory owner/mode restoration failed"; rs_bad=$((rs_bad + 1))
          fi
        fi
      done < "$WORK/rs.dirs.rev"
    fi
    IFS=$SX_IFS
  fi

  # files that exist now but were not there when the snapshot was taken
  awk -F "$TAB" '$1 == "DIR" || $1 == "ABSENT" { print $2 }' "$rs_idx" > "$WORK/rs.roots"
  : > "$WORK/rs.cand"
  while IFS= read -r rs_r; do
    if [ -h "$rs_r" ]; then printf '%s\n' "$rs_r" >> "$WORK/rs.cand"
    elif [ -d "$rs_r" ]; then find "$rs_r" -xdev \( -type f -o -type l \) 2>/dev/null >> "$WORK/rs.cand"
    elif [ -f "$rs_r" ]; then printf '%s\n' "$rs_r" >> "$WORK/rs.cand"
    fi
  done < "$WORK/rs.roots"
  awk -F "$TAB" 'NR == FNR { if ($1 == "FILE") known[$5] = 1; if ($1 == "LINK") known[$3] = 1; if ($1 == "SKIP") known[$2] = 1; next } !($0 in known)' "$rs_idx" "$WORK/rs.cand" > "$WORK/rs.extra"
  if [ "$rs_mode" = auto ]; then
    # Never automatically delete an untracked new file: another administrator or
    # daemon may have created it concurrently. Keep it and expose it in the report.
    : > "$WORK/rs.extra2"
    while IFS= read -r rs_x; do
      snap_skip "$rs_x" && continue
      printf '%s\n' "$rs_x" >> "$WORK/rs.extra2"
    done < "$WORK/rs.extra"
    mv "$WORK/rs.extra2" "$WORK/rs.extra"
  else
    : > "$WORK/rs.extra2"
    while IFS= read -r rs_x; do snap_skip "$rs_x" || printf '%s\n' "$rs_x" >> "$WORK/rs.extra2"; done < "$WORK/rs.extra"
    mv "$WORK/rs.extra2" "$WORK/rs.extra"
  fi
  rs_xn=$(wc -l < "$WORK/rs.extra" | tr -d ' ')
  rs_rm=0
  if [ "${rs_xn:-0}" -gt 0 ]; then
    say ""
    say "$rs_xn file(s) exist now that were not in the snapshot:"
    awk 'NR <= 30 { print $0 } END { if (NR > 30) print "... and " NR - 30 " more" }' "$WORK/rs.extra" | while read -r rs_l; do say "   $rs_l"; done
    if [ "$rs_plan" = 1 ] || [ "$DRY" = 1 ]; then say "   (a real restore asks whether to remove them)"
    elif [ "$rs_mode" = auto ]; then
      say "   Automatic rollback leaves untracked new files in place to avoid deleting concurrent operator or daemon changes. Review CONFIG_CHANGES_AFTER_ROLLBACK.tsv."
    elif [ "$YES" = 1 ]; then say "   They are left alone: -y never removes files. Run again without -y to be asked."
    elif confirm "Remove these files?"; then rs_rm=1
    fi
  fi
  if [ "$rs_rm" = 1 ]; then
    while IFS= read -r rs_x; do
      if rm -f "$rs_x"; then say "   removed $rs_x"; rs_ok=$((rs_ok + 1)); else say "   could not remove $rs_x"; rs_bad=$((rs_bad + 1)); fi
    done < "$WORK/rs.extra"
  fi
  say "Config files: $rs_ok to restore or restored, $rs_same already as in the snapshot, $rs_bad problem(s)."
  [ "$rs_bad" -eq 0 ]
}

# snapshot_diff_report FILE : list config files changed since the pre-change snapshot.
# It emits line-level diffs when the target has diff; this never changes the server.
snapshot_diff_report() {
  sd_name=$1
  [ "$SNAPDONE" = 1 ] && [ -f "$SNAP/INDEX" ] || return 0
  sd_report="$OUT/$sd_name"
  printf 'STATUS%sPATH%sDETAIL\n' "$TAB" "$TAB" > "$sd_report" || return 1
  sd_changed=0; sd_added=0; sd_removed=0; sd_failed=0
  while IFS="$TAB" read -r sd_k sd_mo sd_ow sd_sum sd_f; do
    IFS=$SX_IFS
    if [ "$sd_k" = LINK ]; then
      sd_link_path=$sd_ow; sd_link_file="$SNAP/links$sd_link_path"
      sd_before=$(cat "$sd_link_file" 2>/dev/null)
      if [ ! -h "$sd_link_path" ]; then
        printf 'TYPE_CHANGED%s%s%s%s\n' "$TAB" "$sd_link_path" "$TAB" 'captured symlink is no longer a symlink' >> "$sd_report"
        sd_changed=$((sd_changed + 1))
      else
        sd_after=$(link_target "$sd_link_path" 2>/dev/null)
        if [ "$sd_before" != "$sd_after" ]; then
          printf 'CHANGED%s%s%s%s\n' "$TAB" "$sd_link_path" "$TAB" 'symlink target' >> "$sd_report"
          sd_changed=$((sd_changed + 1))
        fi
      fi
      continue
    fi
    [ "$sd_k" = FILE ] || continue
    if ! exists "$sd_f"; then
      printf 'REMOVED%s%s%s%s\n' "$TAB" "$sd_f" "$TAB" 'captured file no longer exists' >> "$sd_report"
      sd_removed=$((sd_removed + 1))
      continue
    fi
    if [ -h "$sd_f" ] || [ ! -f "$sd_f" ]; then
      printf 'TYPE_CHANGED%s%s%s%s\n' "$TAB" "$sd_f" "$TAB" 'path is no longer a regular file' >> "$sd_report"
      sd_changed=$((sd_changed + 1))
      continue
    fi
    sd_now=$(cksum < "$sd_f" 2>/dev/null | awk '{ print $1 "_" $2 }')
    sd_mode=$(fmode "$sd_f"); sd_owner=$(fowner_of "$sd_f")
    sd_detail=''
    [ "$sd_now" = "$sd_sum" ] || sd_detail=content
    if [ "$sd_mode" != "$sd_mo" ]; then sd_detail="${sd_detail}${sd_detail:+,}mode"; fi
    if [ "$sd_ow" != - ] && [ "$sd_owner" != "$sd_ow" ]; then sd_detail="${sd_detail}${sd_detail:+,}owner"; fi
    if [ -n "$sd_detail" ]; then
      printf 'CHANGED%s%s%s%s\n' "$TAB" "$sd_f" "$TAB" "$sd_detail" >> "$sd_report"
      sd_changed=$((sd_changed + 1))
      if [ "$sd_now" != "$sd_sum" ] && have diff; then
        sd_diff="$OUT/config_diffs$sd_f.diff"
        if mkdir -p "$(dirname "$sd_diff")"; then
          diff -u "$SNAP/files$sd_f" "$sd_f" > "$sd_diff" 2>/dev/null
          sd_rc=$?
          [ "$sd_rc" -le 1 ] || { rm -f "$sd_diff"; printf 'DIFF_UNAVAILABLE%s%s%s%s\n' "$TAB" "$sd_f" "$TAB" 'diff could not read the file pair' >> "$sd_report"; }
        fi
      fi
    fi
  done < "$SNAP/INDEX"
  IFS=$SX_IFS

  if [ -f "$SNAP/DIRS" ]; then
    while IFS="$TAB" read -r sd_dmode sd_downer sd_dpath; do
      IFS=$SX_IFS
      if [ -h "$sd_dpath" ]; then
        printf 'TYPE_CHANGED_DIR%s%s%s%s\n' "$TAB" "$sd_dpath" "$TAB" 'captured directory is now a symlink' >> "$sd_report"
        sd_changed=$((sd_changed + 1)); continue
      elif [ ! -d "$sd_dpath" ]; then
        printf 'REMOVED_DIR%s%s%s%s\n' "$TAB" "$sd_dpath" "$TAB" 'captured directory no longer exists' >> "$sd_report"
        sd_removed=$((sd_removed + 1)); continue
      fi
      sd_dir_detail=''
      [ "$(fmode "$sd_dpath")" = "$sd_dmode" ] || sd_dir_detail=mode
      if [ "$sd_downer" != - ] && [ "$(fowner_of "$sd_dpath")" != "$sd_downer" ]; then
        sd_dir_detail="${sd_dir_detail}${sd_dir_detail:+,}owner"
      fi
      if [ -n "$sd_dir_detail" ]; then
        printf 'CHANGED_DIR%s%s%s%s\n' "$TAB" "$sd_dpath" "$TAB" "$sd_dir_detail" >> "$sd_report"
        sd_changed=$((sd_changed + 1))
      fi
    done < "$SNAP/DIRS"
    IFS=$SX_IFS
  fi

  # Find new files and symlinks below roots that existed as directories at snapshot time.
  : > "$WORK/snapshot-after.files"
  while IFS="$TAB" read -r sd_k sd_root; do
    IFS=$SX_IFS
    case "$sd_k" in
      DIR)
        if [ -d "$sd_root" ] && [ ! -h "$sd_root" ]; then
          if ! find "$sd_root" -xdev \( -type f -o -type l \) >> "$WORK/snapshot-after.files" 2>/dev/null; then sd_failed=$((sd_failed + 1)); fi
        else
          # Current snapshots have a DIRS inventory that reports missing or
          # type-changed roots with the correct directory-specific status.
          # Keep this fallback only for older snapshots without that inventory.
          if [ ! -f "$SNAP/DIRS" ]; then
            printf 'TYPE_CHANGED%s%s%s%s\n' "$TAB" "$sd_root" "$TAB" 'captured directory no longer exists' >> "$sd_report"
            sd_changed=$((sd_changed + 1))
          fi
        fi
        ;;
      ABSENT)
        if [ -f "$sd_root" ]; then printf '%s\n' "$sd_root" >> "$WORK/snapshot-after.files"
        elif [ -d "$sd_root" ]; then find "$sd_root" -xdev \( -type f -o -type l \) >> "$WORK/snapshot-after.files" 2>/dev/null || sd_failed=$((sd_failed + 1))
        fi
        ;;
    esac
  done < "$SNAP/INDEX"
  IFS=$SX_IFS
  awk -F "$TAB" 'NR == FNR { if ($1 == "FILE") known[$5]=1; if ($1 == "LINK") known[$3]=1; if ($1 == "SKIP") known[$2]=1; next } !known[$0]' \
    "$SNAP/INDEX" "$WORK/snapshot-after.files" > "$WORK/snapshot-added.files"
  while IFS= read -r sd_new; do
    [ -n "$sd_new" ] || continue
    snap_skip "$sd_new" && continue
    printf 'ADDED%s%s%s%s\n' "$TAB" "$sd_new" "$TAB" 'new file or symlink under a captured configuration path' >> "$sd_report"
    sd_added=$((sd_added + 1))
  done < "$WORK/snapshot-added.files"
  # Also report newly created directories, including empty ones. The snapshot's
  # directory inventory is authoritative; this deliberately reports rather than
  # deleting untracked directories during automatic rollback.
  : > "$WORK/snapshot-after.dirs"
  while IFS="$TAB" read -r sd_k sd_root; do
    IFS=$SX_IFS
    case "$sd_k" in
      DIR)
        if [ -d "$sd_root" ] && [ ! -h "$sd_root" ]; then
          if ! find "$sd_root" -xdev -type d >> "$WORK/snapshot-after.dirs" 2>/dev/null; then sd_failed=$((sd_failed + 1)); fi
        fi
        ;;
      ABSENT)
        if [ -d "$sd_root" ] && [ ! -h "$sd_root" ]; then
          if ! find "$sd_root" -xdev -type d >> "$WORK/snapshot-after.dirs" 2>/dev/null; then sd_failed=$((sd_failed + 1)); fi
        fi
        ;;
    esac
  done < "$SNAP/INDEX"
  IFS=$SX_IFS
  : > "$WORK/snapshot-known.dirs"
  [ ! -f "$SNAP/DIRS" ] || awk -F "$TAB" '{ print $3 }' "$SNAP/DIRS" > "$WORK/snapshot-known.dirs"
  printf '\n' >> "$WORK/snapshot-known.dirs"
  awk 'NR == FNR { known[$0] = 1; next } !known[$0]' "$WORK/snapshot-known.dirs" "$WORK/snapshot-after.dirs" > "$WORK/snapshot-added.dirs"
  while IFS= read -r sd_newdir; do
    [ -n "$sd_newdir" ] || continue
    printf 'ADDED_DIR%s%s%s%s\n' "$TAB" "$sd_newdir" "$TAB" 'new directory under a captured configuration path' >> "$sd_report"
    sd_added=$((sd_added + 1))
  done < "$WORK/snapshot-added.dirs"
  [ "$sd_failed" -eq 0 ] || printf 'WARNING%s%s%s%s\n' "$TAB" '-' "$TAB" 'could not enumerate every current configuration path for the diff report' >> "$sd_report"
  printf 'SUMMARY%s%s%s%s\n' "$TAB" '-' "$TAB" "changed=$sd_changed added=$sd_added removed=$sd_removed" >> "$sd_report"
  say "Configuration change report: $sd_report (changed=$sd_changed, added=$sd_added, removed=$sd_removed)"
  if [ -d "$OUT/config_diffs" ]; then say "Line-level configuration diffs: $OUT/config_diffs/"; fi
  return 0
}

# ---- undo: put back what the manifest recorded ------------------------------------------
# u_run COMMAND... : run it, or only say what would run (--dry-run)
u_run() {
  if [ "$DRY" = 1 ]; then say "   would run: $*"; return 0; fi
  "$@" > /dev/null
}

# undo_prepare : $WORK/undo.rev holds the changes to put back, newest first; un_n counts them
undo_prepare() {
  awk -F "$TAB" -v L="$UNDOONLY" 'BEGIN { n = split(L, a, ","); for (i = 1; i <= n; i++) want[a[i]] = 1 }
    $1 == "ITEM" { cur = $2; next }
    { if (L == "" || (cur in want)) print }' "$UNDO" > "$WORK/undo.sel"
  awk '{ l[NR] = $0 } END { for (i = NR; i > 0; i--) print l[i] }' "$WORK/undo.sel" > "$WORK/undo.rev"
  un_n=$(wc -l < "$WORK/undo.rev" | tr -d ' ')
}

# undo_run : replay $WORK/undo.rev. Sets un_ok and un_bad.
undo_run() {
  un_ok=0; un_bad=0
  while IFS="$TAB" read -r u_kind u_a u_b; do
    IFS=$SX_IFS; u_rc=0
    case "$u_kind" in
      FILE)
        # the backup sits at <run folder>/backup<original path>; works even if the folder was moved
        [ -f "$u_b" ] || u_b="$UNDO_DIR/backup$u_a"
        say "restore file   $u_a"
        if [ -f "$u_b" ]; then u_run cp -p "$u_b" "$u_a" || u_rc=1; else say "   the backup is missing: $u_b"; u_rc=1; fi ;;
      NEWFILE) say "remove new     $u_a"; u_run rm -f "$u_a" || u_rc=1 ;;
      MODE) say "restore mode   $u_a -> $u_b"; u_run chmod "$u_b" "$u_a" || u_rc=1 ;;
      OWNER) say "restore owner  $u_a -> $u_b"; u_run chown "$u_b" "$u_a" || u_rc=1 ;;
      SYSCTL)
        say "restore sysctl $u_a = $u_b"
        if [ -n "$u_b" ]; then
          if [ "$OS" = Linux ]; then u_run sysctl -w "$u_a=$u_b" || u_rc=1; else u_run sysctl "$u_a=$u_b" || u_rc=1; fi
        fi ;;
      AIXNO) say "restore no     $u_a = $u_b"; if have no; then u_run no -p -o "$u_a=$u_b" || u_rc=1; else say "   no command is missing"; u_rc=1; fi ;;
      USERATTR) say "restore user   $u_a $u_b"; if have chuser; then u_run chuser "$u_b" "$u_a" || u_rc=1; else say "   chuser is missing"; u_rc=1; fi ;;
      AIXITAB)
        say "restore inittab $u_a"
        if ! have lsitab || ! have mkitab; then say "   lsitab/mkitab is missing"; u_rc=1
        elif lsitab "$u_a" >/dev/null 2>&1; then say "   already present";
        else u_run mkitab "$u_a:$u_b" || u_rc=1; fi ;;
      SVC)
        say "restore svc    $u_a ($u_b)"
        case "$u_b" in
          systemd/enabled*) u_run systemctl enable "$u_a" || u_rc=1 ;;
          sysv/on*) u_run chkconfig "$u_a" on || u_rc=1 ;;
          smf/online*|smf/degraded*|smf/maintenance*|smf/offline*) u_run svcadm enable "$u_a" || u_rc=1 ;;
          rcctl/1/*) u_run rcctl enable "$u_a" || u_rc=1 ;;
        esac
        case "$u_b" in
          aix/active)
            if ! have lssrc || ! have startsrc; then say "   lssrc/startsrc is missing"; u_rc=1
            elif lssrc -s "$u_a" 2>/dev/null | awk 'NR > 1 && $NF == "active" { found = 1 } END { exit !found }'; then
              say "   already active"
            else
              u_run startsrc -s "$u_a" || u_rc=1
            fi ;;
          */active) if have systemctl; then u_run systemctl start "$u_a" || u_rc=1; fi ;;
          sysv/*) u_run service "$u_a" start 2>/dev/null ;;
          bsd/*/1) u_run service "$u_a" onestart || u_rc=1 ;;
          rcctl/*/1) u_run rcctl start "$u_a" || u_rc=1 ;;
        esac ;;
      *) continue ;;
    esac
    if [ "$u_rc" = 0 ]; then un_ok=$((un_ok + 1)); else un_bad=$((un_bad + 1)); say "   -> FAILED"; fi
  done < "$WORK/undo.rev"
  IFS=$SX_IFS
}

# ---- health check ---------------------------------------------------------------------------
hc_failed_units() {
  case "$OS" in
    Linux) if have systemctl; then systemctl --failed --no-legend --plain 2>/dev/null | awk 'NF { n++ } END { print n + 0 }'; else echo 0; fi ;;
    AIX) if have lssrc; then lssrc -a 2>/dev/null | awk '$NF == "inoperative" { n++ } END { print n + 0 }'; else echo 0; fi ;;
    *) echo 0 ;;
  esac
}
hc_ssh_port() {
  hp_p=''
  have sshd && hp_p=$(sshd -T 2>/dev/null | awk 'tolower($1) == "port" { print $2; exit }')
  [ -n "$hp_p" ] || hp_p=$(awk 'tolower($1) == "port" { print $2; exit }' /etc/ssh/sshd_config 2>/dev/null)
  echo "${hp_p:-22}"
}
# hc_listening PORT : something listens on this TCP port (true when the tools to tell are missing)
hc_listening() {
  if have ss; then ss -ltn 2>/dev/null | awk -v p="$1" '$4 ~ (":" p "$") { f = 1 } END { exit !f }'
  elif have netstat; then netstat -an 2>/dev/null | awk -v p="$1" '/LISTEN/ && $4 ~ ("[.:]" p "$") { f = 1 } END { exit !f }'
  else return 0
  fi
}
hc_sshd_ok() {
  have sshd || return 0
  [ -f /etc/ssh/sshd_config ] || return 0
  [ "$(id -u 2>/dev/null)" = 0 ] || return 0
  sshd -t > "$WORK/hc_sshd" 2>&1 && return 0
  grep -i 'privilege separation' "$WORK/hc_sshd" >/dev/null 2>&1 && return 0   # sshd cannot test here: not a config error
  return 1
}
hc_sudo_ok() {
  have visudo || return 0
  [ -f /etc/sudoers ] || return 0
  visudo -c -q > "$WORK/hc_sudo" 2>&1
}

# hc_baseline : what was true before the first change
hc_baseline() {
  HC_PRE_FAILED=$(hc_failed_units)
  HC_PORT=$(hc_ssh_port)
  hc_listening "$HC_PORT" && HC_PRE_LISTEN=1 || HC_PRE_LISTEN=0
  hc_sshd_ok && HC_PRE_SSHD=1 || HC_PRE_SSHD=0
  hc_sudo_ok && HC_PRE_SUDO=1 || HC_PRE_SUDO=0
}

# health_check : is the server still sound after the changes? Prints each problem; returns 0 when it is.
health_check() {
  hc_bad=0
  for hc_f in /etc/passwd /etc/group; do
    [ -s "$hc_f" ] || { say "   health: $hc_f is missing or empty"; hc_bad=1; }
  done
  if [ -s /etc/passwd ]; then
    awk -F: '/^#/ || NF == 0 { next } NF < 7 || $1 == "" { bad = 1 } END { exit bad }' /etc/passwd || { say "   health: /etc/passwd has a damaged line"; hc_bad=1; }
    awk -F: '$1 == "root" && $3 == 0 { f = 1 } END { exit !f }' /etc/passwd || { say "   health: root (uid 0) is not in /etc/passwd"; hc_bad=1; }
  fi
  if [ "$HC_PRE_SSHD" = 1 ] && ! hc_sshd_ok; then
    say "   health: sshd -t rejects /etc/ssh/sshd_config: $(head -n 1 "$WORK/hc_sshd")"; hc_bad=1
  fi
  if [ "$HC_PRE_SUDO" = 1 ] && ! hc_sudo_ok; then
    say "   health: visudo -c rejects the sudoers files: $(head -n 1 "$WORK/hc_sudo")"; hc_bad=1
  fi
  if [ "$HC_PRE_LISTEN" = 1 ] && ! hc_listening "$HC_PORT"; then
    say "   health: nothing listens on the ssh port $HC_PORT any more"; hc_bad=1
  fi
  hc_now=$(hc_failed_units)
  if [ "${hc_now:-0}" -gt "${HC_PRE_FAILED:-0}" ]; then
    say "   health: $hc_now failed service(s), there were ${HC_PRE_FAILED:-0} before"; hc_bad=1
  fi
  if [ -f "$SNAP/INDEX" ]; then
    # login rules that were there before must still be there and not empty
    awk -F "$TAB" '$1 == "FILE" && ($5 ~ /^\/etc\/pam\.d\// || $5 == "/etc/pam.conf") { print $5 }' "$SNAP/INDEX" > "$WORK/hc.pam"
    while read -r hc_p; do
      [ -s "$hc_p" ] || { say "   health: the login rule file $hc_p is missing or empty"; hc_bad=1; }
    done < "$WORK/hc.pam"
  fi
  df -P /etc /var /tmp 2>/dev/null | awk 'NR > 1 && $5 == "100%" { f = 1 } END { exit f }' || { say "   health: a file system is 100% full"; hc_bad=1; }
  if [ -n "$HEALTH" ]; then
    run_cmd sh "$TIMEOUT" "$HEALTH"
    if [ "$TIMEDOUT" = 1 ] || [ "$rc" != 0 ]; then
      say "   health: your health command failed (rc=${rc:--}): $(short "$HEALTH")"; show_output "$OF"; hc_bad=1
    fi
  fi
  [ "$hc_bad" -eq 0 ]
}

# ---- automatic rollback and the safety window --------------------------------------------------
# auto_rollback REASON : put back everything this run changed
auto_rollback() {
  ROLLED=1
  step rollback
  say ""
  say "!!! ROLLING BACK: $1"
  audit "rollback_started reason=\"$1\""
  UNDO=$MAN; UNDO_DIR=$OUT; UNDOONLY=''
  rb_bad=0
  if [ -s "$MAN" ]; then
    undo_prepare
    undo_run
    rb_bad=$un_bad
  fi
  if [ "$SNAPDONE" = 1 ]; then
    restore_snapshot "$SNAP" auto 0 || rb_bad=$((rb_bad + 1))
    snapshot_diff_report CONFIG_CHANGES_AFTER_ROLLBACK.tsv
  fi
  ROLLBAD=$rb_bad
  : > "$OUT/ROLLED_BACK.txt"
  audit "rollback_finished problems=$rb_bad"
  if [ "$rb_bad" -eq 0 ] && [ "$SNAPDONE" = 1 ]; then
    say "Rollback completed for captured configuration files and recorded helper changes."
    say "Untracked new files are deliberately left in place to protect concurrent operator/daemon changes; review CONFIG_CHANGES_AFTER_ROLLBACK.tsv."
    say "Not covered: package transactions, account databases outside captured files, running processes, databases and external data."
  elif [ "$rb_bad" -eq 0 ]; then
    say "LIMITED ROLLBACK: recorded ScriptIX helper changes were restored, but no pre-change configuration snapshot exists."
    say "Free-form command changes may remain. Review the server manually; recovery cannot be certified."
    say "Reload or restart the services you changed (sshd, ...) if needed."
  else
    say "ROLLBACK INCOMPLETE: $rb_bad problem(s). Check $LOG and restore by hand: sh $SX_SELF --restore-snapshot $SNAP"
  fi
}

# confirm_window SECONDS : keep the changes only when someone logs in again and says so
confirm_window() {
  cw_n=$1
  have sleep || { say "No sleep command here: the safety window cannot run. The changes are kept."; return 0; }
  rm -f "$LOCKDIR/keep" "$LOCKDIR/revert"
  say ""
  say "SAFETY WINDOW: $cw_n seconds. Open a SECOND login to this server and run, as root:"
  say "    sh $SX_SELF --keep      keep the changes"
  say "    sh $SX_SELF --revert    put everything back now"
  say "If you do nothing, or this session drops, ScriptIX rolls everything back."
  CW_SIG=0
  trap 'CW_SIG=1' INT TERM HUP
  trap '' PIPE
  cw_i=0; cw_res=timeout
  while [ "$cw_i" -lt "$cw_n" ]; do
    if [ -f "$LOCKDIR/keep" ]; then cw_res=keep; break; fi
    if [ -f "$LOCKDIR/revert" ]; then cw_res=revert; break; fi
    if [ "$CW_SIG" = 1 ]; then cw_res=signal; break; fi
    sleep 1 2>/dev/null; cw_rc=$?
    if [ "$CW_SIG" = 1 ]; then cw_res=signal; break; fi
    case "$cw_rc" in 1|2|126|127) cw_res=keep; say "sleep does not work here: the changes are kept."; break ;; esac
    cw_i=$((cw_i + 1))
    case "$((cw_n - cw_i))" in 120|60|30|10) say "   ... $((cw_n - cw_i)) seconds left" ;; esac
  done
  trap on_signal INT TERM HUP
  trap - PIPE
  rm -f "$LOCKDIR/keep" "$LOCKDIR/revert"
  case "$cw_res" in
    keep) say "Kept: the changes stay." ;;
    revert) auto_rollback "you asked for it (--revert)" ;;
    signal) NOSCREEN=1; auto_rollback "this session was closed or interrupted during the safety window"; NOSCREEN=0 ;;
    *) auto_rollback "nobody confirmed within $cw_n seconds" ;;
  esac
}

# prod_guard : the production confirmation
prod_guard() {
  say ""
  say "PRODUCTION GUARD  |  $HOST ($OS)"
  say "  - $SX_TOTAL command(s) will CHANGE this server ($SX_RISKY flagged as risky)."
  say "  - A config snapshot is taken first:  sh $SX_SELF --restore-snapshot <folder>/snapshot"
  say "  - The run stops at the first failure; rollback mode: $ROLLBACK."
  [ "$CONFIRM" -gt 0 ] && say "  - Safety window: $CONFIRM seconds to confirm from a second login."
  say "  - Keep a second admin session open."
  if [ "$YES" = 1 ]; then
    [ "$CONFHOST" = "$HOST" ] || { err "--prod with -y also needs --confirm-host $HOST"; cleanup; rm -rf "$OUT"; exit 3; }
    return 0
  fi
  printf 'Type the host name (%s) to start: ' "$HOST"
  read pg_ans || pg_ans=''
  if [ "$pg_ans" != "$HOST" ]; then
    printf 'Cancelled. Nothing was changed.\n'
    cleanup; rm -rf "$OUT"
    exit 0
  fi
}

# post_checks : after the last command
post_checks() {
  [ "$DRY" = 0 ] && [ "$READONLY" = 0 ] || return 0
  snapshot_diff_report CONFIG_CHANGES.tsv
  [ "$INTERRUPTED" = 0 ] || return 0
  if [ "$ROLLBACK" != off ] || [ -n "$HEALTH" ]; then
    say ""
    say "Health check after the changes:"
    if health_check; then
      say "   -> healthy"
    else
      HEALTHBAD=1
      say "   -> NOT healthy"
    fi
    if [ "$ROLLBACK" != off ]; then
      if [ "$HEALTHBAD" = 1 ]; then auto_rollback "the health check failed"; return 0; fi
      if [ "$ROLLBACK" = fail ] && [ "$NFAIL" -gt 0 ]; then auto_rollback "$NFAIL command(s) failed (rollback mode: fail)"; return 0; fi
    fi
  fi
  if [ "$CONFIRM" -gt 0 ] && [ "$NPASS" -gt 0 ]; then confirm_window "$CONFIRM"; fi
  return 0
}

# do_signal keep|revert : from a second login, answer a waiting safety window
do_signal() {
  need_root "This must run as root."
  lock_dir
  if [ -f "$LOCKDIR/pid" ] && kill -0 "$(cat "$LOCKDIR/pid" 2>/dev/null)" 2>/dev/null; then
    : > "$LOCKDIR/$1" || { err "Cannot write $LOCKDIR/$1"; exit 3; }
    if [ "$1" = keep ]; then msg "Told the waiting run to keep its changes."; else msg "Told the waiting run to roll everything back."; fi
    exit 0
  fi
  err "No ScriptIX run is waiting on this server."
  exit 3
}

# do_snapshot_only : take the snapshot and stop
do_snapshot_only() {
  if [ "$DRY" = 1 ]; then
    msg "ScriptIX $SX_VERSION snapshot preview on $HOST ($OS): these paths would be kept:"
    snap_paths | while read -r sp_p; do if exists "$sp_p"; then msg "   $sp_p"; else msg "   $sp_p  (not on this server)"; fi; done
    exit 0
  fi
  need_root "A snapshot must run as root (it reads files like /etc/shadow)."
  take_lock || exit 3
  setup_out
  say "ScriptIX $SX_VERSION config snapshot on $HOST ($OS)"
  if ! take_snapshot; then say "The snapshot failed."; cleanup; exit 3; fi
  sn_tar="$OUT/snapshot_${HOST}_${STAMP}.tar"
  if have tar && (cd "$OUT" && tar -cf "$sn_tar" snapshot) 2>/dev/null; then say "Archive: $sn_tar"; fi
  say "Snapshot: $SNAP ($sn_files files, folder mode 0700: it holds password hashes)"
  say "Restore:  sh $SX_SELF --restore-snapshot $SNAP"
  cleanup
  trap - 0
  exit 0
}

# do_restore : put a snapshot back
do_restore() {
  case "$RESTORE" in /*) ;; *) RESTORE="$(pwd)/$RESTORE" ;; esac
  if [ "$DRY" = 0 ]; then need_root "Restoring a snapshot must run as root."; take_lock || exit 3; fi
  setup_out
  rs_src=$RESTORE
  case "$RESTORE" in
    *.tar)
      [ -f "$RESTORE" ] || { say "Not found: $RESTORE"; cleanup; exit 3; }
      if tar -tf "$RESTORE" 2>/dev/null | grep -E '^/|(^|/)\.\.(/|$)' > /dev/null; then
        say "Refused: $RESTORE has file names that point outside the snapshot."; cleanup; exit 3
      fi
      mkdir "$WORK/snapx" && (cd "$WORK/snapx" && tar -xf "$RESTORE") || { say "Cannot unpack $RESTORE"; cleanup; exit 3; }
      rs_src="$WORK/snapx/snapshot" ;;
    *) [ -d "$RESTORE/snapshot" ] && [ ! -f "$RESTORE/INDEX" ] && rs_src="$RESTORE/snapshot" ;;
  esac
  [ -f "$rs_src/INDEX" ] || { say "This is not a snapshot folder (no INDEX file): $RESTORE"; cleanup; exit 3; }
  say "ScriptIX $SX_VERSION restore of a config snapshot on $HOST ($OS): $rs_src"
  say "Taken on: $(awk -F "$TAB" '$1 == "META" { print $2 " at " $3 " (" $4 ")" }' "$rs_src/INDEX")"
  say ""
  say "These files differ from the snapshot:"
  restore_snapshot "$rs_src" manual 1; rs_r=$?
  if [ "$DRY" = 1 ]; then say ""; say "Preview only (--dry-run). Nothing was changed."; cleanup; trap - 0; exit 0; fi
  if [ "$YES" = 0 ] && ! confirm "Restore them now?"; then say "Cancelled. Nothing was changed."; cleanup; exit 0; fi
  # Preserve the server's current config before restoring an older snapshot.
  if ! prepare_recovery_snapshot; then cleanup; exit 3; fi
  say ""
  restore_snapshot "$rs_src" manual 0; rs_r=$?
  if [ "$rs_r" -ne 0 ] && [ "$SNAPDONE" = 1 ]; then
    say "Restore was incomplete; putting the server back to its pre-restore state..."
    restore_snapshot "$SNAP" rollback 0 || rs_r=4
    snapshot_diff_report CONFIG_CHANGES_AFTER_ROLLBACK.tsv
  else
    snapshot_diff_report CONFIG_CHANGES.tsv
  fi
  say ""
  say "Restore finished. Pre-restore snapshot: $SNAP. Log: $LOG"
  say "Reload or restart the services you changed (sshd, ...) if needed."
  cleanup
  trap - 0
  exit "$rs_r"
}

# ---- --undo ------------------------------------------------------------------------
do_undo() {
  [ -f "$UNDO" ] || { err "Manifest not found: $UNDO"; exit 3; }
  UNDO_DIR=$(cd "$(dirname "$UNDO")" && pwd)
  if [ "$DRY" = 0 ]; then need_root "Undo must run as root."; take_lock || exit 3; fi
  setup_out
  undo_prepare
  if [ -n "$UNDOONLY" ]; then un_w=" made by the rule(s) $UNDOONLY"; else un_w=''; fi
  say "ScriptIX $SX_VERSION undo on $HOST ($OS): $un_n recorded change(s)$un_w from $UNDO"
  if [ "$un_n" -eq 0 ]; then say "Nothing to put back. Nothing was changed."; cleanup; trap - 0; exit 0; fi
  if [ "$DRY" = 1 ]; then say "Preview only (--dry-run): nothing is changed."
  elif [ "$YES" = 0 ] && ! confirm "Restore them now?"; then say "Cancelled. Nothing was changed."; cleanup; exit 0; fi
  if [ "$DRY" = 0 ]; then
    if ! prepare_recovery_snapshot; then cleanup; exit 3; fi
  fi
  undo_run
  if [ "$un_bad" -gt 0 ] && [ "$SNAPDONE" = 1 ]; then
    say "Undo was incomplete; restoring the pre-undo configuration snapshot..."
    restore_snapshot "$SNAP" rollback 0 || un_bad=$((un_bad + 1))
    snapshot_diff_report CONFIG_CHANGES_AFTER_ROLLBACK.tsv
  else
    snapshot_diff_report CONFIG_CHANGES.tsv
  fi
  say ""
  if [ "$DRY" = 1 ]; then say "Preview finished: $un_n change(s) would be put back. Log: $LOG"
  else
    say "Undo finished: $un_ok restored, $un_bad failed. Pre-undo snapshot: $SNAP. Log: $LOG"
    say "Reload or restart the services you changed (sshd, ...) if needed."
  fi
  cleanup
  trap - 0
  [ "$un_bad" -gt 0 ] && exit 1
  exit 0
}

# ============================================================================
# The commands (generated from your rules; every value is a single-quoted literal)
# ============================================================================
run_all() {
:
{{ITEMS}}
}

# ============================================================================
# Main
# ============================================================================
case "$ACTION" in
  verify) do_verify ;;
  verifysig) do_verifysig ;;
  aixinfo) aix_info; exit $? ;;
  selftest) do_selftest ;;
  list) run_all; exit 0 ;;
  preflight) do_preflight ;;
  collectrun) do_collectrun ;;
  keep|revert) do_signal "$ACTION" ;;
esac

# All modifying runs, undo and restore actions get a fresh pre-operation snapshot.
# Refusal or inability to capture it prevents any configuration mutation.
confirm_recovery_optouts

trap on_signal INT TERM HUP
trap on_exit 0

[ "$ACTION" = undo ] && do_undo
[ "$ACTION" = restore ] && do_restore
[ "$ACTION" = snapshot ] && do_snapshot_only

if [ "$DRY" = 0 ] && [ "$READONLY" = 0 ] && { [ "$ACTION" = run ] || [ "$ACTION" = undo ] || [ "$ACTION" = restore ]; }; then
  need_root "A complete pre-change configuration snapshot requires root. Run as root, or preview first with: sh $SX_SELF --dry-run"
fi
if [ "$DRY" = 0 ] && [ "$NEEDROOT" = 1 ]; then
  need_root "Run this as root, or preview first with: sh $SX_SELF --dry-run"
fi
if [ "$DRY" = 0 ] && [ "$READONLY" = 0 ]; then
  take_lock || exit 3
fi
setup_out
printf '"schema_version","seq","id","title","severity","time","result","detail","rc","seconds","command","expected","output","mode","os","timeout","shell"\n' > "$CSV"

T_START=$(date '+%Y-%m-%dT%H:%M:%S')
AUDIT=$AUDITF
if [ "$DRY" = 0 ] && [ "$READONLY" = 0 ]; then
  # Gate 1: never start a change with no room for the log and the snapshot.
  gate_m=$(free_mb "$OUT")
  if [ -n "$gate_m" ] && [ "$gate_m" -lt "$MINFREE_MB" ]; then
    err "Only ${gate_m} MB free where the output goes (need ${MINFREE_MB} MB). No changes were made."
    err "cd to a larger file system and run again, or lower the limit once with SX_MINFREE_MB=NN."
    audit "refused reason=\"low disk space ${gate_m}MB\""
    cleanup; rm -rf "$OUT"; exit 3
  fi
fi
gate_req=0
if [ -e "$REQSIG" ] || [ -h "$REQSIG" ]; then
  gate_req=1
  gate_rp=$(trust_problem "$REQSIG")
  if [ -n "$gate_rp" ] && [ "$DRY" = 0 ] && [ "$READONLY" = 0 ]; then
    err "REFUSED: the policy file $REQSIG cannot be trusted: $gate_rp. No changes were made."
    audit "refused reason=\"policy file: $gate_rp\""
    cleanup; rm -rf "$OUT"; exit 3
  fi
fi
gate_appr=0
if [ -e "$REQAPPR" ] || [ -h "$REQAPPR" ]; then
  gate_appr=1
  gate_rp=$(trust_problem "$REQAPPR")
  if [ -n "$gate_rp" ] && [ "$DRY" = 0 ] && [ "$READONLY" = 0 ]; then
    err "REFUSED: the policy file $REQAPPR cannot be trusted: $gate_rp. No changes were made."
    audit "refused reason=\"policy file: $gate_rp\""
    cleanup; rm -rf "$OUT"; exit 3
  fi
fi
# four-eyes needs to know who wrote the script, so an approval requirement is also a signature requirement
if [ "$gate_appr" = 1 ] || [ "$REQAPPRFLAG" = 1 ]; then REQSIGFLAG=1; ALLOWUNSIGNED=0; fi
if [ "$DRY" = 0 ] && { [ "$PROD" = 1 ] || [ "$gate_req" = 1 ] || [ "$REQSIGFLAG" = 1 ]; } && [ "$READONLY" = 0 ]; then
  # Gate 2: signatures are OFF by default. The script must be signed by a trusted key only when --require-signature
  # is given or the administrator created $REQSIG. --prod always still requires the script to match its SHA-256.
  [ "$gate_req" = 1 ] && ALLOWUNSIGNED=0   # a server policy cannot be overridden from the command line
  if [ "$gate_req" = 1 ] || [ "$REQSIGFLAG" = 1 ]; then gate_s=-1; sig_check; gate_s=$?; else gate_s=9; fi
  case "$gate_s" in
    9) SIG_STATE=not_required ;;
    0) SIG_STATE=verified
       audit "signature_verified keyid=$SIG_KEYID signer=${SIG_SIGNER:-unknown}" ;;
    1|5) err "REFUSED: $SIG_WHY. No changes were made."
       audit "refused reason=\"script signature invalid\""
       cleanup; rm -rf "$OUT"; exit 3 ;;
    *) if [ "$ALLOWUNSIGNED" = 1 ]; then
         SIG_STATE=unsigned_override
         printf '%s\n' "Warning: running WITHOUT a verified signature (--allow-unsigned): $SIG_WHY." >&2
         audit "unsigned_override reason=\"$SIG_WHY\""
       else
         err "REFUSED: $SIG_WHY. A signature is required (--require-signature or $REQSIG) and this one does not verify. No changes were made."
         err "Sign the script in ScriptIX, copy SCRIPT.sig next to it and the public key to $SIGDIR/ ; or, with approval, add --allow-unsigned."
         audit "refused reason=\"script not signed: $SIG_WHY\""
         cleanup; rm -rf "$OUT"; exit 3
       fi ;;
  esac
  if [ "$gate_appr" = 1 ] || [ "$REQAPPRFLAG" = 1 ]; then
    # Gate 2b: four-eyes approval
    approval_check; gate_a=$?
    if [ "$gate_a" = 0 ] && [ "$APPR_KEYID" = "$SIG_KEYID" ]; then
      gate_a=1; APPR_WHY="the approval was made with the same key that signed the script (key id $SIG_KEYID): a second person must approve"
    fi
    if [ "$gate_a" = 0 ] && [ -n "$TICKET" ] && [ -n "$APPR_TICKET" ] && [ "$TICKET" != "$APPR_TICKET" ]; then
      gate_a=1; APPR_WHY="the approval is for ticket $APPR_TICKET, not $TICKET"
    fi
    if [ "$gate_a" = 0 ]; then
      APPR_STATE=approved
      [ -n "$TICKET" ] || TICKET=$APPR_TICKET
      audit "approval_verified keyid=$APPR_KEYID approver=${APPR_NAME:-unknown} ticket=${APPR_TICKET:--} author_keyid=$SIG_KEYID"
      msg "Approved by ${APPR_NAME:-unknown} (key id $APPR_KEYID)${APPR_TICKET:+ for $APPR_TICKET}."
    else
      err "REFUSED: $APPR_WHY. A second person's approval is required (--require-approval or $REQAPPR). No changes were made."
      [ "$gate_a" = 2 ] && err "Ask an approver to run: scriptix-cli approve $(basename "$SX_SELF") --key APPROVER.key --ticket CHG... and copy $(basename "$SX_SELF").approval next to the script."
      audit "refused reason=\"approval: $APPR_WHY\""
      cleanup; rm -rf "$OUT"; exit 3
    fi
  fi
  integrity_check; gate_i=$?
  case "$gate_i" in
    1) err "REFUSED: this script was changed after ScriptIX generated it (--verify shows the details). No changes were made."
       audit "refused reason=\"script integrity check failed\""
       cleanup; rm -rf "$OUT"; exit 3 ;;
    2) printf '%s\n' "Warning: integrity could only be checked with the weak POSIX cksum on this server." >&2 ;;
    3) printf '%s\n' "Warning: script integrity could not be checked here (script piped in, or no checksum tool)." >&2 ;;
  esac
fi
if [ -n "$WINDOW" ] && [ "$DRY" = 0 ] && [ "$READONLY" = 0 ]; then
  window_ok || {
    err "Outside the change window $WINDOW (it is $(date +%H:%M)). No changes were made."
    audit "refused reason=\"outside change window $WINDOW\""
    cleanup; rm -rf "$OUT"; exit 3
  }
fi
if [ -n "$EXARG" ]; then EXFILE=$EXARG; elif [ -f "$EXDEFAULT" ]; then EXFILE=$EXDEFAULT; fi
if [ -n "$EXFILE" ]; then
  gate_p=$(exfile_problem "$EXFILE")
  if [ -n "$gate_p" ]; then
    err "REFUSED: the exceptions file $EXFILE cannot be trusted: $gate_p. No changes were made."
    audit "refused reason=\"exceptions file: $gate_p\""
    cleanup; rm -rf "$OUT"; exit 3
  fi
fi
say "ScriptIX $SX_VERSION  |  $SX_KIND script  |  host $HOST ($OS)  |  user $(id -un 2>/dev/null)  |  $(date)"
[ "$OS" != AIX ] || say "AIX release: ${AIX_VERSION:-unknown}  oslevel: ${AIX_OSLEVEL:-unknown}  profile: $AIX_PROFILE"
if [ "$DRY" = 1 ]; then sx_m="DRY RUN (nothing is changed)"; else sx_m=RUN; fi
if [ "$STOP" = 1 ]; then sx_s=yes; else sx_s=no; fi
say "Mode: $sx_m   Stop at first failure: $sx_s   Timeout per command: ${TIMEOUT}s"
[ "$AIXSTRICT" = 1 ] && say "AIX Strict: enabled (AIX host required; POSIX sh / default AIX Korn shell; known non-portable constructs blocked at generation)"
[ "$MAXCOMPAT" = 1 ] && say "MAX Compatibility: enabled (profile: $MAXPROFILE; POSIX shell / conservative base utilities; arbitrary external commands still require target validation)"
[ -n "$ONLY" ] && say "Only: $ONLY"
[ -n "$SKIP" ] && say "Skip: $SKIP"
say "Output: $OUT/"
[ -z "$TICKET" ] || say "Change ticket: $TICKET   Operator: $SX_OPER"
[ -z "$WINDOW" ] || say "Change window: $WINDOW"
[ -z "$EXFILE" ] || say "Exceptions: $EXFILE ($(grep -v '^[[:space:]]*#' "$EXFILE" | grep -c '[^[:space:]]') entries; a rule with a valid one is skipped until its date)"
[ "$VERBOSE" = 1 ] && say "Live progress: on. Every command shows when it starts, a line every ${VB_EVERY}s while it runs, and how it ended. Use -q for only the results."

if [ "$DRY" = 0 ] && [ "$PROD" = 1 ] && [ "$READONLY" = 0 ]; then
  prod_guard
elif [ "$DRY" = 0 ] && [ "$YES" = 0 ]; then
  say ""
  if [ "$READONLY" = 1 ]; then
    say "This runs $SX_TOTAL check command(s) on $HOST. Checks should not change anything."
    sx_q="Run the checks?"
  else
    say "This runs $SX_TOTAL command(s) on $HOST that CHANGE the system ($SX_RISKY flagged as risky)."
    say "Files changed by ScriptIX helpers are backed up to $BAK first, and can be"
    say "restored with --undo."
    say "A mandatory config snapshot is taken first (/etc plus platform cron configuration and selected extra paths)."
    say "ScriptIX also records helper changes. Automatic rollback is enabled by default (mode: $ROLLBACK)."
    say "The snapshot is a file-level recovery point; packages, account databases outside captured files,"
    say "running processes and external data are not universally reversible. Review the change report."
    say "Tip: run --dry-run first, and keep a second admin session open."
    sx_q="Apply?"
  fi
  if ! confirm "$sx_q"; then
    printf 'Cancelled. Nothing was changed.\n'
    cleanup; rm -rf "$OUT"
    exit 0
  fi
fi

SX_STARTED=1; step lock-and-start
dbg "settings version=$SX_VERSION kind=$SX_KIND shell=${BASH_VERSION:+bash}${BASH_VERSION:-sh} os=$OS host=$HOST dry=$DRY yes=$YES prod=$PROD readonly=$READONLY rollback=$ROLLBACK stop=$STOP timeout=$TIMEOUT confirm=$CONFIRM only=$ONLY skip=$SKIP verbose=$VERBOSE minfree=${MINFREE_MB}MB ticket=${TICKET:--}"
audit "started mode=$([ "$DRY" = 1 ] && echo dry-run || { [ "$READONLY" = 1 ] && echo checks || echo apply; }) prod=$PROD planned=$SX_TOTAL"
if [ "$DRY" = 0 ] && [ "$READONLY" = 0 ]; then
  step snapshot
  prepare_recovery_snapshot || { audit "snapshot_failed"; cleanup; exit 3; }
  audit "snapshot_ready files=${sn_files:-?}"
  hc_baseline
fi

{{OVAL}}
step commands
run_all
step post-checks
post_checks
step report
finish
cleanup
trap - 0
exit "$(final_rc)"
