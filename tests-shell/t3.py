from render import render
T='/tmp/sxt'
ok=[('R1',"setcfg %s/etc/ssh/sshd_config PermitRootLogin no"%T),('R2',"sed -i 's/^umask.*/umask 077/' %s/etc/profile"%T),('R3',"echo x > %s/etc/sudoers.d/99-new"%T)]
bad=ok+[('R4',"false")]
render(bad,'/tmp/fail.sh',rollback='fail',paths=T+'/etc')
render(ok,'/tmp/health.sh',rollback='health',health='test -f /tmp/sxt/HEALTHY',paths=T+'/etc')
render(ok,'/tmp/win.sh',confirm=6,paths=T+'/etc')
render(ok,'/tmp/prod.sh',prod=1,paths=T+'/etc')
