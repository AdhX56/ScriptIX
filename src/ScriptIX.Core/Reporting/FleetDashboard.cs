using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace ScriptIX;

/// <summary>One run of one script on one server, read from results_HOST_YYYYMMDD_HHMMSS.csv.</summary>
public sealed record DashboardRun(string Host, DateTime When, string Kind, string File, IReadOnlyList<ResultRow> Rows)
{
    public int Passed => Rows.Count(r => r.Result == "PASS");
    public int Failed => Rows.Count(r => r.Result == "FAIL");
    public int Other => Rows.Count - Passed - Failed;
    /// <summary>Passed / (passed + failed), 0 to 100; null when nothing was decided (every rule skipped).</summary>
    public double? Score => Passed + Failed == 0 ? null : Math.Round(100.0 * Passed / (Passed + Failed), 1);
}

/// <summary>A rule whose result differs between a server's last two runs of the same kind.</summary>
public sealed record DriftItem(string Host, string Id, string Title, string Before, string Now);

public sealed record DashboardHost(string Host, IReadOnlyList<DashboardRun> Runs, bool Stale)
{
    public DashboardRun Latest => Runs[^1];
}

public sealed record RuleFailure(string Id, string Title, string Severity, IReadOnlyList<string> Hosts);

public sealed record DashboardModel(string Title, DateTime Generated, int StaleDays, IReadOnlyList<DashboardHost> Hosts,
                                    IReadOnlyList<DriftItem> Drift, IReadOnlyList<RuleFailure> TopFailures, IReadOnlyList<string> Skipped)
{
    public double? FleetScore
    {
        get
        {
            var p = Hosts.Sum(h => h.Latest.Passed); var f = Hosts.Sum(h => h.Latest.Failed);
            return p + f == 0 ? null : Math.Round(100.0 * p / (p + f), 1);
        }
    }
}

/// <summary>
/// Builds a fleet compliance dashboard from the results files that ScriptIX scripts write, for example the folders that
/// <c>--collect</c> delivers to a collector. Nothing is sent anywhere: the output is one self-contained HTML file (and,
/// optionally, the same data as JSON for other tools).
/// </summary>
public static class FleetDashboard
{
    /// <summary>Finds every results_*.csv under the given files or folders and reads it. Unreadable files are listed in Skipped.</summary>
    public static DashboardModel Build(IEnumerable<string> paths, string title = "ScriptIX fleet compliance", int staleDays = 7, DateTime? now = null)
    {
        var at = now ?? DateTime.Now;
        var runs = new List<DashboardRun>();
        var skipped = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in paths)
        {
            IEnumerable<string> files = Directory.Exists(p)
                ? Directory.EnumerateFiles(p, "results_*.csv", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                : File.Exists(p) ? new[] { p } : throw new FileNotFoundException("not found: " + p);
            foreach (var f in files)
            {
                if (!seen.Add(Path.GetFullPath(f))) continue;
                var (host, when) = ResultsParser.Describe(f);
                if (host.Length == 0 || !DateTime.TryParseExact(when, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                {
                    skipped.Add($"{f}: the name is not results_HOST_YYYYMMDD_HHMMSS.csv");
                    continue;
                }
                try { runs.Add(new DashboardRun(host, dt, KindOf(f), f, ResultsParser.Parse(File.ReadAllText(f)))); }
                catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) { skipped.Add($"{f}: {e.Message}"); }
            }
        }

        // the same run can be present twice (on the collector and in a local copy): keep one
        runs = runs.GroupBy(r => (r.Host.ToLowerInvariant(), r.When, r.Kind)).Select(g => g.First()).ToList();

        var hosts = runs.GroupBy(r => r.Host, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var list = g.OrderBy(r => r.When).ToList();
                return new DashboardHost(list[^1].Host, list, (at - list[^1].When).TotalDays > staleDays);
            })
            .OrderBy(h => h.Latest.Score ?? 101).ThenBy(h => h.Host, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var drift = new List<DriftItem>();
        foreach (var h in hosts)
        {
            var last = h.Latest;
            var prev = h.Runs.Take(h.Runs.Count - 1).LastOrDefault(r => r.Kind == last.Kind);
            if (prev == null) continue;
            var before = prev.Rows.GroupBy(r => r.Id, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.Last().Result, StringComparer.Ordinal);
            foreach (var r in last.Rows.GroupBy(x => x.Id, StringComparer.Ordinal).Select(x => x.Last()))
                if (before.TryGetValue(r.Id, out var b) && b != r.Result && (b is "PASS" or "FAIL" || r.Result is "PASS" or "FAIL"))
                    drift.Add(new DriftItem(h.Host, r.Id, r.Title, b, r.Result));
        }
        // regressions first
        drift = drift.OrderBy(d => d.Now == "FAIL" ? 0 : 1).ThenBy(d => d.Host, StringComparer.OrdinalIgnoreCase).ThenBy(d => d.Id, StringComparer.Ordinal).ToList();

        var top = hosts.SelectMany(h => h.Latest.Rows.Where(r => r.Result == "FAIL").Select(r => (h.Host, r)))
            .GroupBy(x => x.r.Id, StringComparer.Ordinal)
            .Select(g => new RuleFailure(g.Key, g.First().r.Title, g.First().r.Severity, g.Select(x => x.Host).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList()))
            .OrderByDescending(f => f.Hosts.Count).ThenBy(f => SeverityRank(f.Severity)).ThenBy(f => f.Id, StringComparer.Ordinal)
            .Take(25).ToList();

        return new DashboardModel(title, at, staleDays, hosts, drift, top, skipped);
    }

    /// <summary>check, apply, undo, ... from the run folder name (scriptix_check_HOST_...), or "run".</summary>
    static string KindOf(string file)
    {
        var dir = Path.GetFileName(Path.GetDirectoryName(file) ?? "");
        if (dir.StartsWith("scriptix_", StringComparison.OrdinalIgnoreCase))
        {
            var rest = dir["scriptix_".Length..];
            var i = rest.IndexOf('_');
            if (i > 0) return rest[..i].ToLowerInvariant();
        }
        return "run";
    }

    static int SeverityRank(string s) => s.ToLowerInvariant() switch { "critical" => 0, "high" => 1, "medium" => 2, "low" => 3, _ => 4 };

    // ---------------- output ----------------

    public static string Json(DashboardModel m)
    {
        var o = new
        {
            schema = 1, product = "ScriptIX", version = AppInfo.Version, title = m.Title,
            generated = m.Generated.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
            fleet = new { hosts = m.Hosts.Count, score = m.FleetScore, failing_hosts = m.Hosts.Count(h => h.Latest.Failed > 0), stale_hosts = m.Hosts.Count(h => h.Stale), stale_days = m.StaleDays },
            hosts = m.Hosts.Select(h => new
            {
                host = h.Host, stale = h.Stale,
                latest = new { when = Stamp(h.Latest.When), kind = h.Latest.Kind, score = h.Latest.Score, passed = h.Latest.Passed, failed = h.Latest.Failed, other = h.Latest.Other },
                history = h.Runs.Select(r => new { when = Stamp(r.When), kind = r.Kind, score = r.Score, passed = r.Passed, failed = r.Failed })
            }),
            drift = m.Drift.Select(d => new { host = d.Host, id = d.Id, title = d.Title, before = d.Before, now = d.Now }),
            top_failures = m.TopFailures.Select(f => new { id = f.Id, title = f.Title, severity = f.Severity, hosts = f.Hosts }),
            skipped = m.Skipped
        };
        return JsonSerializer.Serialize(o, new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }

    static string Stamp(DateTime d) => d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    static string H(string s) => WebUtility.HtmlEncode(s);
    static string Pct(double? v) => v == null ? "–" : v.Value.ToString("0.#", CultureInfo.InvariantCulture) + "%";

    static string ScoreClass(double? v) => v == null ? "na" : v >= 95 ? "good" : v >= 80 ? "warn" : "bad";

    /// <summary>A small inline SVG line of the score over the runs (newest on the right).</summary>
    static string Sparkline(IReadOnlyList<DashboardRun> runs)
    {
        var pts = runs.Where(r => r.Score != null).TakeLast(30).ToList();
        if (pts.Count == 0) return "";
        const int w = 120, h = 28;
        var sb = new StringBuilder($"<svg class=\"spark\" width=\"{w}\" height=\"{h}\" viewBox=\"0 0 {w} {h}\" role=\"img\" aria-label=\"score trend\">");
        string P(int i) => (pts.Count == 1 ? w / 2.0 : 2 + i * (w - 4.0) / (pts.Count - 1)).ToString("0.#", CultureInfo.InvariantCulture) + ","
                           + (h - 3 - (pts[i].Score!.Value / 100.0) * (h - 6)).ToString("0.#", CultureInfo.InvariantCulture);
        if (pts.Count > 1) sb.Append("<polyline fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.5\" points=\"").Append(string.Join(" ", Enumerable.Range(0, pts.Count).Select(P))).Append("\"/>");
        var last = P(pts.Count - 1).Split(',');
        sb.Append($"<circle cx=\"{last[0]}\" cy=\"{last[1]}\" r=\"2.5\" fill=\"currentColor\"/></svg>");
        return sb.ToString();
    }

    public static string Html(DashboardModel m)
    {
        var sb = new StringBuilder();
        var failing = m.Hosts.Count(h => h.Latest.Failed > 0);
        var stale = m.Hosts.Count(h => h.Stale);
        var regress = m.Drift.Count(d => d.Now == "FAIL");
        sb.Append("<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
          .Append("<title>").Append(H(m.Title)).Append("</title><style>").Append(Css).Append("</style></head><body><main>");
        sb.Append("<header><h1>").Append(H(m.Title)).Append("</h1><p class=\"meta\">Generated ").Append(Stamp(m.Generated))
          .Append(" by ScriptIX ").Append(H(AppInfo.Version)).Append(" from ").Append(m.Hosts.Sum(h => h.Runs.Count)).Append(" runs</p></header>");

        sb.Append("<section class=\"kpis\">")
          .Append(Kpi("Fleet compliance", Pct(m.FleetScore), ScoreClass(m.FleetScore), "passed / (passed + failed), latest run per server"))
          .Append(Kpi("Servers", m.Hosts.Count.ToString(CultureInfo.InvariantCulture), "na", "with at least one run"))
          .Append(Kpi("Servers with failures", failing.ToString(CultureInfo.InvariantCulture), failing == 0 ? "good" : "bad", "in their latest run"))
          .Append(Kpi("Regressions", regress.ToString(CultureInfo.InvariantCulture), regress == 0 ? "good" : "bad", "rules that passed before and fail now"))
          .Append(Kpi("Not scanned recently", stale.ToString(CultureInfo.InvariantCulture), stale == 0 ? "good" : "warn", $"no run in the last {m.StaleDays} days"))
          .Append("</section>");

        if (m.Hosts.Count == 0)
            sb.Append("<p class=\"empty\">No results files were found. Point the dashboard at the folders that hold <code>results_*.csv</code> files, for example a collector folder.</p>");

        if (m.Hosts.Count > 0)
        {
            sb.Append("<section><div class=\"bar\"><h2>Servers</h2><input id=\"q\" type=\"search\" placeholder=\"Filter servers\" aria-label=\"Filter servers\"></div>")
              .Append("<table id=\"hosts\"><thead><tr><th>Server</th><th>Compliance</th><th>Trend</th><th class=\"n\">Passed</th><th class=\"n\">Failed</th><th class=\"n\">Other</th><th>Last run</th><th>Runs</th></tr></thead><tbody>");
            foreach (var h in m.Hosts)
            {
                var l = h.Latest;
                sb.Append("<tr><td>").Append(H(h.Host)).Append("</td>")
                  .Append("<td><span class=\"pill ").Append(ScoreClass(l.Score)).Append("\">").Append(Pct(l.Score)).Append("</span></td>")
                  .Append("<td class=\"").Append(ScoreClass(l.Score)).Append("\">").Append(Sparkline(h.Runs)).Append("</td>")
                  .Append("<td class=\"n\">").Append(l.Passed).Append("</td><td class=\"n\">").Append(l.Failed).Append("</td><td class=\"n\">").Append(l.Other).Append("</td>")
                  .Append("<td>").Append(Stamp(l.When)).Append(" <span class=\"kind\">").Append(H(l.Kind)).Append("</span>").Append(h.Stale ? " <span class=\"pill warn\">stale</span>" : "").Append("</td>")
                  .Append("<td class=\"n\">").Append(h.Runs.Count).Append("</td></tr>");
            }
            sb.Append("</tbody></table></section>");
        }

        sb.Append("<section><h2>Changes since the previous run</h2>");
        if (m.Drift.Count == 0) sb.Append("<p class=\"empty\">No rule changed result between each server's last two runs of the same kind.</p>");
        else
        {
            sb.Append("<table><thead><tr><th>Server</th><th>Rule</th><th>Title</th><th>Before</th><th>Now</th></tr></thead><tbody>");
            foreach (var d in m.Drift)
                sb.Append("<tr><td>").Append(H(d.Host)).Append("</td><td><code>").Append(H(d.Id)).Append("</code></td><td>").Append(H(d.Title))
                  .Append("</td><td>").Append(Res(d.Before)).Append("</td><td>").Append(Res(d.Now)).Append("</td></tr>");
            sb.Append("</tbody></table>");
        }
        sb.Append("</section>");

        sb.Append("<section><h2>Most common failures</h2>");
        if (m.TopFailures.Count == 0) sb.Append("<p class=\"empty\">No failed rules in the latest runs.</p>");
        else
        {
            sb.Append("<table><thead><tr><th>Rule</th><th>Title</th><th>Severity</th><th class=\"n\">Servers</th><th>Where</th></tr></thead><tbody>");
            foreach (var f in m.TopFailures)
                sb.Append("<tr><td><code>").Append(H(f.Id)).Append("</code></td><td>").Append(H(f.Title)).Append("</td><td>").Append(H(f.Severity))
                  .Append("</td><td class=\"n\">").Append(f.Hosts.Count).Append("</td><td class=\"where\">").Append(H(string.Join(", ", f.Hosts))).Append("</td></tr>");
            sb.Append("</tbody></table>");
        }
        sb.Append("</section>");

        if (m.Skipped.Count > 0)
        {
            sb.Append("<section><h2>Files not read</h2><ul class=\"skipped\">");
            foreach (var s in m.Skipped) sb.Append("<li>").Append(H(s)).Append("</li>");
            sb.Append("</ul></section>");
        }
        sb.Append("<footer>Compliance counts only rules that passed or failed; skipped, manual and excepted rules are shown under Other. ")
          .Append("This page was generated offline from results files and contacts no server.</footer>");
        sb.Append("</main><script>").Append(Js).Append("</script></body></html>\n");
        return sb.ToString();
    }

    static string Kpi(string label, string value, string cls, string hint) =>
        $"<div class=\"kpi\"><div class=\"label\">{H(label)}</div><div class=\"value {cls}\">{H(value)}</div><div class=\"hint\">{H(hint)}</div></div>";

    static string Res(string r) => $"<span class=\"pill {(r == "PASS" ? "good" : r == "FAIL" ? "bad" : "na")}\">{H(r)}</span>";

    const string Css = """
:root{--bg:#f6f7f9;--card:#fff;--text:#1b1f24;--muted:#5d6670;--line:#e1e4e8;--good:#1a7f37;--warn:#9a6700;--bad:#cf222e;--na:#6e7781}
@media (prefers-color-scheme:dark){:root{--bg:#0d1117;--card:#161b22;--text:#e6edf3;--muted:#8d96a0;--line:#30363d;--good:#3fb950;--warn:#d29922;--bad:#f85149;--na:#8d96a0}}
*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font:14px/1.45 "Segoe UI",system-ui,-apple-system,sans-serif}
main{max-width:1200px;margin:0 auto;padding:28px 20px 48px}h1{font-size:22px;margin:0}h2{font-size:16px;margin:0 0 10px}
.meta,.hint,.kind,footer{color:var(--muted)}.meta{margin:4px 0 20px}
.kpis{display:grid;grid-template-columns:repeat(auto-fit,minmax(180px,1fr));gap:12px;margin-bottom:24px}
.kpi,section>table,.empty{background:var(--card);border:1px solid var(--line);border-radius:8px}
.kpi{padding:14px 16px}.kpi .label{font-size:12px;text-transform:uppercase;letter-spacing:.04em;color:var(--muted)}
.kpi .value{font-size:28px;font-weight:600;margin:2px 0}.kpi .hint{font-size:12px}
section{margin-bottom:26px}.bar{display:flex;justify-content:space-between;align-items:center;gap:12px;margin-bottom:10px}.bar h2{margin:0}
input[type=search]{padding:6px 10px;border:1px solid var(--line);border-radius:6px;background:var(--card);color:var(--text);min-width:220px}
table{width:100%;border-collapse:separate;border-spacing:0;overflow:hidden}th,td{padding:8px 12px;text-align:left;border-bottom:1px solid var(--line);vertical-align:middle}
th{font-size:12px;color:var(--muted);font-weight:600;cursor:pointer;user-select:none}#hosts td:first-child{white-space:nowrap}tr:last-child td{border-bottom:0}.n{text-align:right;font-variant-numeric:tabular-nums}
.pill{display:inline-block;padding:1px 8px;border-radius:999px;font-size:12px;font-weight:600;border:1px solid currentColor}
.good{color:var(--good)}.warn{color:var(--warn)}.bad{color:var(--bad)}.na{color:var(--na)}.spark{display:block}
code{font:12px ui-monospace,Consolas,monospace}.empty{padding:14px 16px;color:var(--muted)}.where{color:var(--muted);font-size:12px}
.skipped{color:var(--muted);font-size:12px}footer{font-size:12px;margin-top:30px}
@media print{input{display:none}body{background:#fff}}
""";

    const string Js = """
(function(){var q=document.getElementById('q');if(q){q.addEventListener('input',function(){var v=q.value.toLowerCase();document.querySelectorAll('#hosts tbody tr').forEach(function(r){r.style.display=r.cells[0].textContent.toLowerCase().indexOf(v)<0?'none':''})})}
document.querySelectorAll('table').forEach(function(t){t.querySelectorAll('th').forEach(function(th,i){var asc=true;th.addEventListener('click',function(){var b=t.tBodies[0];var rows=Array.prototype.slice.call(b.rows);rows.sort(function(x,y){var a=x.cells[i].textContent.trim(),c=y.cells[i].textContent.trim();var na=parseFloat(a),nc=parseFloat(c);var r=(!isNaN(na)&&!isNaN(nc))?na-nc:a.localeCompare(c);return asc?r:-r});asc=!asc;rows.forEach(function(r){b.appendChild(r)})})})})})();
""";
}
