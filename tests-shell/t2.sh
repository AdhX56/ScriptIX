SH=$1
sh /tmp/reset.sh; cd /tmp/run1
$SH /tmp/apply.sh -y >/dev/null 2>&1
D=$(ls -d /tmp/run1/scriptix_apply_*); M=$(ls $D/changes_*.manifest)
echo "## restore real, extras confirmed with y"
echo y | $SH /tmp/apply.sh --restore-snapshot $D/snapshot 2>&1 | tail -9
cat /tmp/sxt/etc/profile /tmp/sxt/etc/ssh/sshd_config; ls /tmp/sxt/etc/sudoers.d | wc -l
echo "## undo dry-run + undo-only"
sh /tmp/reset.sh; cd /tmp/run1; $SH /tmp/apply.sh -y >/dev/null 2>&1
D=$(ls -d /tmp/run1/scriptix_apply_*); M=$(ls $D/changes_*.manifest)
$SH /tmp/apply.sh --undo $M --dry-run 2>&1 | tail -6
$SH /tmp/apply.sh --undo $M --undo-only NOPE -y 2>&1 | tail -3
$SH /tmp/apply.sh --undo $M --undo-only R1 -y 2>&1 | tail -4
cat /tmp/sxt/etc/ssh/sshd_config
