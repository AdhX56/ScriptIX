# Hand-carry package: reads the shell templates straight out of Handoff.cs, builds the files the way Handoff.Build does
# (same chunking, same placeholders), then runs them in dash and bash with limited tool sets. Run: python3 t4_handoff.py
import re, os, sys, glob, hashlib, base64, gzip, shutil, subprocess, tempfile, codecs
SRC = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'src', 'ScriptIX.Core', 'Engine', 'Handoff.cs')
src = open(SRC).read()
def raw(name):
    m = re.search(r'public const string %s = """\n(.*?)\n""";' % name, src, re.S); assert m, name
    return m.group(1) + "\n"
RUN, SHAFN, DEC = raw('RunTemplate'), raw('ShaFn'), raw('DecodeTemplate')
m = re.search(r'PerlGet = "(.*)";\n', src); PERLGET = codecs.decode(m.group(1), 'unicode_escape')

def sha(b): return hashlib.sha256(b).hexdigest()
def run_sh(payload, prepare, run, results, stamp, data):
    prep = ("%s || { echo 'The check of the file failed. Nothing was run.' >&2; exit 4; }" % prepare) if prepare else ":"
    if results.startswith("cat scriptix_"):
        col = 'for f in "$W"/scriptix_*/results_*.csv; do [ -f "$f" ] || continue; cp "$f" "$HERE/" 2>/dev/null; echo "Results file: $f"; done'
    elif results: col = '%s > "$W/results_`uname -n`_%s.csv" && echo "Results file: $W/results_`uname -n`_%s.csv"' % (results, stamp, stamp)
    else: col = ":"
    # In this test harness, retain the sandbox PATH to simulate missing tools.
    # Production RunTemplate deliberately resets PATH to trusted system locations.
    test_run = RUN.replace("PATH=/usr/bin:/bin:/usr/sbin:/sbin", "PATH=$PATH")
    s = test_run.replace("{{SHAFN}}", SHAFN).replace("{{STAMP}}", stamp).replace("{{PAYLOAD}}", payload)
    s = s.replace("{{SHA}}", sha(data) if payload else "").replace("{{SIZE}}", str(len(data)) if payload else "0")
    return s.replace("{{PREPARE}}", prep).replace("{{RUN}}", run).replace("{{COLLECT}}", col)

def paste_parts(files, stamp, gz, chunk_kb):
    tag = "SXEOF_" + stamp; d = "$HOME/scriptix_" + stamp; budget = max(2, chunk_kb) * 1024
    def enc(b):
        if gz: b = gzip.compress(b)
        t = base64.b64encode(b).decode(); return [t[i:i+64] for i in range(0, len(t), 64)]
    packed, cur, used = [], [], 0
    for name, data in files:
        for line in enc(data):
            if used + len(line) + 1 > budget and used > 0: packed.append(cur); cur, used = [], 0
            if not cur or cur[-1][0] != name: cur.append((name, []))
            cur[-1][1].append(line); used += len(line) + 1
    if cur: packed.append(cur)
    gets = "".join("sx_get %s %d %s || exit 1\n" % (n, len(b), sha(b)) for n, b in files)
    fin = DEC.replace("{{SHAFN}}", SHAFN).replace("{{STAMP}}", stamp).replace("{{GZ}}", "1" if gz else "0").replace("{{GETS}}", gets)
    out = []
    for i, part in enumerate(packed):
        s = "# ScriptIX paste %d of %d.\n" % (i+1, len(packed))
        if i == 0: s += 'umask 077; rm -rf "%s"; mkdir -p "%s"\n' % (d, d)
        for name, lines in part:
            s += 'cd "%s" && cat >> %s.b64 <<\'%s\'\n' % (d, name, tag) + "".join(l + "\n" for l in lines) + tag + "\n"
        if i == len(packed) - 1: s += "sh <<'%s_DONE'\n%s%s_DONE\n" % (tag, fin, tag)
        out.append(s)
    return out

TOOLS = "sh dash bash cat awk wc tr rm mkdir chmod cp dirname uname sed grep head ls sort tar mv".split()
def sandbox(extra):
    d = tempfile.mkdtemp(); 
    for t in TOOLS + extra:
        p = ("/usr/bin/rm" if t == "rm" and os.path.exists("/usr/bin/rm") else shutil.which(t))
        if p: os.symlink(p, os.path.join(d, t))
    return d

def play(shell, parts, home, path):
    env = {"HOME": home, "PATH": path}
    outs = []
    for p in parts:
        r = subprocess.run([shell], input=p, capture_output=True, text=True, env=env); outs.append(r.stdout + r.stderr)
    return "\n".join(outs)

STAMP = "TEST_T4_" + str(os.getpid())
TEMPBASE = "/var/tmp" if os.path.isdir("/var/tmp") and os.access("/var/tmp", os.W_OK) else "/tmp"

fails = 0
def check(cond, what):
    global fails
    print(("ok   " if cond else "FAIL ") + what); fails += (not cond)

script = ("#!/bin/sh\n# test payload\n\techo hello from the payload\nmkdir -p scriptix_apply_x\necho 'id,res' > scriptix_apply_x/results_h1_20260101.csv\n" + "echo line\n" * 3000).encode()
files = [("scriptix_apply.sh", script)]
rs = run_sh("scriptix_apply.sh", "sh scriptix_apply.sh --verify 1>&2", "sh scriptix_apply.sh -y 1>&2", "cat scriptix_*/results_*.csv", STAMP, script)
files.append(("run.sh", rs.encode()))
dec_sets = {"base64": ["base64", "sha256sum", "gzip"], "perl only": ["perl", "sha256sum", "gzip"],
            "openssl only": ["openssl", "sha256sum", "gzip"], "python3 only": ["python3", "sha256sum", "gzip"]}
for shell in ("dash", "bash"):
    for gz in (False, True):
        for label, extra in dec_sets.items():
            if not all(shutil.which(x) for x in extra): print("skip", label); continue
            parts = paste_parts(files, STAMP, gz, 12)
            home = tempfile.mkdtemp(); path = sandbox(extra)
            out = play(shell, parts, home, path)
            d = os.path.join(home, "scriptix_" + STAMP)
            good = os.path.exists(d + "/run.sh") and open(d + "/scriptix_apply.sh", "rb").read() == script and not [f for f in os.listdir(d) if f.endswith(".b64")]
            check(good and "All files are here and checked" in out, "%s gz=%s %s: %d parts rebuild and verify" % (shell, gz, label, len(parts)))
            if label == "base64":
                r = subprocess.run([shell, "run.sh"], cwd=d, capture_output=True, text=True, env={"HOME": home, "PATH": path})
                check(r.returncode == 0 and any(f.startswith("results_h1") for f in os.listdir(d)) and "Results file" in r.stdout,
                      "%s gz=%s run.sh runs the payload and returns the results (rc=%d)" % (shell, gz, r.returncode))
                if r.returncode: print(r.stdout, r.stderr)
                check("private staging" in rs and 'sx_check "$W/$PAYLOAD"' in rs,
                      "%s gz=%s runner stages and re-verifies payload before execution" % (shell, gz))
# damage: drop a line from part 2; and a tool-less server
parts = paste_parts(files, STAMP, False, 12)
bad = list(parts); l = bad[1].split("\n"); del l[5]; bad[1] = "\n".join(l)
home = tempfile.mkdtemp(); out = play("dash", bad, home, sandbox(["base64", "sha256sum"]))
check("damaged" in out.lower() and "Start again" in out, "a lost line is caught")
home = tempfile.mkdtemp(); out = play("dash", parts, home, sandbox([]))
check("No base64 decoder" in out, "no decoder gives a clear message")
home = tempfile.mkdtemp(); out = play("dash", parts, home, sandbox(["base64"]))
check("only the size" in out and "All files are here" in out, "no SHA-256 tool: size-only warning, still ok")
# run.sh refuses a damaged payload and works from a read-only folder
d = tempfile.mkdtemp(); open(d + "/scriptix_apply.sh", "wb").write(script + b"x"); open(d + "/run.sh", "w").write(rs)
r = subprocess.run(["dash", "run.sh"], cwd=d, capture_output=True, text=True, env={"PATH": sandbox(["sha256sum"]), "HOME": d})
check(r.returncode == 3 and "damaged" in r.stderr, "run.sh stops on a damaged file (rc=%d)" % r.returncode)
# the perl downloader against a real http server
import threading, http.server, functools
web = tempfile.mkdtemp(); os.makedirs(web + "/TOK"); open(web + "/TOK/f.bin", "wb").write(os.urandom(200000))
H = functools.partial(http.server.SimpleHTTPRequestHandler, directory=web)
srv = http.server.HTTPServer(("127.0.0.1", 0), H); threading.Thread(target=srv.serve_forever, daemon=True).start()
port = srv.server_address[1]; out = tempfile.mkdtemp()
cmd = PERLGET + " 127.0.0.1 %d /TOK/f.bin f.bin" % port
r = subprocess.run(["sh", "-c", cmd], cwd=out, capture_output=True, text=True)
check(r.returncode == 0 and open(out + "/f.bin", "rb").read() == open(web + "/TOK/f.bin", "rb").read(), "perl one-liner downloads a binary file intact")
r = subprocess.run(["sh", "-c", PERLGET + " 127.0.0.1 %d /TOK/nope nope" % port], cwd=out, capture_output=True, text=True)
check(r.returncode != 0 and "server said" in r.stderr, "perl one-liner reports a 404")
for workdir in glob.glob(os.path.join(TEMPBASE, "scriptix_" + STAMP + "_*")):
    shutil.rmtree(workdir, ignore_errors=True)
print("FAILED" if fails else "ALL OK"); sys.exit(1 if fails else 0)
