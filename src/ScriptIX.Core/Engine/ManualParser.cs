using System.Text;
using System.Text.RegularExpressions;

namespace ScriptIX;

/// <summary>
/// Own-commands format: one command per line. "# text" titles the next command.
/// A trailing backslash continues the line. Markers at the end of a line (any number, any order):
///   ## expect: x | ## expect-exact: x | ## expect-regex: x | ## expect-not: x | ## expect-rc: N
///   ## timeout: SECONDS | ## os: linux|aix|any | ## id: NAME | ## shell: bash
/// </summary>
public static class ManualParser
{
    static readonly Regex Marker = new(
        @"\s##\s*(expect-regex|expect-exact|expect-not|expect-rc|expect|timeout|os|id|shell)\s*:",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static List<ScriptItem> Parse(string? text)
    {
        var items = new List<ScriptItem>();
        string? title = null;
        int n = 1;
        var lines = (text ?? "").Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var t = lines[i].Trim();
            if (t.Length == 0 || t.StartsWith("#!", StringComparison.Ordinal)) continue;
            if (t.StartsWith('#')) { title = t.TrimStart('#').Trim(); continue; }

            var sb = new StringBuilder(t);
            while (sb[^1] == '\\' && i + 1 < lines.Length)
                sb.Append('\n').Append(lines[++i].Trim());

            var cmd = sb.ToString();
            string mode = "rc0", expected = "", os = "any", shell = "sh";
            string? id = null;
            int timeout = 0;

            var ms = Marker.Matches(cmd);
            if (ms.Count > 0)
            {
                var head = cmd[..ms[0].Index].TrimEnd();
                for (int k = 0; k < ms.Count; k++)
                {
                    int start = ms[k].Index + ms[k].Length;
                    int end = k + 1 < ms.Count ? ms[k + 1].Index : cmd.Length;
                    var value = cmd[start..end].Trim();
                    switch (ms[k].Groups[1].Value.ToLowerInvariant())
                    {
                        case "expect": mode = "contains"; expected = value; break;
                        case "expect-exact": mode = "equals"; expected = value; break;
                        case "expect-regex": mode = "regex"; expected = value; break;
                        case "expect-not": mode = "notcontains"; expected = value; break;
                        case "expect-rc": mode = "rc"; expected = value; break;
                        case "timeout": int.TryParse(value, out timeout); break;
                        case "os": os = value; break;
                        case "id": id = value; break;
                        case "shell": shell = value.Equals("bash", StringComparison.OrdinalIgnoreCase) ? "bash" : "sh"; break;
                    }
                }
                cmd = head;
            }
            if (cmd.Length == 0) continue;
            items.Add(new ScriptItem(id ?? $"M-{n:000}", title ?? Short(cmd), "medium", os, mode, expected, cmd, timeout, shell));
            n++;
            title = null;
        }
        return items;
    }

    static string Short(string cmd)
    {
        var first = cmd.Split('\n')[0];
        return first.Length > 60 ? first[..60] + "..." : first;
    }
}

/// <summary>Checks before a script is created.</summary>
public static class Validator
{
    /// Problems that stop the script from being created.
    public static List<string> Blocking(IReadOnlyCollection<ScriptItem> items)
    {
        var list = new List<string>();
        foreach (var i in items)
        {
            if (string.IsNullOrWhiteSpace(i.Command)) list.Add($"{i.Id}: the command is empty.");
            if ((i.Id + i.Title + i.Expected + i.Command).Contains('\0')) list.Add($"{i.Id}: contains a NUL character. Remove it and try again.");
        }
        return list;
    }

    /// Things worth a look; the user can still continue.
    public static List<string> Warnings(IReadOnlyCollection<ScriptItem> items)
    {
        var list = new List<string>();
        foreach (var g in items.GroupBy(i => i.Id).Where(g => g.Count() > 1))
            list.Add($"Duplicate ID {g.Key} ({g.Count()}x): the script will number them {g.Key}_2, {g.Key}_3...");
        foreach (var i in items)
        {
            if (!QuotesClosed(i.Command))
                list.Add($"{i.Id}: quotes look unbalanced: {Trim(i.Command)}");
            if (i.Mode is "atleast" or "atmost" or "rc" && !long.TryParse(i.Expected, out _))
                list.Add($"{i.Id}: expects a number but the expected value is \"{Trim(i.Expected)}\".");
            if (i.Mode is "regex" && !IsValidRegex(i.Expected))
                list.Add($"{i.Id}: the expected regex looks malformed: {Trim(i.Expected)}");
        }
        return list;
    }

    /// <summary>Scans like sh does: '...' is literal, "..." honours \", a backslash outside quotes escapes one char.</summary>
    public static bool QuotesClosed(string s)
    {
        char q = '\0';
        for (int k = 0; k < s.Length; k++)
        {
            char c = s[k];
            if (q == '\'') { if (c == '\'') q = '\0'; }
            else if (q == '"') { if (c == '\\') k++; else if (c == '"') q = '\0'; }
            else if (c == '\\') k++;
            else if (c is '\'' or '"') q = c;
            else if (c == '#' && (k == 0 || char.IsWhiteSpace(s[k - 1]))) break;   // comment
        }
        return q == '\0';
    }

    static readonly (Regex Pattern, string Message, bool GnuOnly)[] Lint =
    {
        (new(@"(^|[\s;&|!])\[\[\s"), "uses [[ ]], which plain sh doesn't have", false),
        (new(@"\becho\s+-[en]\b"), "uses echo -e/-n, which differs between systems (use printf)", false),
        (new(@"(^|[;&|]\s*)source\s"), "uses source (use . instead)", false),
        (new(@"\$'"), "uses $'...' quoting, which isn't POSIX", false),
        (new(@"\$\{\w+(//|:[0-9])"), "uses ${var//x/y} or ${var:n}, which plain sh doesn't have", false),
        (new(@"(^|\s)function\s+\w+"), "uses the function keyword (write name() { ... })", false),
        (new(@"<\("), "uses process substitution <( ), which plain sh doesn't have", false),
        (new(@"(^|[;&|]\s*)local\s"), "uses local, which AIX ksh88 doesn't have", false),
        (new(@"\[\s[^\]]*\s==\s"), "uses == inside [ ] (use =)", false),
        (new(@"\bsed\s+(-[a-zA-Z]+\s+)*-[a-zA-Z]*i"), "uses sed -i, which AIX sed doesn't have (use setcfg/line_del)", true),
        (new(@"\breadlink\s+-f"), "uses readlink -f, which AIX doesn't have", true),
        (new(@"\bgrep\s+(-[a-zA-Z]+\s+)*-[a-zA-Z]*P"), "uses grep -P, which only GNU grep has", true),
        (new(@"\bstat\s+(-[a-zA-Z]+\s+)*-c"), "uses stat -c, which AIX doesn't have (use ls -ld)", true),
        (new(@"\bfind\b[^\n]*\s-printf(?:\s|$)"), "uses find -printf, which AIX find doesn't have", true),
        (new(@"\bfind\b[^\n]*\s-maxdepth(?:\s|$)"), "uses find -maxdepth, which AIX find doesn't have", true),
        (new(@"\bsed\s+(-[a-zA-Z]+\s+)*-[a-zA-Z]*r(?:\s|$)"), "uses sed -r, which AIX sed doesn't have (use -E where supported)", true),
        (new(@"\bgrep\s+(-[a-zA-Z]+\s+)*-[a-zA-Z]*o(?:\s|$)"), "uses grep -o, which is not portable to AIX grep", true),
        (new(@"\bdate\s+(-[a-zA-Z]+\s+)*-d\b"), "uses date -d, which only GNU date has", true),
        (new(@"\bxargs\s+(-[a-zA-Z]+\s+)*-[a-zA-Z]*r"), "uses xargs -r, which only GNU xargs has", true),
        (new(@"(^|[;&|]\s*)timeout\s+\d"), "uses timeout, which AIX doesn't have (use ## timeout: N)", true),
        (new(@"\bsystemctl\b"), "uses systemctl, which AIX doesn't have", true),
    };

    /// Strict AIX profile: commands must target AIX-compatible systems, use POSIX sh,
    /// and must not match any known AIX portability warning. This is a conservative
    /// static guard, not a proof that arbitrary external commands/options exist on a host.
    public static List<string> AixStrictErrors(IReadOnlyCollection<ScriptItem> items)
    {
        var errors = new List<string>();
        foreach (var i in items)
        {
            var rawTarget = (i.Target ?? "").Trim().ToLowerInvariant();
            var target = RuleImporter.ParseOs(rawTarget);
            if (rawTarget.Length > 0 && rawTarget is not ("any" or "aix" or "unix" or "non-linux"))
                errors.Add($"{i.Id}: target '{i.Target}' is not permitted in AIX Strict mode (use AIX, Unix or any)." );
            else if (target is not (OsTarget.Any or OsTarget.AIX or OsTarget.Unix))
                errors.Add($"{i.Id}: target '{i.Target}' is not permitted in AIX Strict mode (use AIX, Unix or any)." );
            if (i.Shell.Equals("bash", StringComparison.OrdinalIgnoreCase))
                errors.Add($"{i.Id}: Bash is not permitted in AIX Strict mode; use POSIX sh / the AIX default Korn shell." );
        }
        errors.AddRange(Portability(items, int.MaxValue).Select(x => "AIX Strict mode: " + x));
        return errors;
    }

    /// <summary>
    /// MAX Compatibility is a conservative POSIX-shell profile for a selected operating-system family.
    /// It blocks known non-portable command syntax and platform-target mismatches; it cannot prove that
    /// arbitrary commands, vendor utilities, installed packages or local policies exist on a target.
    /// </summary>
    public static List<string> MaxCompatibilityErrors(IReadOnlyCollection<ScriptItem> items, string profile)
    {
        var allowedProfiles = new[] {
            "Auto", "AIX", "Ubuntu", "Debian", "RHEL", "CentOS", "Rocky Linux", "AlmaLinux", "Oracle Linux", "Amazon Linux", "Fedora", "Alpine",
            "SUSE Linux Enterprise", "openSUSE", "Solaris", "Illumos", "FreeBSD", "OpenBSD", "NetBSD", "Generic POSIX Unix",
            "Ubuntu/Debian", "Red Hat family", "SUSE", "Solaris/Illumos", "BSD/Unix generic"
        };
        if (!allowedProfiles.Contains(profile, StringComparer.Ordinal))
            return new List<string> { $"Unknown MAX Compatibility profile '{profile}'." };

        var errors = new List<string>();
        foreach (var item in items)
        {
            var target = RuleImporter.ParseOs(item.Target);
            bool targetOk = profile switch
            {
                "AIX" => target is OsTarget.Any or OsTarget.AIX or OsTarget.Unix,
                "Ubuntu" or "Debian" or "RHEL" or "CentOS" or "Rocky Linux" or "AlmaLinux" or "Oracle Linux" or "Amazon Linux" or "Fedora" or "Alpine"
                    or "SUSE Linux Enterprise" or "openSUSE" or "Ubuntu/Debian" or "Red Hat family" or "SUSE"
                    => target is OsTarget.Any or OsTarget.Linux,
                "Solaris" or "Illumos" or "Solaris/Illumos" => target is OsTarget.Any or OsTarget.Solaris or OsTarget.Unix,
                "FreeBSD" or "OpenBSD" or "NetBSD" => target is OsTarget.Any or OsTarget.BSD or OsTarget.Unix,
                "Generic POSIX Unix" or "BSD/Unix generic" => target is OsTarget.Any or OsTarget.BSD or OsTarget.Unix or OsTarget.Linux or OsTarget.AIX,
                _ => true
            };
            if (!targetOk) errors.Add($"{item.Id}: target '{item.Target}' does not match MAX Compatibility profile '{profile}'.");
            if (item.Shell.Equals("bash", StringComparison.OrdinalIgnoreCase))
                errors.Add($"{item.Id}: Bash is disabled in MAX Compatibility mode; use POSIX sh.");
            foreach (var (pattern, message, _) in Lint)
                if (pattern.IsMatch(item.Command)) errors.Add($"{item.Id}: {message}.");

            var command = item.Command;
            if (profile == "AIX" && Regex.IsMatch(command, @"\b(systemctl|apt-get|apt|dnf|yum|zypper|rpm|dpkg)\b"))
                errors.Add($"{item.Id}: Linux package/service utility is not suitable for the AIX profile.");
            if (new[] { "Ubuntu", "Debian", "Ubuntu/Debian" }.Contains(profile, StringComparer.Ordinal)
                && Regex.IsMatch(command, @"\b(rpm|yum|dnf|zypper|apk|installp|stopsrc|startsrc)\b"))
                errors.Add($"{item.Id}: command belongs to a different platform family than Ubuntu/Debian.");
            if (new[] { "RHEL", "CentOS", "Rocky Linux", "AlmaLinux", "Oracle Linux", "Amazon Linux", "Fedora", "Red Hat family" }.Contains(profile, StringComparer.Ordinal)
                && Regex.IsMatch(command, @"\b(dpkg|apt-get|apt|zypper|apk|installp|stopsrc|startsrc)\b"))
                errors.Add($"{item.Id}: command belongs to a different platform family than Red Hat.");
            if (new[] { "SUSE Linux Enterprise", "openSUSE", "SUSE" }.Contains(profile, StringComparer.Ordinal)
                && Regex.IsMatch(command, @"\b(dpkg|apt-get|apt|yum|dnf|apk|installp|stopsrc|startsrc)\b"))
                errors.Add($"{item.Id}: command belongs to a different platform family than SUSE.");
            if (profile == "Alpine" && Regex.IsMatch(command, @"\b(rpm|dpkg|apt-get|apt|yum|dnf|zypper|installp|stopsrc|startsrc)\b"))
                errors.Add($"{item.Id}: command belongs to a different platform family than Alpine Linux.");
            if (new[] { "Solaris", "Illumos", "Solaris/Illumos" }.Contains(profile, StringComparer.Ordinal)
                && Regex.IsMatch(command, @"\b(rpm|dpkg|apt-get|apt|yum|dnf|zypper|apk|installp|stopsrc|startsrc|systemctl)\b"))
                errors.Add($"{item.Id}: command belongs to a different platform family than Solaris/Illumos.");
            if (new[] { "FreeBSD", "OpenBSD", "NetBSD", "BSD/Unix generic" }.Contains(profile, StringComparer.Ordinal)
                && Regex.IsMatch(command, @"\b(rpm|dpkg|apt-get|apt|yum|dnf|zypper|apk|installp|stopsrc|startsrc|systemctl)\b"))
                errors.Add($"{item.Id}: command belongs to a different platform family than BSD.");
            if (profile == "Generic POSIX Unix" && Regex.IsMatch(command, @"\b(systemctl|apt-get|apt|dnf|yum|zypper|rpm|dpkg|apk|installp|stopsrc|startsrc)\b"))
                errors.Add($"{item.Id}: MAX Generic POSIX profile does not assume a vendor package or service manager.");
        }
        return errors.Distinct(StringComparer.Ordinal).ToList();
    }

    /// Portability notes for commands that run on AIX (or "any" OS).
    public static List<string> Portability(IReadOnlyCollection<ScriptItem> items, int max = 40)
    {
        var list = new List<string>();
        foreach (var i in items)
        {
            if (i.Shell == "bash") continue;
            bool mayRunOnAix = RuleImporter.ParseOs(i.Target) != OsTarget.Linux;
            foreach (var (p, msg, gnu) in Lint)
                if ((!gnu || mayRunOnAix) && p.IsMatch(i.Command))
                    list.Add($"{i.Id}: {msg}.");
            if (list.Count >= max) break;
        }
        return list;
    }

    static bool IsValidRegex(string s)
    {
        try { _ = new Regex(s); return true; }
        catch (ArgumentException) { return false; }
    }

    static string Trim(string s) => s.Length > 60 ? s[..60] + "..." : s;
}
