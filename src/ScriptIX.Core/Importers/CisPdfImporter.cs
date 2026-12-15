using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace ScriptIX;

/// <summary>One line of text from a PDF page. Code = printed in a monospace font (CIS command boxes).</summary>
public sealed record PdfLine(string Text, bool Code, int Page, double Left = 0, double Right = 0, double Size = 0, bool Bold = false);

/// <summary>
/// Imports CIS Benchmark PDFs (Experimental). CIS PDFs share one layout per recommendation:
/// "1.2.3 Title (Automated|Manual)", Profile Applicability, Description, Rationale, Audit, Remediation...
/// Commands are the monospace lines. Nothing is invented: a remediation without a command line
/// stays empty (Needs review), and "Manual" recommendations always need review.
/// The benchmark file is the user's own copy; nothing from it is shipped with ScriptIX.
/// </summary>
public static class CisPdfImporter
{
    public const long MaxPdf = 200L * 1024 * 1024;

    public static ImportReport Load(Stream stream, string source, CancellationToken ct = default) =>
        Parse(ReadText(stream, ct), source, ct);

    /// <summary>Reads the text lines of a PDF once, so the file can be recognised first and imported after.</summary>
    public static List<PdfLine> ReadText(Stream stream, CancellationToken ct = default)
    {
        List<PdfLine> lines;
        try
        {
            lines = ReadLines(stream, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (UglyToad.PdfPig.Exceptions.PdfDocumentEncryptedException ex)
        {
            throw new FormatException("This PDF is protected with a password. Open it in a PDF reader with the password and print it to a new PDF (Microsoft Print to PDF), then open that copy.", ex);
        }
        catch (Exception ex) when (ex is not FormatException)
        {
            throw new FormatException("This PDF could not be read (damaged, encrypted or not a PDF). " + ex.Message, ex);
        }
        if (lines.Count == 0)
            throw new FormatException("No text was found in this PDF. It may be a scanned image; ScriptIX needs a text PDF.");
        return lines;
    }

    /// <summary>True when the lines have the CIS layout: several numbered recommendations that carry "(Automated)" or "(Manual)" and a Profile Applicability line.</summary>
    public static bool LooksLikeCis(IReadOnlyList<PdfLine> lines)
    {
        int n = 0;
        for (int i = 0; i < lines.Count && n < 3; i++)
            if (!lines[i].Code && HeadingStart.IsMatch(lines[i].Text) && TryHeading(lines, i, out _, out _)) n++;
        return n >= 3;
    }

    // ---------------------------------------------------------------- PDF -> lines
    // font names that say "fixed pitch"; "ArialUnicodeMS" holds "code" and "Monotype Corsiva" holds "mono", so those are excluded
    static readonly Regex Mono = new(@"courier|mono(?!type)|consol|menlo|monaco|typewriter|fixedsys|lettergothic|(?<!uni)code", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // one extracted line with where it stood on the page, before the running headers and footers are taken out
    sealed record Raw(PdfLine Line, double Y, double PageHeight);

    // a line's letters, kept until every font of the document has been measured
    sealed record Cluster(List<Letter> Letters, int Page, double Y, double Extent, double Along0);

    /// <summary>Visible single-character glyph widths (relative to the font size) of one font, to tell fixed from proportional pitch.</summary>
    sealed class FontStat
    {
        public readonly List<double> Widths = new();
        public readonly HashSet<char> Letters = new();
        public bool? Fixed;
    }

    static string FontKey(Letter l)
    {
        var n = l.FontName ?? "";
        int plus = n.IndexOf('+');
        return plus is > 0 and <= 7 ? n[(plus + 1)..] : n;   // "ABCDEE+Calibri" is a subset of Calibri
    }

    static List<PdfLine> ReadLines(Stream stream, CancellationToken ct)
    {
        var clusters = new List<Cluster>();
        var fonts = new Dictionary<string, FontStat>(StringComparer.Ordinal);
        int pages = 0;
        using var doc = PdfDocument.Open(stream, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });
        foreach (var page in doc.GetPages())
        {
            ct.ThrowIfCancellationRequested();
            pages++;
            var all = page.Letters.Where(l => l.Value.Length > 0).ToList();
            if (all.Count == 0) continue;
            // the page's reading direction is the one most letters have; diagonal watermarks and side notes are left out
            var dominant = all.GroupBy(l => l.TextOrientation).OrderByDescending(g => g.Count()).First().Key;
            var letters = all.Where(l => l.TextOrientation == dominant).ToList();
            var dir = Direction(letters);
            double Along(Letter l) => l.StartBaseLine.X * dir.X + l.StartBaseLine.Y * dir.Y;
            double Across(Letter l) => l.StartBaseLine.Y * dir.X - l.StartBaseLine.X * dir.Y;   // larger = earlier line
            // the across-coordinates of the page corners: where the last line ends (origin) and how far the first one is
            var corners = new[] { (0.0, 0.0), (page.Width, 0.0), (0.0, page.Height), (page.Width, page.Height) }
                .Select(p => p.Item2 * dir.X - p.Item1 * dir.Y).ToList();
            double origin = corners.Min(), extent = Math.Max(1, corners.Max() - origin);

            foreach (var l in letters)
            {
                if (l.Value.Length != 1 || char.IsWhiteSpace(l.Value[0]) || l.Width <= 0 || l.PointSize <= 0) continue;
                var key = FontKey(l);
                if (!fonts.TryGetValue(key, out var fs)) fonts[key] = fs = new FontStat();
                if (fs.Widths.Count < 4000) fs.Widths.Add(l.Width / l.PointSize);
                if (char.IsLetter(l.Value[0])) fs.Letters.Add(char.ToLowerInvariant(l.Value[0]));
            }

            // group into lines by baseline (first line of the page first)
            var lines = new List<List<Letter>>();
            foreach (var l in letters.OrderByDescending(l => Math.Round(Across(l), 1)).ThenBy(Along))
            {
                var c = lines.Count > 0 && Math.Abs(Across(lines[^1][0]) - Across(l)) < 2.0 ? lines[^1] : null;
                if (c == null) lines.Add(c = new List<Letter>());
                c.Add(l);
            }
            foreach (var c in lines)
            {
                double y = Across(c[0]) - origin;
                if (y > extent * 0.975 || y < extent * 0.02) continue;   // the very edge of the page: never content
                var ordered = Dedupe(c.OrderBy(Along).ToList(), Along);
                clusters.Add(new Cluster(ordered, page.Number, y, extent, Along(ordered[0])));
            }
        }
        foreach (var f in fonts.Values) f.Fixed = MeasuredFixed(f);

        var raw = new List<Raw>();
        int garbled = 0, total = 0;
        foreach (var cl in clusters)
        {
            var ordered = cl.Letters;
            var shown = ordered.Where(l => !string.IsNullOrWhiteSpace(l.Value)).ToList();
            int visible = shown.Count;
            if (visible == 0) continue;
            total++;
            int mono = shown.Count(l => fonts.TryGetValue(FontKey(l), out var f) && f.Fixed is bool fx ? fx : Mono.IsMatch(FontKey(l)));
            // a font with too few glyphs to measure still gives itself away when every glyph of the line is equally wide
            bool code = mono * 2 > visible || (FixedPitch(shown) && shown.All(l => !fonts.TryGetValue(FontKey(l), out var f) || f.Fixed != false));
            var text = Join(ordered, code);
            if (text.Trim().Length == 0) continue;
            if (Garbled(text)) { garbled++; continue; }
            var size = shown.Average(l => l.PointSize);
            var bold = shown.Count(l => (l.FontName ?? "").Contains("Bold", StringComparison.OrdinalIgnoreCase)) * 2 > visible;
            var left = cl.Along0;
            var right = shown.Max(l => l.EndBaseLine.X);
            var line = new PdfLine(code ? text.TrimEnd() : Regex.Replace(text, @"\s+", " ").Trim(), code, cl.Page, left, right, size, bold);
            raw.Add(new Raw(line, cl.Y, cl.Extent));
        }
        if (total > 20 && garbled * 10 > total * 3)
            throw new FormatException($"The text of this PDF cannot be decoded ({garbled} of {total} lines are unreadable): its fonts do not say which letters they draw. " +
                                      "Open it in a PDF reader and print it to a new PDF (Microsoft Print to PDF), or export it again from the original document.");

        // running headers and footers: the outermost lines of a page (the first two or the last two), with the same
        // text (numbers aside) at the same height on many pages. A body line that happens to sit near the edge of a page,
        // such as "Remediation:", is neither outermost on every page nor always at the same height, so it stays.
        var rank = new Dictionary<Raw, (int FromTop, int FromBottom)>(ReferenceEqualityComparer.Instance);
        foreach (var pg in raw.GroupBy(r => r.Line.Page))
        {
            var ys = pg.Select(r => Math.Round(r.Y, 1)).Distinct().OrderByDescending(v => v).ToList();
            foreach (var r in pg)
            {
                int i = ys.IndexOf(Math.Round(r.Y, 1));
                rank[r] = (i, ys.Count - 1 - i);
            }
        }
        bool Edge(Raw r) => rank[r] is var k && (k.FromTop <= 1 || k.FromBottom <= 1) && r.Y / r.PageHeight is <= 0.12 or >= 0.88;
        string Key(Raw r) => Regex.Replace(r.Line.Text, @"\s+|\d+", "") + "@" + Math.Round(r.Y / 4);
        int need = Math.Max(3, (int)(pages * 0.3));
        var repeated = raw.Where(Edge).GroupBy(Key).Where(g => g.Select(r => r.Line.Page).Distinct().Count() >= need)
            .Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var result = new List<PdfLine>(raw.Count);
        foreach (var r in raw)
        {
            if (Edge(r))
            {
                if (repeated.Contains(Key(r))) continue;
                if (Regex.IsMatch(r.Line.Text.Trim(), @"^(Page\s+)?\d{1,4}(\s*(/|of)\s*\d{1,4})?$", RegexOptions.IgnoreCase)) continue;   // a bare page number
            }
            result.Add(r.Line);
        }
        return result;
    }

    // the reading direction of a page: the average baseline direction of its letters (1,0 for ordinary text)
    static (double X, double Y) Direction(List<Letter> letters)
    {
        double dx = 0, dy = 0;
        foreach (var l in letters)
        {
            double x = l.EndBaseLine.X - l.StartBaseLine.X, y = l.EndBaseLine.Y - l.StartBaseLine.Y, n = Math.Sqrt(x * x + y * y);
            if (n > 0.01) { dx += x / n; dy += y / n; }
        }
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1e-6) return (1, 0);
        dx /= len; dy /= len;
        // snap to the axes: rounding noise must not tilt the lines
        if (Math.Abs(dx) > 0.98) return (Math.Sign(dx), 0);
        if (Math.Abs(dy) > 0.98) return (0, Math.Sign(dy));
        return (dx, dy);
    }

    // "fake bold" draws every glyph two or three times at almost the same place: keep one
    static List<Letter> Dedupe(List<Letter> ordered, Func<Letter, double> along)
    {
        var keep = new List<Letter>(ordered.Count);
        foreach (var l in ordered)
        {
            bool dup = false;
            for (int k = keep.Count - 1; k >= 0 && k >= keep.Count - 3; k--)
                if (keep[k].Value == l.Value && Math.Abs(along(keep[k]) - along(l)) < Math.Max(0.6, l.PointSize * 0.08) &&
                    Math.Abs(keep[k].StartBaseLine.Y - l.StartBaseLine.Y) < 1.0 && !string.IsNullOrWhiteSpace(l.Value)) { dup = true; break; }
            if (!dup) keep.Add(l);
        }
        return keep;
    }

    // fixed pitch measured over the whole document: every visible glyph of the font has the same advance
    static bool? MeasuredFixed(FontStat f)
    {
        if (f.Widths.Count < 20 || f.Letters.Count < 6) return null;   // too little text to tell
        var sorted = f.Widths.OrderBy(x => x).ToList();
        // ignore the outer 2 % (a stray glyph from another encoding)
        double lo = sorted[(int)(sorted.Count * 0.02)], hi = sorted[(int)(sorted.Count * 0.98) - 1 < 0 ? 0 : (int)(sorted.Count * 0.98) - 1];
        return hi > 0 && (hi - lo) / hi < 0.03;
    }

    // text whose font has no character map comes out as control or private-use characters
    internal static bool Garbled(string text)
    {
        int bad = 0, n = 0;
        foreach (var ch in text)
        {
            if (ch == ' ') continue;
            n++;
            if (ch == '\uFFFD' || (ch < ' ' && ch != '\t') || (ch >= '\uE000' && ch <= '\uF8FF') || char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.OtherNotAssigned) bad++;
        }
        return n >= 3 && bad * 2 > n;
    }

    // all visible glyphs of the line have the same advance: a fixed-pitch (monospace) font
    static bool FixedPitch(List<Letter> shown)
    {
        if (shown.Count < 8 || shown.Select(l => l.Value).Distinct().Count() < 4) return false;
        var w = shown.Where(l => l.Value.Length == 1).Select(l => l.Width).Where(x => x > 0).ToList();
        if (w.Count < 8) return false;
        var avg = w.Average();
        var dev = Math.Sqrt(w.Sum(x => (x - avg) * (x - avg)) / w.Count);
        return dev / avg < 0.02;
    }

    /// Rebuilds a line from letters: spaces come from explicit space glyphs or from gaps.
    /// In monospace lines the number of spaces follows the gap, so indentation and "a  b" survive.
    static string Join(List<Letter> ls, bool code)
    {
        var sb = new StringBuilder();
        double right = double.NaN, cw = 0;
        if (code)
        {
            var w = ls.Where(l => l.Value.Trim().Length > 0).Select(l => l.Width).Where(x => x > 0).ToList();
            cw = w.Count > 0 ? w.Average() : 0;
        }
        foreach (var l in ls)
        {
            if (l.Value == " " || l.Value == "\u00A0") { sb.Append(' '); right = l.EndBaseLine.X; continue; }
            if (!double.IsNaN(right))
            {
                double gap = l.StartBaseLine.X - right;
                double unit = code && cw > 0 ? cw : Math.Max(l.PointSize * 0.25, 1);
                if (gap > unit * 0.6 && (sb.Length == 0 || sb[^1] != ' '))
                    sb.Append(' ', code && cw > 0 ? Math.Max(1, (int)Math.Round(gap / cw)) : 1);
            }
            sb.Append(Normalize(l.Value));
            right = l.EndBaseLine.X;
        }
        return sb.ToString();
    }

    // PDF typography that would break a shell command
    static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
            switch (ch)
            {
                case '\u2018': case '\u2019': case '\u201B': case '\u2032': sb.Append('\''); break;
                case '\u201C': case '\u201D': case '\u201F': case '\u2033': sb.Append('"'); break;
                case '\u2010': case '\u2011': case '\u2012': case '\u2013': case '\u2014': case '\u2212': sb.Append('-'); break;
                case '\u00A0': case '\u2002': case '\u2003': case '\u2009': case '\u202F': sb.Append(' '); break;
                case '\u00AD': case '\u200B': case '\u200C': case '\u200D': case '\uFEFF': break;   // soft hyphen, zero-width
                case '\uFB00': sb.Append("ff"); break;
                case '\uFB01': sb.Append("fi"); break;
                case '\uFB02': sb.Append("fl"); break;
                case '\uFB03': sb.Append("ffi"); break;
                case '\uFB04': sb.Append("ffl"); break;
                case '\u2026': sb.Append("..."); break;
                default: sb.Append(ch); break;
            }
        return sb.ToString();
    }

    // ---------------------------------------------------------------- lines -> rules
    static readonly Regex Heading = new(@"^(\d{1,2}(?:\.\d{1,3}){1,6})\s+(.+?)\s*\((Automated|Manual|Scored|Not Scored)\)\s*$", RegexOptions.Compiled);
    static readonly Regex HeadingStart = new(@"^(\d{1,2}(?:\.\d{1,3}){1,6})\s+\S", RegexOptions.Compiled);
    static readonly string[] Labels =
    {
        "Profile Applicability:", "Description:", "Rationale:", "Impact:", "Audit:", "Remediation:",
        "Default Value:", "References:", "Additional Information:", "CIS Controls:", "MITRE ATT&CK Mappings:", "Note:",
        "Audit Procedure:", "Remediation Procedure:"
    };

    // other names the same section goes by
    static readonly Dictionary<string, string> Alias = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Audit Procedure"] = "Audit", ["Remediation Procedure"] = "Remediation", ["Fix"] = "Remediation",
    };
    static readonly Regex ChapterLine = new(@"^(\d{1,2}(?:\.\d{1,3}){0,4})\s+([A-Z][^()]{2,90}?)\s*$", RegexOptions.Compiled);

    sealed class Rec
    {
        public string Number = "", Title = "", Kind = "";
        public readonly List<string> Profiles = new();
        public readonly Dictionary<string, List<PdfLine>> Sections = new();
    }

    /// <summary>Turns extracted lines into rules. Public so it can be checked without a PDF.</summary>
    public static ImportReport Parse(IReadOnlyList<PdfLine> lines, string source, CancellationToken ct = default)
    {
        var target = DetectOs(lines);
        var recs = new List<Rec>();
        Rec? cur = null;
        string? section = null;
        var chapters = new Dictionary<string, string>(StringComparer.Ordinal);
        var codeMax = new Dictionary<int, double>();
        foreach (var l in lines)
            if (l.Code && l.Right > 0 && (!codeMax.TryGetValue(l.Page, out var m) || l.Right > m)) codeMax[l.Page] = l.Right;

        for (int i = 0; i < lines.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var ln = lines[i];
            if (!ln.Code && TryHeading(lines, i, out var rec, out var used))
            {
                recs.Add(cur = rec);
                section = null;
                i += used - 1;
                continue;
            }
            if (!ln.Code && !ln.Text.Contains("....", StringComparison.Ordinal) && ChapterLine.Match(ln.Text) is { Success: true } cm
                && !Labels.Any(x => ln.Text.StartsWith(x, StringComparison.OrdinalIgnoreCase))
                && !(i + 1 < lines.Count && lines[i + 1].Text.StartsWith("Profile Applicability", StringComparison.OrdinalIgnoreCase)))
            {
                // "1.1 Filesystem": a chapter title (table-of-contents lines have dot leaders and are skipped)
                if (!chapters.ContainsKey(cm.Groups[1].Value) && cm.Groups[1].Value.Split('.').Length <= 4) chapters[cm.Groups[1].Value] = cm.Groups[2].Value;
            }
            if (cur == null) continue;
            if (!ln.Code)
            {
                var label = Labels.FirstOrDefault(l => ln.Text.Equals(l, StringComparison.OrdinalIgnoreCase) ||
                                                       ln.Text.StartsWith(l + " ", StringComparison.OrdinalIgnoreCase) ||
                                                       ln.Text.Trim().Equals(l.TrimEnd(':'), StringComparison.OrdinalIgnoreCase));
                if (label != null)
                {
                    section = label.TrimEnd(':');
                    if (Alias.TryGetValue(section, out var canon)) section = canon;
                    var rest = ln.Text.Length > label.Length ? ln.Text[label.Length..].Trim() : "";
                    if (!cur.Sections.ContainsKey(section)) cur.Sections[section] = new List<PdfLine>();
                    if (rest.Length > 0) cur.Sections[section].Add(ln with { Text = rest });
                    continue;
                }
            }
            if (section == null) continue;
            if (section == "Profile Applicability" && !ln.Code)
            {
                var p = ln.Text.TrimStart('•', '•', '-', '*', ' ').Trim();
                if (p.StartsWith("Level", StringComparison.OrdinalIgnoreCase)) cur.Profiles.Add(p);
                continue;
            }
            cur.Sections[section].Add(ln);
        }

        // a PDF that prints commands in its body font: in Audit and Remediation, "# command" lines are still commands
        bool noCodeFont = !lines.Any(l => l.Code);
        if (noCodeFont)
            foreach (var r in recs)
                foreach (var key in new[] { "Audit", "Remediation" })
                    if (r.Sections.TryGetValue(key, out var sec))
                        for (int k = 0; k < sec.Count; k++)
                            if (PromptedCommand(sec[k].Text)) sec[k] = sec[k] with { Code = true };

        var rep = new ImportReport { Source = source, Scap = new XccdfDocument() };
        var doc = rep.Scap;
        doc.Title = lines.Take(40).FirstOrDefault(l => l.Text.Contains("Benchmark", StringComparison.OrdinalIgnoreCase))?.Text ?? Path.GetFileName(source);
        var profiles = new Dictionary<string, XccdfProfile>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int withCheck = 0, withFix = 0, manual = 0, wrapped = 0;

        foreach (var r in recs)
        {
            if (!seen.Add(r.Number)) { rep.Problems.Add($"{r.Number}: appears twice, the second one was skipped."); continue; }
            var audit = r.Sections.GetValueOrDefault("Audit") ?? new();
            var remed = r.Sections.GetValueOrDefault("Remediation") ?? new();
            if (audit.Count == 0 && remed.Count == 0)
            {
                rep.Problems.Add($"{r.Number} {Short(r.Title)}: no Audit or Remediation section found.");
                continue;
            }

            var check = Commands(audit, codeMax, true, out var checkScript, out var outputs, out var checkWrapped, out var mustBeEmpty, out var unprompted);
            var fix = Commands(remed, codeMax, false, out var fixScript, out _, out var fixWrapped, out _, out _);
            bool isManual = r.Kind is "Manual" or "Not Scored";
            var rule = new RuleItem
            {
                Id = r.Number,
                Title = r.Title,
                Target = target,
                Severity = Severity.Medium,
                Shell = target == OsTarget.Linux || BashShebang(audit) || BashShebang(remed) ? "bash" : "sh",
                CheckShell = BashShebang(audit) ? "bash" : "sh",
                Notes = NotesFor(r, audit, remed),
                Mode = CompareMode.ExitCode,
                Expected = "0",
                Chapter = ChapterOf(r.Number, chapters),
                Level = string.Join("; ", r.Profiles),
                Assessment = r.Kind is "Scored" ? "Automated" : r.Kind is "Not Scored" ? "Manual" : r.Kind,
            };
            if (check.Length > 0 && ChangesSystem(check))
            {
                // a check must only read; a command that would change the server is left in the notes for a person
                rep.Problems.Add($"{r.Number} {Short(r.Title)}: the Audit section holds a command that changes the system; it was not used as a check.");
                check = "";
            }
            if (check.Length > 0)
            {
                withCheck++;
                rule.Command = check;
                if (checkScript && check.Contains("** PASS **", StringComparison.Ordinal)) { rule.Mode = CompareMode.Contains; rule.Expected = "** PASS **"; }
                else if (unprompted && outputs.Count == 1 && !outputs[0].Contains('<'))
                { rule.Mode = CompareMode.Regex; rule.Expected = LooseLine(outputs[0]); }
                else if (!checkScript && outputs.Count > 0 && !outputs.Any(o => o.Contains('<')))
                { rule.Mode = CompareMode.Equals; rule.Expected = string.Join("\n", outputs); }
                else if (!checkScript && mustBeEmpty)
                {
                    // "should yield no output" means no result lines; an error such as "file does not exist" is not output here
                    rule.Command = "{ " + check + "\n} 2>/dev/null";
                    rule.Mode = CompareMode.Equals; rule.Expected = "";
                }
            }
            if (fix.Length > 0) { withFix++; rule.Remediation = fix; }
            if (noCodeFont && rule.Command.Length > 0 && rule.Mode == CompareMode.ExitCode && !isManual)
                rule.ReviewReason = "This PDF prints commands in its normal font, so their expected output could not be read: the check only looks at the exit code. Compare it with the PDF.";
            if (isManual) { manual++; rule.ReviewReason = "CIS marks this recommendation Manual: read it and adapt the fix before using it."; }
            else if (check.Length == 0 && fix.Length > 0)
                rule.ReviewReason = "No usable check was found in the PDF, so the fix would run without checking first. Add a check, or read the fix before using it.";
            else if (fixWrapped || checkWrapped)
            {
                wrapped++;
                rule.ReviewReason = "A long command was wrapped over several lines in the PDF and was joined again. Compare it with the PDF before using it.";
            }
            rule.InProfile = true;
            doc.Rules.Add(new XccdfRule { Id = r.Number, ShortId = r.Number, Title = r.Title });
            (doc.Prebuilt ??= new()).Add(rule);

            foreach (var p in r.Profiles)
            {
                if (!profiles.TryGetValue(p, out var prof)) profiles[p] = prof = new XccdfProfile { Id = p, Title = p };
                prof.Selected.Add(r.Number);
            }
        }

        if (doc.Prebuilt == null || doc.Prebuilt.Count == 0)
            throw new FormatException("No CIS recommendations were found in this PDF. ScriptIX expects the CIS Benchmark layout (\"1.2.3 Title (Automated)\", Audit:, Remediation:).");

        // "Level 2" builds on "Level 1": include its rules, like CIS does
        foreach (var p in profiles.Values)
        {
            var m = Regex.Match(p.Title, @"^Level\s*2\b(.*)$", RegexOptions.IgnoreCase);
            if (m.Success && profiles.TryGetValue("Level 1" + m.Groups[1].Value, out var l1)) p.Selected.UnionWith(l1.Selected);
        }
        doc.Profiles.AddRange(profiles.Values.OrderBy(p => p.Title, StringComparer.OrdinalIgnoreCase));

        rep.Rules.AddRange(doc.ToRules(null));
        rep.Notes.Add($"CIS PDF import (Experimental): {doc.Title}");
        rep.Notes.Add($"Target OS: {(target == OsTarget.Any ? "not detected (any)" : target.ToString())}. {recs.Count} recommendations, {withCheck} with an audit command, {withFix} with fix commands.");
        if (manual > 0) rep.Notes.Add(manual == 1 ? "1 is marked Manual by CIS and always needs review." : $"{manual} are marked Manual by CIS and always need review.");
        if (wrapped > 0) rep.Notes.Add($"{wrapped} rule(s) have a command that wrapped over lines in the PDF. They need review: check where the lines were joined.");
        if (noCodeFont) rep.Notes.Add("This PDF prints commands in its normal font: only \"# command\" lines were taken, and expected output was not read.");
        rep.Notes.Add("Fixes written as prose (\"edit the file and set...\") have no command and need review. Nothing is guessed.");
        if (doc.Profiles.Count > 0) rep.Notes.Add($"Pick a profile ({string.Join(", ", doc.Profiles.Select(p => p.Title))}) to tick its ready rules.");
        rep.Notes.Add("Always check a few rules against the PDF: text extraction from PDFs is never perfect.");
        return rep;
    }

    static bool TryHeading(IReadOnlyList<PdfLine> lines, int i, out Rec rec, out int used)
    {
        rec = new Rec(); used = 0;
        if (!HeadingStart.IsMatch(lines[i].Text)) return false;
        // the title may wrap over up to 3 lines before "(Automated)"
        var text = lines[i].Text;
        for (int n = 1; n <= 3; n++)
        {
            var m = Heading.Match(text);
            if (m.Success)
            {
                // a real recommendation (not the table of contents) is followed by "Profile Applicability:"
                bool real = false;
                for (int k = i + n; k < Math.Min(lines.Count, i + n + 6); k++)
                    if (lines[k].Text.StartsWith("Profile Applicability", StringComparison.OrdinalIgnoreCase)) { real = true; break; }
                if (!real) return false;
                rec.Number = m.Groups[1].Value;
                rec.Title = m.Groups[2].Value.Trim();
                rec.Kind = m.Groups[3].Value;
                used = n;
                return true;
            }
            if (i + n >= lines.Count || lines[i + n].Code || HeadingStart.IsMatch(lines[i + n].Text)) break;
            if (lines[i + n].Text.StartsWith("Profile Applicability", StringComparison.OrdinalIgnoreCase)) break;
            text += " " + lines[i + n].Text;
        }
        // no "(Automated)" or "(Manual)": still a recommendation when "Profile Applicability" follows the title directly
        var plain = Regex.Match(lines[i].Text, @"^(\d{1,2}(?:\.\d{1,3}){1,6})\s+(.{4,})$");
        if (!plain.Success || lines[i].Text.Contains("....", StringComparison.Ordinal)) return false;
        var title = plain.Groups[2].Value.Trim();
        for (int k = i + 1; k < Math.Min(lines.Count, i + 4); k++)
        {
            if (lines[k].Text.StartsWith("Profile Applicability", StringComparison.OrdinalIgnoreCase))
            {
                rec.Number = plain.Groups[1].Value;
                rec.Title = title;
                rec.Kind = "";
                used = k - i;
                return true;
            }
            if (lines[k].Code || HeadingStart.IsMatch(lines[k].Text)) return false;
            title += " " + lines[k].Text.Trim();
        }
        return false;
    }

    /// <summary>
    /// Commands in a section: a "#!" block is one script; otherwise lines that start with a root prompt
    /// ("# " or "$ ") are commands (a trailing "\" joins the next line) and the monospace lines right
    /// after a command are its expected output. If no line has a prompt, the monospace lines of an
    /// Audit section are taken as commands only when they look like commands, never in a Remediation
    /// (there they are usually file content to type into a file).
    /// </summary>
    static string Commands(List<PdfLine> sec, IReadOnlyDictionary<int, double> codeMax, bool audit, out bool script, out List<string> outputs, out bool wrapped, out bool noOutput, out bool unprompted)
    {
        script = false;
        wrapped = false;
        noOutput = false;
        unprompted = false;
        outputs = new List<string>();
        var codeLines = sec.Where(l => l.Code).ToList();
        if (codeLines.Count == 0) return "";
        var code = codeLines.Select(l => l.Text).ToList();

        int shebang = code.FindIndex(l => l.TrimStart().StartsWith("#!", StringComparison.Ordinal));
        if (shebang >= 0)
        {
            script = true;
            // the script runs to the end of its monospace block
            var block = new List<string>();
            int start = sec.FindIndex(l => l.Code && l.Text.TrimStart().StartsWith("#!", StringComparison.Ordinal));
            for (int k = start + 1; k < sec.Count && sec[k].Code; k++) block.Add(sec[k].Text);
            return string.Join("\n", block).Trim('\n');
        }

        // a line that reaches the right edge of the code box was probably wrapped by the PDF
        bool Full(PdfLine l) => l.Right > 0 && codeMax.TryGetValue(l.Page, out var m) && l.Right >= m - Math.Max(l.Size, 6) * 0.7 && l.Text.Length >= 40;
        static bool Prompt(string t) => t.StartsWith("# ", StringComparison.Ordinal) || t.StartsWith("$ ", StringComparison.Ordinal);

        var cmds = new List<string>();
        bool afterCmd = false;
        for (int k = 0; k < code.Count; k++)
        {
            var t = code[k].TrimStart();
            if (Prompt(t) && !Sentence.IsMatch(t[2..].Trim()))
            {
                var c = t[2..].Trim();
                while (c.EndsWith('\\') && k + 1 < code.Count) c = c + "\n" + code[++k].Trim();
                // wrapped by the PDF: the line is full and the next one is not a new prompt
                while (Full(codeLines[k]) && k + 1 < code.Count && !Prompt(code[k + 1].TrimStart()))
                {
                    c += code[++k].Trim();
                    wrapped = true;
                }
                if (c.Length > 0) cmds.Add(c);
                afterCmd = true;
            }
            else if (afterCmd && cmds.Count == 1 && t.Length > 0) outputs.Add(code[k].TrimEnd());
        }
        if (cmds.Count == 0 && audit) { unprompted = true; return Unprompted(sec, codeMax, out outputs, out wrapped, out noOutput); }
        if (cmds.Count != 1) outputs.Clear();
        return string.Join("\n", cmds);
    }

    // a program that changes the system, where a command starts (line start, after | ; & ( or $( or `)
    static readonly Regex Changer = new(
        @"(?:^|[|;&(`]|\$\(|(?:-c|\beval)\s+['""])\s*(?:sudo\s+)?(?:/\S*/)?(?:" +
        @"ch(?:user|sec|dev|fs|group|mod|own|grp|subserver|itab|rctcp|lv|vg|nfsexp|tcpip|attr)|mk(?:user|group|itab|dev|fs|lv|nfsexp)|" +
        @"rm(?:user|group|itab|dev|fs|lv)?|mv|ln|touch|truncate|tee|dd|pwdadm|passwd|chpasswd|user(?:add|mod|del)|group(?:add|mod|del)|" +
        @"stopsrc|startsrc|refresh|kill|pkill|killall|shutdown|reboot|halt|installp|emgr|crontab|at|setenforce|" +
        @"systemctl\s+(?:enable|disable|stop|start|restart|mask|unmask)|service\s+\S+\s+(?:stop|start|restart)|" +
        @"sysctl\s+-w|sed\s+(?:-\w*\s+)*-i|rpm\s+-[eiU]|(?:yum|dnf|apt-get|apt|zypper)\s+(?:-y\s+)?(?:install|remove|erase|purge)" +
        @")(?=\s|$)|" +
        @"(?:^|[|;&(`]|\$\()\s*(?:/\S*/)?no\s+(?:-\w+\s+)*(?:-[pr]\b|-o\s+\w+=)",   // AIX network options: -p/-r or name=value set them
        RegexOptions.Compiled | RegexOptions.Multiline);
    // writing a file: "> file" or ">> file", not "2>/dev/null" or ">&2"
    static readonly Regex WritesFile = new(@"(?<![-=<>])>>?\s*(?!/dev/null\b|&)[^\s&|;>]", RegexOptions.Compiled);
    static readonly Regex Quoted = new(@"'[^']*'|""(?:[^""\\]|\\.)*""", RegexOptions.Compiled);

    /// <summary>True when a check command would change the server (or write a file). A "&gt;" inside quotes is text, not a redirect.</summary>
    internal static bool ChangesSystem(string command) => Changer.IsMatch(command) || WritesFile.IsMatch(Quoted.Replace(command, "''"));

    /// <summary>One expected output line as an extended regex for one whole line, with any run of blanks matching
    /// any other (AIX pads numbers, for example "       0" from wc -l).</summary>
    internal static string LooseLine(string line)
    {
        var parts = line.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => Regex.Replace(p, @"[\\.^$|?*+()\[\]{}]", m => m.Value == "\\" ? "\\\\" : "\\" + m.Value));
        return "^[[:space:]]*" + string.Join("[[:space:]]+", parts) + "[[:space:]]*$";
    }

    // "The above command should yield the following output:", "... should yield no output."
    static readonly Regex OutputIntro = new(@"\b(should|will|must)\b.{0,20}\b(yield|return|output|display|show|print)|\bexpected output\b|\boutput (should|will|must) be\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex NoOutput = new(@"\bno output\b|\bnothing\b|\bno results?\b|\bno lines?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static bool PromptedCommand(string text)
    {
        var t = text.TrimStart();
        if (!(t.StartsWith("# ", StringComparison.Ordinal) || t.StartsWith("$ ", StringComparison.Ordinal))) return false;
        var c = t[2..].Trim();
        return CommandLike.IsMatch(c) && !Sentence.IsMatch(c);
    }

    // "# While the command below is remediation, ...": a comment in English after a prompt sign, not a command
    static readonly Regex Sentence = new(@"^[A-Z][a-z]+(?:\s+[a-z][a-z']*,?){2,}", RegexOptions.Compiled);
    // a command line: a lowercase program name or a path, then arguments; not "key=value" or "stanza attr=value" output
    static readonly Regex CommandLike = new(@"^(?:/[\w.+-]+)+(?:\s|$)|^[a-z][\w.+-]*(?:\s|$)", RegexOptions.Compiled);

    /// <summary>
    /// Audit sections without "# " or "$ " prompts (for example the CIS AIX benchmarks): the monospace lines are
    /// the commands until a prose line announces the expected output ("should yield the following output");
    /// the monospace lines after it are that output. "should yield no output" means the output must be empty.
    /// A line is a command only when it looks like one, and the check is kept only when it is exactly one command
    /// with a stated result; anything else leaves the rule without a check (its text stays in the notes).
    /// </summary>
    static string Unprompted(List<PdfLine> sec, IReadOnlyDictionary<int, double> codeMax, out List<string> outputs, out bool wrapped, out bool noOutput)
    {
        outputs = new List<string>();
        wrapped = false;
        noOutput = false;
        var cmds = new List<string>();
        bool inOutput = false;
        bool Full(PdfLine l) => l.Right > 0 && codeMax.TryGetValue(l.Page, out var m) && l.Right >= m - Math.Max(l.Size, 6) * 0.7 && l.Text.Length >= 40;
        for (int k = 0; k < sec.Count; k++)
        {
            var l = sec[k];
            if (!l.Code)
            {
                if (cmds.Count > 0 && OutputIntro.IsMatch(l.Text))
                {
                    inOutput = true;
                    if (NoOutput.IsMatch(l.Text)) noOutput = true;
                }
                continue;
            }
            var t = l.Text.Trim();
            if (t.Length == 0) continue;
            if (inOutput) { outputs.Add(l.Text.TrimEnd()); continue; }
            if (!CommandLike.IsMatch(t) || t.EndsWith(':')) { cmds.Clear(); break; }
            var c = t;
            while ((c.EndsWith('\\') || Full(sec[k])) && k + 1 < sec.Count && sec[k + 1].Code)
            {
                if (!c.EndsWith('\\')) wrapped = true;
                c = c.EndsWith('\\') ? c + "\n" + sec[++k].Text.Trim() : c + sec[++k].Text.Trim();
            }
            cmds.Add(c);
        }
        // without a stated result the exit code would say PASS for a command whose output must be read: no check
        if (cmds.Count != 1 || (!noOutput && outputs.Count == 0)) { outputs.Clear(); noOutput = false; return ""; }
        if (noOutput) outputs.Clear();
        return cmds[0];
    }

    /// <summary>The commands of one section of any PDF (prompt lines in monospace boxes), for the importers of non-CIS documents.</summary>
    internal static string PromptCommands(List<PdfLine> sec, IReadOnlyList<PdfLine> all, out bool wrapped)
    {
        var codeMax = new Dictionary<int, double>();
        foreach (var l in all)
            if (l.Code && l.Right > 0 && (!codeMax.TryGetValue(l.Page, out var m) || l.Right > m)) codeMax[l.Page] = l.Right;
        var c = Commands(sec, codeMax, false, out var script, out _, out wrapped, out _, out _);
        return script ? "" : c;   // a whole script from a document is shown in the notes, never taken as a fix
    }

    static bool BashShebang(List<PdfLine> sec) =>
        sec.Any(l => l.Code && l.Text.TrimStart().StartsWith("#!", StringComparison.Ordinal) && l.Text.Contains("bash", StringComparison.Ordinal));

    static string ChapterOf(string number, Dictionary<string, string> chapters)
    {
        var parts = number.Split('.');
        for (int n = parts.Length - 1; n >= 1; n--)
        {
            var key = string.Join(".", parts.Take(n));
            if (chapters.TryGetValue(key, out var title)) return key + " " + title;
        }
        return "";
    }

    static string NotesFor(Rec r, List<PdfLine> audit, List<PdfLine> remed)
    {
        string Prose(IEnumerable<PdfLine> l, int max)
        {
            var s = string.Join(" ", l.Select(x => x.Text.Trim()));
            return s.Length > max ? s[..max] + "..." : s;
        }
        var sb = new StringBuilder($"CIS {r.Number} ({r.Kind})");
        if (r.Profiles.Count > 0) sb.Append(" - ").Append(string.Join(", ", r.Profiles));
        void Add(string key, string label, int max)
        {
            if (r.Sections.TryGetValue(key, out var l) && l.Count > 0) sb.Append("\n\n").Append(label).Append(": ").Append(Prose(l, max));
        }
        if (r.Sections.TryGetValue("Description", out var d)) sb.Append("\n\n").Append(Prose(d, 700));
        Add("Rationale", "Rationale", 500);
        Add("Impact", "Impact", 500);
        if (audit.Count > 0) sb.Append("\n\nAudit (from the PDF): ").Append(Prose(audit, 900));
        if (remed.Count > 0) sb.Append("\n\nRemediation (from the PDF): ").Append(Prose(remed, 900));
        Add("Default Value", "Default value", 300);
        Add("References", "References", 400);
        Add("CIS Controls", "CIS Controls", 300);
        Add("MITRE ATT&CK Mappings", "MITRE ATT&CK", 300);
        Add("Additional Information", "More", 400);
        return sb.ToString();
    }

    static OsTarget DetectOs(IReadOnlyList<PdfLine> lines)
    {
        var head = string.Join(" ", lines.Take(60).Select(l => l.Text));
        if (Regex.IsMatch(head, @"\bAIX\b")) return OsTarget.AIX;
        if (Regex.IsMatch(head, @"Solaris", RegexOptions.IgnoreCase)) return OsTarget.Solaris;
        if (Regex.IsMatch(head, @"HP-UX", RegexOptions.IgnoreCase)) return OsTarget.HPUX;
        if (Regex.IsMatch(head, @"FreeBSD|OpenBSD|NetBSD", RegexOptions.IgnoreCase)) return OsTarget.BSD;
        if (Regex.IsMatch(head, @"Linux|Ubuntu|Debian|Red Hat|RHEL|SUSE|Rocky|AlmaLinux|CentOS|Fedora", RegexOptions.IgnoreCase)) return OsTarget.Linux;
        return OsTarget.Any;
    }

    static string Short(string s) => s.Length > 60 ? s[..60] + "..." : s;
}
