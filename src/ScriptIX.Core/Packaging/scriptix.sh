#!/bin/sh
# scriptix {{PKGVERSION}} - runs the ScriptIX scripts installed on this server.
# Strict POSIX sh: AIX 4.1+ Korn shell (ksh88), dash, bash, ksh93, mksh, busybox ash.

# ---- safe environment --------------------------------------------------------
PATH=/usr/bin:/bin:/usr/sbin:/sbin
[ -d /usr/xpg4/bin ] && PATH=/usr/xpg4/bin:$PATH
export PATH
LC_ALL=C; LANG=C; export LC_ALL LANG
unset CDPATH ENV BASH_ENV TMPDIR LIBPATH LD_LIBRARY_PATH LD_PRELOAD LD_AUDIT DYLD_LIBRARY_PATH DYLD_INSERT_LIBRARIES
IFS=$(printf ' \t\n.'); IFS=${IFS%.}
NL=$(printf '\n.'); NL=${NL%.}
unset PERL5LIB PERL5OPT PERLLIB PERL5DB
UMASK0=$(umask)
umask 077
ORIG=$(pwd 2>/dev/null) || ORIG=/

VERSION='{{PKGVERSION}}'
LIB=/usr/share/scriptix/scripts
SCAPLIB=/usr/share/scriptix/lib
STATE=/var/lib/scriptix
RUNS=$STATE/runs
KEEP=30
TMPD=''; LOCKED=0; SSH_ON=0; OSCAP=0; SSH_FILE=''
CRONCMD='/usr/bin/scriptix scan -q'
OS=$(uname -s 2>/dev/null)

msg() { printf '%s\n' "$*"; }
err() { printf '%s\n' "$*" >&2; }
die() { err "scriptix: $1"; leave "${2:-1}"; }
# exit; the oscap names (scriptix xccdf eval ...) have oscap's exit codes: 0 passed, 2 a rule failed, 1 error
leave() {
  if [ "$OSCAP" = 1 ]; then case "$1" in 0) exit 0 ;; 1) exit "${2:-2}" ;; *) exit 1 ;; esac; fi
  exit "$1"
}
# set at the top, not in a function: in ksh88 a function's own exit trap runs when the function ends
tidy() {
  [ "$SSH_ON" = 1 ] && ssh_end
  [ -n "$TMPD" ] && rm -rf "$TMPD"
  [ "$LOCKED" = 1 ] && rm -rf "$STATE/lock"
  return 0
}
trap 'tidy' 0
trap 'tidy; trap - 0; exit 4' 1 2 15
have() {
  for hv_d in /usr/bin /bin /usr/sbin /sbin; do
    if [ -f "$hv_d/$1" ] && [ -x "$hv_d/$1" ]; then return 0; fi
  done
  return 1
}

usage() {
  cat <<'EOF'
scriptix - run the ScriptIX scripts on this server, or on others over ssh

  scriptix list                     scripts on this server
  scriptix scan [NAME...] [-q]      run the check scripts (they change nothing)
       --ticket REF   --no-syslog   --debug    as for apply, below
       --ship DEST    also send the reports of each scan to another server or folder
  scriptix status                   last result of every script
  scriptix results [NAME] [--all]   failed rules of the last run (--all: every rule)
  scriptix diff [NAME]              what changed between the last two runs
  scriptix export [NAME] [--stamp]  print the last results file (CSV; --stamp: its time first)

 SCAP files (data stream, XCCDF, OVAL), as with oscap
  scriptix content                  the SCAP files on this server
  scriptix info [FILE]              what is in a file, with its profiles
  scriptix eval --profile P [FILE]  scan this server with it (no FILE: the one made for this system)
       --report F.html   --results F.xml   --results-arf F.xml   --csv F   files to write
       --tailoring-file F   --set NAME=VALUE   --rule ID   --skip-rule ID   --benchmark-id ID
       --remediate       fix what failed (it asks first, -y: no question), then scan again.
                         A pre-change config snapshot and failure rollback are automatic; keep an independent backup for packages, databases and external state.
       -v   every command and its output            -q   only the last line
  scriptix add FILE.xml --profile P [--name N]   keep it as a check script, for scan, schedule and ssh
  scriptix report [NAME | RESULTS]  a web page of the last run (--html F, --results F, --results-arf F, --csv F)
  scriptix guide [FILE] --profile P [--out F.html]   the rules as a web page
  scriptix fix [FILE] --profile P [--type bash|ansible|...] [--results NAME|F] [--out F]
       --type script     a ScriptIX script of the fixes, with a log of each (preview lists them)
  scriptix tailor [FILE] --profile P [--select ID] [--unselect ID] [--set NAME=VALUE] --out F.xml
  scriptix validate FILE            find mistakes in a file
  scriptix xccdf eval | validate | generate guide, fix, report    the same, under the names oscap uses

  scriptix ssh [USER@]HOST...       run the check scripts on other servers (they need nothing installed)
       -c FILE --profile P           scan them with a SCAP file
       --out DIR  a report of each server in this folder
       -f FILE    servers from a file, one per line     -s NAME    only this script
       -i KEY     ssh key file                          -p PORT    ssh port (or HOST:PORT)
       --sudo     for a user that is not root           -q         only the summary
       --via M    how the script is copied: pipe (default), scp, scp-old, sftp or rsync
                  (without --via a terminal is asked when a script changes the servers)
       --jump H   go through a bastion first: user@bastion[:port], several hops separated by commas
       --ssh-opt K=V   an extra ssh option for old servers, e.g. HostKeyAlgorithms=+ssh-rsa (repeat it for more)
       --apply NAME   run a script that changes them (each asks first, -y: no question)
       --ticket REF   a change ticket, recorded on each server (log, audit trail, syslog)
       --ship DEST    also send each server's reports to a collector (see scriptix ship); --ship-key/-port/-when
       --max-fail N   stop starting new servers after N have failed (--apply: 1, so a bad change
                      reaches one server, not all; checks: 0 = never stop)   --continue-on-fail
       --window HH:MM-HH:MM   change window; each server refuses to change outside it
       --no-syslog    keep the audit events out of syslog on the servers
  scriptix servers                  last result of every server
       results, diff and export take  --host HOST  for one of them

  scriptix preflight [NAME]         is this server ready? privileges, script integrity, disk space, lock, tools
                                    (read-only; exit 0 ready, 3 not ready). Do this before the first apply.
  scriptix preview NAME             show what a script would change
  scriptix apply NAME [OPTIONS]     run a script that changes the server (it asks first)
  scriptix undo [MANIFEST]          put back what the last apply changed
                                    --only ID,ID  undo only those rules    --dry-run  show, change nothing
  scriptix snapshot NAME            back up the config files and system state now (no change made)
  scriptix exceptions [list]        accepted risks: rules to skip, with owner, reason and expiry date
  scriptix exceptions add ID --until YYYY-MM-DD --reason TEXT [--owner NAME] [--ticket REF]
  scriptix exceptions remove ID
  scriptix ship DEST... [NAME]      send the last reports and logs of NAME to another server or folder
                                    DEST is [USER@]HOST:DIR (ssh key login) or an absolute folder (NFS share).
                                    The originals stay here. Never sent: snapshots and backups.
       --ship-key FILE  --ship-port N  --ship-when always|fail
  scriptix collect [NAME] --to DEST [--include CATS] [--to DEST2 --include CATS2]   verified copy of the last run to a collector
                                    DEST is [USER@]HOST[:PORT] (ssh key login) or an absolute folder. CATS: reports,csv,summary,
                                    logs,audit,debug,changes or all. Layout: DIR/HOST/YYYY/MM/DD/RUN-ID/ with manifest.json.
                                    Nothing is overwritten; the originals stay here; snapshots/backups are never sent.
       --dir DIR  --group G  --key FILE  --known-hosts FILE  --allow-unverified  --list  --status  --retry
  scriptix audit [NAME]             who ran what: the audit trail of the last run (the same lines go to syslog)
  scriptix summary [NAME]           the last run as JSON: state, exit code, counts, ticket, folder
  scriptix restore NAME DIR|TAR     put every backed-up config file back (-y: no questions)
                                    Production options of apply: --prod --rollback off|fail|health
                                    --confirm-window SEC --health-cmd CMD --snapshot-paths /a,/b
                                    --ticket REF (change ticket, kept in the log, audit trail and syslog)
                                    --require-signature (optional; off by default) --collect DEST (see scriptix collect)
                                    --debug (debug_*.txt for a bug report) --no-syslog --preflight
                                    --no-snapshot. After a window starts: scriptix apply NAME --keep | --revert

  scriptix add FILE.sh              add a script made by ScriptIX (or a SCAP file, see above)
  scriptix remove NAME              remove an added script
  scriptix verify                   check that no script was changed
  scriptix selftest                 check that this server has every tool needed

  scriptix schedule daily HH:MM     scan every day
  scriptix schedule weekly DAY HH:MM   scan every week (DAY: mon ... sun)
  scriptix schedule off             stop the scheduled scan
  scriptix schedule                 show the schedule
  scriptix version

Run it as root. Results are kept in /var/lib/scriptix (the last 30 scans).
ssh asks for passwords itself. They are never stored.
Exit codes: 0 all passed, 1 a rule failed, 2 usage error, 3 cannot run (not root, lock held, low disk space,
            script changed), 4 interrupted, 5 rolled back automatically (apply).
Scanning needs only sh and awk. SCAP commands require Perl 5.8+; legacy AIX may need Perl installed separately.
EOF
}

# ---- helpers -------------------------------------------------------------------
need_root() {
  [ "$(id -u 2>/dev/null)" = 0 ] || die "run this as root" 3
  mkdir -p "$STATE/scripts" "$STATE/runs" "$STATE/content" || die "cannot create $STATE" 3
  chmod 700 "$STATE" "$STATE/scripts" "$STATE/runs" "$STATE/content"
}
good_name() {
  case "$1" in
    ''|.*|-*|*[!A-Za-z0-9._-]*) return 1 ;;
  esac
  return 0
}
# all_scripts : "NAME FILE" for every script, added ones first
all_scripts() {
  for as_d in "$STATE/scripts" "$LIB"; do
    [ -d "$as_d" ] || continue
    for as_f in "$as_d"/*.sh; do
      [ -f "$as_f" ] || continue
      as_n=${as_f##*/}; as_n=${as_n%.sh}; as_n=${as_n#scriptix_}
      good_name "$as_n" && printf '%s %s\n' "$as_n" "$as_f"
    done
  done
}
# find_script NAME : prints the file
find_script() {
  fs_n=${1#scriptix_}; fs_n=${fs_n%.sh}
  fs_f=$(all_scripts | awk -v n="$fs_n" '$1 == n { print $2; exit }')
  [ -n "$fs_f" ] || return 1
  printf '%s\n' "$fs_f"
}
# the first READONLY= line is the app's own; a later one could be part of a rule
is_check() { [ "$(sed -n 's/^READONLY=//p' "$1" | head -n 1)" = 1 ]; }
check_names() { all_scripts | while read cn_n cn_f; do is_check "$cn_f" && printf '%s\n' "$cn_n"; done; }
# runs NAME : run folders, oldest first (sorted by the time in the name)
runs() {
  [ -d "$RUNS/$1" ] || return 0
  ls "$RUNS/$1" | grep '^scriptix_' | grep -v '^scriptix_undo_' |
    sed -n 's/^\(.*_\([0-9]\{8\}_[0-9]\{6\}\)\)$/\2 \1/p' | sort | awk '{ print $2 }'
}
csv_of() { for co_f in "$1"/results_*.csv; do [ -f "$co_f" ] && printf '%s\n' "$co_f"; done | head -n 1; }
# last_csv NAME [N] : the Nth newest results file (1 = newest)
last_csv() {
  lc_n=${2:-1}
  for lc_d in $(runs "$1" | awk '{ a[NR] = $0 } END { for (i = NR; i > 0; i--) print a[i] }'); do
    lc_f=$(csv_of "$RUNS/$1/$lc_d")
    [ -n "$lc_f" ] || continue
    if [ "$lc_n" -le 1 ]; then printf '%s\n' "$lc_f"; return 0; fi
    lc_n=$((lc_n - 1))
  done
  return 1
}
# the first N fields of a CSV line whose fields are all in quotes
CSVAWK='
function fields(s, n,   i, c, v, p) {
  for (i = 1; i <= n; i++) {
    v = ""
    s = substr(s, 2)
    while ((p = index(s, "\"")) > 0) {
      v = v substr(s, 1, p - 1)
      c = substr(s, p + 1, 1)
      if (c == "\"") { v = v "\""; s = substr(s, p + 2) } else { s = substr(s, p + 2); break }
    }
    if (p == 0) { v = v s; s = "" }
    F[i] = v
  }
}'
# counts FILE : "passed failed skipped"
counts() {
  awk "$CSVAWK"' NR > 1 { fields($0, 7); if (F[7] == "PASS") p++; else if (F[7] == "FAIL") f++; else s++ }
    END { print p + 0, f + 0, s + 0 }' "$1"
}
when_of() { printf '%s\n' "$1" | sed 's/^.*_\([0-9]\{4\}\)\([0-9][0-9]\)\([0-9][0-9]\)_\([0-9][0-9]\)\([0-9][0-9]\)[0-9][0-9]\.csv$/\1-\2-\3 \4:\5/'; }
pick_name() {   # the script a command is about: the given one, or the only (first) check script
  if [ -n "$1" ]; then
    pn_n=${1#scriptix_}; pn_n=${pn_n%.sh}
    good_name "$pn_n" || die "bad script name: $1" 2
  elif [ "$RUNS" != "$STATE/runs" ]; then
    # another server: the first check script that was run there
    pn_n=''
    for pn_i in $(check_names) $(ls "$RUNS"); do
      if [ -z "$pn_n" ] && last_csv "$pn_i" > /dev/null; then pn_n=$pn_i; fi
    done
    [ -n "$pn_n" ] || die "$pn_h has no results" 3
  else
    pn_n=$(check_names | head -n 1)
    [ -n "$pn_n" ] || die "no check script is installed (scriptix add FILE.sh)" 3
  fi
}
# use_host HOST : look at the results of another server
use_host() {
  SSH_PORT=''
  split_target "$1" || die "bad server name: $1" 2
  pn_h=$1; RUNS=$STATE/hosts/$tg_dir
  [ -d "$RUNS" ] || die "no results of $1 yet (see: scriptix servers)" 3
}
lock() {
  if ! mkdir "$STATE/lock" 2>/dev/null; then
    lk_p=$(cat "$STATE/lock/pid" 2>/dev/null)
    case "$lk_p" in *[!0-9]*) lk_p='' ;; esac
    if [ -n "$lk_p" ] && kill -0 "$lk_p" 2>/dev/null; then die "another scan is running (pid $lk_p)" 3; fi
    [ -n "$lk_p" ] || sleep 2   # perhaps it was made just now
    lk_q=$(cat "$STATE/lock/pid" 2>/dev/null)
    [ "$lk_p" = "$lk_q" ] || die "another scan is running" 3
    rm -rf "$STATE/lock"
    mkdir "$STATE/lock" 2>/dev/null || die "cannot lock $STATE" 3
  fi
  LOCKED=1
  printf '%s\n' $$ > "$STATE/lock/pid"
}

# ---- commands ------------------------------------------------------------------
do_list() {
  need_root
  ls_any=0
  while read ls_n ls_f; do
    [ -n "$ls_n" ] || continue
    ls_any=1
    if is_check "$ls_f"; then ls_k='check  (changes nothing)'; else ls_k='apply  (changes the server)'; fi
    case "$ls_f" in "$LIB"/*) ls_w=package ;; *) ls_w=added ;; esac
    ls_t=$(sed -n 's/^SX_TOTAL=//p' "$ls_f" | head -n 1)
    printf '%-24s %-28s %5s commands  %s\n' "$ls_n" "$ls_k" "$ls_t" "$ls_w"
  done <<EOF
$(all_scripts)
EOF
  [ "$ls_any" = 1 ] || msg "No scripts yet. Add one with: scriptix add FILE.sh"
}

do_scan() {
  need_root
  sc_q=0; sc_names=''; sc_x=''; sc_w=''; sc_w2=''
  for sc_a in "$@"; do
    if [ -n "$sc_w2" ]; then
      case "$sc_a" in ''|*[!A-Za-z0-9@._:/~-]*) die "bad value for $sc_w2: $sc_a" 2 ;; esac
      sc_x="$sc_x $sc_w2=$sc_a"; sc_w2=''; continue
    fi
    if [ -n "$sc_w" ]; then
      good_ticket "$sc_a" || die "--ticket is up to 64 letters, digits, dot, underscore, slash or hyphen" 2
      sc_x="$sc_x --ticket=$sc_a"; sc_w=''; continue
    fi
    case "$sc_a" in
      -q|--quiet) sc_q=1 ;;
      --ticket) sc_w=1 ;;
      --ticket=*) good_ticket "${sc_a#--ticket=}" || die "--ticket is up to 64 letters, digits, dot, underscore, slash or hyphen" 2
        sc_x="$sc_x $sc_a" ;;
      --no-syslog|--debug) sc_x="$sc_x $sc_a" ;;
      --ship|--ship-key|--ship-port|--ship-when) sc_w2=$sc_a ;;
      --ship=*|--ship-key=*|--ship-port=*|--ship-when=*) sc_x="$sc_x $sc_a" ;;
      -*) die "unknown option: $sc_a" 2 ;;
      *) sc_a=${sc_a#scriptix_}; sc_a=${sc_a%.sh}
         good_name "$sc_a" || die "bad script name: $sc_a" 2
         sc_names="$sc_names $sc_a" ;;
    esac
  done
  [ -z "$sc_w" ] || die "--ticket needs a reference" 2
  [ -z "$sc_w2" ] || die "$sc_w2 needs a value" 2
  [ -n "$sc_names" ] || sc_names=$(check_names)
  [ -n "$sc_names" ] || die "no check script is installed (scriptix add FILE.sh)" 3
  lock
  sc_rc=0
  for sc_n in $sc_names; do
    sc_f=$(find_script "$sc_n") || { err "scriptix: no script named $sc_n"; sc_rc=3; continue; }
    is_check "$sc_f" || { err "scriptix: $sc_n changes the server. Use: scriptix apply $sc_n"; sc_rc=3; continue; }
    if ! sh "$sc_f" --verify >/dev/null 2>&1; then
      err "scriptix: $sc_n was changed, or it cannot be verified. Not run. See: scriptix verify"
      sc_rc=3; continue
    fi
    mkdir -p "$STATE/runs/$sc_n" && cd "$STATE/runs/$sc_n" || { sc_rc=3; continue; }
    # run folders are named by the second: never two in the same one
    case "$(runs "$sc_n" | tail -n 1)" in *_$(date +%Y%m%d_%H%M%S)) sleep 1 ;; esac
    sc_old=$(last_csv "$sc_n")
    if [ "$sc_q" = 1 ]; then sh "$sc_f" -y $sc_x >/dev/null 2>&1 </dev/null; sc_r=$?
    else sh "$sc_f" -y $sc_x </dev/null; sc_r=$?; fi
    sc_new=$(last_csv "$sc_n")
    cd /
    if [ "$sc_new" = "$sc_old" ] || [ -z "$sc_new" ]; then
      err "scriptix: $sc_n did not finish (exit code $sc_r)"; sc_rc=3; continue
    fi
    sc_c=$(counts "$sc_new")
    sc_line=$(printf '%s\n' "$sc_c" | awk -v n="$sc_n" '{ printf "%s: %d passed, %d failed, %d skipped", n, $1, $2, $3 }')
    [ "$sc_q" = 1 ] || msg "$sc_line"
    have logger && logger -t scriptix -p auth.notice "$sc_line" 2>/dev/null
    case "$sc_r" in
      0) ;;
      1) [ "$sc_rc" = 0 ] && sc_rc=1 ;;
      *) sc_rc=3 ;;
    esac
    prune "$sc_n"
  done
  exit "$sc_rc"
}

# prune NAME : keep the newest scans. Only folders of check scripts are ever removed.
prune() {
  pr_t=$(runs "$1" | wc -l | tr -d ' ')
  [ "$pr_t" -gt "$KEEP" ] || return 0
  for pr_d in $(runs "$1" | head -n "$((pr_t - KEEP))"); do
    case "$pr_d" in
      scriptix_*[!A-Za-z0-9._-]*) ;;
      scriptix_check_*|scriptix_oscap_*) rm -rf "$RUNS/$1/$pr_d" ;;
    esac
  done
}

do_status() {
  need_root
  printf '%-36s %-17s %7s %7s %8s\n' SCRIPT 'LAST RUN' PASSED FAILED SKIPPED
  all_scripts | while read st_n st_f; do
    st_c=$(last_csv "$st_n")
    if [ -z "$st_c" ]; then printf '%-36s %s\n' "$st_n" "never"; continue; fi
    set -- $(counts "$st_c")
    printf '%-36s %-17s %7s %7s %8s\n' "$st_n" "$(when_of "$st_c")" "$1" "$2" "$3"
  done
  # scans with a SCAP file
  for st_d in "$STATE"/runs/*; do
    st_n=${st_d##*/}
    case "$st_n" in *_fix|undo|'*') continue ;; esac
    find_script "$st_n" > /dev/null && continue
    st_c=$(last_csv "$st_n") || continue
    set -- $(counts "$st_c")
    printf '%-36s %-17s %7s %7s %8s\n' "$st_n" "$(when_of "$st_c")" "$1" "$2" "$3"
  done
  msg ""
  show_schedule
}

do_results() {
  need_root
  rs_all=0; rs_n=''
  while [ $# -gt 0 ]; do
    case "$1" in
      --all) rs_all=1 ;;
      --host) [ $# -ge 2 ] || die "--host needs a server" 2; use_host "$2"; shift ;;
      -*) die "unknown option: $1" 2 ;;
      *) rs_n=$1 ;;
    esac
    shift
  done
  pick_name "$rs_n"
  rs_f=$(last_csv "$pn_n") || die "$pn_n was not run yet" 3
  msg "${pn_h:+$pn_h, }$pn_n, $(when_of "$rs_f")"
  awk -v all="$rs_all" "$CSVAWK"' NR > 1 { fields($0, 8)
      if (F[7] == "PASS") p++; else if (F[7] == "FAIL") f++; else s++
      if (all == 1 || F[7] == "FAIL") printf "%-8s %-14s %-40s %s\n", F[7], F[8], F[3], F[4] }
    END { printf "%d passed, %d failed, %d skipped\n", p, f, s }' "$rs_f"
  msg "Full results: $rs_f"
}

do_diff() {
  need_root
  df_n=''
  while [ $# -gt 0 ]; do
    case "$1" in
      --host) [ $# -ge 2 ] || die "--host needs a server" 2; use_host "$2"; shift ;;
      -*) die "unknown option: $1" 2 ;;
      *) df_n=$1 ;;
    esac
    shift
  done
  pick_name "$df_n"
  df_new=$(last_csv "$pn_n") || die "$pn_n was not run yet" 3
  df_old=$(last_csv "$pn_n" 2) || die "$pn_n was run only once" 3
  msg "${pn_h:+$pn_h, }$pn_n: $(when_of "$df_old")  ->  $(when_of "$df_new")"
  awk "$CSVAWK"' FNR == 1 { file++; next }
    { fields($0, 7) }
    file == 1 { old[F[3]] = F[7]; next }
    { seen[F[3]] = 1
      if (!(F[3] in old)) { printf "%-8s -> %-8s %-40s %s\n", "(new)", F[7], F[3], F[4]; n++ }
      else if (old[F[3]] != F[7]) { printf "%-8s -> %-8s %-40s %s\n", old[F[3]], F[7], F[3], F[4]; n++ } }
    END { for (k in old) if (!(k in seen)) { printf "%-8s -> %-8s %s\n", old[k], "(gone)", k; n++ }
      printf "%d difference(s)\n", n }' "$df_old" "$df_new"
}

do_export() {
  need_root
  ex_n=''; ex_s=0
  while [ $# -gt 0 ]; do
    case "$1" in
      --stamp) ex_s=1 ;;
      --host) [ $# -ge 2 ] || die "--host needs a server" 2; use_host "$2"; shift ;;
      -*) die "unknown option: $1" 2 ;;
      *) ex_n=$1 ;;
    esac
    shift
  done
  pick_name "$ex_n"
  ex_f=$(last_csv "$pn_n") || die "$pn_n was not run yet" 3
  [ "$ex_s" = 1 ] && printf '%s\n' "$ex_f" | sed 's/^.*_\([0-9]\{8\}_[0-9]\{6\}\)\.csv$/#scriptix \1/'
  cat "$ex_f"
}

# ext_sig FILE : checks FILE.sig from OUTSIDE the script, so a tampered script cannot skip the check.
#   0 verified by a trusted key in /etc/scriptix/trusted_keys   1 a signature is present and does NOT verify
#   2 cannot tell (no .sig, no openssl, no trusted key)
ext_sig() {
  es_s="$1.sig"; es_k=/etc/scriptix/trusted_keys
  [ -f "$es_s" ] || return 2
  have openssl || return 2
  [ -d "$es_k" ] && [ ! -h "$es_k" ] || return 2
  es_t="$STATE/.sig.$$"
  sed '/^#/d' "$es_s" | tr -d ' \t\r\n' | fold -w 64 > "$es_t.b64"; echo >> "$es_t.b64"
  if ! openssl base64 -d -in "$es_t.b64" -out "$es_t.bin" 2>/dev/null || [ ! -s "$es_t.bin" ]; then rm -f "$es_t.b64" "$es_t.bin"; return 1; fi
  es_n=0
  for es_p in "$es_k"/*.pem; do
    [ -f "$es_p" ] && [ ! -h "$es_p" ] || continue
    es_n=1
    if openssl dgst -sha256 -verify "$es_p" -signature "$es_t.bin" "$1" >/dev/null 2>&1; then rm -f "$es_t.b64" "$es_t.bin"; return 0; fi
  done
  rm -f "$es_t.b64" "$es_t.bin"
  [ "$es_n" = 1 ] && return 1
  return 2
}

do_apply() {
  need_root
  [ $# -ge 1 ] || die "which script? See: scriptix list" 2
  ap_f=$(find_script "$1") || die "no script named $1" 2
  ap_n=${1#scriptix_}; ap_n=${ap_n%.sh}
  shift
  ap_prod=''; ap_un=''
  for ap_a in "$@"; do
    case "$ap_a" in --prod) ap_prod=1 ;; --allow-unsigned) ap_un=1 ;; esac
  done
  # The script cannot vouch for itself (an edited script can simply skip its own checks),
  # so this installed command verifies the detached signature before the script ever starts.
  ap_s=2
  # Signatures are off by default: checked only when the server requires them, or --require-signature is given.
  case " $* " in *" --require-signature "*) ap_rq=1 ;; *) ap_rq='' ;; esac
  # four-eyes approval is checked by the script itself, which is only trustworthy once its signature verified here
  ap_pol=''
  if [ -e /etc/scriptix/require_signed ] || [ -e /etc/scriptix/require_approval ]; then ap_pol=1; fi
  case " $* " in *" --require-approval "*) ap_rq=1; ap_un='' ;; esac
  [ -e /etc/scriptix/require_approval ] && ap_un=''
  if [ -n "$ap_rq" ] || [ -n "$ap_pol" ]; then ext_sig "$ap_f"; ap_s=$?; fi
  if [ "$ap_s" = 2 ] && [ -n "$ap_rq" ] && [ -z "$ap_un" ] && [ -z "$ap_pol" ]; then
    die "$ap_n cannot be verified (no SCRIPT.sig, no openssl, or no trusted key in /etc/scriptix/trusted_keys) and $(case " $* " in *" --require-signature "*) echo --require-signature ;; *) echo --require-approval ;; esac) was given. Not run." 3
  fi
  if [ "$ap_s" = 1 ]; then die "$ap_n has a signature that does NOT verify against /etc/scriptix/trusted_keys: it was changed or signed by another key. Not run." 3; fi
  if [ "$ap_s" = 2 ] && [ -n "$ap_pol" ]; then
    die "$ap_n cannot be verified and /etc/scriptix/require_signed or /etc/scriptix/require_approval is set on this server: every modifying run needs a valid signature. Not run." 3
  fi
  sh "$ap_f" --verify >/dev/null 2>&1 || die "$ap_n was changed, or it cannot be verified. Not run. See: scriptix verify" 3
  mkdir -p "$STATE/runs/$ap_n" && cd "$STATE/runs/$ap_n" || exit 3
  exec sh "$ap_f" "$@"
}

do_undo() {
  need_root
  un_m=''; un_y=''; un_w=''; un_x=''; un_dry=''
  for un_a in "$@"; do
    if [ -n "$un_w" ]; then un_x="$un_x $un_a"; un_w=''; continue; fi
    case "$un_a" in
      -y|--yes) un_y=--yes ;;
      --dry-run) un_dry=--dry-run ;;
      --only) un_w=1; un_x="$un_x --undo-only" ;;
      -*) die "unknown option: $un_a" 2 ;;
      *) un_m=$un_a ;;
    esac
  done
  [ -z "$un_w" ] || die "--only needs rule ids" 2
  if [ -z "$un_m" ]; then
    # newest change list that was not undone yet
    un_m=$(for un_f in "$STATE"/runs/*/scriptix_*/changes_*.manifest; do
        [ -f "$un_f" ] && [ ! -f "$un_f.undone" ] && printf '%s\n' "$un_f"
      done | sed -n 's/^\(.*_\([0-9]\{8\}_[0-9]\{6\}\)\.manifest\)$/\2 \1/p' | sort | tail -n 1 | awk '{ print $2 }')
    [ -n "$un_m" ] || die "nothing to undo" 3
  fi
  [ -f "$un_m" ] || die "no such file: $un_m" 2
  case "$un_m" in
    "$STATE"/runs/*) un_n=${un_m#$STATE/runs/}; un_n=${un_n%%/*} ;;
    *) un_n='' ;;
  esac
  un_s=''
  [ -n "$un_n" ] && un_s=$(find_script "$un_n")
  [ -n "$un_s" ] || un_s=$(all_scripts | awk 'NR == 1 { print $2 }')
  [ -n "$un_s" ] || die "no script is installed to run the undo with" 3
  msg "Undo: $un_m"
  if [ -z "$un_y" ]; then
    printf 'Put these changes back? [y/N] '
    read un_r || un_r=n
    case "$un_r" in y|Y|yes|YES) un_y=--yes ;; *) msg "Cancelled. Nothing was changed."; exit 0 ;; esac
  fi
  un_d=${un_n:-undo}
  mkdir -p "$STATE/runs/$un_d" && cd "$STATE/runs/$un_d" || exit 3
  # shellcheck disable=SC2086
  sh "$un_s" --undo "$un_m" --yes $un_dry $un_x; un_r=$?
  [ "$un_r" = 0 ] && [ -z "$un_dry" ] && [ -z "$un_x" ] && : > "$un_m.undone"
  exit "$un_r"
}

good_ticket() { case "$1" in ''|*[!A-Za-z0-9._/-]*) return 1 ;; esac; [ "${#1}" -le 64 ]; }

# last_file NAME PATTERN : the newest run folder's file that matches (apply, scan and checks alike)
last_file() {
  lf_n=$1; lf_p=$2
  for lf_d in $(runs "$lf_n" | awk '{ a[NR] = $0 } END { for (i = NR; i > 0; i--) print a[i] }'); do
    for lf_f in "$RUNS/$lf_n/$lf_d"/$lf_p; do
      [ -f "$lf_f" ] && { printf '%s\n' "$lf_f"; return 0; }
    done
  done
  return 1
}
# do_last WHAT PATTERN [NAME] : print the last audit trail or summary
do_last() {
  dl_w=$1; dl_p=$2; shift 2
  pick_name "$1"; dl_n=$pn_n
  dl_f=$(last_file "$dl_n" "$dl_p") || die "no $dl_w yet for $dl_n (it is written by every run of a ScriptIX 2.9.5 or newer script)" 3
  msg "# $dl_f"
  cat "$dl_f"
}
# ---- exceptions (accepted risks) -------------------------------------------------
EXF=/etc/scriptix/exceptions.conf
do_exceptions() {
  ex_c=${1:-list}; [ $# -eq 0 ] || shift
  case "$ex_c" in
    list|ls)
      [ -f "$EXF" ] || { msg "No exceptions. Add one: scriptix exceptions add ID --until YYYY-MM-DD --reason TEXT"; return 0; }
      ex_t=$(date +%Y%m%d)
      printf '%-22s %-11s %-9s %-12s %-14s %s\n' RULE UNTIL STATE OWNER TICKET REASON
      awk -F'|' -v t="$ex_t" '/^[ \t]*#/ || NF < 2 { next }
        { id = $1; u = $2; gsub(/^[ \t]+|[ \t]+$/, "", id); gsub(/ /, "", u); v = u; gsub(/-/, "", v)
          st = (u !~ /^[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]$/) ? "INVALID" : ((v + 0 >= t + 0) ? "active" : "expired")
          printf "%-22s %-11s %-9s %-12s %-14s %s\n", id, u, st, $3, $5, $4 }' "$EXF" ;;
    add)
      need_root
      [ $# -ge 1 ] || die "scriptix exceptions add ID --until YYYY-MM-DD --reason TEXT" 2
      ex_id=$1; shift; ex_u=''; ex_r=''; ex_o=''; ex_k=''
      case "$ex_id" in ''|*[!A-Za-z0-9._:-]*) die "bad rule id: $ex_id" 2 ;; esac
      while [ $# -gt 0 ]; do
        [ $# -ge 2 ] || die "$1 needs a value" 2
        case "$1" in
          --until) ex_u=$2 ;; --reason) ex_r=$2 ;; --owner) ex_o=$2 ;; --ticket) ex_k=$2 ;;
          *) die "unknown option: $1" 2 ;;
        esac
        shift 2
      done
      case "$ex_u" in [0-9][0-9][0-9][0-9]-[0-1][0-9]-[0-3][0-9]) ;; *) die "--until must be a date like 2027-03-31 (every exception expires)" 2 ;; esac
      [ "$(printf '%s' "$ex_u" | tr -d -)" -ge "$(date +%Y%m%d)" ] || die "--until is in the past" 2
      [ -n "$ex_r" ] || die "--reason is required: say why the risk is accepted" 2
      [ -z "$ex_k" ] || good_ticket "$ex_k" || die "bad --ticket" 2
      [ -n "$ex_o" ] || ex_o=${SUDO_USER:-$(logname 2>/dev/null)}
      [ -n "$ex_o" ] || ex_o=$(id -un)
      ex_r=$(printf '%s' "$ex_r" | tr '|\012\015\011' '/   ' | cut -c1-200)
      ex_o=$(printf '%s' "$ex_o" | tr -c 'A-Za-z0-9._-' '_')
      mkdir -p "${EXF%/*}" && chmod 755 "${EXF%/*}" 2>/dev/null
      [ -f "$EXF" ] || { (umask 077; printf '# ScriptIX accepted risks: RULE|until YYYY-MM-DD|owner|reason|ticket\n' > "$EXF"); }
      chmod 600 "$EXF"
      ex_t="$EXF.$$"
      awk -F'|' -v id="$ex_id" '{ k = $1; gsub(/^[ \t]+|[ \t]+$/, "", k); if (k != id || /^[ \t]*#/) print }' "$EXF" > "$ex_t" \
        && printf '%s|%s|%s|%s|%s\n' "$ex_id" "$ex_u" "$ex_o" "$ex_r" "$ex_k" >> "$ex_t" \
        && chmod 600 "$ex_t" && mv "$ex_t" "$EXF" || { rm -f "$ex_t"; die "cannot write $EXF" 3; }
      have logger && logger -t scriptix -p auth.notice "exception added by $(id -un) (operator ${SUDO_USER:-unknown}): rule $ex_id until $ex_u owner $ex_o ticket ${ex_k:--}" 2>/dev/null
      msg "Exception added: $ex_id until $ex_u (owner $ex_o). Scripts skip this rule until that date." ;;
    remove|rm)
      need_root
      [ $# -eq 1 ] || die "scriptix exceptions remove ID" 2
      [ -f "$EXF" ] || die "no exceptions file" 3
      awk -F'|' -v id="$1" '{ k = $1; gsub(/^[ \t]+|[ \t]+$/, "", k); if (/^[ \t]*#/ || k != id) print; else f = 1 } END { exit f ? 0 : 1 }' "$EXF" > "$EXF.$$" \
        || { rm -f "$EXF.$$"; die "no exception for $1" 2; }
      chmod 600 "$EXF.$$" && mv "$EXF.$$" "$EXF"
      have logger && logger -t scriptix -p auth.notice "exception removed by $(id -un) (operator ${SUDO_USER:-unknown}): rule $1" 2>/dev/null
      msg "Exception removed: $1" ;;
    *) die "scriptix exceptions [list] | add ID --until DATE --reason TEXT | remove ID" 2 ;;
  esac
}

# ---- shipping reports to another server or folder ---------------------------------
SHIP_LIST=''; SHIP_KEY=''; SHIP_PORT=''; SHIP_WHEN=always
ship_dest_ok() {
  case "$1" in ''|*[!A-Za-z0-9@._:/~-]*|*..*) return 1 ;; esac
  case "$1" in /*) return 0 ;; esac
  case "$1" in [A-Za-z0-9_]*:?*) ;; *) return 1 ;; esac
  return 0
}
# ship_opt OPT VALUE : one of the --ship options; sets the variables
ship_opt() {
  case "$1" in
    --ship) ship_dest_ok "$2" || die "bad --ship destination: $2 (use [USER@]HOST:DIR or /absolute/folder)" 2
      SHIP_LIST="$SHIP_LIST $2"; set -- $SHIP_LIST; [ $# -le 5 ] || die "--ship can be given up to 5 times" 2 ;;
    --ship-key) case "$2" in ''|*[!A-Za-z0-9._/~-]*) die "bad --ship-key" 2 ;; esac; SHIP_KEY=$2 ;;
    --ship-port) case "$2" in ''|*[!0-9]*) die "--ship-port must be a number" 2 ;; esac; SHIP_PORT=$2 ;;
    --ship-when) case "$2" in always|fail) SHIP_WHEN=$2 ;; *) die "--ship-when must be always or fail" 2 ;; esac ;;
  esac
}
# ship_dir DIR FAILED : send the reports in a run folder to every --ship destination. Never changes the exit code.
ship_dir() {
  [ -n "$SHIP_LIST" ] || return 0
  sd_dir=$1; sd_nf=${2:-0}
  if [ "$SHIP_WHEN" = fail ] && [ "$sd_nf" = 0 ]; then msg "Shipping: nothing failed, so nothing was sent."; return 0; fi
  sd_t="$STATE/.ship.$$"
  (umask 077; mkdir -p "$sd_t") 2>/dev/null || { err "scriptix: shipping skipped, no temporary folder"; return 0; }
  sd_files=$(cd "$sd_dir" && for sd_f in run_*.txt history_*.txt results_*.csv summary_*.json audit_*.txt debug_*.txt *.html *.xml *.manifest scap.ref; do
    [ -f "$sd_f" ] && printf '%s ' "$sd_f"
  done)
  [ -n "$sd_files" ] || { err "scriptix: shipping skipped, no report files in $sd_dir"; rm -rf "$sd_t"; return 0; }
  sd_n=${sd_dir##*/}
  if have gzip; then sd_a="$sd_t/$sd_n.tgz"; ( cd "$sd_dir" && tar cf - $sd_files ) | gzip -c > "$sd_a" 2>/dev/null
  else sd_a="$sd_t/$sd_n.tar"; ( cd "$sd_dir" && tar cf - $sd_files ) > "$sd_a" 2>/dev/null; fi
  [ -s "$sd_a" ] || { err "scriptix: shipping skipped, the archive could not be made"; rm -rf "$sd_t"; return 0; }
  sd_c="$sd_a.sha256"
  if have sha256sum; then ( cd "$sd_t" && sha256sum "${sd_a##*/}" ) > "$sd_c" 2>/dev/null
  elif have shasum; then ( cd "$sd_t" && shasum -a 256 "${sd_a##*/}" ) > "$sd_c" 2>/dev/null
  elif have openssl; then printf '%s  %s\n' "$(openssl dgst -sha256 "$sd_a" | awk '{ print $NF }')" "${sd_a##*/}" > "$sd_c"
  else : > "$sd_c"; fi
  for sd_d in $SHIP_LIST; do
    case "$sd_d" in
      /*) sd_r=$(mkdir -p "$sd_d" 2>&1 && cp "$sd_a" "$sd_c" "$sd_d"/ 2>&1); sd_rc=$? ;;
      *)
        if have ssh && have scp; then
          sd_o="-o BatchMode=yes -o ConnectTimeout=15 -o ServerAliveInterval=10 -o ServerAliveCountMax=3"
          [ -z "$SHIP_KEY" ] || sd_o="$sd_o -i $SHIP_KEY"
          sd_p1=''; sd_p2=''; [ -z "$SHIP_PORT" ] || { sd_p1="-p $SHIP_PORT"; sd_p2="-P $SHIP_PORT"; }
          sd_h=${sd_d%%:*}; sd_q=${sd_d#*:}
          sd_r=$(ssh $sd_o $sd_p1 "$sd_h" "mkdir -p $sd_q" 2>&1 < /dev/null && scp -q $sd_o $sd_p2 "$sd_a" "$sd_c" "$sd_h:$sd_q/" 2>&1 < /dev/null); sd_rc=$?
        else sd_r='ssh or scp is not installed here'; sd_rc=1; fi ;;
    esac
    if [ "$sd_rc" = 0 ]; then
      msg "Shipped ${sd_a##*/} to $sd_d"
      have logger && logger -t scriptix -p auth.notice "reports shipped by $(id -un): $sd_n to $sd_d" 2>/dev/null
    else
      err "scriptix: WARNING: could not ship to $sd_d: $(printf '%s' "$sd_r" | tail -n 1). The files are still in $sd_dir"
      have logger && logger -t scriptix -p auth.warning "shipping of $sd_n to $sd_d failed" 2>/dev/null
    fi
  done
  rm -rf "$sd_t"
  return 0
}
do_ship() {
  need_root
  ds_n=''
  while [ $# -gt 0 ]; do
    case "$1" in
      --ship-key|--ship-port|--ship-when) [ $# -ge 2 ] || die "$1 needs a value" 2; ship_opt "$1" "$2"; shift 2 ;;
      -*) die "unknown option: $1" 2 ;;
      /*|*:*) ship_opt --ship "$1"; shift ;;
      *) [ -z "$ds_n" ] || die "scriptix ship DEST... [NAME]" 2; ds_n=$1; shift ;;
    esac
  done
  [ -n "$SHIP_LIST" ] || die "scriptix ship DEST... [NAME]  (DEST is [USER@]HOST:DIR or /absolute/folder)" 2
  pick_name "$ds_n"; ds_n=$pn_n
  ds_d=$(runs "$ds_n" | tail -n 1)
  [ -n "$ds_d" ] || die "no run of $ds_n yet" 3
  ds_c=$(last_csv "$ds_n"); ds_nf=1
  [ -z "$ds_c" ] || ds_nf=$(counts "$ds_c" | awk '{ print $2 }')
  ship_dir "$RUNS/$ds_n/$ds_d" "$ds_nf"
}

# collect: the generated script owns the engine, so this runs it with --collect-run on the last run folder
do_collect() {
  need_root
  dc_n=''; dc_args=''; dc_mode=send; dc_cur=''
  while [ $# -gt 0 ]; do
    case "$1" in
      --to) [ $# -ge 2 ] || die "--to needs a destination" 2; dc_args="$dc_args --collect $(quoted "$2")"; shift 2 ;;
      --include) [ $# -ge 2 ] || die "--include needs categories" 2; dc_args="$dc_args --collect-files $(quoted "$2")"; shift 2 ;;
      --dir) [ $# -ge 2 ] || die "--dir needs a name" 2; dc_args="$dc_args --collect-dir $(quoted "$2")"; shift 2 ;;
      --group) [ $# -ge 2 ] || die "--group needs a name" 2; dc_args="$dc_args --collect-group $(quoted "$2")"; shift 2 ;;
      --key) [ $# -ge 2 ] || die "--key needs a file" 2; dc_args="$dc_args --collect-key $(quoted "$2")"; shift 2 ;;
      --port) [ $# -ge 2 ] || die "--port needs a number" 2; dc_args="$dc_args --collect-port $(quoted "$2")"; shift 2 ;;
      --known-hosts) [ $# -ge 2 ] || die "--known-hosts needs a file" 2; dc_args="$dc_args --collect-known-hosts $(quoted "$2")"; shift 2 ;;
      --allow-unverified) dc_args="$dc_args --collect-allow-unverified"; shift ;;
      --list) dc_mode=list; shift ;;
      --status) dc_mode=status; shift ;;
      --retry) dc_mode=retry; shift ;;
      -*) die "unknown option: $1" 2 ;;
      *) [ -z "$dc_n" ] || die "scriptix collect [NAME] --to DEST" 2; dc_n=$1; shift ;;
    esac
  done
  pick_name "$dc_n"; dc_n=$pn_n
  dc_d=$(runs "$dc_n" | tail -n 1)
  [ -n "$dc_d" ] || die "no run of $dc_n yet" 3
  dc_r="$RUNS/$dc_n/$dc_d"
  case "$dc_mode" in
    list) ls -l "$dc_r" 2>/dev/null; return 0 ;;
    status)
      if [ -s "$dc_r/delivery_status.txt" ]; then cat "$dc_r/delivery_status.txt"; else echo "Nothing was sent from $dc_r yet."; fi
      return 0 ;;
  esac
  [ "$dc_mode" = retry ] || [ -n "$dc_args" ] || die "scriptix collect [NAME] --to DEST [--include CATS]  (DEST is [USER@]HOST[:PORT] or /absolute/folder)" 2
  dc_f=$(find_script "$dc_n") || die "no script named $dc_n" 2
  eval "exec sh \"\$dc_f\" --collect-run \"\$dc_r\" $dc_args"
}
do_audit() { do_last "audit trail" 'audit_*.txt' "$@"; }
do_summary() { do_last "summary" 'summary_*.json' "$@"; }

# do_preflight [NAME] : the readiness report of a script, on this server. Read-only.
do_preflight() {
  [ $# -le 1 ] || die "scriptix preflight [NAME]" 2
  if [ -n "$1" ]; then
    pf_n=${1#scriptix_}; pf_n=${pf_n%.sh}
    good_name "$pf_n" || die "bad script name: $1" 2
  else
    pf_n=$(all_scripts | awk 'NR == 1 { print $1 }')
    [ -n "$pf_n" ] || die "no script is installed (scriptix add FILE.sh)" 3
  fi
  pf_f=$(find_script "$pf_n") || die "no script named $pf_n" 2
  mkdir -p "$STATE/runs/$pf_n" 2>/dev/null && cd "$STATE/runs/$pf_n" || cd /
  exec sh "$pf_f" --preflight
}

do_snapshot() {
  need_root
  [ $# -ge 1 ] || die "which script? See: scriptix list" 2
  sn_n=$1; shift
  do_apply "$sn_n" --snapshot-only "$@"
}

do_restore() {
  need_root
  [ $# -ge 2 ] || die "scriptix restore NAME DIR|TAR" 2
  rt_n=$1; rt_p=$2; shift 2
  case "$rt_p" in -*) die "give the snapshot folder or .tar after the script name" 2 ;; esac
  do_apply "$rt_n" --restore-snapshot "$rt_p" "$@"
}

do_add() {
  for ad_a in "$@"; do case "$ad_a" in *.xml|--profile*) do_add_scap "$@"; return ;; esac; done
  need_root
  [ $# -eq 1 ] || die "scriptix add FILE.sh" 2
  [ -f "$1" ] || die "no such file: $1" 2
  case "$1" in -*) set -- "./$1" ;; esac
  ad_n=${1##*/}; ad_n=${ad_n%.sh}; ad_n=${ad_n#scriptix_}
  good_name "$ad_n" || die "the file name may only have letters, digits, . _ -" 2
  [ -f "$LIB/scriptix_$ad_n.sh" ] || [ -f "$LIB/$ad_n.sh" ] && die "$ad_n comes with the package. Give the file another name." 2
  ad_t="$STATE/scripts/.add.$$"
  cp "$1" "$ad_t" || die "cannot copy $1" 3
  if ! grep '^#__SCRIPTIX_BODY__$' "$ad_t" >/dev/null 2>&1; then rm -f "$ad_t"; die "$1 is not a ScriptIX script" 2; fi
  if ! sh "$ad_t" --verify >/dev/null 2>&1; then rm -f "$ad_t"; die "$1 was changed, or it cannot be verified" 3; fi
  chmod 700 "$ad_t" && mv -f "$ad_t" "$STATE/scripts/$ad_n.sh" || { rm -f "$ad_t"; die "cannot add $1" 3; }
  msg "Added: $ad_n"
}

do_remove() {
  need_root
  [ $# -eq 1 ] || die "scriptix remove NAME" 2
  rm_n=${1#scriptix_}; rm_n=${rm_n%.sh}
  good_name "$rm_n" || die "bad script name: $1" 2
  if [ -f "$STATE/scripts/$rm_n.sh" ]; then rm -f "$STATE/scripts/$rm_n.sh" && msg "Removed: $rm_n (its results are kept)"; rm -rf "$STATE/content/$rm_n" "$STATE/content/$rm_n.ref"; return; fi
  find_script "$rm_n" >/dev/null && die "$rm_n comes with the package" 2
  die "no script named $rm_n" 2
}

do_verify() {
  need_root
  vf_bad=0
  while read vf_n vf_f; do
    [ -n "$vf_n" ] || continue
    if vf_o=$(sh "$vf_f" --verify 2>&1 </dev/null); then printf 'ok       %s\n' "$vf_n"
    else printf 'CHANGED  %s  (%s)\n' "$vf_n" "$(printf '%s\n' "$vf_o" | tail -n 1)"; vf_bad=1; fi
  done <<EOF
$(all_scripts)
EOF
  exit "$vf_bad"
}

do_selftest() {
  need_root
  sf_f=$(all_scripts | awk 'NR == 1 { print $2 }')
  [ -n "$sf_f" ] || die "no script is installed (scriptix add FILE.sh)" 3
  cd /tmp || exit 3
  exec sh "$sf_f" --selftest
}

# ---- SCAP files -------------------------------------------------------------------
# scap.pl reads the file and writes a check script; the check script does the scan.
CONTENT="/usr/share/scriptix/content /usr/share/xml/scap/ssg/content"

need_perl() {
  [ -f "$SCAPLIB/scap.pl" ] || die "$SCAPLIB/scap.pl is missing (install the package again)" 3
  for np_f in /usr/bin/perl /usr/opt/perl5/bin/perl /opt/freeware/bin/perl /usr/local/bin/perl; do
    if [ -x "$np_f" ] && "$np_f" -e 'exit($] >= 5.008 ? 0 : 1)' >/dev/null 2>&1; then
      PERL=$np_f
      return 0
    fi
  done
  die "SCAP commands need Perl 5.8 or newer. Install a compatible Perl on AIX if it is not present; on Red Hat use dnf install perl-interpreter, and on Debian/Ubuntu use apt install perl-base." 3
}
# what the user gets is written with the user's own umask
scap() { (umask "$UMASK0"; exec "$PERL" "$SCAPLIB/scap.pl" "$@"); }
abs() { case "$1" in /*) printf '%s\n' "$1" ;; *) printf '%s\n' "$ORIG/$1" ;; esac; }
quoted() { printf '%s\n' "$1" | sed "s/'/'\\\\''/g; 1s/^/'/; \$s/\$/'/"; }

# add_load KIND VALUE : an option of scap.pl that says what to load; also kept for later reports
add_load() {
  case "$2" in *"$NL"*) die "a line break in the value of --$1" 2 ;; esac
  SP="$SP --$1 $(quoted "$2")"
  SREF="$SREF$1 $2$NL"
}
in_file() { [ -f "$1" ] || die "no such file: $1" 2; abs "$1"; }
out_file() {
  [ "$1" = - ] && { msg -; return; }
  of_f=$(abs "$1")
  [ -d "${of_f%/*}" ] || [ "${of_f%/*}" = '' ] || die "no such folder: ${of_f%/*}" 2
  [ -d "$of_f" ] && die "$1 is a folder" 2
  printf '%s\n' "$of_f"
}
scap_opts() {
  SP=''; SREF=''; SEL=''; SF=''; O_HTML=''; O_XCCDF=''; O_ARF=''; O_CSV=''; O_OUT=''; O_TYPE=bash; O_IN=''; O_NAME=''; O_HOST=''; O_CONTENT=''; O_SELF=0
  REMEDIATE=0; QUIET=0; FULL=0; YES=''
  while [ $# -gt 0 ]; do
    case "$1" in
      --*=*) sp_o=${1%%=*}; sp_v=${1#*=}; shift; set -- "$sp_o" "$sp_v" "$@" ;;
    esac
    case "$1" in
      --profile|--tailoring-file|--tailoring|--benchmark-id|--benchmark|--set|--rule|--skip-rule|--results|--xccdf|--results-arf|--arf|--report|--html|--csv|\
      --out|--output|--type|--fix-type|--result-id|--name|--host|--content|--select|--unselect|--title|--verbose|--verbose-log-file)
        [ $# -ge 2 ] || die "$1 needs a value" 2 ;;
    esac
    case "$1" in
      --profile) [ "$2" = '(default)' ] || add_load profile "$2"; shift ;;
      --tailoring-file|--tailoring) sp_f=$(in_file "$2") || exit $?; add_load tailoring "$sp_f"; shift ;;
      --benchmark-id|--benchmark) add_load benchmark "$2"; shift ;;
      --set) add_load set "$2"; shift ;;
      --rule|--skip-rule|--select|--unselect|--title) SEL="$SEL $1 $(quoted "$2")"; shift ;;
      --results|--xccdf)
        if [ "$SCMD" = fix ]; then O_IN=$2; else O_XCCDF=$(out_file "$2") || exit $?; fi; shift ;;
      --results-arf|--arf) O_ARF=$(out_file "$2") || exit $?; shift ;;
      --report|--html) O_HTML=$(out_file "$2") || exit $?; shift ;;
      --csv) O_CSV=$(out_file "$2") || exit $?; shift ;;
      --out|--output) O_OUT=$(out_file "$2") || exit $?; shift ;;
      --type|--fix-type) O_TYPE=$2; shift ;;
      --result-id) O_SELF=1; shift ;;   # oscap: the file holds the results as well
      --name) O_NAME=$2; good_name "$2" || die "the name may only have letters, digits, . _ -" 2; shift ;;
      --host) O_HOST=$2; shift ;;
      --content) O_CONTENT=$2; shift ;;
      --remediate) REMEDIATE=1 ;;
      -y|--yes) YES=-y ;;
      -q|--quiet) QUIET=1 ;;
      -v|--full) FULL=1 ;;
      # options of oscap that change nothing here
      --verbose|--verbose-log-file) shift ;;
      --progress|--progress-full|--skip-valid|--skip-validation|--without-syschar|--thin-results|--oval-results|--check-engine-results) ;;
      --fetch-remote-resources) err "scriptix: nothing is downloaded, --fetch-remote-resources is ignored" ;;
      --) ;;
      -*) die "unknown option: $1" 2 ;;
      *) [ -z "$SF" ] || die "one file at a time ($SF, $1)" 2; SF=$1 ;;
    esac
    shift
  done
}
# the names this system has in the SCAP Security Guide
os_names() {
  on_f=/etc/os-release; [ -r "$on_f" ] || on_f=/usr/lib/os-release
  if [ -r "$on_f" ]; then
    on_i=$(sed -n 's/^ID=//p' "$on_f" | tr -d "\"'" | head -n 1)
    on_v=$(sed -n 's/^VERSION_ID=//p' "$on_f" | tr -d "\"'" | head -n 1)
    on_m=${on_v%%.*}; on_a=$(printf '%s\n' "$on_v" | tr -d .)
    case "$on_i" in
      sles|sled) msg "sle$on_m" ;;
      centos) msg "cs$on_m centos$on_m" ;;
      rocky) msg "rl$on_m rocky$on_m" ;;
      amzn) msg "al$on_a" ;;
      opensuse*) msg "opensuse opensuse$on_m" ;;
      fedora) msg fedora ;;
      *) msg "$on_i$on_a $on_i$on_m" ;;
    esac
  elif [ "$OS" = AIX ]; then msg "aix$(uname -v)$(uname -r) aix$(uname -v)"
  fi
}
own_content() {   # the SCAP file made for this system
  for oc_n in $(os_names); do
    case "$oc_n" in *[!a-z0-9]*) continue ;; esac
    for oc_d in $CONTENT; do
      for oc_f in "$oc_d/ssg-$oc_n-ds.xml" "$oc_d/ssg-$oc_n-xccdf.xml" "$oc_d/$oc_n.xml"; do
        if [ -f "$oc_f" ]; then printf '%s\n' "$oc_f"; return 0; fi
      done
    done
  done
  # the only file that came with the package
  oc_l=$(ls /usr/share/scriptix/content/*.xml 2>/dev/null)
  case "$oc_l" in ''|*"$NL"*) return 1 ;; esac
  printf '%s\n' "$oc_l"
}
# find_content NAME : sets fc_f
find_content() {
  if [ -n "$1" ]; then
    fc_f=$(abs "$1")
    [ -f "$fc_f" ] && return 0
    case "$1" in */*) die "no such file: $1" 2 ;; esac
    fc_f=$(for fc_d in $CONTENT; do
        for fc_x in "$fc_d/$1" "$fc_d/$1.xml" "$fc_d/ssg-$1-ds.xml"; do [ -f "$fc_x" ] && printf '%s\n' "$fc_x"; done
      done | head -n 1)
    [ -n "$fc_f" ] || die "no such file: $1 (see: scriptix content)" 2
  else
    fc_f=$(own_content) || die "which SCAP file? None was found for this system (see: scriptix content)" 2
  fi
}
do_content() {
  ct_o=$(own_content)
  ct_l=$(for ct_d in $CONTENT; do ls -d "$ct_d"/*.xml 2>/dev/null; done | grep -v -e '-oval\.xml$' -e '-ocil\.xml$' -e '-cpe-dictionary\.xml$')
  if [ -z "$ct_l" ]; then
    msg "No SCAP files here. Copy one to this server, or install the SCAP Security Guide:"
    msg "  Red Hat: dnf install scap-security-guide    SUSE: zypper install scap-security-guide"
    msg "  Debian and Ubuntu: apt install ssg-debderived ssg-debian"
    return 0
  fi
  printf '%s\n' "$ct_l" | while read -r ct_f; do
    if [ "$ct_f" = "$ct_o" ]; then msg "$ct_f   <- used when no file is named"; else msg "$ct_f"; fi
  done
}
make_tmp() {
  TMPD=$STATE/.tmp.$$
  rm -rf "$TMPD"; mkdir "$TMPD" || die "cannot create $TMPD" 3
}
# compile FILE OUT : makes the check script. Sets cp_name, cp_total, cp_title
compile() {
  cp_f=$1; cp_o=$2
  add_load file "$cp_f"
  eval "set -- $SP $SEL"
  cp_l=$(scap compile --lib "$SCAPLIB" --out "$cp_o" "$@") || leave 3
  cp_name=$(printf '%s\n' "$cp_l" | cut -f1)
  cp_total=$(printf '%s\n' "$cp_l" | cut -f2)
  cp_title=$(printf '%s\n' "$cp_l" | cut -f3)
  good_name "$cp_name" || die "bad name: $cp_name" 3
}
# eval_run NAME SCRIPT : one scan. Sets er_rc and er_csv
eval_run() {
  mkdir -p "$STATE/runs/$1" && cd "$STATE/runs/$1" || die "cannot create $STATE/runs/$1" 3
  case "$(runs "$1" | tail -n 1)" in *_$(date +%Y%m%d_%H%M%S)) sleep 1 ;; esac
  er_old=$(last_csv "$1")
  if [ "$QUIET" = 1 ]; then sh "$2" -y > /dev/null 2>&1 < /dev/null; er_rc=$?
  elif [ "$FULL" = 1 ]; then sh "$2" -y < /dev/null; er_rc=$?
  else
    { sh "$2" -y < /dev/null; printf '%s\n' $? > "$TMPD/rc"; } | awk '
      /^=== \[[0-9]+\/[0-9]+\] / { id = $3; t = $0; sub(/^=== \[[0-9\/]+\] +[^ ]+ +/, "", t); next }
      /^   -> / { r = $2; d = $3; gsub(/[()]/, "", d); if (d ~ /^rc=/) d = ""; printf "%-8s %-15s %-44s %s\n", r, d, id, t }'
    er_rc=$(cat "$TMPD/rc")
  fi
  er_csv=$(last_csv "$1")
  cd /
  if [ "$er_csv" = "$er_old" ] || [ -z "$er_csv" ]; then die "the scan did not finish (exit code $er_rc)" 3; fi
  printf '%s' "$SREF" > "${er_csv%/*}/scap.ref"
  prune "$1"
}
# write_reports CSV : the files that were asked for. Sets wr_score
write_reports() {
  eval "set -- $SP"
  [ -z "$O_HTML" ] || set -- "$@" --html "$O_HTML"
  [ -z "$O_XCCDF" ] || set -- "$@" --xccdf "$O_XCCDF"
  [ -z "$O_ARF" ] || set -- "$@" --arf "$O_ARF"
  wr_score=$(scap report --csv "$WR_CSV" "$@") || return 1
  [ -z "$O_CSV" ] || (umask "$UMASK0"; cat "$WR_CSV" > "$O_CSV") || return 1
  for wr_f in "$O_HTML" "$O_XCCDF" "$O_ARF" "$O_CSV"; do
    [ -z "$wr_f" ] || [ "$QUIET" = 1 ] || msg "Wrote $wr_f"
  done
  return 0
}
no_stdout() { for ns_f in "$O_HTML" "$O_XCCDF" "$O_ARF" "$O_CSV"; do [ "$ns_f" = - ] && die "give a file name, not -" 2; done; return 0; }

do_eval() {
  SCMD=eval; scap_opts "$@"
  need_root; need_perl; no_stdout
  if [ "$REMEDIATE" = 1 ] && [ -z "$YES" ]; then
    [ -t 0 ] || die "there is no terminal to ask on (add -y to fix without a question)" 3
  fi
  find_content "$SF"
  make_tmp
  compile "$fc_f" "$TMPD/check.sh"
  lock
  if [ "$QUIET" = 0 ]; then
    msg "File:    $cp_f"
    msg "Profile: $cp_title"
    msg "Rules:   $cp_total"
    msg ""
  fi
  eval_run "$cp_name" "$TMPD/check.sh"
  if [ "$REMEDIATE" = 1 ] && [ "$er_rc" = 1 ]; then
    eval "set -- $SP"
    if ev_n=$(scap fix --type script --csv "$er_csv" --lib "$SCAPLIB" --out "$TMPD/fix.sh" "$@"); then
      msg ""
      msg "Fixes for $ev_n failed rules come from the SCAP file. ScriptIX takes a mandatory pre-change config snapshot and enables failure rollback; package, database and external side effects may still require a separate backup."
      mkdir -p "$STATE/runs/${cp_name}_fix" && cd "$STATE/runs/${cp_name}_fix" || die "cannot create a folder for the fixes" 3
      # shellcheck disable=SC2086
      sh "$TMPD/fix.sh" $YES; ev_r=$?
      cd /
      case "$ev_r" in
        0|1) msg ""; msg "Scanning again:"; eval_run "$cp_name" "$TMPD/check.sh" ;;
        *) err "scriptix: the fixes did not finish (exit code $ev_r)" ;;
      esac
    fi
  fi
  WR_CSV=$er_csv; wr_score=''
  if [ "$QUIET" = 0 ] || [ -n "$O_HTML$O_XCCDF$O_ARF$O_CSV" ]; then
    write_reports || { err "scriptix: the reports could not be written"; er_rc=3; }
  fi
  set -- $(counts "$er_csv")
  ev_l="$cp_name: $1 passed, $2 failed, $3 skipped"
  have logger && logger -t scriptix -p auth.notice "$ev_l" 2>/dev/null
  msg ""
  msg "$ev_l${wr_score:+, score $wr_score of 100}"
  if [ "$1$2" = 00 ]; then msg "No rule could be checked. Is this file made for this system?"; fi
  [ "$QUIET" = 1 ] || msg "See them again: scriptix results $cp_name      As a web page: scriptix report $cp_name"
  case "$er_rc" in 0|1) ;; *) er_rc=3 ;; esac
  leave "$er_rc"
}
do_info() { SCMD=info; scap_opts "$@"; need_perl; find_content "$SF"; add_load file "$fc_f"; eval "set -- $SP"; scap info "$@"; }
do_validate() { SCMD=validate; scap_opts "$@"; need_perl; find_content "$SF"; scap validate --file "$fc_f"; leave $? 1; }
do_guide() {
  SCMD=guide; scap_opts "$@"; need_perl; find_content "$SF"; add_load file "$fc_f"
  eval "set -- $SP"
  scap guide --out "${O_OUT:--}" "$@" || leave 3
  [ -z "$O_OUT" ] || msg "Wrote $O_OUT" >&2
}
do_tailor() {
  SCMD=tailor; scap_opts "$@"; need_perl; find_content "$SF"; add_load file "$fc_f"
  eval "set -- $SP $SEL"
  scap tailor --out "${O_OUT:--}" "$@" || leave 3
  [ -z "$O_OUT" ] || msg "Wrote $O_OUT" >&2
}
do_fix() {
  SCMD=fix; scap_opts "$@"; need_perl
  fx_c=''
  [ "$O_SELF" = 0 ] || O_IN=$SF
  if [ -n "$O_IN" ]; then   # a results file, or the last run of a name
    if [ -f "$O_IN" ]; then fx_c=$(abs "$O_IN")
    else
      need_root; pick_name "$O_IN"
      fx_c=$(last_csv "$pn_n") || die "$O_IN is not a file, and was not run yet" 2
      [ -n "$SP$SF" ] || [ ! -f "${fx_c%/*}/scap.ref" ] || read_ref "${fx_c%/*}/scap.ref"
    fi
  fi
  if [ -z "$RF_OK" ]; then find_content "$SF"; add_load file "$fc_f"; fi
  [ "$O_TYPE" != script ] || [ -n "$O_OUT" ] || O_OUT=$ORIG/scriptix_fix.sh
  [ "$O_TYPE$O_OUT" != script- ] || die "give a file name, not -" 2
  eval "set -- $SP"
  [ -z "$fx_c" ] || set -- "$@" --csv "$fx_c"
  fx_n=''
  if [ "$O_TYPE" = script ]; then fx_n=$(scap fix --type script --lib "$SCAPLIB" --out "$O_OUT" "$@") || leave 3
  else scap fix --type "$O_TYPE" --out "${O_OUT:--}" "$@" || leave 3; fi
  [ -z "$O_OUT" ] || [ "$O_OUT" = - ] || msg "Wrote $O_OUT${fx_n:+ ($fx_n fixes). Use it with: scriptix add $O_OUT}" >&2
}
# read_ref FILE : what was scanned, out of a run folder
RF_OK=''
read_ref() {
  while read -r rf_k rf_v; do
    case "$rf_k" in
      file) [ -f "$rf_v" ] || { SP=''; RF_OK=''; return 0; }; RF_OK=1; SP="$SP --file $(quoted "$rf_v")" ;;
      tailoring) [ -f "$rf_v" ] && SP="$SP --tailoring $(quoted "$rf_v")" ;;
      profile|set|benchmark) SP="$SP --$rf_k $(quoted "$rf_v")" ;;
    esac
  done < "$1"
  # a tailored profile cannot be found without its file
  if grep '^tailoring ' "$1" > /dev/null 2>&1 && [ ! -f "$(sed -n 's/^tailoring //p' "$1" | head -n 1)" ]; then SP=''; RF_OK=''; fi
  return 0
}
ref_of() {   # ref_of CSV NAME : reads what was scanned, when it is known
  if [ -f "${1%/*}/scap.ref" ]; then read_ref "${1%/*}/scap.ref"
  elif [ -f "$STATE/content/$2.ref" ]; then read_ref "$STATE/content/$2.ref"
  elif ro_f=$(own_content); then SP="--file $(quoted "$ro_f")"; fi   # used only when it has these rules
}
do_report() {
  SCMD=report; scap_opts "$@"; need_perl
  if [ -n "$SF" ] && [ -f "$SF" ]; then
    WR_CSV=$(abs "$SF"); rp_n=${SF##*/}; rp_n=${rp_n%.*}
  else
    need_root
    [ -z "$O_HOST" ] || use_host "$O_HOST"
    pick_name "$SF"
    WR_CSV=$(last_csv "$pn_n") || die "$pn_n was not run yet" 3
    rp_n=scriptix_${O_HOST:+${tg_dir}_}$pn_n
    [ -n "$O_CONTENT" ] || ref_of "$WR_CSV" "$pn_n"
  fi
  if [ -n "$O_CONTENT" ]; then find_content "$O_CONTENT"; add_load file "$fc_f"; fi
  rp_d=$ORIG/$rp_n.html
  [ "$OSCAP" = 1 ] && rp_d=-
  if [ -z "$O_HTML$O_XCCDF$O_ARF$O_CSV" ]; then O_HTML=${O_OUT:-$rp_d}; fi
  if [ "$O_HTML" = - ]; then eval "set -- $SP"; scap report --csv "$WR_CSV" --html - "$@"; return; fi
  no_stdout
  write_reports || leave 3
}
# add FILE.xml : its checks become a check script of this server
do_add_scap() {
  SCMD=add; scap_opts "$@"
  need_root; need_perl; find_content "$SF"
  make_tmp
  compile "$fc_f" "$TMPD/check.sh"
  as_n=${O_NAME:-$cp_name}
  [ -f "$LIB/scriptix_$as_n.sh" ] || [ -f "$LIB/$as_n.sh" ] && die "$as_n comes with the package. Use --name." 2
  # reports need the file later: a copy, unless it belongs to a package
  mkdir "$TMPD/c" || exit 3
  as_r=''
  while read -r as_k as_v; do
    case "$as_k $as_v" in
      'file /usr/share/'*|'tailoring /usr/share/'*) ;;
      'file '*) cp "$as_v" "$TMPD/c/content.xml" || exit 3; as_v=$STATE/content/$as_n/${as_v##*/}; mv "$TMPD/c/content.xml" "$TMPD/c/${as_v##*/}" || exit 3 ;;
      'tailoring '*) cp "$as_v" "$TMPD/c/tailoring.scriptix.xml" || exit 3; as_v=$STATE/content/$as_n/tailoring.scriptix.xml ;;
    esac
    [ -z "$as_k" ] || as_r="$as_r$as_k $as_v$NL"
  done <<EOF
$SREF
EOF
  rm -rf "$STATE/content/$as_n"
  mv "$TMPD/c" "$STATE/content/$as_n" && printf '%s' "$as_r" > "$STATE/content/$as_n.ref" &&
    chmod 700 "$TMPD/check.sh" && mv -f "$TMPD/check.sh" "$STATE/scripts/$as_n.sh" || die "cannot add $SF" 3
  rmdir "$STATE/content/$as_n" 2>/dev/null
  msg "Added: $as_n  ($cp_title, $cp_total rules)"
  msg "Run it: scriptix scan $as_n"
}
# the names oscap uses for the same things
do_oscap() {
  OSCAP=1
  case "$1 $2" in
    'xccdf eval'|'oval eval'|'ds eval') shift 2; do_eval "$@" ;;
    'xccdf validate'|'oval validate'|'ds sds-validate') shift 2; do_validate "$@" ;;
    'xccdf generate')
      case "$3" in
        guide) shift 3; do_guide "$@" ;;
        fix) shift 3; do_fix "$@" ;;
        report) shift 3; [ $# -gt 0 ] || die "which results file?" 2
          do_report "$@" ;;
        *) die "xccdf generate guide, fix or report" 2 ;;
      esac ;;
    *) die "known here: xccdf eval, xccdf validate, xccdf generate guide|fix|report, oval eval" 2 ;;
  esac
}
# ---- other servers, over ssh --------------------------------------------------------
# The script is sent, run and removed again: the other server needs only sh and sshd.
# ssh itself asks for passwords, on the terminal. They never pass through here.

# split_target [USER@]HOST[:PORT] : sets tg_user, tg_host, tg_port and tg_dir (the folder for its results)
split_target() {
  tg_host=$1; tg_user=''; tg_port=$SSH_PORT
  case "$tg_host" in
    *@*) tg_user=${tg_host%@*}; tg_host=${tg_host##*@}
      case "$tg_user" in ''|[!A-Za-z_]*|*[!A-Za-z0-9._-]*) return 1 ;; esac ;;
  esac
  case "$tg_host" in *:*) tg_port=${tg_host##*:}; tg_host=${tg_host%:*}; [ -n "$tg_port" ] || return 1 ;; esac
  case "$tg_host" in [!A-Za-z0-9]*) return 1 ;; esac
  good_name "$tg_host" || return 1
  good_port "$tg_port" || return 1
  tg_dir=$tg_host
  [ -n "$tg_port" ] && tg_dir=${tg_host}_$tg_port
  return 0
}
good_port() {
  case "$1" in '') return 0 ;; *[!0-9]*|??????*) return 1 ;; esac
  [ "$1" -ge 1 ] && [ "$1" -le 65535 ]
}
# ssh_do MODE [COMMAND] : run ssh for the current target. MODE: tty, plain, open or close (the shared connection)
ssh_do() {
  so_m=$1; so_c=$2
  set -- -a -x -o ConnectTimeout=15 -o ServerAliveInterval=30
  [ -n "$SSH_JUMP" ] && set -- "$@" -o "ProxyJump=$SSH_JUMP"
  for so_o in $SSH_OPTS; do set -- "$@" -o "$so_o"; done
  [ -n "$tg_port" ] && set -- "$@" -p "$tg_port"
  [ -n "$SSH_KEY" ] && set -- "$@" -i "$SSH_KEY"
  [ -n "$tg_user" ] && set -- "$@" -l "$tg_user"
  [ "$SSH_TTY_OK" = 1 ] || set -- "$@" -o BatchMode=yes
  [ -n "$SSH_MUX" ] && set -- "$@" -o "ControlPath=$SSH_MUX"
  case "$so_m" in
    open) ssh "$@" -T -f -N -o ControlMaster=yes -o ControlPersist=600 "$tg_host" < /dev/null > /dev/null ;;
    close) ssh "$@" -O exit "$tg_host" < /dev/null > /dev/null 2>&1 ;;
    tty) ssh "$@" -t "$tg_host" "sh -c '$so_c'" < /dev/tty ;;
    *) ssh "$@" -T "$tg_host" "sh -c '$so_c'" ;;
  esac
}
# xfer_do FILE DEST : copy FILE to DEST (relative to the login folder) the way --via says: scp, scp-old, sftp or rsync
xfer_do() {
  xf_f=$1; xf_d=$2; xf_u=$tg_host
  [ -n "$tg_user" ] && xf_u=$tg_user@$tg_host
  set -- -o ConnectTimeout=15
  [ -n "$SSH_JUMP" ] && set -- "$@" -o "ProxyJump=$SSH_JUMP"
  for xf_o in $SSH_OPTS; do set -- "$@" -o "$xf_o"; done
  [ -n "$SSH_KEY" ] && set -- "$@" -i "$SSH_KEY"
  [ -n "$SSH_MUX" ] && set -- "$@" -o "ControlPath=$SSH_MUX"
  case "$SSH_VIA" in
    scp|scp-old|sftp) [ -n "$tg_port" ] && set -- "$@" -P "$tg_port" ;;
  esac
  case "$SSH_VIA" in
    scp) have scp || return 127; scp -q "$@" "$xf_f" "$xf_u:$xf_d" < /dev/tty ;;
    scp-old) have scp || return 127; scp -O -q "$@" "$xf_f" "$xf_u:$xf_d" < /dev/tty ;;
    sftp) have sftp || return 127; printf 'put "%s" "%s"\nbye\n' "$xf_f" "$xf_d" | sftp -q "$@" "$xf_u" ;;
    rsync) have rsync || return 127
      xf_e="ssh -o ConnectTimeout=15"
      [ -n "$SSH_JUMP" ] && xf_e="$xf_e -o ProxyJump=$SSH_JUMP"
      for xf_o in $SSH_OPTS; do xf_e="$xf_e -o $xf_o"; done
      [ -n "$tg_port" ] && xf_e="$xf_e -p $tg_port"
      [ -n "$SSH_KEY" ] && xf_e="$xf_e -i $SSH_KEY"
      [ -n "$SSH_MUX" ] && xf_e="$xf_e -o ControlPath=$SSH_MUX"
      rsync -q -e "$xf_e" "$xf_f" "$xf_u:$xf_d" < /dev/tty ;;
    *) return 2 ;;
  esac
}
# ssh_up : put the script on the current target, verified, in its own folder $s1_d (the way --via says)
ssh_up() {
  case "$SSH_VIA" in
    ''|pipe) ssh_do plain "$s1_pre$s1_put" < "$s1_f"; return $? ;;
  esac
  ssh_do plain "${s1_pre}mkdir $s1_d" < /dev/null || return $?
  xfer_do "$s1_f" "$s1_d/$s1_p" || { ssh_do plain "rm -rf $s1_d" < /dev/null; return 98; }
  ssh_do plain "cd $s1_d || exit 96; sh $s1_p --verify 1>&2 || { cd; rm -rf $s1_d; exit 97; }" < /dev/null
}
ssh_end() {
  [ "$SSH_OPEN" = 1 ] && ssh_do close
  SSH_OPEN=0
  rm -f "$STATE/.ssh.$$" "$STATE/.ssh.$$.rc"
}
# ssh_one NAME FILE : run one script on the current target. Sets so_state, and so_csv when results came back.
ssh_one() {
  s1_n=$1; s1_f=$2; so_csv=''; so_state=failed
  s1_kind=$(sed -n "s/^SX_KIND='\([a-z0-9-]*\)'.*/\1/p" "$s1_f" | head -n 1)
  RUNS=$STATE/hosts/$tg_dir
  while :; do
    s1_ts=$(date +%Y%m%d_%H%M%S)
    s1_run=$RUNS/$s1_n/scriptix_${s1_kind}_${tg_dir}_$s1_ts
    [ -d "$s1_run" ] || break
    sleep 1
  done
  mkdir -p "$s1_run" || { so_state="cannot create $s1_run"; return 3; }
  s1_d=scriptix_${s1_ts}_$$
  s1_p=scriptix_$s1_n.sh
  s1_part=$s1_run/part
  s1_log=$s1_run/run_${tg_dir}_$s1_ts.txt
  s1_pre="unset CDPATH ENV BASH_ENV IFS TMPDIR LIBPATH LD_LIBRARY_PATH LD_PRELOAD LD_AUDIT DYLD_LIBRARY_PATH DYLD_INSERT_LIBRARIES PERL5LIB PERL5OPT PERLLIB PERL5DB; LC_ALL=C; LANG=C; export LC_ALL LANG; umask 077; PATH=/usr/bin:/bin:/usr/sbin:/sbin; export PATH; "
  s1_put="mkdir $s1_d && cd $s1_d || exit 96; cat > $s1_p && sh $s1_p --verify 1>&2 || { cd; rm -rf $s1_d; exit 97; }; "
  s1_get="find scriptix_* -name results_\\*.csv -exec cat {} \\;"
  s1_y=-y
  [ -n "$SSH_APPLY" ] && s1_y=$SSH_YES
  s1_y="$s1_y$SSH_XARGS"
  s1_rc=0
  if [ "$SSH_ASKS" = 1 ]; then
    # a question or sudo's password needs a terminal, so this takes three steps
    s1_s=''
    [ "$SSH_SUDO" = 1 ] && s1_s='sudo '
    s1_clean=''
    [ -n "$SSH_APPLY" ] || s1_clean="${s1_s}rm -rf scriptix_*; "
    ssh_up; s1_rc=$?
    if [ "$s1_rc" = 0 ]; then
      ssh_do tty "${s1_pre}cd $s1_d || exit 96; ${s1_s}sh $s1_p $s1_y; r=\$?; ${s1_s}$s1_get > out.csv; ${s1_clean}exit \$r"; s1_rc=$?
      if [ -n "$SSH_APPLY" ]; then s1_end="rm -f $s1_d/out.csv"; else s1_end="rm -rf $s1_d"; fi
      ssh_do plain "cat $s1_d/out.csv; $s1_end" < /dev/null > "$s1_part"
    fi
  else
    s1_s=''
    [ "$SSH_SUDO" = 1 ] && s1_s='sudo -n '
    s1_end=''
    [ -n "$SSH_APPLY" ] || s1_end="${s1_s}rm -rf scriptix_*; cd; rm -rf $s1_d; "
    s1_c="$s1_pre$s1_put${s1_s}sh $s1_p $s1_y 1>&2 < /dev/null; r=\$?; $s1_s$s1_get; ${s1_end}exit \$r"
    if [ "$SSH_QUIET" = 1 ]; then ssh_do plain "$s1_c" < "$s1_f" > "$s1_part" 2> "$s1_log"; s1_rc=$?
    else
      { ssh_do plain "$s1_c" < "$s1_f" > "$s1_part"; printf '%s\n' $? > "$STATE/.ssh.$$.rc"; } 2>&1 | tee "$s1_log"
      s1_rc=$(cat "$STATE/.ssh.$$.rc")
    fi
  fi
  # what another server sends is not trusted: no control characters, and nothing before the first line of the results
  if [ -s "$s1_part" ]; then
    tr -d '\000-\011\013-\037\177' < "$s1_part" | sed -n '/^"schema_version","seq",/,$p' > "$s1_part.2"
    if [ -s "$s1_part.2" ]; then
      so_csv=$s1_run/results_${tg_dir}_$s1_ts.csv
      mv "$s1_part.2" "$so_csv"
    fi
  fi
  rm -f "$s1_part" "$s1_part.2"
  if [ -z "$so_csv" ]; then
    case "$s1_rc" in
      255) so_state='no connection' ;;
      96) so_state='cannot write in the home folder there' ;;
      97) so_state='the script did not arrive whole, or cannot be verified there' ;;
      98) so_state="the copy with $SSH_VIA failed (try --via with another method)" ;;
      0) [ -n "$SSH_APPLY" ] && so_state='cancelled' ;;
      *) so_state="no results (exit code $s1_rc)" ;;
    esac
    [ "$SSH_QUIET" = 1 ] && [ -s "$s1_log" ] && tail -n 3 "$s1_log" >&2
    rm -rf "$s1_run"
    [ "$so_state" = cancelled ] && return 0
    return 3
  fi
  so_state=ok
  if [ -n "$SSH_APPLY" ]; then
    msg ""
    msg "The log, the backups and the list of changes stay on $tg_host, in ~$tg_user/$s1_d"
    msg "To put everything back, there as root: cd ~$tg_user/$s1_d && sh $s1_p --undo scriptix_${s1_kind}_*/changes_*.manifest"
  fi
  [ -n "$SSH_FILE" ] && printf '%s' "$SREF" > "$s1_run/scap.ref"
  if [ -n "$SSH_OUT" ]; then
    # shellcheck disable=SC2034
    ( [ -n "$SSH_FILE" ] || { SP=''; ref_of "$so_csv" "$s1_n"; }
      QUIET=1; WR_CSV=$so_csv; O_CSV=''; O_ARF=''; O_HTML=$SSH_OUT/${tg_dir}_$s1_n.html; O_XCCDF=$SSH_OUT/${tg_dir}_$s1_n.xml
      write_reports && msg "Wrote $O_HTML and .xml" ) || err "scriptix: the report of $tg_dir could not be written"
  fi
  set -f; so_nf=$(counts "$so_csv" | awk '{ print $2 }'); set +f
  ship_dir "$s1_run" "${so_nf:-1}"
  prune "$s1_n"
  case "$s1_rc" in 0|1) return "$s1_rc" ;; esac
  so_state="not finished (exit code $s1_rc)"
  return 3
}

ssh_script() { if [ -n "$SSH_FILE" ]; then printf '%s\n' "$SSH_FILE"; else find_script "$1"; fi; }

do_ssh() {
  need_root
  SSH_PORT=''; SSH_KEY=''; SSH_SUDO=0; SSH_QUIET=0; SSH_APPLY=''; SSH_YES=''; SSH_MUX=''; SSH_OPEN=0; SSH_ASKS=0; SSH_TTY_OK=0; SSH_VIA=''; SSH_JUMP=''; SSH_OPTS=''; SSH_XARGS=''; SSH_MAXFAIL=''
  dh_names=''; dh_hosts=''; dh_cont=''; SSH_OUT=''; SP=''; SREF=''; SEL=''
  while [ $# -gt 0 ]; do
    case "$1" in
      --*=*) dh_o=${1%%=*}; dh_v=${1#*=}; shift; set -- "$dh_o" "$dh_v" "$@" ;;
    esac
    case "$1" in
      -p|-i|-f|-s|--via|--jump|--ssh-opt|--apply|-c|--content|--profile|--tailoring-file|--tailoring|--benchmark-id|--set|--rule|--skip-rule|--out|--ticket|--max-fail|--window|--ship|--ship-key|--ship-port|--ship-when) [ $# -ge 2 ] || die "$1 needs a value" 2 ;;
    esac
    case "$1" in
      -p) SSH_PORT=$2; [ -n "$2" ] && good_port "$2" || die "bad port: $2" 2; shift ;;
      -i) SSH_KEY=$2; [ -f "$2" ] || die "no such key file: $2" 2; shift ;;
      -f) [ -f "$2" ] || die "no such file: $2" 2
        dh_hosts="$dh_hosts $(sed 's/#.*//' "$2" | tr -d '\015' | awk 'NF { print $1 }')"; shift ;;
      -s) dh_n=${2#scriptix_}; dh_n=${dh_n%.sh}; good_name "$dh_n" || die "bad script name: $2" 2
        dh_names="$dh_names $dh_n"; shift ;;
      --apply) dh_n=${2#scriptix_}; dh_n=${dh_n%.sh}; good_name "$dh_n" || die "bad script name: $2" 2
        SSH_APPLY=$dh_n; shift ;;
      -c|--content) dh_cont=$2; [ -n "$2" ] || die "which SCAP file?" 2; shift ;;
      --profile) add_load profile "$2"; shift ;;
      --tailoring-file|--tailoring) dh_v=$(in_file "$2") || exit $?; add_load tailoring "$dh_v"; shift ;;
      --benchmark-id) add_load benchmark "$2"; shift ;;
      --set) add_load set "$2"; shift ;;
      --rule|--skip-rule) SEL="$SEL $1 $(quoted "$2")"; shift ;;
      --out) SSH_OUT=$(abs "$2"); shift ;;
      --ticket) good_ticket "$2" || die "--ticket is up to 64 letters, digits, dot, underscore, slash or hyphen" 2
        SSH_XARGS="$SSH_XARGS --ticket=$2"; shift ;;
      --no-syslog) SSH_XARGS="$SSH_XARGS --no-syslog" ;;
      --max-fail) case "$2" in ''|*[!0-9]*) die "--max-fail needs a whole number (0 = never stop)" 2 ;; esac
        SSH_MAXFAIL=$2; shift ;;
      --continue-on-fail) SSH_MAXFAIL=0 ;;
      --ship|--ship-key|--ship-port|--ship-when) ship_opt "$1" "$2"; shift ;;
      --window) case "$2" in [0-2][0-9]:[0-5][0-9]-[0-2][0-9]:[0-5][0-9]) ;; *) die "--window must look like 22:00-04:00" 2 ;; esac
        SSH_XARGS="$SSH_XARGS --window=$2"; shift ;;
      --sudo) SSH_SUDO=1 ;;
      --jump) case "$2" in ''|*[!A-Za-z0-9._@:,-]*) die "--jump is user@bastion[:port], several hops separated by commas" 2 ;; esac; SSH_JUMP=$2; shift ;;
      --ssh-opt) case "$2" in
          HostKeyAlgorithms=*|PubkeyAcceptedAlgorithms=*|PubkeyAcceptedKeyTypes=*|KexAlgorithms=*|Ciphers=*|MACs=*|StrictHostKeyChecking=*|UserKnownHostsFile=*|GlobalKnownHostsFile=*|HostKeyAlias=*|PreferredAuthentications=*|IdentitiesOnly=*|AddressFamily=*|NumberOfPasswordPrompts=*|ConnectTimeout=*|ServerAliveInterval=*|ServerAliveCountMax=*|CheckHostIP=*|ForwardAgent=*)
            case "${2#*=}" in *[!A-Za-z0-9+,._@:/-]*) die "--ssh-opt: the value has characters that are not allowed" 2 ;; esac
            SSH_OPTS="$SSH_OPTS $2" ;;
          *) die "--ssh-opt takes Key=Value with a key like HostKeyAlgorithms, KexAlgorithms, Ciphers, MACs, StrictHostKeyChecking, UserKnownHostsFile" 2 ;;
        esac; shift ;;
      --via) case "$2" in pipe|scp|scp-old|sftp|rsync) SSH_VIA=$2 ;; *) die "--via is one of: pipe scp scp-old sftp rsync" 2 ;; esac; shift ;;
      -y|--yes) SSH_YES=-y ;;
      -q|--quiet) SSH_QUIET=1 ;;
      -*) die "unknown option: $1" 2 ;;
      *) case "$1" in *[!A-Za-z0-9._@:-]*) die "bad server name: $1 (use [USER@]HOST[:PORT])" 2 ;; esac
        dh_hosts="$dh_hosts $1" ;;
    esac
    shift
  done
  set -f   # words from here on are names, never patterns
  set -- $dh_hosts
  set +f
  [ $# -gt 0 ] || die "which server? scriptix ssh [USER@]HOST[:PORT]..." 2
  for dh_h in "$@"; do split_target "$dh_h" || die "bad server name: $dh_h (use [USER@]HOST[:PORT])" 2; done
  if [ -n "$SSH_APPLY" ]; then
    [ -z "$dh_names" ] || die "use -s or --apply, not both" 2
    dh_names=$SSH_APPLY
  fi
  if [ -n "$SSH_OUT" ]; then
    [ -z "$SSH_APPLY" ] || die "--out is for check scripts" 2
    need_perl
    (umask "$UMASK0"; mkdir -p "$SSH_OUT") || die "cannot create $SSH_OUT" 3
  fi
  if [ -n "$dh_cont" ]; then
    [ -z "$dh_names" ] || die "use -c, -s or --apply, only one of them" 2
    need_perl
    find_content "$dh_cont"
    make_tmp
    compile "$fc_f" "$TMPD/check.sh"
    SSH_FILE=$TMPD/check.sh
    dh_names=$cp_name
  else
    [ -z "$SP$SEL" ] || die "--profile and the like need a SCAP file: -c FILE" 2
  fi
  [ -n "$dh_names" ] || dh_names=$(check_names)
  [ -n "$dh_names" ] || die "no check script is installed (scriptix add FILE.sh)" 3
  for dh_n in $dh_names; do
    dh_f=$(ssh_script "$dh_n") || die "no script named $dh_n" 2
    if is_check "$dh_f"; then
      [ -z "$SSH_APPLY" ] || die "$dh_n only checks. Use: scriptix ssh -s $dh_n" 2
    else
      [ -n "$SSH_APPLY" ] || die "$dh_n changes the server. Use: scriptix ssh --apply $dh_n" 2
    fi
    sh "$dh_f" --verify > /dev/null 2>&1 || die "$dh_n was changed, or it cannot be verified. Not sent. See: scriptix verify" 3
  done
  have ssh || die "the ssh command is missing on this server" 3
  (: < /dev/tty) 2>/dev/null && SSH_TTY_OK=1
  [ -n "$SSH_APPLY" ] && [ -z "$SSH_YES" ] && SSH_ASKS=1
  [ "$SSH_SUDO" = 1 ] && [ "$SSH_TTY_OK" = 1 ] && SSH_ASKS=1
  # asking on a terminal how the file should be copied (a script that changes servers, or sudo)
  if [ "$SSH_ASKS" = 1 ] && [ "$SSH_TTY_OK" = 1 ] && [ -z "$SSH_VIA" ]; then
    printf 'How should the script be copied to the server(s)?\n  1) over the ssh login (default)\n  2) scp\n  3) scp -O (old protocol, for AIX and old servers)\n  4) sftp\n  5) rsync\nChoose [1-5]: ' >&2
    read dh_a < /dev/tty || dh_a=1
    case "$dh_a" in 2) SSH_VIA=scp ;; 3) SSH_VIA=scp-old ;; 4) SSH_VIA=sftp ;; 5) SSH_VIA=rsync ;; *) SSH_VIA=pipe ;; esac
  fi
  case "$SSH_VIA" in ''|pipe) ;; *) [ "$SSH_TTY_OK" = 1 ] || die "--via $SSH_VIA needs a terminal (the password is asked there)" 3
    SSH_ASKS=1 ;; esac
  [ "$SSH_ASKS" = 1 ] && [ "$SSH_TTY_OK" = 0 ] && die "there is no terminal to ask on (add -y to apply without a question)" 3
  # one shared connection per server, so a password is asked for once
  ssh -G -o ControlMaster=yes -o ControlPersist=600 localhost > /dev/null 2>&1 < /dev/null && SSH_MUX=$STATE/.cm.$$
  : > "$STATE/.ssh.$$"
  SSH_ON=1
  # A rollout that changes servers stops at the first server that fails, so a bad change reaches one server, not all.
  [ -n "$SSH_MAXFAIL" ] || { [ -n "$SSH_APPLY" ] && SSH_MAXFAIL=1 || SSH_MAXFAIL=0; }
  dh_rc=0; dh_i=0; dh_total=$#; dh_nf=0
  while [ $# -gt 0 ]; do
    dh_h=$1; shift
    dh_i=$((dh_i + 1)); dh_hf=0
    split_target "$dh_h"
    [ "$SSH_QUIET" = 1 ] || { msg ""; msg "==== $dh_h  ($dh_i of $dh_total)"; }
    if [ -n "$SSH_MUX" ]; then
      if ssh_do open; then SSH_OPEN=1
      else
        printf '%-24s %-18s %s\n' "$tg_dir" - 'no connection' >> "$STATE/.ssh.$$"
        dh_rc=3; dh_hf=1
      fi
    fi
    [ "$dh_hf" = 1 ] || for dh_n in $dh_names; do
      ssh_one "$dh_n" "$(ssh_script "$dh_n")"; dh_r=$?
      if [ -n "$so_csv" ]; then
        set -f; dh_c=$(counts "$so_csv"); set +f
        printf '%s\n' "$dh_c" | awk -v h="$tg_dir" -v n="$dh_n" -v s="$so_state" '{ printf "%-24s %-18s %7d %7d %8d  %s\n", h, n, $1, $2, $3, (s == "ok" ? "" : s) }' >> "$STATE/.ssh.$$"
        have logger && logger -t scriptix -p auth.notice "$tg_dir $dh_n: $dh_c (passed failed skipped)" 2>/dev/null
      else
        printf '%-24s %-18s %s\n' "$tg_dir" "$dh_n" "$so_state" >> "$STATE/.ssh.$$"
      fi
      case "$dh_r" in
        0) ;;
        1) [ "$dh_rc" = 0 ] && dh_rc=1; dh_hf=1 ;;
        *) dh_rc=3; dh_hf=1 ;;
      esac
    done
    [ "$SSH_OPEN" = 1 ] && ssh_do close
    SSH_OPEN=0
    if [ "$dh_hf" = 1 ]; then
      dh_nf=$((dh_nf + 1))
      if [ "$SSH_MAXFAIL" -gt 0 ] && [ "$dh_nf" -ge "$SSH_MAXFAIL" ] && [ $# -gt 0 ]; then
        msg ""; msg "!!! STOPPED: $dh_nf server(s) failed, so the other $# were not touched (--continue-on-fail to go on)."
        for dh_s in "$@"; do split_target "$dh_s"; printf '%-24s %-18s %s\n' "$tg_dir" - 'NOT STARTED (rollout stopped)' >> "$STATE/.ssh.$$"; done
        have logger && logger -t scriptix -p auth.warning "ssh rollout stopped after $dh_nf failed server(s); $# not started" 2>/dev/null
        dh_rc=3
        break
      fi
    fi
  done
  msg ""
  printf '%-24s %-18s %7s %7s %8s\n' SERVER SCRIPT PASSED FAILED SKIPPED
  cat "$STATE/.ssh.$$"
  [ "$SSH_QUIET" = 1 ] || { msg ""; msg "What failed on one of them:  scriptix results --host HOST"; }
  exit "$dh_rc"
}

# the servers that were scanned over ssh
do_servers() {
  need_root
  sv_any=0
  for sv_d in "$STATE"/hosts/*/*; do
    [ -d "$sv_d" ] || continue
    sv_n=${sv_d##*/}; RUNS=${sv_d%/*}
    sv_c=$(last_csv "$sv_n") || continue
    [ "$sv_any" = 1 ] || printf '%-24s %-18s %-17s %7s %7s %8s\n' SERVER SCRIPT 'LAST RUN' PASSED FAILED SKIPPED
    sv_any=1
    set -- $(counts "$sv_c")
    printf '%-24s %-18s %-17s %7s %7s %8s\n' "${RUNS##*/}" "$sv_n" "$(when_of "$sv_c")" "$1" "$2" "$3"
  done
  [ "$sv_any" = 1 ] || msg "No servers yet. Scan one with: scriptix ssh [USER@]HOST"
}

# ---- schedule --------------------------------------------------------------------
CROND=/etc/cron.d/scriptix
UNIT=/etc/systemd/system/scriptix
# where the schedule goes on this system: cron.d, systemd or crontab
sched_kind() {
  if [ "$OS" = Linux ]; then
    if [ -d /etc/cron.d ] && { have cron || have crond; }; then msg cron.d; return; fi
    if have systemctl && [ -d /run/systemd/system ]; then msg systemd; return; fi
  fi
  if have crontab; then msg crontab; else msg none; fi
}
# root's crontab without our line, into FILE. Fails rather than lose somebody's entries.
other_cron() {
  if crontab -l > "$1.all" 2>/dev/null; then :
  else
    for oc_f in /var/spool/cron/crontabs/root /var/spool/cron/root /var/cron/tabs/root; do
      if [ -s "$oc_f" ]; then rm -f "$1.all"; err "scriptix: cannot read root's crontab, so it was left alone"; return 1; fi
    done
    : > "$1.all"
  fi
  # Vixie cron prints three comment lines of its own that must not pile up
  awk -v c="$CRONCMD" 'NR <= 3 && /^# (DO NOT EDIT THIS FILE|\(.* installed on |\(Cron version)/ { next } index($0, c) == 0' "$1.all" > "$1"
  rm -f "$1.all"
}
sched_clear() {
  [ -f "$CROND" ] && rm -f "$CROND"
  if [ -f "$UNIT.timer" ]; then
    have systemctl && systemctl disable --now scriptix.timer >/dev/null 2>&1
    rm -f "$UNIT.timer" "$UNIT.service"
    have systemctl && systemctl daemon-reload >/dev/null 2>&1
  fi
  if have crontab && crontab -l 2>/dev/null | grep "$CRONCMD" >/dev/null 2>&1; then
    sl_t="$STATE/.cron.$$"
    other_cron "$sl_t" || return 1
    crontab "$sl_t"; sl_r=$?
    rm -f "$sl_t"
    return "$sl_r"
  fi
  return 0
}
show_schedule() {
  if [ -f "$CROND" ]; then sh_l=$(grep "$CRONCMD" "$CROND")
  elif [ -f "$UNIT.timer" ]; then sh_l=$(sed -n 's/^OnCalendar=//p' "$UNIT.timer")
  else sh_l=$(crontab -l 2>/dev/null | grep "$CRONCMD"); fi
  [ -n "$sh_l" ] || { msg "Scheduled scan: off"; return 0; }
  case "$sh_l" in
    *"$CRONCMD"*) printf '%s\n' "$sh_l" | awk '{ split("sun mon tue wed thu fri sat", d, " ")
        printf "Scheduled scan: %s at %02d:%02d\n", ($5 == "*" ? "every day" : "every " d[$5 + 1]), $2, $1 }' ;;
    *) msg "Scheduled scan: $sh_l" ;;
  esac
}
do_schedule() {
  need_root
  case "$1" in
    '') show_schedule; return 0 ;;
    off) sched_clear || exit 3; msg "Scheduled scan: off"; return 0 ;;
    daily) sd_t=$2; sd_d='*'; sd_s='*-*-*' ;;
    weekly)
      sd_t=$3
      case "$2" in
        sun) sd_d=0; sd_s='Sun *-*-*' ;; mon) sd_d=1; sd_s='Mon *-*-*' ;; tue) sd_d=2; sd_s='Tue *-*-*' ;;
        wed) sd_d=3; sd_s='Wed *-*-*' ;; thu) sd_d=4; sd_s='Thu *-*-*' ;; fri) sd_d=5; sd_s='Fri *-*-*' ;;
        sat) sd_d=6; sd_s='Sat *-*-*' ;; *) die "the day must be one of: mon tue wed thu fri sat sun" 2 ;;
      esac ;;
    *) die "scriptix schedule [daily HH:MM | weekly DAY HH:MM | off]" 2 ;;
  esac
  case "$sd_t" in
    [01][0-9]:[0-5][0-9]|2[0-3]:[0-5][0-9]) ;;
    *) die "the time must look like 02:30" 2 ;;
  esac
  sd_h=${sd_t%:*}; sd_m=${sd_t#*:}
  # no leading zeros: some crons read them badly
  case "$sd_h" in 0?) sd_h=${sd_h#0} ;; esac
  case "$sd_m" in 0?) sd_m=${sd_m#0} ;; esac
  [ -n "$(check_names)" ] || die "no check script is installed (scriptix add FILE.sh)" 3
  sd_k=$(sched_kind)
  [ "$sd_k" = none ] && die "this server has no cron and no systemd" 3
  sched_clear || exit 3
  case "$sd_k" in
    cron.d)
      { printf '# made by: scriptix schedule\nSHELL=/bin/sh\n'
        printf '%s %s * * %s root %s >/dev/null 2>&1\n' "$sd_m" "$sd_h" "$sd_d" "$CRONCMD"; } > "$CROND.$$" &&
        chmod 644 "$CROND.$$" && mv -f "$CROND.$$" "$CROND" || { rm -f "$CROND.$$"; die "cannot write $CROND" 3; } ;;
    systemd)
      printf '[Unit]\nDescription=ScriptIX scan\n\n[Service]\nType=oneshot\nExecStart=%s\nSuccessExitStatus=1\n' "$CRONCMD" > "$UNIT.service" &&
        printf '[Unit]\nDescription=ScriptIX scan\n\n[Timer]\nOnCalendar=%s %s:00\nPersistent=true\n\n[Install]\nWantedBy=timers.target\n' "$sd_s" "$sd_t" > "$UNIT.timer" &&
        chmod 644 "$UNIT.service" "$UNIT.timer" && systemctl daemon-reload && systemctl enable --now scriptix.timer >/dev/null 2>&1 ||
        die "systemd did not accept the timer" 3 ;;
    crontab)
      sd_f="$STATE/.cron.$$"
      other_cron "$sd_f" || exit 3
      printf '%s %s * * %s %s >/dev/null 2>&1\n' "$sd_m" "$sd_h" "$sd_d" "$CRONCMD" >> "$sd_f"
      crontab "$sd_f" || { rm -f "$sd_f"; die "crontab did not accept the entry" 3; }
      rm -f "$sd_f" ;;
  esac
  show_schedule
}

# ---- main ------------------------------------------------------------------------
[ $# -gt 0 ] || { usage; exit 2; }
sx_c=$1; shift
case "$sx_c" in
  list) do_list ;;
  scan) do_scan "$@" ;;
  status) do_status ;;
  results) do_results "$@" ;;
  diff) do_diff "$@" ;;
  export) do_export "$@" ;;
  ssh) do_ssh "$@" ;;
  content) do_content ;;
  info) do_info "$@" ;;
  eval) do_eval "$@" ;;
  report) do_report "$@" ;;
  guide) do_guide "$@" ;;
  fix) do_fix "$@" ;;
  tailor) do_tailor "$@" ;;
  validate) do_validate "$@" ;;
  xccdf|oval|ds) do_oscap "$sx_c" "$@" ;;
  servers) do_servers ;;
  preflight) do_preflight "$@" ;;
  audit) do_audit "$@" ;;
  ship) do_ship "$@" ;;
  collect) do_collect "$@" ;;
  exceptions) do_exceptions "$@" ;;
  summary) do_summary "$@" ;;
  preview) [ $# -ge 1 ] || die "which script? See: scriptix list" 2
    sx_n=$1; shift; do_apply "$sx_n" --dry-run "$@" ;;
  apply) do_apply "$@" ;;
  undo) do_undo "$@" ;;
  snapshot) do_snapshot "$@" ;;
  restore) do_restore "$@" ;;
  add) do_add "$@" ;;
  remove) do_remove "$@" ;;
  verify) do_verify ;;
  selftest) do_selftest ;;
  schedule) do_schedule "$1" "$2" "$3" ;;
  version|--version) msg "scriptix $VERSION" ;;
  help|-h|--help) usage ;;
  *) err "scriptix: unknown command: $sx_c"; err "Run: scriptix help"; exit 2 ;;
esac
