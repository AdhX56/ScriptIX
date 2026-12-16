#!/bin/sh
# Runs every shell test file and prints a summary. Exit status 1 when any file fails.
# Run as root (the package tests need it) and without a controlling terminal:
#   sudo setsid -w sh tests/shell/run-all.sh
cd "$(dirname "$0")" || exit 2
pass=0 fail=""
logdir=$(mktemp -d) || exit 2
for t in t*.py; do
  if timeout 300 python3 -B "$t" > "$logdir/$t.log" 2>&1; then
    pass=$((pass + 1)); echo "pass  $t"
  else
    fail="$fail $t"; echo "FAIL  $t"
  fi
done
for f in $fail; do echo "== $f"; tail -25 "$logdir/$f.log"; done
rm -rf "$logdir"
echo "passed: $pass, failed:${fail:- none}"
[ -z "$fail" ]
