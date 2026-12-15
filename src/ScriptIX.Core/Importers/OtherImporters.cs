using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace ScriptIX;

/// <summary>What a file seems to be. Anything that is not clearly ScriptIX's own or CIS is asked about before it is read.</summary>
public enum SourceKind { CisPdf, OtherPdf, ScriptixJson, ScriptixCsv, Scap, Nessus, Lynis, ScannerCsv, Unknown, ComplianceReport }

public static class FormatDetector
{
    static readonly HashSet<string> Native = new() { "command", "check", "audit", "expected", "compare", "mode", "shell", "undo", "apply", "fix", "remediation" };
    static readonly HashSet<string> ScannerOnly = new()
    {
        "host", "ip", "ip address", "hostname", "plugin id", "pluginid", "plugin name", "qid", "cve", "risk", "risk factor", "port",
        "protocol", "status", "result", "solution", "synopsis", "asset", "vuln id", "stig id", "cvss", "plugin output", "nvt oid", "oid"
    };

    /// <summary>Looks at the first part of a text file. ext is like ".csv".</summary>
    public static SourceKind DetectText(string ext, string head)
    {
        ext = ext.ToLowerInvariant();
        if (ext == ".nessus" || head.Contains("NessusClientData", StringComparison.Ordinal)) return SourceKind.Nessus;
        if (head.Contains("report_version_major=", StringComparison.Ordinal) || head.Contains("lynis_version=", StringComparison.Ordinal)) return SourceKind.Lynis;
        if (ext == ".xml")
            return Regex.IsMatch(head, @"<(\w+:)?(Benchmark|data-stream-collection|oval_definitions|TestResult|Tailoring)\b") ? SourceKind.Scap : SourceKind.Unknown;
        if (ext == ".json") return SourceKind.ScriptixJson;
        if (ext is ".csv" or ".tsv")
        {
            if (ext == ".tsv") head = string.Join("\n", head.Split('\n').Select(l => string.Join(",", l.TrimEnd('\r').Split('\t'))));
            var rows = Csv.Parse(head);
            if (rows.Count == 0) return SourceKind.Unknown;
            var h = rows[0].Select(x => x.Trim().TrimStart('﻿').ToLowerInvariant()).ToList();
            int nat = h.Count(Native.Contains), sc = h.Count(ScannerOnly.Contains);
            if (nat >= 1 && sc < 2 && ext != ".tsv") return SourceKind.ScriptixCsv;
            return h.Count >= 2 ? SourceKind.ScannerCsv : SourceKind.Unknown;
        }
        return SourceKind.Unknown;
    }

    public static SourceKind DetectPdf(IReadOnlyList<PdfLine> lines) =>
        CisPdfImporter.LooksLikeCis(lines) ? SourceKind.CisPdf
        : ComplianceImporter.LooksLikeReport(lines.Select(l => l.Text)) ? SourceKind.ComplianceReport
        : SourceKind.OtherPdf;

    /// <summary>Plain words for the "how should I read this" question.</summary>
    public static string Describe(SourceKind k) => k switch
    {
        SourceKind.OtherPdf => "a PDF that is not a CIS Benchmark (for example a STIG or a vendor hardening guide)",
        SourceKind.ComplianceReport => "a compliance scan report (for example a Tenable Nessus or Security Center CIS audit)",
        SourceKind.Nessus => "a Nessus scan (.nessus)",
        SourceKind.Lynis => "a Lynis report (report.dat)",
        SourceKind.ScannerCsv => "a table exported from a scanner",
        _ => "a file ScriptIX does not recognise",
    };
}

/// <summary>
/// Reads other scanners' and other documents' findings as rules to review. A finding tells what is wrong,
/// not how to fix it on this server, so no fix command is ever invented: every rule stays "Needs review"
/// and nothing is ticked.
/// </summary>
public static class ScannerImporters
{
    public const string Reason = "Imported from a file that is not a CIS Benchmark: read the finding and write or confirm the fix yourself.";

    static RuleItem Make(string id, string title, Severity sev, string notes, string chapter = "")
    {
        var r = new RuleItem { Id = id, Title = title, Severity = sev, Notes = notes, Chapter = chapter, Target = OsTarget.Any, Mode = CompareMode.ExitCode, Expected = "0", ReviewReason = Reason };
        return r;
    }

    // the same text always gets the same number (string.GetHashCode changes from run to run)
    static string StableHash(string s)
    {
        uint h = 2166136261;
        foreach (var c in s) h = (h ^ (uint)c) * 16777619u;
        return (h % 100000).ToString();
    }

    static string Cut(string s, int max) { s = (s ?? "").Trim(); return s.Length > max ? s[..max] + "..." : s; }

    public static Severity Sev(string text)
    {
        var s = (text ?? "").Trim().ToLowerInvariant();
        if (s is "critical" or "high" or "severe" or "4" or "3" or "cat i" or "cat 1" or "cat1" or "i") return Severity.High;
        if (s is "medium" or "moderate" or "2" or "cat ii" or "cat 2" or "cat2" or "ii") return Severity.Medium;
        if (s is "low" or "info" or "informational" or "none" or "0" or "1" or "cat iii" or "cat 3" or "cat3" or "iii") return Severity.Low;
        if (double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d))
            return d >= 7 ? Severity.High : d >= 4 ? Severity.Medium : Severity.Low;
        return Severity.Medium;
    }

    // compliance results next to ordinary findings: added unless a finding has the same id
    static void Merge(ImportReport rep, List<ComplianceFinding> findings, string source, string what, IEnumerable<string> osHints)
    {
        ImportReport c;
        try { c = ComplianceImporter.ToReport(findings, source, what, ComplianceImporter.DetectOs(osHints.Concat(findings.Take(50).Select(f => f.Name))), fromPdf: false); }
        catch (FormatException ex) when (rep.Rules.Count > 0) { rep.Notes.Add(ex.Message); return; }
        var ids = rep.Rules.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var r in c.Rules) if (ids.Add(r.Id)) rep.Rules.Add(r);
        rep.Notes.AddRange(c.Notes);
        rep.Problems.AddRange(c.Problems);
    }

    static ImportReport Finish(ImportReport rep, string what)
    {
        if (rep.Rules.Count == 0) throw new FormatException($"No findings were found in this {what}.");
        rep.Notes.Insert(0, $"{what} read as findings (not a CIS Benchmark): {rep.Rules.Count} rule(s), all marked Needs review.");
        rep.Notes.Add("A scanner says what is wrong, not the command that fixes it on your server. No fix was invented: add your own fix to a rule to use it.");
        return rep;
    }

    // ---------------------------------------------------------------- Nessus
    public static ImportReport FromNessus(Stream stream, string source, CancellationToken ct = default)
    {
        var rep = new ImportReport { Source = source };
        var byId = new Dictionary<string, RuleItem>(StringComparer.Ordinal);
        var hosts = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        int info = 0;
        var compliance = new List<ComplianceFinding>();
        var audits = new List<string>();
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true };
        using var xr = XmlReader.Create(stream, settings);
        string host = "";
        try
        {
            while (!xr.EOF)
            {
                ct.ThrowIfCancellationRequested();
                if (xr.NodeType == XmlNodeType.Element && xr.LocalName == "ReportHost") { host = xr.GetAttribute("name") ?? ""; xr.Read(); continue; }
                if (xr.NodeType != XmlNodeType.Element || xr.LocalName != "ReportItem") { xr.Read(); continue; }
                var el = (XElement)XNode.ReadFrom(xr);
                string Child(string name) => el.Elements().FirstOrDefault(x => x.Name.LocalName == name)?.Value.Trim() ?? "";
                var plugin = el.Attribute("pluginID")?.Value ?? "";
                var name = el.Attribute("pluginName")?.Value ?? "";
                var sevNum = el.Attribute("severity")?.Value ?? "0";
                var result = Child("compliance-result");
                string id, title, notes;
                Severity sev;
                if (result.Length > 0)
                {
                    // a compliance (audit) result: read with its audit command and expected pattern
                    var f = new ComplianceFinding
                    {
                        Name = Child("compliance-check-name") is { Length: > 0 } cn ? cn : name, Result = result.ToUpperInvariant(), Host = host,
                        Severity = Child("risk_factor").Length > 0 ? Child("risk_factor") : sevNum,
                    };
                    f.Info.AddRange(ComplianceImporter.FromText(Child("compliance-info")));
                    f.Actual.AddRange(ComplianceImporter.FromText(Child("compliance-actual-value")));
                    f.Policy.AddRange(ComplianceImporter.FromText(Child("compliance-policy-value")));
                    f.Solution.AddRange(ComplianceImporter.FromText(Child("compliance-solution")));
                    f.SeeAlso.AddRange(ComplianceImporter.FromText(Child("compliance-see-also")));
                    compliance.Add(f);
                    if (Child("compliance-audit-file") is { Length: > 0 } af) audits.Add(af);
                    if (Child("compliance-benchmark-name") is { Length: > 0 } bn) audits.Add(bn + " Benchmark");
                    continue;
                }
                else
                {
                    if (sevNum == "0") { info++; continue; }
                    id = plugin; title = name; sev = Sev(sevNum);
                    notes = $"{Cut(Child("synopsis"), 300)}\n\n{Cut(Child("description"), 900)}\n\nSolution: {Cut(Child("solution"), 700)}" +
                            (Child("cve").Length > 0 ? $"\n\nCVE: {Cut(Child("cve"), 200)}" : "");
                }
                if (id.Length == 0 || title.Length == 0) continue;
                if (!byId.TryGetValue(id, out var rule)) { byId[id] = rule = Make(id, title, sev, notes, el.Attribute("pluginFamily")?.Value ?? ""); rep.Rules.Add(rule); }
                if (!hosts.TryGetValue(id, out var set)) hosts[id] = set = new HashSet<string>(StringComparer.Ordinal);
                if (host.Length > 0) set.Add(host);
            }
        }
        catch (XmlException ex) { throw new FormatException("The Nessus file could not be read: " + ex.Message, ex); }
        foreach (var r in rep.Rules)
            if (hosts.TryGetValue(r.Id, out var set) && set.Count > 0)
                r.Notes += $"\n\nSeen on {set.Count} host(s): {string.Join(", ", set.Take(5))}{(set.Count > 5 ? ", ..." : "")}";
        if (info > 0) rep.Notes.Add($"{info} informational item(s) were skipped.");
        if (compliance.Count > 0) Merge(rep, compliance, source, "Nessus compliance scan", audits);
        return Finish(rep, "Nessus file");
    }

    // ---------------------------------------------------------------- Lynis
    public static ImportReport FromLynis(string text, string source)
    {
        var rep = new ImportReport { Source = source };
        var target = OsTarget.Any;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("os=", StringComparison.Ordinal) && line.Contains("Linux", StringComparison.OrdinalIgnoreCase)) target = OsTarget.Linux;
            bool warn = line.StartsWith("warning[]=", StringComparison.Ordinal);
            if (!warn && !line.StartsWith("suggestion[]=", StringComparison.Ordinal)) continue;
            var f = line[(line.IndexOf('=') + 1)..].Split('|');
            var id = f[0].Trim();
            if (id.Length == 0) continue;
            string F(int i) => i < f.Length && f[i].Trim() is { Length: > 0 } v && v != "-" ? v : "";
            var title = F(1).Length > 0 ? F(1) : id;
            var r = Make(id, title, warn ? Severity.High : Severity.Low,
                (warn ? "Lynis warning" : "Lynis suggestion") + (F(2).Length > 0 ? $"\n\nDetails: {Cut(F(2), 500)}" : "") + (F(3).Length > 0 ? $"\n\nSolution: {Cut(F(3), 500)}" : ""));
            r.Target = target;
            rep.Rules.Add(r);
        }
        return Finish(rep, "Lynis report");
    }

    // ---------------------------------------------------------------- any scanner table
    static readonly string[] IdNames = { "plugin id", "pluginid", "plugin", "qid", "nvt oid", "oid", "vuln id", "stig id", "rule id", "check id", "control id", "finding id", "benchmark id", "id", "number", "cis id" };
    static readonly string[] TitleNames = { "plugin name", "rule title", "title", "name", "vulnerability", "check", "control", "finding", "rule", "synopsis", "description" };
    static readonly string[] SevNames = { "severity", "risk", "risk factor", "cvss", "cvss score", "priority", "criticality" };
    static readonly string[] FixNames = { "solution", "fix", "fix text", "remediation", "recommendation", "how to fix", "mitigation" };
    static readonly string[] DescNames = { "description", "synopsis", "details", "check text", "rationale", "discussion", "plugin output" };
    static readonly string[] StatusNames = { "status", "result", "compliance", "state", "compliance status", "finding status" };
    static readonly string[] HostNames = { "host", "ip", "ip address", "hostname", "asset", "server" };
    static readonly string[] ChapterNames = { "plugin family", "family", "category", "section", "group", "chapter" };
    static readonly HashSet<string> Passing = new(StringComparer.OrdinalIgnoreCase)
    {
        "pass", "passed", "compliant", "ok", "success", "not a finding", "notafinding", "closed", "fixed", "resolved", "not applicable", "na", "n/a", "not_applicable"
    };

    public static ImportReport FromScannerCsv(string text, string source)
    {
        var delimiter = text.Split('\n').FirstOrDefault() is { } first && first.Count(c => c == '\t') > first.Count(c => c == ',') ? '\t' : ',';
        if (delimiter == '\t') text = ToCsv(text);
        var rows = Csv.Parse(text);
        if (rows.Count < 2) throw new FormatException("The table has no data rows.");
        var h = rows[0].Select(x => x.Trim().TrimStart('﻿').ToLowerInvariant()).ToList();
        int Col(string[] names, int skip = -1) { foreach (var n in names) { int i = h.IndexOf(n); if (i >= 0 && i != skip) return i; } return -1; }
        var cId = Col(IdNames);
        var cTitle = Col(TitleNames, cId);
        var cSev = Col(SevNames);
        var cFix = Col(FixNames);
        var cDesc = Col(DescNames, cTitle);
        var cStat = Col(StatusNames);
        var cHost = Col(HostNames);
        var cChap = Col(ChapterNames);
        if (cId < 0 && cTitle < 0) throw new FormatException("No id or title column was found in this table. Expected names like Plugin ID, Name, Rule ID, Title, Severity, Solution.");

        static string Get(string[] r, int i) => i >= 0 && i < r.Length ? r[i].Trim() : "";
        var rep = new ImportReport { Source = source };
        // a compliance export keeps the audit (check name, policy value, actual value) in one cell per row
        var used = new HashSet<int>();
        var compliance = new List<ComplianceFinding>();
        for (int c = 0; c < h.Count; c++)
        {
            if (!rows.Skip(1).Take(200).Any(r => c < r.Length && r[c].Contains("Policy Value", StringComparison.OrdinalIgnoreCase) && ComplianceImporter.LooksLikeReport(ComplianceImporter.FromText(r[c] + "\n" + r[c]).Select(l => l.Text))))
                continue;
            for (int k = 1; k < rows.Count; k++)
            {
                if (c >= rows[k].Length) continue;
                var found = ComplianceImporter.ParseLines(ComplianceImporter.FromText(rows[k][c]), Get(rows[k], cHost), cSev >= 0 ? Get(rows[k], cSev) : "");
                if (found.Count == 0) continue;
                compliance.AddRange(found);
                used.Add(k);
            }
            break;
        }
        var byKey = new Dictionary<string, RuleItem>(StringComparer.Ordinal);
        var hosts = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        int skippedPassing = 0, n = 0;
        foreach (var r in rows.Skip(1))
        {
            n++;
            if (used.Contains(n)) continue;
            if (r.All(x => x.Trim().Length == 0)) continue;
            if (cStat >= 0 && Passing.Contains(Get(r, cStat))) { skippedPassing++; continue; }
            var id = Get(r, cId);
            var title = Get(r, cTitle);
            if (id.Length == 0 && title.Length == 0) { rep.Problems.Add($"row {n + 1}: no id or title"); continue; }
            if (title.Length == 0) title = id;
            if (id.Length == 0) id = "S-" + n.ToString("0000");
            var key = id + "\u0001" + title;
            if (!byKey.TryGetValue(key, out var rule))
            {
                var notes = new StringBuilder("Scanner finding");
                if (Get(r, cStat).Length > 0) notes.Append(" (").Append(Get(r, cStat)).Append(')');
                if (Get(r, cDesc).Length > 0) notes.Append("\n\n").Append(Cut(Get(r, cDesc), 900));
                if (Get(r, cFix).Length > 0) notes.Append("\n\nSolution: ").Append(Cut(Get(r, cFix), 700));
                byKey[key] = rule = Make(id, title, cSev >= 0 ? Sev(Get(r, cSev)) : Severity.Medium, notes.ToString(), Get(r, cChap));
                rep.Rules.Add(rule);
            }
            if (cHost >= 0 && Get(r, cHost).Length > 0)
            {
                if (!hosts.TryGetValue(key, out var set)) hosts[key] = set = new HashSet<string>(StringComparer.Ordinal);
                set.Add(Get(r, cHost));
            }
        }
        foreach (var kv in hosts)
            byKey[kv.Key].Notes += $"\n\nSeen on {kv.Value.Count} host(s): {string.Join(", ", kv.Value.Take(5))}{(kv.Value.Count > 5 ? ", ..." : "")}";
        if (skippedPassing > 0) rep.Notes.Add($"{skippedPassing} row(s) that passed were skipped.");
        if (compliance.Count > 0) Merge(rep, compliance, source, "compliance scan export", rows.Skip(1).Take(50).SelectMany(r => r));
        // two rules with the same id would collide in the rule list
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var r in rep.Rules)
            if (seen.TryGetValue(r.Id, out var c)) { seen[r.Id] = c + 1; r.Id = $"{r.Id}_{c + 1}"; } else seen[r.Id] = 1;
        return Finish(rep, "scanner table");
    }

    static string ToCsv(string tsv)
    {
        var sb = new StringBuilder();
        foreach (var line in tsv.Replace("\r", "").Split('\n'))
            sb.Append(string.Join(",", line.Split('\t').Select(c => "\"" + c.Replace("\"", "\"\"") + "\""))).Append('\n');
        return sb.ToString();
    }

    // ---------------------------------------------------------------- STIGs and other hardening guides (PDF)
    static readonly string[] Keys =
    {
        "Vuln ID", "Group ID", "STIG ID", "Rule ID", "Severity", "Rule Title", "Group Title", "Discussion", "Check Text", "Fix Text",
        "Description", "Solution", "Remediation", "Audit", "Rationale", "Impact", "Check", "Fix"
    };
    static readonly Regex NumberedHeading = new(@"^(\d{1,2}(?:\.\d{1,3}){1,5})\.?\s+(\S.{3,120})$", RegexOptions.Compiled);

    public static ImportReport FromOtherPdf(IReadOnlyList<PdfLine> lines, string source, CancellationToken ct = default)
    {
        string? Key(PdfLine l, out string rest)
        {
            rest = "";
            if (l.Code) return null;
            foreach (var k in Keys)
            {
                if (l.Text.Equals(k, StringComparison.OrdinalIgnoreCase) || l.Text.Equals(k + ":", StringComparison.OrdinalIgnoreCase)) return k;
                if (l.Text.StartsWith(k + ":", StringComparison.OrdinalIgnoreCase)) { rest = l.Text[(k.Length + 1)..].Trim(); return k; }
            }
            return null;
        }
        bool stig = lines.Count(l => Key(l, out _) is "Vuln ID" or "Group ID") >= 3;
        var recs = new List<(string Id, string Title, Dictionary<string, List<PdfLine>> Sec)>();
        Dictionary<string, List<PdfLine>>? cur = null;
        string? sec = null;
        string num = "", head = "";
        foreach (var ln in lines)
        {
            ct.ThrowIfCancellationRequested();
            var k = Key(ln, out var rest);
            bool start = stig ? k is "Vuln ID" or "Group ID"
                              : !ln.Code && !ln.Text.Contains("....", StringComparison.Ordinal) && NumberedHeading.IsMatch(ln.Text) && k == null;
            if (start)
            {
                cur = new Dictionary<string, List<PdfLine>>(StringComparer.OrdinalIgnoreCase);
                if (stig) { recs.Add(("", "", cur)); }
                else
                {
                    var m = NumberedHeading.Match(ln.Text);
                    num = m.Groups[1].Value; head = m.Groups[2].Value;
                    recs.Add((num, head, cur));
                }
                sec = null;
            }
            if (cur == null) continue;
            if (k != null)
            {
                sec = k;
                if (!cur.ContainsKey(k)) cur[k] = new List<PdfLine>();
                if (rest.Length > 0) cur[k].Add(ln with { Text = rest });
                continue;
            }
            if (start) continue;
            if (sec != null) cur[sec].Add(ln);
        }

        var rep = new ImportReport { Source = source };
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string Text(Dictionary<string, List<PdfLine>> d, params string[] ks) =>
            string.Join(" ", ks.Where(d.ContainsKey).SelectMany(x => d[x]).Where(x => !x.Code).Select(x => x.Text));
        List<PdfLine> Lines(Dictionary<string, List<PdfLine>> d, params string[] ks) => ks.Where(d.ContainsKey).SelectMany(x => d[x]).ToList();
        int wrapped = 0;
        foreach (var (id0, title0, d) in recs)
        {
            var id = id0; var title = title0;
            if (stig)
            {
                id = Text(d, "STIG ID"); if (id.Length == 0) id = Text(d, "Vuln ID", "Group ID", "Rule ID");
                title = Text(d, "Rule Title"); if (title.Length == 0) title = Text(d, "Group Title");
            }
            id = id.Split(' ')[0].Trim();
            if (id.Length == 0 || title.Length == 0 || !seen.Add(id)) continue;
            var sevText = Text(d, "Severity");
            var notes = new StringBuilder(stig ? "STIG / vendor guide" : "Hardening guide");
            void Add(string label, int max, params string[] ks) { var t = Text(d, ks); if (t.Length > 0) notes.Append("\n\n").Append(label).Append(": ").Append(Cut(t, max)); }
            Add("Description", 700, "Discussion", "Description", "Rationale");
            Add("Impact", 400, "Impact");
            Add("Check", 900, "Check Text", "Check", "Audit");
            Add("Fix", 900, "Fix Text", "Fix", "Remediation", "Solution");
            var rule = Make(id, title, sev: Sev(sevText.Length > 0 ? sevText : "medium"), notes.ToString());
            rule.Remediation = CisPdfImporter.PromptCommands(Lines(d, "Fix Text", "Fix", "Remediation", "Solution"), lines, out var w1);
            rule.Command = CisPdfImporter.PromptCommands(Lines(d, "Check Text", "Check", "Audit"), lines, out var w2);
            if (w1 || w2) wrapped++;
            rule.CheckShell = "sh";
            rep.Rules.Add(rule);
        }
        if (wrapped > 0) rep.Notes.Add($"{wrapped} rule(s) have a command that wrapped over lines in the PDF: check where the lines were joined.");
        rep.Notes.Add(stig ? "Read as a STIG-style document (Vuln ID, Rule Title, Check Text, Fix Text)." : "Read by its numbered headings (1.2.3 Title) and the labels under them.");
        return Finish(rep, "document");
    }
}
