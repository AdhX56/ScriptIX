using System.Text;
using System.Text.RegularExpressions;

namespace ScriptIX;

/// <summary>One compliance check result from a scanner report (Tenable Nessus, Tenable.sc / Security Center and the like).</summary>
public sealed class ComplianceFinding
{
    /// <summary>One line of a field. Full = the line reached the right margin of a PDF page, so the PDF may have broken it there.</summary>
    public readonly record struct Line(string Text, bool Full);

    public string Name = "", Result = "", Severity = "", Host = "";
    public readonly List<Line> Info = new(), Actual = new(), Policy = new(), Solution = new(), SeeAlso = new();
}

/// <summary>
/// Reads the results of a CIS compliance scan: the PDF, CSV or .nessus output of Tenable scanners, where every
/// finding carries "Check Name", "Result", "Actual Value", "Policy Value" (the audit's cmd and expect) and "Solution".
/// The audit's own command and expected pattern become the check, so the server can be checked again the same way.
/// Nothing is invented: a finding whose command or pattern cannot be read exactly keeps it in its notes for a person.
/// </summary>
public static class ComplianceImporter
{
    public const string Reason = "Imported from a compliance scan report: the check is the scanner's own audit command. Read it, and write or confirm the fix yourself.";

    // ---------------------------------------------------------------- recognising a report
    static readonly Regex CheckName = new(@"^Check Name\s*:\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    // Nessus plugin output and CSV exports: "1.1.1 Ensure ..." : [FAILED]
    static readonly Regex QuotedHead = new(@"^""(?<name>.+?)""\s*:\s*\[(?<res>PASSED|FAILED|WARNING|ERROR|SKIPPED|INFO)\]\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>True when the text has the compliance result layout: several "Check Name:" (or "NAME" : [RESULT]) findings with a Policy Value or Result.</summary>
    public static bool LooksLikeReport(IEnumerable<string> lines)
    {
        int names = 0, policy = 0;
        foreach (var t0 in lines)
        {
            var t = t0.Trim();
            if (CheckName.IsMatch(t) || QuotedHead.IsMatch(t)) names++;
            else if (t.StartsWith("Policy Value", StringComparison.OrdinalIgnoreCase) || t.StartsWith("Result:", StringComparison.OrdinalIgnoreCase)) policy++;
            if (names >= 2 && policy >= 1) return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- text -> findings
    enum Field { None, Name, Info, Result, Actual, Policy, Solution, SeeAlso, Skip }

    static readonly (string Key, Field Field)[] Keys =
    {
        ("Information", Field.Info), ("Description", Field.Info), ("Result", Field.Result), ("Actual Value", Field.Actual),
        ("Policy Value", Field.Policy), ("Solution", Field.Solution), ("See Also", Field.SeeAlso),
        ("Reference Information", Field.Skip), ("Reference(s)", Field.Skip), ("References", Field.Skip), ("Synopsis", Field.Skip),
        ("Steps to Remediate", Field.Skip), ("CVSS V3 Base Score", Field.Skip), ("CVSS V2 Base Score", Field.Skip), ("CVSS Base Score", Field.Skip),
        ("Vuln Publication Date", Field.Skip), ("Patch Publication Date", Field.Skip), ("Exploit Ease", Field.Skip), ("Recast Risk Comment", Field.Skip),
        ("Plugin Output", Field.Skip), ("Plugin ID", Field.Skip), ("Audit File", Field.Skip), ("First Discovered", Field.Skip), ("Last Observed", Field.Skip),
    };
    static readonly Regex DetailsRow = new(@"\b(?<sev>Critical|High|Medium|Low|Info)\s+(TCP|UDP|ICMP)\b", RegexOptions.Compiled);
    static readonly Regex HostLine = new(@"^(IP Address|Host|Host Name|Hostname|Target)\s*:\s*(?<h>\S+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Splits report text into findings. In a PDF, Full marks lines that may continue on the next one.</summary>
    public static List<ComplianceFinding> ParseLines(IReadOnlyList<ComplianceFinding.Line> lines, string host = "", string severity = "")
    {
        var list = new List<ComplianceFinding>();
        ComplianceFinding? cur = null;
        var field = Field.None;
        string pendingSev = severity, curHost = host;
        foreach (var line in lines)
        {
            var t = line.Text.Trim();
            if (t.Length == 0)
            {
                // a blank line ends the multi-line name of the quoted form, nothing else
                if (field == Field.Name) field = Field.None;
                continue;
            }
            Match m;
            if ((m = CheckName.Match(t)).Success || (m = QuotedHead.Match(t)).Success)
            {
                list.Add(cur = new ComplianceFinding { Host = curHost, Severity = pendingSev });
                pendingSev = severity;
                if (m.Groups["name"].Success)
                {
                    cur.Name = m.Groups["name"].Value.Trim();
                    cur.Result = m.Groups["res"].Value.ToUpperInvariant();
                    field = Field.Info;   // the quoted form goes straight on with the description
                }
                else { cur.Name = m.Groups[1].Value.Trim(); field = Field.Name; }
                continue;
            }
            var key = Keys.FirstOrDefault(k => t.StartsWith(k.Key + ":", StringComparison.OrdinalIgnoreCase) || t.Equals(k.Key, StringComparison.OrdinalIgnoreCase));
            if (key.Key != null)
            {
                field = key.Field;
                var rest = t.Length > key.Key.Length ? t[(key.Key.Length + 1)..].Trim() : "";
                if (cur != null && rest.Length > 0) Add(cur, field, new ComplianceFinding.Line(rest, line.Full));
                if (field == Field.Skip && (m = DetailsRow.Match(t)).Success) pendingSev = m.Groups["sev"].Value;
                continue;
            }
            // outside a finding's text: the details table row (severity) and the host headings
            if (cur == null || field is Field.Skip or Field.None)
            {
                if ((m = DetailsRow.Match(t)).Success) pendingSev = m.Groups["sev"].Value;
                else if ((m = HostLine.Match(t)).Success) curHost = m.Groups["h"].Value;
                if (t.StartsWith("Plugin Name", StringComparison.OrdinalIgnoreCase)) field = Field.Skip;
                continue;
            }
            if (field == Field.Name) { cur.Name += " " + t; continue; }
            Add(cur, field, line with { Text = line.Text.TrimEnd() });
        }
        list.RemoveAll(f => f.Name.Length == 0);
        return list;
    }

    static void Add(ComplianceFinding f, Field field, ComplianceFinding.Line l)
    {
        switch (field)
        {
            case Field.Info: f.Info.Add(l); break;
            case Field.Result: f.Result = (f.Result + " " + l.Text).Trim().Split(' ')[0].ToUpperInvariant(); break;
            case Field.Actual: f.Actual.Add(l); break;
            case Field.Policy: f.Policy.Add(l); break;
            case Field.Solution: f.Solution.Add(l); break;
            case Field.SeeAlso: f.SeeAlso.Add(l); break;
        }
    }

    /// <summary>Lines of a PDF report with a "may continue" mark: the line reaches the right margin of its page.</summary>
    public static List<ComplianceFinding.Line> FromPdfLines(IReadOnlyList<PdfLine> lines)
    {
        var maxRight = lines.GroupBy(l => l.Page).ToDictionary(g => g.Key, g => g.Max(l => l.Right));
        return lines.Select(l => new ComplianceFinding.Line(l.Text,
            l.Right > 0 && l.Right >= maxRight[l.Page] - Math.Max(l.Size, 6) * 2.5 && l.Text.Length >= 60)).ToList();
    }

    /// <summary>Exact text (a .nessus field, a CSV cell): no line was broken by a page margin.</summary>
    public static List<ComplianceFinding.Line> FromText(string text) =>
        text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(t => new ComplianceFinding.Line(t, false)).ToList();

    // ---------------------------------------------------------------- findings -> rules
    public static ImportReport FromPdf(IReadOnlyList<PdfLine> lines, string source, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var text = lines.Select(l => l.Text).ToList();
        return ToReport(ParseLines(FromPdfLines(lines)), source, "compliance scan report (PDF)", DetectOs(text), fromPdf: true);
    }

    public static ImportReport FromReportText(string text, string source) =>
        ToReport(ParseLines(FromText(text)), source, "compliance scan report", DetectOs(text.Split('\n')), fromPdf: false);

    /// <summary>The target OS from the audit name in the report ("CIS_Red_Hat_Enterprise_Linux_8...audit"), else from the text.</summary>
    public static OsTarget DetectOs(IEnumerable<string> lines)
    {
        var all = lines.ToList();
        var audit = string.Join(" ", all.Where(l => l.Contains(".audit", StringComparison.OrdinalIgnoreCase) || l.Contains("Benchmark", StringComparison.OrdinalIgnoreCase)).Take(20));
        foreach (var s in new[] { audit, string.Join(" ", all.Take(400)) })
        {
            if (Regex.IsMatch(s, @"\bAIX\b")) return OsTarget.AIX;
            if (Regex.IsMatch(s, @"Solaris", RegexOptions.IgnoreCase)) return OsTarget.Solaris;
            if (Regex.IsMatch(s, @"HP-UX", RegexOptions.IgnoreCase)) return OsTarget.HPUX;
            if (Regex.IsMatch(s, @"Linux|Ubuntu|Debian|Red[ _]Hat|RHEL|SUSE|SLES|Rocky|Alma|CentOS|Fedora|Amazon", RegexOptions.IgnoreCase)) return OsTarget.Linux;
        }
        return OsTarget.Any;
    }

    internal static ImportReport ToReport(List<ComplianceFinding> findings, string source, string what, OsTarget target, bool fromPdf)
    {
        var rep = new ImportReport { Source = source };
        var byId = new Dictionary<string, RuleItem>(StringComparer.Ordinal);
        var hosts = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        int passed = 0, withCheck = 0, manual = 0, noCommand = 0, unsure = 0;
        var results = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var f in findings)
        {
            var res = f.Result.Length > 0 ? f.Result : "UNKNOWN";
            if (res == "PASSED") { passed++; continue; }
            results[res] = results.GetValueOrDefault(res) + 1;
            var rule = ToRule(f, target, out var kind, out var problem);
            if (problem != null) rep.Problems.Add(problem);
            if (!byId.TryGetValue(rule.Id, out var existing))
            {
                byId[rule.Id] = rule;
                rep.Rules.Add(rule);
                switch (kind)
                {
                    case CheckKind.Automatic: withCheck++; break;
                    case CheckKind.Manual: manual++; break;
                    case CheckKind.Unsure: unsure++; break;
                    default: noCommand++; break;
                }
            }
            if (f.Host.Length > 0)
            {
                if (!hosts.TryGetValue(rule.Id, out var set)) hosts[rule.Id] = set = new SortedSet<string>(StringComparer.Ordinal);
                set.Add(f.Host);
            }
        }
        foreach (var r in rep.Rules)
            if (hosts.TryGetValue(r.Id, out var set))
                r.Notes += $"\n\nFound on {set.Count} host(s): {string.Join(", ", set.Take(8))}{(set.Count > 8 ? ", ..." : "")}";
        if (rep.Rules.Count == 0)
            throw new FormatException(passed > 0 ? $"Every one of the {passed} compliance checks in this {what} passed: there is nothing to fix." : $"No compliance findings were found in this {what}.");

        rep.Notes.Add($"Read as a {what}: {rep.Rules.Count} finding(s) ({string.Join(", ", results.Select(kv => $"{kv.Value} {kv.Key.ToLowerInvariant()}"))}). Target OS: {(target == OsTarget.Any ? "not detected (any)" : target.ToString())}.");
        if (withCheck > 0) rep.Notes.Add($"{withCheck} have a check: the scanner's own audit command and the pattern its output must match.");
        if (manual > 0) rep.Notes.Add($"{manual} need a person to read the command output (the scanner says Manual Review Required): the check script asks about them.");
        if (unsure > 0) rep.Notes.Add($"{unsure} have a command or pattern that the PDF broke over lines where a space may be missing: it is in the notes, not used as a check.{(fromPdf ? " The CSV or .nessus export of the same scan has the exact text." : "")}");
        if (noCommand > 0) rep.Notes.Add($"{noCommand} have no command in the report (multi-line scripts, file and composite checks): their notes say what the scanner checked.");
        if (passed > 0) rep.Notes.Add($"{passed} check(s) that passed were skipped.");
        rep.Notes.Add("Every finding is marked Needs review: a scanner says what is wrong, not the safe fix for your server. Fix commands are only taken from \"# command\" lines of the solution.");
        return rep;
    }

    internal enum CheckKind { None, Automatic, Manual, Unsure }

    static readonly string[] PolicyKeys =
    {
        "cmd", "expect", "not_expect", "dont_echo_cmd", "file", "regex", "file_required", "operator", "name", "timeout", "system", "type",
        "string_required", "min_occurrences", "max_occurrences", "required", "value_type", "value_data", "check_type", "owner", "group",
        "mask", "mode", "ignore", "include_paths", "exclude_paths", "description", "item", "attribute", "severity", "check_option", "uid", "gid"
    };
    static readonly Regex PolicyKey = new(@"^(?<k>" + string.Join("|", PolicyKeys) + @")\s*:\s?(?<v>.*)$", RegexOptions.Compiled);
    static readonly Regex IdTitle = new(@"^(?<id>\d{1,2}(?:\.\d{1,3}){1,6})\.?\s+(?<t>.+)$", RegexOptions.Compiled);

    internal static RuleItem ToRule(ComplianceFinding f, OsTarget target, out CheckKind kind, out string? problem)
    {
        problem = null;
        kind = CheckKind.None;
        var name = Regex.Replace(f.Name, @"\s+", " ").Trim().Trim('"');
        var m = IdTitle.Match(name);
        var id = m.Success ? m.Groups["id"].Value : "C-" + StableHash(name);
        var title = m.Success ? m.Groups["t"].Value.Trim() : name;

        var rule = new RuleItem
        {
            Id = id, Title = title, Target = target, Severity = ScannerImporters.Sev(f.Severity.Length > 0 ? f.Severity : f.Result == "FAILED" ? "medium" : "low"),
            Mode = CompareMode.ExitCode, Expected = "0", ReviewReason = Reason,
            CheckShell = target == OsTarget.Linux ? "bash" : "sh", Shell = target == OsTarget.Linux ? "bash" : "sh",
        };

        // the audit's own fields: cmd, expect, not_expect...
        var policy = new Dictionary<string, List<ComplianceFinding.Line>>(StringComparer.OrdinalIgnoreCase);
        List<ComplianceFinding.Line>? curList = null;
        foreach (var l in f.Policy)
        {
            var pm = PolicyKey.Match(l.Text.Trim());
            if (pm.Success && !(curList != null && policy.ContainsKey(pm.Groups["k"].Value)))
            {
                policy[pm.Groups["k"].Value] = curList = new List<ComplianceFinding.Line>();
                if (pm.Groups["v"].Value.Length > 0) curList.Add(l with { Text = pm.Groups["v"].Value });
            }
            else curList?.Add(l);
        }

        string? cmd = null, pattern = null, notPattern = null;
        bool unsure = false;
        if (policy.TryGetValue("cmd", out var cmdLines) && cmdLines.Count > 0)
        {
            var copy = CommandCopy(f.Actual);
            cmd = Rebuild(cmdLines, copy, out var sure);
            if (!sure) unsure = true;
            if (Regex.IsMatch(cmd, @"^multiple line script", RegexOptions.IgnoreCase)) cmd = null;
        }
        if (policy.TryGetValue("expect", out var ex) && ex.Count > 0) { pattern = Rebuild(ex, null, out var s1); if (!s1) unsure = true; }
        if (policy.TryGetValue("not_expect", out var nx) && nx.Count > 0) { notPattern = Rebuild(nx, null, out var s2); if (!s2) unsure = true; }

        string? reasonNoCheck = null;
        if (cmd == null) reasonNoCheck = policy.ContainsKey("cmd") ? "the audit runs a multi-line script that the report does not show" : "the report shows no command for this check";
        else if (unsure) { kind = CheckKind.Unsure; reasonNoCheck = "the PDF broke the command or its pattern over lines and a space may be missing"; }
        else if (CisPdfImporter.ChangesSystem(cmd))
        {
            reasonNoCheck = "the audit command would change the system";
            problem = $"{id} {Short(title)}: the audit command changes the system; it was not used as a check.";
        }
        else if (pattern != null && Regex.IsMatch(pattern, @"^\^?Manual Review Required\$?$", RegexOptions.IgnoreCase))
        {
            kind = CheckKind.Manual;
            rule.ManualCheck = $"Run this command and compare its output with the benchmark ({id} {title}):\n{cmd}";
        }
        else if (pattern != null || notPattern != null)
        {
            var ere = PcreToEre(pattern ?? notPattern!);
            if (ere == null) reasonNoCheck = "the expected pattern uses regular expression features that have no POSIX equivalent";
            else
            {
                kind = CheckKind.Automatic;
                if (pattern != null) { rule.Command = cmd; rule.Mode = CompareMode.Regex; rule.Expected = ere; }
                else { rule.Command = "{ " + cmd + "\n} 2>&1 | grep -E -e '" + ere.Replace("'", "'\\''") + "'"; rule.Mode = CompareMode.Equals; rule.Expected = ""; }
                if (target != OsTarget.Linux && Bashism.IsMatch(cmd)) rule.CheckShell = "bash";
            }
        }
        else reasonNoCheck = "the report gives no expected result for the command";

        // fix commands: only "# command" lines of the solution, never an example script
        var fix = SolutionCommands(f.Solution, out var fixUnsure);
        if (fix.Length > 0 && !fixUnsure) rule.Remediation = fix;

        var sb = new StringBuilder($"Compliance scan result: {(f.Result.Length > 0 ? f.Result : "unknown")}");
        void Part(string label, IEnumerable<ComplianceFinding.Line> ls, int max)
        {
            var t = string.Join(" ", ls.Select(x => x.Text.Trim())).Trim();
            if (t.Length > 0) sb.Append("\n\n").Append(label).Append(": ").Append(t.Length > max ? t[..max] + "..." : t);
        }
        Part("Description", f.Info, 900);
        if (cmd != null && rule.Command.Length == 0 && rule.ManualCheck.Length == 0) sb.Append("\n\nScanner command (").Append(reasonNoCheck).Append("):\n").Append(cmd);
        else if (reasonNoCheck != null) sb.Append("\n\nNo check: ").Append(reasonNoCheck).Append('.');
        if (pattern != null) sb.Append("\n\nExpected (pattern): ").Append(pattern);
        if (notPattern != null) sb.Append("\n\nMust not match (pattern): ").Append(notPattern);
        Part("Policy value", f.Policy.Where(l => cmd == null || !l.Text.TrimStart().StartsWith("cmd", StringComparison.OrdinalIgnoreCase)), 500);
        Part("Actual value", f.Actual, 500);
        Part("Solution", f.Solution, 1200);
        if (fix.Length > 0 && fixUnsure) sb.Append("\n\nThe solution's commands were broken over lines by the PDF and were not taken as a fix.");
        Part("See also", f.SeeAlso, 300);
        rule.Notes = sb.ToString();
        return rule;
    }

    static readonly Regex Bashism = new(@"echo\s+-e\b|\[\[|\$'|\$\{[^}]*(//|:-?\d)|<\(|\bdeclare\b|\bshopt\b|\breadarray\b|\bmapfile\b|\blocal\s|grep\s+-\w*P", RegexOptions.Compiled);

    /// <summary>The second copy of a command in "Actual Value: The command 'CMD' returned :", with its own line breaks.</summary>
    static List<ComplianceFinding.Line>? CommandCopy(List<ComplianceFinding.Line> actual)
    {
        const string open = "The command '", close = "' returned :";
        int start = actual.FindIndex(l => l.Text.TrimStart().StartsWith(open, StringComparison.Ordinal));
        if (start < 0) return null;
        var copy = new List<ComplianceFinding.Line>();
        for (int k = start; k < actual.Count && k < start + 40; k++)
        {
            var t = k == start ? actual[k].Text.TrimStart()[open.Length..] : actual[k].Text;
            int end = t.LastIndexOf(close, StringComparison.Ordinal);
            if (end >= 0) { copy.Add(actual[k] with { Text = t[..end] }); return copy; }
            copy.Add(actual[k] with { Text = t });
        }
        return null;
    }

    /// <summary>
    /// Joins the lines of a field again. Where a PDF broke a full line, it cannot tell whether a space stood there;
    /// a second copy of the same text, broken at other places, answers that. sure = false when a break stays unknown.
    /// </summary>
    internal static string Rebuild(List<ComplianceFinding.Line> a, List<ComplianceFinding.Line>? b, out bool sure)
    {
        var (ca, ga) = Gaps(a);
        sure = true;
        if (b != null)
        {
            var (cb, gb) = Gaps(b);
            if (cb == ca)
                for (int i = 0; i < ga.Length; i++) if (ga[i] == null) ga[i] = gb[i];
        }
        var sb = new StringBuilder();
        for (int i = 0; i < ca.Length; i++)
        {
            sb.Append(ca[i]);
            if (i == ca.Length - 1) break;
            if (ga[i] == null) { sure = false; continue; }
            sb.Append(ga[i]);
        }
        return sb.ToString();
    }

    // the visible characters of the text and, after each of them, the white space that follows (null = unknown: a page-margin break)
    static (string Chars, string?[] Gaps) Gaps(List<ComplianceFinding.Line> lines)
    {
        var chars = new StringBuilder();
        var gaps = new List<string?>();
        var ws = new StringBuilder();
        for (int k = 0; k < lines.Count; k++)
        {
            var t = k == 0 ? lines[k].Text.TrimStart() : lines[k].Text;
            if (k > 0 && chars.Length > 0)
            {
                // the break between line k-1 and line k
                var lead = t.Length - t.TrimStart().Length;
                gaps[^1] = lines[k - 1].Full ? (ws.Length > 0 || lead > 0 ? " " : null) : "\n";
                ws.Clear();
                t = t.TrimStart();
            }
            foreach (var ch in t)
            {
                if (char.IsWhiteSpace(ch)) { ws.Append(ch); continue; }
                if (chars.Length > 0 && gaps[^1] == "") gaps[^1] = ws.ToString();
                ws.Clear();
                chars.Append(ch);
                gaps.Add("");
            }
        }
        return (chars.ToString(), gaps.ToArray());
    }

    static readonly Regex Sentence = new(@"^[A-Z][a-z]+(?:\s+[a-z][a-z']*,?){2,}", RegexOptions.Compiled);
    static readonly Regex CommandStart = new(@"^(?:/[\w.+-]+)+(?:\s|$)|^[a-z][\w.+-]*(?:\s|$)", RegexOptions.Compiled);

    /// <summary>"# command" lines of a solution (prompt removed). An example script ("#!...") ends the search: scripts are never taken as a fix.</summary>
    static string SolutionCommands(List<ComplianceFinding.Line> solution, out bool unsure)
    {
        unsure = false;
        var cmds = new List<string>();
        for (int k = 0; k < solution.Count; k++)
        {
            var t = solution[k].Text.Trim();
            if (t.StartsWith("#!", StringComparison.Ordinal)) break;
            if (!(t.StartsWith("# ", StringComparison.Ordinal) || t.StartsWith("$ ", StringComparison.Ordinal))) continue;
            var c = t[2..].Trim();
            if (!CommandStart.IsMatch(c) || Sentence.IsMatch(c)) continue;
            if (solution[k].Full) unsure = true;
            while (c.EndsWith('\\') && k + 1 < solution.Count) c += "\n" + solution[++k].Text.Trim();
            cmds.Add(c);
        }
        return string.Join("\n", cmds);
    }

    // ---------------------------------------------------------------- PCRE -> POSIX ERE
    /// <summary>
    /// Translates the Perl-style patterns of scanner audits into POSIX extended regular expressions (grep -E), which
    /// every target has. (?i), \h \s \d \w and their negations, \b, lazy quantifiers and (?:) are translated;
    /// null when the pattern needs something ERE does not have (look-around, back-references, \n, \p...).
    /// </summary>
    public static string? PcreToEre(string re)
    {
        bool ci = false;
        if (re.StartsWith("(?i)", StringComparison.Ordinal)) { ci = true; re = re[4..]; }
        var sb = new StringBuilder();
        bool lastWasQuant = false;
        for (int i = 0; i < re.Length; i++)
        {
            char c = re[i];
            bool quant = false;
            switch (c)
            {
                case '\\':
                {
                    if (i + 1 >= re.Length) return null;
                    char n = re[++i];
                    switch (n)
                    {
                        case 'h': sb.Append("[[:blank:]]"); break;
                        case 'H': sb.Append("[^[:blank:]]"); break;
                        case 's': sb.Append("[[:space:]]"); break;
                        case 'S': sb.Append("[^[:space:]]"); break;
                        case 'd': sb.Append("[0-9]"); break;
                        case 'D': sb.Append("[^0-9]"); break;
                        case 'w': sb.Append("[[:alnum:]_]"); break;
                        case 'W': sb.Append("[^[:alnum:]_]"); break;
                        case 'b': sb.Append(AtStart(sb) ? "(^|[^[:alnum:]_])" : "([^[:alnum:]_]|$)"); break;
                        case 'A': sb.Append('^'); break;
                        case 'z': case 'Z': sb.Append('$'); break;
                        case 't': sb.Append('\t'); break;
                        default:
                            if (char.IsLetterOrDigit(n)) return null;   // \n \r \1 \x \p \K ...
                            sb.Append(".[]{}()*+?^$|\\".IndexOf(n) >= 0 ? "\\" + n : n.ToString());
                            break;
                    }
                    break;
                }
                case '[':
                {
                    var cls = Bracket(re, ref i, ci);
                    if (cls == null) return null;
                    sb.Append(cls);
                    break;
                }
                case '(':
                    if (i + 1 < re.Length && re[i + 1] == '?')
                    {
                        if (i + 2 < re.Length && re[i + 2] == ':') { sb.Append('('); i += 2; break; }
                        return null;   // look-around, named group, inline flags
                    }
                    sb.Append('(');
                    break;
                case '*': case '+': case '?':
                    if (lastWasQuant)
                    {
                        if (c == '?') { quant = true; break; }   // lazy: the same matches for "is there a match"
                        return null;                              // possessive
                    }
                    sb.Append(c); quant = true;
                    break;
                case '{':
                {
                    int close = re.IndexOf('}', i);
                    if (close > i && Regex.IsMatch(re[(i + 1)..close], @"^\d+(,\d*)?$")) { sb.Append(re, i, close - i + 1); i = close; quant = true; }
                    else sb.Append("\\{");
                    break;
                }
                default:
                    if (ci && char.IsLetter(c) && char.ToUpperInvariant(c) != char.ToLowerInvariant(c))
                        sb.Append('[').Append(char.ToLowerInvariant(c)).Append(char.ToUpperInvariant(c)).Append(']');
                    else sb.Append(c);
                    break;
            }
            lastWasQuant = quant;
        }
        return sb.ToString();
    }

    static bool AtStart(StringBuilder sb) => sb.Length == 0 || sb[^1] is '^' or '(' or '|';

    // a bracket expression: escapes become POSIX classes, "\]" "\-" "\\" become literal members in the places ERE needs them
    static string? Bracket(string re, ref int i, bool ci)
    {
        int j = i + 1;
        bool neg = false;
        if (j < re.Length && re[j] == '^') { neg = true; j++; }
        var items = new List<string>();
        bool rbracket = false, dash = false, caret = false, backslash = false, droppedNewline = false;
        bool first = true;
        for (; j < re.Length; j++)
        {
            char c = re[j];
            if (c == ']' && !first) break;
            first = false;
            if (c == ']') { rbracket = true; continue; }
            if (c == '[' && j + 1 < re.Length && re[j + 1] == ':')
            {
                int end = re.IndexOf(":]", j + 2, StringComparison.Ordinal);
                if (end < 0) return null;
                items.Add(re[j..(end + 2)]); j = end + 1; continue;
            }
            if (c == '\\')
            {
                if (j + 1 >= re.Length) return null;
                char n = re[++j];
                switch (n)
                {
                    case 's': items.Add("[:space:]"); break;
                    case 'h': items.Add("[:blank:]"); break;
                    case 'd': items.Add("0-9"); break;
                    case 'w': items.Add("[:alnum:]"); items.Add("_"); break;
                    case 't': items.Add("\t"); break;
                    case 'n': case 'r': droppedNewline = true; break;   // grep reads one line at a time: a line never holds one
                    case ']': rbracket = true; break;
                    case '-': dash = true; break;
                    case '^': caret = true; break;
                    case '\\': backslash = true; break;
                    default:
                        if (char.IsLetterOrDigit(n)) return null;   // \S \D \W \x ... inside a class
                        items.Add(n.ToString());
                        break;
                }
                continue;
            }
            if (c == '-' && (items.Count == 0 || j + 1 >= re.Length || re[j + 1] == ']')) { dash = true; continue; }
            if (c == '^') { caret = true; continue; }
            if (c == '-' && j + 1 < re.Length && items.Count > 0 && items[^1].Length == 1)
            {
                // a range: x-y
                char lo = items[^1][0], hi = re[j + 1] == '\\' ? '\0' : re[j + 1];
                if (hi == '\0') return null;
                items[^1] = $"{lo}-{hi}";
                j++;
                continue;
            }
            items.Add(c.ToString());
        }
        if (ci)
        {
            // (?i): every letter and every letter range also in the other case
            var extra = new List<string>();
            foreach (var it in items)
            {
                if (it.Length == 1 && char.IsLetter(it[0]) && char.ToUpperInvariant(it[0]) != char.ToLowerInvariant(it[0]))
                    extra.Add(char.IsLower(it[0]) ? char.ToUpperInvariant(it[0]).ToString() : char.ToLowerInvariant(it[0]).ToString());
                else if (it.Length == 3 && it[1] == '-' && char.IsLetter(it[0]) && char.IsLetter(it[2]))
                    extra.Add(char.IsLower(it[0]) ? $"{char.ToUpperInvariant(it[0])}-{char.ToUpperInvariant(it[2])}" : $"{char.ToLowerInvariant(it[0])}-{char.ToLowerInvariant(it[2])}");
            }
            items.AddRange(extra.Where(e => !items.Contains(e)));
        }
        if (j >= re.Length) return null;   // no closing ]
        i = j;
        var body = new StringBuilder();
        if (rbracket) body.Append(']');
        foreach (var it in items) body.Append(it);
        if (backslash) body.Append('\\');
        if (caret) body.Append('^');
        if (dash) body.Append('-');
        if (body.Length == 0) return neg && droppedNewline ? "." : null;
        if (body.Length == 1 && body[0] == '^' && !neg) return "\\^";
        return "[" + (neg ? "^" : "") + body + "]";
    }

    static string StableHash(string s)
    {
        uint h = 2166136261;
        foreach (var c in s) h = (h ^ c) * 16777619u;
        return (h % 100000).ToString("00000");
    }

    static string Short(string s) => s.Length > 60 ? s[..60] + "..." : s;
}
