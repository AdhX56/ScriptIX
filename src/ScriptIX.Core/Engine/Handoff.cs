using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ScriptIX;

/// <param name="Stamp">letters, digits and _ ; names the folders on the server</param>
/// <param name="Gzip">smaller paste parts; the server then needs gzip (AIX base has none, so it is off by default)</param>
/// <param name="ChunkKb">size of one paste part in KB of text; small parts survive slow or lossy consoles</param>
public sealed record HandoffOptions(string Stamp, bool Gzip = false, int ChunkKb = 12);

/// <summary>
/// Delivery without a connection from this PC: a folder to carry (USB stick, file share, ticket, jump host) and
/// the same files as small paste parts for a console (HMC virtual terminal, iDRAC, serial). Each file is checked on
/// the server with its size and SHA-256 before anything runs. Only text goes through a console, so a binary payload
/// travels as base64 and is decoded with whatever the server has: base64, openssl, perl or python3.
/// </summary>
public static class Handoff
{
    /// <summary>Bigger payloads (packages) are carried, not pasted.</summary>
    public const int MaxPasteBytes = 400_000;
    static readonly char[] Bad = { '"', '\'', '%', '\r', '\n', '!', '^', '$', '`', '\\' };

    public static string Sha256(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    /// <summary>All the files of the hand-carry folder, by relative path (paste parts are in paste/).</summary>
    /// <param name="payload">the file the job copies to the server (job.Payload), or null when it has none</param>
    public static List<(string Name, byte[] Data)> Build(SshJob job, byte[]? payload, HandoffOptions o)
    {
        if (!Regex.IsMatch(o.Stamp, "^[A-Za-z0-9_]+$")) throw new FormatException("Bad name.");
        if (!Regex.IsMatch(job.Payload, "^[A-Za-z0-9._-]*$")) throw new FormatException("Bad script name.");
        if ((job.Prepare + job.Run + job.Results).IndexOfAny(Bad) >= 0) throw new FormatException("Bad command.");
        if (job.Payload.Length > 0 && payload == null) throw new FormatException("The file to carry is missing.");
        var utf8 = new UTF8Encoding(false);

        var carry = new List<(string Name, byte[] Data)>();
        string sha = "", size = "0";
        if (job.Payload.Length > 0)
        {
            carry.Add((job.Payload, payload!));
            sha = Sha256(payload!);
            size = payload!.Length.ToString(CultureInfo.InvariantCulture);
        }
        carry.Add(("run.sh", utf8.GetBytes(RunSh(job, o.Stamp, sha, size))));

        var all = new List<(string Name, byte[] Data)>(carry);
        all.Add(("SHA256SUMS", utf8.GetBytes(string.Concat(carry.Select(c => $"{Sha256(c.Data)}  {c.Name}\n")))));

        var parts = PasteParts(carry, o);
        var readme = Readme(job, o, carry, parts.Count);
        all.Add(("README.txt", utf8.GetBytes(readme)));
        for (int i = 0; i < parts.Count; i++)
            all.Add(($"paste/paste_{i + 1:00}_of_{parts.Count:00}.txt", utf8.GetBytes(parts[i])));
        if (parts.Count > 0) all.Add(("paste/paste_ALL.txt", utf8.GetBytes(string.Concat(parts))));
        return all;
    }

    // ---------- the runner that goes with the files ----------

    static string RunSh(SshJob job, string stamp, string sha, string size)
    {
        var run = job.Run.Replace("{sudo}", "");
        var prep = job.Prepare.Length > 0 ? $"{job.Prepare} || {{ echo 'The check of the file failed. Nothing was run.' >&2; exit 4; }}" : ":";
        string collect;
        if (job.Results.StartsWith("cat scriptix_", StringComparison.Ordinal))
            collect = "for f in \"$W\"/scriptix_*/results_*.csv; do [ -f \"$f\" ] || continue; cp \"$f\" \"$HERE/\" 2>/dev/null; echo \"Results file: $f\"; done";
        else if (job.Results.Length > 0)
            collect = $"{job.Results} > \"$W/results_`uname -n`_{stamp}.csv\" && echo \"Results file: $W/results_`uname -n`_{stamp}.csv\"";
        else collect = ":";
        return Templates.RunTemplate.Replace("\r\n", "\n")
            .Replace("{{SHAFN}}", Templates.ShaFn.Replace("\r\n", "\n"))
            .Replace("{{STAMP}}", stamp).Replace("{{PAYLOAD}}", job.Payload).Replace("{{SHA}}", sha).Replace("{{SIZE}}", size)
            .Replace("{{PREPARE}}", prep).Replace("{{RUN}}", run).Replace("{{COLLECT}}", collect);
    }

    // ---------- paste parts ----------

    static List<string> Encode(byte[] data, bool gzip)
    {
        if (gzip)
        {
            using var ms = new MemoryStream();
            using (var z = new GZipStream(ms, CompressionLevel.SmallestSize, true)) z.Write(data, 0, data.Length);
            data = ms.ToArray();
        }
        var b64 = Convert.ToBase64String(data);
        var lines = new List<string>();
        for (int i = 0; i < b64.Length; i += 64) lines.Add(b64.Substring(i, Math.Min(64, b64.Length - i)));   // 64 columns: every decoder takes them
        return lines;
    }

    /// <summary>Empty when the files are too big to paste.</summary>
    static List<string> PasteParts(List<(string Name, byte[] Data)> files, HandoffOptions o)
    {
        var result = new List<string>();
        if (files.Sum(f => f.Data.Length) > MaxPasteBytes) return result;
        var tag = "SXEOF_" + o.Stamp;
        var dir = "$HOME/scriptix_" + o.Stamp;
        var budget = Math.Max(2, o.ChunkKb) * 1024;

        var packed = new List<List<(string Name, List<string> Lines)>>();
        var cur = new List<(string Name, List<string> Lines)>();
        int used = 0;
        foreach (var f in files)
            foreach (var line in Encode(f.Data, o.Gzip))
            {
                if (used + line.Length + 1 > budget && used > 0) { packed.Add(cur); cur = new(); used = 0; }
                if (cur.Count == 0 || cur[^1].Name != f.Name) cur.Add((f.Name, new List<string>()));
                cur[^1].Lines.Add(line);
                used += line.Length + 1;
            }
        if (cur.Count > 0) packed.Add(cur);

        var gets = string.Concat(files.Select(f =>
            $"sx_get {f.Name} {f.Data.Length.ToString(CultureInfo.InvariantCulture)} {Sha256(f.Data)} || exit 1\n"));
        var finish = Templates.DecodeTemplate.Replace("\r\n", "\n")
            .Replace("{{SHAFN}}", Templates.ShaFn.Replace("\r\n", "\n"))
            .Replace("{{STAMP}}", o.Stamp).Replace("{{GZ}}", o.Gzip ? "1" : "0").Replace("{{GETS}}", gets);

        for (int i = 0; i < packed.Count; i++)
        {
            var sb = new StringBuilder();
            sb.Append($"# ScriptIX paste {i + 1} of {packed.Count}. Paste all of it, wait for the prompt, then paste the next part.\n");
            if (i == 0) sb.Append($"umask 077; rm -rf \"{dir}\"; mkdir -p \"{dir}\"\n");
            foreach (var seg in packed[i])
            {
                sb.Append($"cd \"{dir}\" && cat >> {seg.Name}.b64 <<'{tag}'\n");
                foreach (var l in seg.Lines) sb.Append(l).Append('\n');
                sb.Append(tag).Append('\n');
            }
            if (i == packed.Count - 1)
            {
                sb.Append($"sh <<'{tag}_DONE'\n").Append(finish);
                if (!finish.EndsWith('\n')) sb.Append('\n');
                sb.Append($"{tag}_DONE\n");
            }
            result.Add(sb.ToString());
        }
        return result;
    }

    // ---------- fetching from this PC ----------

    /// <summary>Commands for the server to download the files from this PC (see PullServer). Tools that exist on AIX come last.</summary>
    public static string PullCommands(string host, int port, string token, IEnumerable<string> names)
    {
        var sb = new StringBuilder();
        foreach (var n in names)
        {
            var path = $"/{token}/{n}";
            sb.Append($"  curl -fsS -o {n} http://{host}:{port}{path}\n");
            sb.Append($"  wget -q -O {n} http://{host}:{port}{path}\n");
            sb.Append($"  {Templates.PerlGet} {host} {port} {path} {n}\n\n");
        }
        return sb.ToString();
    }

    // ---------- the instructions ----------

    static string Readme(SshJob job, HandoffOptions o, List<(string Name, byte[] Data)> carry, int pasteParts)
    {
        var sb = new StringBuilder();
        void L(string s = "") => sb.Append(s).Append('\n');
        var names = string.Join(", ", carry.Select(c => c.Name));
        L($"ScriptIX hand-carry package {o.Stamp}");
        L("==========================================");
        L();
        L($"Files: {names}  (SHA256SUMS lists their checksums)");
        L("Nothing here connects to anything. run.sh checks the file, runs it and leaves the results next to it.");
        L("Run it as root (or: sudo sh run.sh). Scripts that change the server ask before they do.");
        L();
        L("A. Carry the folder to the server (USB stick, file share, ticket, jump host)");
        L("   1. Copy the files above to any folder on the server. Keep them together.");
        L("   2. cd to that folder, then:   sh run.sh");
        L("   3. Results: results_*.csv, next to run.sh (or in the folder the screen names).");
        L("   4. Carry the results_*.csv file(s) back to the PC and open them in ScriptIX (File, Open, or drop them on the window).");
        L();
        L("B. Paste into a console (HMC virtual terminal, iDRAC or iLO, serial, any session that has no copy command)");
        if (pasteParts == 0)
            L("   The files are too big to paste. Use A or C.");
        else
        {
            L($"   1. Open the console as root. Paste paste/paste_01_of_{pasteParts:00}.txt, wait for the prompt, then the next part, and so on.");
            L($"      Or paste paste/paste_ALL.txt in one go if your console keeps up (a long paste can drop characters; the check below tells you).");
            L("   2. The last part rebuilds the files in $HOME/scriptix_" + o.Stamp + ", checks size and SHA-256 and says OK or tells you to start again.");
            L($"   3. Then:   cd $HOME/scriptix_{o.Stamp} && sh run.sh");
            L("   4. The results are printed with their path. They are plain CSV text: select it, paste it into a file on the PC called results_SERVER.csv and open that in ScriptIX.");
            L("   The server needs one of: base64, openssl, perl or python3 (AIX has perl). Parts are small on purpose: make them smaller if the console drops text.");
        }
        L();
        L("C. The server downloads it from this PC (when the server can reach the PC but the PC cannot ssh in)");
        L("   On the PC:   scriptix-cli serve <this folder>        (it prints the exact commands, with the address and a random token)");
        L("   On the server, in an empty folder, one of these for each file; the first that works:");
        L("   (the address is the PC's, the token is printed by serve; plain http, so only on a network you trust)");
        L();
        L(PullCommands("PC_ADDRESS", 8080, "TOKEN", carry.Select(c => c.Name)).TrimEnd('\n'));
        L();
        L("   Then run:  sh run.sh      (it checks every file first).");
        L();
        L("D. HMC, VIOS and AIX");
        L("   Through an HMC: ssh to the HMC, open the LPAR console with  mkvterm -m SYSTEM -p LPAR  and use B.");
        L("   A VIOS is an ordinary AIX shell after  oem_setup_env  as padmin: A, B and C work there too.");
        L("   Through a bastion: in ScriptIX give the server a jump host (Servers, JUMP) and it connects through it.");
        L("   With NIM: put the folder in a NIM script resource and run it with  nim -o cust -a script=RESOURCE CLIENT .");
        L();
        L("What run.sh does: " + (job.Prepare.Length > 0 ? "checks the script (" + job.Prepare.Replace(" 1>&2", "") + "), " : "") + "runs " + job.Run.Replace("{sudo}", "").Replace(" 1>&2", "") + ".");
        return sb.ToString();
    }
}

/// <summary>The shell text of the package. Kept apart so tests/tests-shell can read it straight from this file.</summary>
static class Templates
{
    public const string PerlGet = "perl -e 'use IO::Socket::INET;($h,$p,$u,$o)=@ARGV;$s=IO::Socket::INET->new(PeerAddr=>$h,PeerPort=>$p) or die \"cannot connect\\n\";print $s \"GET $u HTTP/1.0\\r\\nHost: $h\\r\\n\\r\\n\";binmode $s;local $/;$r=<$s>;$r=~s/\\A(.*?)\\r\\n\\r\\n//s or die \"bad reply\\n\";$hd=$1;$hd=~/\\AHTTP\\/1\\.. 200/ or die \"server said: $hd\\n\";open(F,\">\",$o) or die \"$o: $!\\n\";binmode F;print F $r;close F'";

    public const string ShaFn = """
sx_sha() {
  if type sha256sum >/dev/null 2>&1; then sha256sum "$1" | awk '{print $1}'
  elif type shasum >/dev/null 2>&1; then shasum -a 256 "$1" | awk '{print $1}'
  elif type csum >/dev/null 2>&1; then csum -h SHA256 "$1" | awk '{print $1}'
  elif type openssl >/dev/null 2>&1; then openssl dgst -sha256 "$1" | awk '{print $NF}'
  fi
}
sx_check() {
  sx_n=`wc -c < "$1" | tr -d ' '`
  [ "$sx_n" = "$3" ] || { echo "$1 has $sx_n bytes, expected $3: damaged on the way." >&2; return 1; }
  sx_g=`sx_sha "$1"`
  if [ -z "$sx_g" ]; then echo "No SHA-256 tool on this server: only the size of $1 was checked." >&2; return 0; fi
  [ "$sx_g" = "$2" ] || { echo "SHA-256 of $1 differs: damaged on the way." >&2; return 1; }
  echo "$1: size and SHA-256 OK"
}
""";

    public const string RunTemplate = """
#!/bin/sh
# ScriptIX hand-carry runner {{STAMP}}. Run it as root, or: sudo sh run.sh
unset CDPATH ENV BASH_ENV IFS TMPDIR LIBPATH LD_LIBRARY_PATH LD_PRELOAD LD_AUDIT DYLD_LIBRARY_PATH DYLD_INSERT_LIBRARIES PERL5LIB PERL5OPT PERLLIB PERL5DB
LC_ALL=C; LANG=C; export LC_ALL LANG
PATH=/usr/bin:/bin:/usr/sbin:/sbin
[ -d /usr/xpg4/bin ] && PATH=/usr/xpg4/bin:$PATH
# AIX Toolbox is optional; use it only when all path components are real,
# root-owned and not group- or world-writable. Never inherit the caller's PATH.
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
HERE=`dirname "$0"`; HERE=`cd "$HERE" && pwd` || exit 1
PAYLOAD='{{PAYLOAD}}'
SUM='{{SHA}}'
SIZE='{{SIZE}}'
{{SHAFN}}
if [ -n "$PAYLOAD" ]; then
  [ -f "$HERE/$PAYLOAD" ] || { echo "$PAYLOAD is missing next to run.sh." >&2; exit 2; }
  sx_check "$HERE/$PAYLOAD" "$SUM" "$SIZE" || { echo "Copy the file again." >&2; exit 3; }
fi
# Always execute from a private staging directory. The hand-carry folder may
# be writable by another account when this runner is invoked with sudo/root.
if [ -d /var/tmp ] && [ -w /var/tmp ]; then W=/var/tmp/scriptix_{{STAMP}}_$$
else W=/tmp/scriptix_{{STAMP}}_$$
fi
(umask 077; mkdir "$W") || { echo "Cannot create the private work directory $W (it may already exist)." >&2; exit 1; }
if [ -n "$PAYLOAD" ]; then
  cp "$HERE/$PAYLOAD" "$W/$PAYLOAD" || { echo "Could not copy $PAYLOAD into private staging." >&2; exit 1; }
  sx_check "$W/$PAYLOAD" "$SUM" "$SIZE" || { echo "The staged payload failed its integrity check. Nothing was run." >&2; exit 3; }
fi
cd "$W" || exit 1
{{PREPARE}}
{{RUN}}
rc=$?
{{COLLECT}}
echo "Finished with exit code $rc."
exit $rc
""";

    public const string DecodeTemplate = """
cd "$HOME/scriptix_{{STAMP}}" || exit 1
{{SHAFN}}
sx_dec() {
  if type base64 >/dev/null 2>&1 && echo QQ== | base64 -d >/dev/null 2>&1; then base64 -d
  elif type openssl >/dev/null 2>&1; then openssl base64 -d
  elif type perl >/dev/null 2>&1; then perl -MMIME::Base64 -ne 'print decode_base64($_)'
  elif type python3 >/dev/null 2>&1; then python3 -c 'import sys,base64;sys.stdout.buffer.write(base64.b64decode(sys.stdin.buffer.read()))'
  else echo "No base64 decoder here (base64, openssl, perl or python3)." >&2; return 1
  fi
}
sx_get() {
  if [ "{{GZ}}" = 1 ]; then sx_dec < "$1.b64" | gzip -dc > "$1"; else sx_dec < "$1.b64" > "$1"; fi
  sx_check "$1" "$3" "$2" || { echo "Damaged. Start again from paste part 1." >&2; return 1; }
}
{{GETS}}rm -f *.b64
chmod 700 run.sh
echo "All files are here and checked. Now run:  cd $HOME/scriptix_{{STAMP}} && sh run.sh"
""";
}
