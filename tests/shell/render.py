import sys, hashlib

rt = open('../../src/ScriptIX.Core/Engine/runtime.sh').read()


def q(s):
    return "'" + s.replace("'", "'\\''") + "'"


def posix_cksum(data: bytes) -> str:
    def update(crc: int, value: int) -> int:
        crc ^= value << 24
        for _ in range(8):
            if crc & 0x80000000:
                crc = ((crc << 1) ^ 0x04C11DB7) & 0xFFFFFFFF
            else:
                crc = (crc << 1) & 0xFFFFFFFF
        return crc

    crc = 0
    for value in data:
        crc = update(crc, value)
    length = len(data)
    while length:
        crc = update(crc, length & 0xFF)
        length >>= 8
    return f"{(~crc) & 0xFFFFFFFF} {len(data)}"


def render(items, out, readonly=0, snapshot=0, prod=0, rollback='fail', confirm=0,
           health='', paths='', snapshot_roots=None, stop=0, aixstrict=0, maxcompat=0, maxprofile='Auto', verbose=0):
    v = dict(KIND='apply', VERSION='test', TOTAL=len(items), RISKY=0, STOP=stop,
             NEEDROOT=0, TIMEOUT=60, VERBOSE=verbose, REDACT=1, READONLY=readonly, AIXSTRICT=aixstrict,
             MAXCOMPAT=maxcompat, MAXPROFILE=q(maxprofile),
             SNAPSHOT=snapshot, PROD=prod, ROLLBACK=q(rollback), CONFIRM=confirm,
             HEALTH=q(health), SNAPPATHS=q(paths))
    b = rt
    for k, x in v.items():
        b = b.replace('{{%s}}' % k, str(x))
    # Isolate filesystem tests from the real /etc of the test host.
    roots = snapshot_roots if snapshot_roots is not None else ([x for x in paths.split(',') if x] if paths else None)
    if roots is not None:
        root_lines = ''.join("    printf '%s\\n' %s\n" % ('%s', q(x)) for x in roots)
        test_paths = "snap_paths() {\n" + root_lines + "}\n"
        start = b.index('snap_paths() {')
        end = b.index('\n}\n\n# snap_one', start) + 3
        b = b[:start] + test_paths + b[end:]
    lines = ''.join("run_item %s %s medium any rc0 '' 0 '' %s\n" % (q(i), q(i), q(c))
                    for i, c in items)
    a, rest = b.split('{{ITEMS}}\n')
    c, d = rest.split('{{OVAL}}\n')
    body = a + lines + c + d
    body_bytes = body.encode('utf-8')
    sha = hashlib.sha256(body_bytes).hexdigest()
    checksum = posix_cksum(body_bytes)
    with open(out, 'w', newline='\n') as f:
        f.write("#!/bin/sh\nSX_SHA256='%s'\nSX_CKSUM='%s'\n#__SCRIPTIX_BODY__\n" % (sha, checksum))
        f.write(body)
