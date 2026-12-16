from render import render
import os
T='/tmp/sxt'
items=[('R1',"setcfg %s/etc/ssh/sshd_config PermitRootLogin no"%T),
       ('R2',"sed -i 's/^umask.*/umask 077/' %s/etc/profile"%T),
       ('R3',"echo x > %s/etc/sudoers.d/99-new"%T)]
render(items,'/tmp/apply.sh',paths='%s/etc'%T)
