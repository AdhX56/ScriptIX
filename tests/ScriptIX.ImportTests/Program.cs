// Import tests: every PDF is built here, in memory, from invented text, so no benchmark or scan report is
// needed or shipped. Each case is one layout ScriptIX must read: run with
//   dotnet run --project tests/ScriptIX.ImportTests -c Release
using ScriptIX;
using UglyToad.PdfPig.Content;
using PdfPoint = UglyToad.PdfPig.Core.PdfPoint;
using PdfLine = ScriptIX.PdfLine;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

var failures = new List<string>();
int checks = 0;
void Check(string name, bool ok, string detail = "")
{
    checks++;
    if (!ok) failures.Add($"{name}{(detail.Length > 0 ? ": " + detail : "")}");
}
void Eq(string name, string? actual, string? expected) =>
    Check(name, actual == expected, $"expected [{Show(expected)}] got [{Show(actual)}]");
static string Show(string? s) => s?.Replace("\n", "\\n") ?? "null";
void Throws(string name, Action a, string contains)
{
    try { a(); Check(name, false, "no exception"); }
    catch (FormatException ex) { Check(name, ex.Message.Contains(contains, StringComparison.OrdinalIgnoreCase), ex.Message); }
    catch (Exception ex) { Check(name, false, $"{ex.GetType().Name}: {ex.Message}"); }
}
void Case(string name, Action body)
{
    try { body(); }
    catch (Exception ex) { failures.Add($"{name}: {ex.GetType().Name}: {ex.Message}"); }
}
static ImportReport Cis(byte[] pdf) => CisPdfImporter.Load(new MemoryStream(pdf), "test.pdf");
static List<PdfLine> Lines(byte[] pdf) => CisPdfImporter.ReadText(new MemoryStream(pdf));
static RuleItem R(ImportReport r, string id) => r.Rules.FirstOrDefault(x => x.Id == id) ?? throw new Exception($"rule {id} missing");

// enough ordinary recommendations to fill several pages (running headers are only recognised when they repeat)
static void Filler(Pdf p, string chapter, int n)
{
    for (int i = 1; i <= n; i++)
    {
        p.B($"{chapter}.{i} Ensure filler setting {i} is configured (Automated)");
        p.P("Profile Applicability:").P("•  Level 1 - Server");
        p.P("Description:").P("A setting used to fill the page.");
        p.P("Audit:").P("Run the following command and verify the output:");
        p.C($"# sysctl kernel.filler_{i}").C($"kernel.filler_{i} = 1");
        p.P("Remediation:").P("Run the following command:").C($"# sysctl -w kernel.filler_{i}=1");
    }
}

// ---------------------------------------------------------------- 1. the usual CIS layout
Case("standard", () =>
{
    var p = new Pdf();
    p.B("Test Hardening Benchmark", 18).P("v1.0.0 - 01-01-2026").P("");
    p.B("1 Initial Setup", 14);
    p.B("1.1 Ensure the audit service is enabled (Automated)");
    p.P("Profile Applicability:").P("•  Level 1 - Server");
    p.P("Description:").P("The audit service records security events.");
    p.P("Audit:").P("Run the following command and verify the result is enabled:");
    p.C("# systemctl is-enabled auditd").C("enabled");
    p.P("Remediation:").P("Run the following command to enable the service:").C("# systemctl --now enable auditd");
    p.B("1.2 Ensure an exceptionally long recommendation title is joined again");
    p.B("after it wraps onto a second line (Manual)");
    p.P("Profile Applicability:").P("•  Level 2 - Server");
    p.P("Audit:").C("# grep -Ei '^\\s*PermitRootLogin\\s+no' /etc/ssh/sshd_config").C("PermitRootLogin no");
    p.P("Remediation:").P("Edit /etc/ssh/sshd_config and set the parameter as follows:").C("PermitRootLogin no");
    p.B("1.3 Ensure a command that wraps is joined again (Automated)");
    p.P("Profile Applicability:").P("•  Level 1 - Server");
    p.P("Audit:").C("# awk -F: '($3 == 0 && $1 != \"root\") { print $1 }' /etc/passwd /etc/sha").C("dow");
    p.P("Remediation:").P("Remove the extra accounts.");
    p.B("1.4 Ensure typographic quotes are straightened (Automated)");
    p.P("Profile Applicability:").P("•  Level 1 - Server");
    p.P("Audit:").C("# grep “^umask” /etc/profile").C("umask 027");
    p.P("Remediation:").P("Set the umask.");
    p.B("1.5 Ensure a script audit is kept whole (Automated)");
    p.P("Profile Applicability:").P("•  Level 1 - Server");
    p.P("Audit:").P("Run the following script:").C("#!/usr/bin/env bash").C("echo \"** PASS **\"");
    p.P("Remediation:").P("Nothing to do.");
    Filler(p, "2", 30);
    var pdf = p.Build();
    var lines = Lines(pdf);
    Check("standard: detected as CIS", FormatDetector.DetectPdf(lines) == SourceKind.CisPdf);
    Check("standard: running header removed", !lines.Any(l => l.Text.Contains("Test Hardening Benchmark - running header")));
    Check("standard: page numbers removed", !lines.Any(l => l.Text.StartsWith("Page ", StringComparison.Ordinal)));
    var rep = Cis(pdf);
    var r11 = R(rep, "1.1");
    Eq("standard 1.1 check", r11.Command, "systemctl is-enabled auditd");
    Check("standard 1.1 mode", r11.Mode == CompareMode.Equals, r11.Mode.ToString());
    Eq("standard 1.1 expected", r11.Expected, "enabled");
    Eq("standard 1.1 fix", r11.Remediation, "systemctl --now enable auditd");
    Check("standard 1.1 level", r11.Level.Contains("Level 1 - Server"), r11.Level);
    Eq("standard 1.1 chapter", r11.Chapter, "1 Initial Setup");
    var r12 = R(rep, "1.2");
    Eq("standard 1.2 wrapped title", r12.Title, "Ensure an exceptionally long recommendation title is joined again after it wraps onto a second line");
    Eq("standard 1.2 manual", r12.Assessment, "Manual");
    Eq("standard 1.2 file content is no fix", r12.Remediation, "");
    Check("standard 1.2 needs review", r12.Status == RuleStatus.NeedsReview);
    var r13 = R(rep, "1.3");
    Check("standard 1.3 wrapped command joined", r13.Command.EndsWith("/etc/passwd /etc/shadow", StringComparison.Ordinal), r13.Command);
    Check("standard 1.3 wrapped needs review", r13.ReviewReason.Contains("wrapped", StringComparison.OrdinalIgnoreCase), r13.ReviewReason);
    Eq("standard 1.4 quotes", R(rep, "1.4").Command, "grep \"^umask\" /etc/profile");
    Eq("standard 1.4 expected", R(rep, "1.4").Expected, "umask 027");
    Check("standard 1.5 script", R(rep, "1.5").Mode == CompareMode.Contains && R(rep, "1.5").Expected == "** PASS **");
    Check("standard: 35 rules", rep.Rules.Count == 35, rep.Rules.Count + ": " + string.Join(",", rep.Rules.Select(x => x.Id)));
    Check("standard: section labels near page edges are kept", lines.Count(l => l.Text == "Remediation:") == 35, lines.Count(l => l.Text == "Remediation:").ToString());
    Eq("standard 2.7 filler", R(rep, "2.7").Command, "sysctl kernel.filler_7");
});

// ---------------------------------------------------------------- 2. AIX style: commands without a prompt
Case("aix", () =>
{
    var p = new Pdf();
    p.B("Test AIX 7.1 Benchmark", 18);
    p.B("3.1 Ensure the minimum password length is set (Automated)");
    p.P("Profile Applicability:").P("•  Level 1");
    p.P("Audit:").P("From the command prompt, execute the following command:");
    p.C("lssec -f /etc/security/user -s default -a minlen");
    p.P("The above command should yield the following output:").C("default minlen=14");
    p.P("Remediation:").C("chsec -f /etc/security/user -s default -a minlen=14");
    p.B("3.2 Ensure the hosts.equiv file is removed (Automated)");
    p.P("Profile Applicability:").P("•  Level 1");
    p.P("Audit:").P("Ensure the file was removed:").C("ls /etc/hosts.equiv").P("The above command should yield no output.");
    p.P("Remediation:").C("rm /etc/hosts.equiv");
    p.B("3.3 Ensure bootps is disabled (Automated)");
    p.P("Profile Applicability:").P("•  Level 1");
    p.P("Audit:").C("lssrc -s inetd -l | grep bootps | wc -l").P("The above command should yield:").C("0");
    p.P("Remediation:").C("chsubserver -d -v bootps -p udp");
    p.B("3.4 Ensure all accounts have a password (Automated)");
    p.P("Profile Applicability:").P("•  Level 1");
    p.P("Audit:").C("# While the command below is remediation, you may want to run it,").C("/usr/bin/chuser account_locked='true' ${user}");
    p.P("Remediation:").C("# /usr/bin/chuser account_locked='true' ${user}");
    p.B("3.5 Ensure at.allow is reviewed (Automated)");
    p.P("Profile Applicability:").P("•  Level 1");
    p.P("Audit:").C("cat /var/adm/cron/at.allow").P("Review the output.");
    p.P("Remediation:").P("Add the users that need at.");
    p.B("3.6 Ensure the bin account is locked (Automated)");
    p.P("Profile Applicability:").P("\u2022  Level 1");
    p.P("Audit:").C("/usr/bin/chuser account_locked='true' bin").P("The above command should yield no output.");
    p.P("Remediation:").P("Lock the account.");
    Filler(p, "4", 20);
    var rep = Cis(p.Build());
    var r1 = R(rep, "3.1");
    Eq("aix 3.1 check", r1.Command, "lssec -f /etc/security/user -s default -a minlen");
    Check("aix 3.1 mode", r1.Mode == CompareMode.Regex, r1.Mode.ToString());
    Eq("aix 3.1 expected", r1.Expected, "^[[:space:]]*default[[:space:]]+minlen=14[[:space:]]*$");
    Eq("aix 3.1 unprompted fix not taken", r1.Remediation, "");
    var r2 = R(rep, "3.2");
    Eq("aix 3.2 no output", r2.Command, "{ ls /etc/hosts.equiv\n} 2>/dev/null");
    Check("aix 3.2 empty expected", r2.Mode == CompareMode.Equals && r2.Expected == "");
    Eq("aix 3.3 padded count", R(rep, "3.3").Expected, "^[[:space:]]*0[[:space:]]*$");
    Eq("aix 3.4 changing audit dropped", R(rep, "3.4").Command, "");
    Eq("aix 3.6 changing audit dropped", R(rep, "3.6").Command, "");
    Check("aix 3.6 reported", rep.Problems.Any(x => x.StartsWith("3.6 ", StringComparison.Ordinal)), string.Join(" | ", rep.Problems));
    Check("aix 3.4 not ready", R(rep, "3.4").Status != RuleStatus.Ready, R(rep, "3.4").Status.ToString());
    Eq("aix 3.5 no stated result: no check", R(rep, "3.5").Command, "");
    Check("aix target", r1.Target == OsTarget.AIX, r1.Target.ToString());
});

// ---------------------------------------------------------------- 3. older CIS: (Scored), "Audit Procedure", a label without a colon, "$ " prompts
Case("old style", () =>
{
    var p = new Pdf();
    p.B("Test Linux Benchmark", 18);
    p.B("5.1 Ensure cron is enabled (Scored)");
    p.P("Profile Applicability:").P("•  Level 1 - Server");
    p.P("Audit Procedure:").C("$ systemctl is-enabled crond").C("enabled");
    p.P("Remediation").C("$ systemctl enable crond");
    p.B("5.2 Ensure the at daemon is reviewed (Not Scored)");
    p.P("Profile Applicability:").P("•  Level 2 - Server");
    p.P("Audit Procedure:").C("$ systemctl is-enabled atd").C("disabled");
    p.P("Remediation Procedure:").C("$ systemctl disable atd");
    Filler(p, "6", 12);
    var rep = Cis(p.Build());
    Eq("old 5.1 check", R(rep, "5.1").Command, "systemctl is-enabled crond");
    Eq("old 5.1 fix (label without colon)", R(rep, "5.1").Remediation, "systemctl enable crond");
    Eq("old 5.1 scored", R(rep, "5.1").Assessment, "Automated");
    Eq("old 5.2 not scored", R(rep, "5.2").Assessment, "Manual");
    Eq("old 5.2 fix (procedure label)", R(rep, "5.2").Remediation, "systemctl disable atd");
});

// ---------------------------------------------------------------- 4. headings without (Automated)/(Manual)
Case("no status", () =>
{
    var p = new Pdf();
    p.B("Test Benchmark", 18);
    for (int i = 1; i <= 6; i++)
    {
        p.B($"7.{i} Ensure the sample service {i} is disabled");
        p.P("Profile Applicability:").P("•  Level 1 - Workstation");
        p.P("Audit:").C($"# systemctl is-enabled sample{i}").C("disabled");
        p.P("Remediation:").C($"# systemctl disable sample{i}");
    }
    var pdf = p.Build();
    Check("no status: detected as CIS", FormatDetector.DetectPdf(Lines(pdf)) == SourceKind.CisPdf);
    var rep = Cis(pdf);
    Check("no status: 6 rules", rep.Rules.Count == 6, rep.Rules.Count.ToString());
    Eq("no status 7.3 title", R(rep, "7.3").Title, "Ensure the sample service 3 is disabled");
    Eq("no status 7.3 check", R(rep, "7.3").Command, "systemctl is-enabled sample3");
});

// ---------------------------------------------------------------- 5. commands printed in the body font
Case("no code font", () =>
{
    var p = new Pdf();
    p.B("Test Benchmark", 18);
    for (int i = 1; i <= 4; i++)
    {
        p.B($"8.{i} Ensure permissions on file {i} are configured (Automated)");
        p.P("Profile Applicability:").P("•  Level 1 - Server");
        p.P("Audit:").P("Run the following command and verify the permissions:");
        p.P($"# stat -c '%a %U' /etc/file{i}").P("600 root");
        p.P("Remediation:").P("Run the following command:").P($"# chmod 600 /etc/file{i}");
    }
    var pdf = p.Build();
    Check("no code font: no line marked code", !Lines(pdf).Any(l => l.Code));
    var rep = Cis(pdf);
    Eq("no code font 8.2 check", R(rep, "8.2").Command, "stat -c '%a %U' /etc/file2");
    Eq("no code font 8.2 fix", R(rep, "8.2").Remediation, "chmod 600 /etc/file2");
    Check("no code font 8.2 needs review", R(rep, "8.2").Status == RuleStatus.NeedsReview && R(rep, "8.2").ReviewReason.Contains("normal font"), R(rep, "8.2").ReviewReason);
    Check("no code font note", rep.Notes.Any(n => n.Contains("normal font")));
});

// ---------------------------------------------------------------- 6. "fake bold": every glyph drawn twice
Case("fake bold", () =>
{
    var p = new Pdf();
    p.Twice("Test Benchmark");
    for (int i = 1; i <= 4; i++)
    {
        p.Twice($"9.{i} Ensure the bold heading {i} is read once (Automated)");
        p.P("Profile Applicability:").P("•  Level 1 - Server");
        p.P("Audit:").C($"# test -f /etc/bold{i}");
        p.P("Remediation:").C($"# touch /etc/bold{i}");
    }
    var rep = Cis(p.Build());
    Eq("fake bold title", R(rep, "9.2").Title, "Ensure the bold heading 2 is read once");
});

// ---------------------------------------------------------------- 7. a compliance scan report (Tenable layout) in a PDF
const string Cmd = "/sbin/modprobe -n -v cramfs 2>&1 | /bin/grep -E \"(install|blacklist)\" ; /bin/echo \"- the cramfs module check has finished for this host\"";
Case("compliance pdf", () =>
{
    // the PDF breaks lines at 100 characters, wherever that falls; a space that falls on a break is lost
    const int Width = 100;
    Check("compliance fixture: the policy copy loses a space at its break", ("Policy Value: cmd: " + Cmd)[Width] == ' ');
    Check("compliance fixture: the actual copy breaks inside a word", ("Actual Value: The command '" + Cmd)[Width] != ' ');
    var p = new Pdf(header: "Confidential", mono: true);
    p.P("Test Bank - Linux CIS Scan", 16);
    p.P("Generated on January 1, 2026");
    p.P("CIS_Test_Linux_v1.0.0_L1_Server.audit from CIS Test Linux v1.0.0");
    p.P("IP Address: 192.0.2.10");
    void Finding(string row, string name, string result, string[] actual, string[] policy, string[] solution)
    {
        p.P("Plugin Name          Severity     Protocol    Port    Exploit?");
        p.P(row);
        p.P("Plugin Output:");
        p.P("Check Name: " + name);
        p.P("Information: A test finding written for the importer tests.");
        p.P("Result: " + result);
        foreach (var l in Wrap("Actual Value: " + string.Join("\n", actual), Width)) p.P(l);
        foreach (var l in Wrap("Policy Value: " + string.Join("\n", policy), Width)) p.P(l);
        foreach (var l in Wrap("Solution: " + string.Join("\n", solution), Width)) p.P(l);
        p.P("See Also: https://example.org/benchmarks/1");
        p.P("Reference Information: 800-53|CM-7,CSCv8|4.8");
    }
    Finding("1.1.1 Ensure cramfs       High         TCP         0       No", "1.1.1 Ensure the cramfs module is disabled", "FAILED",
        new[] { $"The command '{Cmd}' returned :", "install /bin/true" },
        new[] { "cmd: " + Cmd, "expect: (?i)^\\h*install\\h+cramfs\\h+/bin/(true|false)\\b" },
        new[] { "Run the following command:", "# printf \"install cramfs /bin/false\\n\" >> /etc/modprobe.d/cramfs.conf" });
    Finding("1.2.1 Ensure repos     Medium       TCP         0       No", "1.2.1 Ensure package repositories are configured", "WARNING",
        new[] { "The command '/bin/dnf repolist' returned :", "repo id repo name" },
        new[] { "cmd: /bin/dnf repolist", "expect: ^Manual Review Required$" },
        new[] { "Configure your repositories according to site policy." });
    Finding("1.3.1 Ensure aide      High         TCP         0       No", "1.3.1 Ensure AIDE is installed", "FAILED",
        new[] { "The command script with multiple lines returned :", "fail - aide is not installed" },
        new[] { "cmd: multiple line script", "expect: ^pass$" },
        new[] { "Install AIDE:", "# dnf install aide" });
    Finding("6.2.1 Ensure passwords  High        TCP         0       No", "6.2.1 Ensure accounts have passwords", "FAILED",
        new[] { "The command '/bin/awk -F: '($2 == \"\") { print $1 }' /etc/shadow' returned :", "guest" },
        new[] { "cmd: /bin/awk -F: '($2 == \"\") { print $1 }' /etc/shadow", "not_expect: .+" },
        new[] { "Lock or set a password for these accounts." });
    Finding("1.4.1 Ensure boot      High         TCP         0       No", "1.4.1 Ensure the boot loader is owned by root", "PASSED",
        new[] { "The command 'stat /boot' returned :", "root" }, new[] { "cmd: stat /boot", "expect: root" }, new[] { "Nothing." });
    var pdf = p.Build();
    var lines = Lines(pdf);
    Check("compliance: detected", FormatDetector.DetectPdf(lines) == SourceKind.ComplianceReport, FormatDetector.DetectPdf(lines).ToString());
    var rep = ComplianceImporter.FromPdf(lines, "report.pdf");
    Check("compliance: 4 findings (passed skipped)", rep.Rules.Count == 4, rep.Rules.Count.ToString());
    var r1 = R(rep, "1.1.1");
    Eq("compliance 1.1.1 command rebuilt from both copies", r1.Command, Cmd);
    Check("compliance 1.1.1 regex mode", r1.Mode == CompareMode.Regex, r1.Mode.ToString());
    Eq("compliance 1.1.1 expected (PCRE -> ERE)", r1.Expected,
        "^[[:blank:]]*[iI][nN][sS][tT][aA][lL][lL][[:blank:]]+[cC][rR][aA][mM][fF][sS][[:blank:]]+/[bB][iI][nN]/([tT][rR][uU][eE]|[fF][aA][lL][sS][eE])([^[:alnum:]_]|$)");
    Check("compliance 1.1.1 severity", r1.Severity == Severity.High, r1.Severity.ToString());
    Check("compliance 1.1.1 linux + bash", r1.Target == OsTarget.Linux && r1.CheckShell == "bash", $"{r1.Target} {r1.CheckShell}");
    Eq("compliance 1.1.1 fix", r1.Remediation, "printf \"install cramfs /bin/false\\n\" >> /etc/modprobe.d/cramfs.conf");
    Check("compliance 1.1.1 needs review", r1.Status == RuleStatus.NeedsReview);
    Check("compliance 1.1.1 host", r1.Notes.Contains("192.0.2.10"), r1.Notes);
    var r2 = R(rep, "1.2.1");
    Check("compliance 1.2.1 manual", r2.Command.Length == 0 && r2.ManualCheck.Contains("/bin/dnf repolist"), r2.ManualCheck);
    Check("compliance 1.2.1 severity", r2.Severity == Severity.Medium, r2.Severity.ToString());
    var r3 = R(rep, "1.3.1");
    Check("compliance 1.3.1 no command", r3.Command.Length == 0 && r3.Notes.Contains("multi-line script"), r3.Notes);
    var r4 = R(rep, "6.2.1");
    Eq("compliance 6.2.1 not_expect", r4.Command, "{ /bin/awk -F: '($2 == \"\") { print $1 }' /etc/shadow\n} 2>&1 | grep -E -e '.+'");
    Check("compliance 6.2.1 empty expected", r4.Mode == CompareMode.Equals && r4.Expected == "");
    Check("compliance: passed note", rep.Notes.Any(n => n.Contains("1 check(s) that passed")), string.Join(" | ", rep.Notes));
});

// ---------------------------------------------------------------- 8. the same in .nessus and CSV exports (exact text, no page breaks)
Case("nessus", () =>
{
    var xml = """
        <?xml version="1.0" ?>
        <NessusClientData_v2 xmlns:cm="http://www.nessus.org/cm">
        <Report name="test"><ReportHost name="192.0.2.20"><HostProperties></HostProperties>
        <ReportItem port="0" svc_name="general" protocol="tcp" severity="3" pluginID="21157" pluginName="Unix Compliance Checks" pluginFamily="Policy Compliance">
        <cm:compliance-check-name>5.2.1 Ensure permissions on the SSH server configuration are configured</cm:compliance-check-name>
        <cm:compliance-result>FAILED</cm:compliance-result>
        <cm:compliance-info>The SSH server configuration must only be writable by root.</cm:compliance-info>
        <cm:compliance-policy-value>cmd: /usr/bin/stat -c '%a %U %G' /etc/ssh/sshd_config
        expect: ^600 root root$</cm:compliance-policy-value>
        <cm:compliance-actual-value>The command '/usr/bin/stat -c '%a %U %G' /etc/ssh/sshd_config' returned :

        644 root root</cm:compliance-actual-value>
        <cm:compliance-solution>Run the following commands:
        # chown root:root /etc/ssh/sshd_config
        # chmod u-x,go-rwx /etc/ssh/sshd_config</cm:compliance-solution>
        <cm:compliance-audit-file>CIS_Test_Linux_v1.0.0_L1_Server.audit</cm:compliance-audit-file>
        <risk_factor>High</risk_factor>
        </ReportItem>
        <ReportItem port="0" svc_name="general" protocol="tcp" severity="0" pluginID="21157" pluginName="Unix Compliance Checks" pluginFamily="Policy Compliance">
        <cm:compliance-check-name>5.2.2 Ensure SSH logging is configured</cm:compliance-check-name>
        <cm:compliance-result>PASSED</cm:compliance-result>
        <cm:compliance-policy-value>cmd: sshd -T | grep loglevel
        expect: INFO</cm:compliance-policy-value>
        </ReportItem>
        <ReportItem port="22" svc_name="ssh" protocol="tcp" severity="2" pluginID="70658" pluginName="SSH Server CBC Mode Ciphers Enabled" pluginFamily="Misc.">
        <synopsis>The SSH server is configured to use Cipher Block Chaining.</synopsis>
        <solution>Disable CBC mode cipher encryption.</solution>
        <risk_factor>Low</risk_factor>
        </ReportItem>
        </ReportHost></Report></NessusClientData_v2>
        """;
    var rep = ScannerImporters.FromNessus(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml)), "scan.nessus");
    var r = R(rep, "5.2.1");
    Eq("nessus 5.2.1 command", r.Command, "/usr/bin/stat -c '%a %U %G' /etc/ssh/sshd_config");
    Check("nessus 5.2.1 regex", r.Mode == CompareMode.Regex && r.Expected == "^600 root root$", $"{r.Mode} {r.Expected}");
    Eq("nessus 5.2.1 fix", r.Remediation, "chown root:root /etc/ssh/sshd_config\nchmod u-x,go-rwx /etc/ssh/sshd_config");
    Check("nessus 5.2.1 host", r.Notes.Contains("192.0.2.20"), r.Notes);
    Check("nessus passed skipped", rep.Rules.All(x => x.Id != "5.2.2"));
    Check("nessus ordinary finding kept", rep.Rules.Any(x => x.Id == "70658"));
});

Case("csv", () =>
{
    var cell = """
        "5.2.3 Ensure SSH root login is disabled" : [FAILED]

        Root login over SSH should be disabled.

        Solution:
        Edit /etc/ssh/sshd_config and set PermitRootLogin no

        Policy Value:
        cmd: /usr/sbin/sshd -T 2>/dev/null | /bin/grep -i '^permitrootlogin'
        expect: ^permitrootlogin\s+no$

        Actual Value:
        The command '/usr/sbin/sshd -T 2>/dev/null | /bin/grep -i '^permitrootlogin'' returned :

        permitrootlogin yes
        """;
    var csv = "Plugin,Plugin Name,Family,Severity,IP Address,Protocol,Port,Description\n" +
              "21157,Unix Compliance Checks,Policy Compliance,High,192.0.2.30,TCP,0,\"" + cell.Replace("\"", "\"\"") + "\"\n" +
              "70658,SSH Server CBC Mode Ciphers Enabled,Misc.,Low,192.0.2.30,TCP,22,The SSH server allows CBC ciphers.\n";
    Check("csv: detected as scanner table", FormatDetector.DetectText(".csv", csv) == SourceKind.ScannerCsv);
    var rep = ScannerImporters.FromScannerCsv(csv, "export.csv");
    var r = R(rep, "5.2.3");
    Eq("csv 5.2.3 command", r.Command, "/usr/sbin/sshd -T 2>/dev/null | /bin/grep -i '^permitrootlogin'");
    Eq("csv 5.2.3 expected", r.Expected, "^permitrootlogin[[:space:]]+no$");
    Check("csv ordinary row kept", rep.Rules.Any(x => x.Id == "70658" && x.Title == "SSH Server CBC Mode Ciphers Enabled"), string.Join(",", rep.Rules.Select(x => x.Id)));
});

// ---------------------------------------------------------------- 9. files that are not what they seem
Case("not cis", () =>
{
    var p = new Pdf();
    p.P("Quarterly newsletter", 16);
    for (int i = 0; i < 40; i++) p.P($"Paragraph {i}: nothing here is a recommendation, a finding or a command.");
    var lines = Lines(p.Build());
    Check("not cis: detected as other", FormatDetector.DetectPdf(lines) == SourceKind.OtherPdf);
    Throws("not cis: CIS reader explains", () => CisPdfImporter.Parse(lines, "n.pdf"), "No CIS recommendations");
    Throws("not cis: guide reader explains", () => ScannerImporters.FromOtherPdf(lines, "n.pdf"), "No findings");
});
Case("empty", () =>
{
    var b = new PdfDocumentBuilder();
    b.AddPage(PageSize.A4);
    var bytes = b.Build();
    Throws("empty pdf", () => Lines(bytes), "No text");
});
Throws("not a pdf", () => Lines(System.Text.Encoding.ASCII.GetBytes("this is not a PDF at all\n")), "could not be read");
Check("garbled: private-use glyphs", CisPdfImporter.Garbled(" "));
Check("garbled: plain text", !CisPdfImporter.Garbled("PermitRootLogin no"));

// ---------------------------------------------------------------- 10. pattern translation and the "check must only read" guard
foreach (var (pcre, ere) in new (string, string?)[]
{
    (@"^\h*0\b", "^[[:blank:]]*0([^[:alnum:]_]|$)"),
    (@"(?i)^\h*mac\h*=\h*([^#\n\r]+)?-128\b", "^[[:blank:]]*[mM][aA][cC][[:blank:]]*=[[:blank:]]*([^#]+)?-128([^[:alnum:]_]|$)"),
    (@"^[\s]*\*[\s]+hard[\s]+core[\s]+0[\s]*$", @"^[[:space:]]*\*[[:space:]]+hard[[:space:]]+core[[:space:]]+0[[:space:]]*$"),
    (@"^\d{2,}\s", "^[0-9]{2,}[[:space:]]"),
    (@"a.*?b", "a.*b"),
    (@"(?:yes|no)", "(yes|no)"),
    (@"[\-a]", "[a-]"),
    (@"[^\]x]", "[^]x]"),
    (@"\bword\b", "(^|[^[:alnum:]_])word([^[:alnum:]_]|$)"),
    (@"1\.2\/etc", @"1\.2/etc"),
    (@"(?i)[a-c]x", "[a-cA-C][xX]"),
    (@"^\S+\s+\w+$", "^[^[:space:]]+[[:space:]]+[[:alnum:]_]+$"),
    (@"foo(?=bar)", null), (@"(a)\1", null), (@"x\ny", null), (@"a*+", null), (@"[\S]", null), (@"\p{L}", null),
})
    Eq($"pcre {pcre}", ComplianceImporter.PcreToEre(pcre), ere);

foreach (var (cmd, changes) in new (string, bool)[]
{
    ("rpm -q gpg-pubkey --queryformat '%{name} --> %{summary}\\n'", false),
    ("ls /etc/hosts.equiv 2>/dev/null", false),
    ("grep -c x /etc/passwd >&2", false),
    ("lssec -f /etc/security/user -s default -a minlen", false),
    ("awk '$3 > 0 { print }' /etc/passwd", false),
    ("echo x > /etc/motd", true),
    ("cat a >> /etc/profile", true),
    ("/usr/bin/chuser account_locked=true bin", true),
    ("sh -c 'rm -rf /tmp/x'", true),
    ("no -p -o tcp_tcpsecure=7", true),
    ("no -o tcp_tcpsecure", false),
    ("sed -i 's/a/b/' /etc/x", true),
    ("systemctl is-enabled auditd", false),
    ("systemctl disable auditd", true),
})
    Check($"changes system: {cmd}", CisPdfImporter.ChangesSystem(cmd) == changes, $"expected {changes}");

// the two copies of a command, broken at different places, give the exact text back
{
    var a = new List<ComplianceFinding.Line> { new("echo one two", true), new("three four", false) };      // "two three" lost its space
    var b = new List<ComplianceFinding.Line> { new("echo one tw", true), new("o three four", false) };     // broken inside "two"
    Eq("rebuild from two copies", ComplianceImporter.Rebuild(a, b, out var sure), "echo one two three four");
    Check("rebuild sure", sure);
    ComplianceImporter.Rebuild(a, null, out var sure1);
    Check("rebuild alone is unsure", !sure1);
    Eq("rebuild keeps real newlines", ComplianceImporter.Rebuild(new() { new("a", false), new("b", false) }, null, out _), "a\nb");
}

// fleet dashboard: three servers, two runs each for two of them, drift, a stale one, a stray file
Case("dashboard", () =>
{
    var root = Path.Combine(Path.GetTempPath(), "sx-dash-" + Guid.NewGuid().ToString("N"));
    const string head = "\"schema_version\",\"seq\",\"id\",\"title\",\"severity\",\"time\",\"result\",\"detail\",\"rc\",\"seconds\",\"command\",\"expected\",\"output\",\"mode\",\"os\",\"timeout\",\"shell\"\n";
    void Run(string host, string stamp, params (string Id, string Res, string Sev)[] rules)
    {
        var dir = Path.Combine(root, host, $"scriptix_check_{host}_{stamp}");
        Directory.CreateDirectory(dir);
        var body = string.Concat(rules.Select((r, i) => $"\"3\",\"{i + 1}\",\"{r.Id}\",\"Rule <{r.Id}>\",\"{r.Sev}\",\"10:00:00\",\"{r.Res}\",\"\",\"0\",\"0\",\"true\",\"\",\"\",\"rc0\",\"any\",\"0\",\"sh\"\n"));
        File.WriteAllText(Path.Combine(dir, $"results_{host}_{stamp}.csv"), head + body);
    }
    try
    {
        Run("aix01", "20261201_100000", ("R1", "PASS", "high"), ("R2", "PASS", "medium"), ("R3", "FAIL", "low"));
        Run("aix01", "20261215_100000", ("R1", "FAIL", "high"), ("R2", "PASS", "medium"), ("R3", "PASS", "low"));
        Run("lnx01", "20261214_100000", ("R1", "FAIL", "high"), ("R2", "PASS", "medium"), ("R4", "SKIPPED", "low"));
        Run("old01", "20261101_100000", ("R1", "PASS", "high"));
        File.WriteAllText(Path.Combine(root, "results_bad.csv"), "x");
        var m = FleetDashboard.Build(new[] { root, root }, "Test <fleet>", 7, new DateTime(2026, 12, 16, 12, 0, 0));
        Check("dashboard hosts", m.Hosts.Count == 3, m.Hosts.Count.ToString());
        Check("dashboard runs deduplicated", m.Hosts.Sum(h => h.Runs.Count) == 4);
        Check("dashboard worst first", m.Hosts[0].Host == "lnx01", m.Hosts[0].Host);
        Check("dashboard host score", m.Hosts.First(h => h.Host == "aix01").Latest.Score == 66.7);
        Check("dashboard skipped ignored in score", m.Hosts.First(h => h.Host == "lnx01").Latest.Score == 50);
        Check("dashboard fleet score", m.FleetScore == 66.7, m.FleetScore?.ToString() ?? "null");   // 4 passed / 6 decided
        Check("dashboard stale", m.Hosts.Single(h => h.Stale).Host == "old01");
        Check("dashboard drift", m.Drift.Count == 2 && m.Drift[0].Id == "R1" && m.Drift[0].Before == "PASS" && m.Drift[0].Now == "FAIL");
        Check("dashboard top failure", m.TopFailures.Count == 1 && m.TopFailures[0].Id == "R1" && m.TopFailures[0].Hosts.Count == 2);
        Check("dashboard stray file listed", m.Skipped.Count == 1 && m.Skipped[0].Contains("results_bad.csv"));
        var html = FleetDashboard.Html(m);
        Check("dashboard html escapes", html.Contains("Rule &lt;R1&gt;") && html.Contains("Test &lt;fleet&gt;") && !html.Contains("Rule <R1>"));
        Check("dashboard html self-contained", !html.Contains("http://") && !html.Contains("https://") && !html.Contains("<link") && !html.Contains(" src="));
        Check("dashboard sparkline", html.Contains("<polyline"));
        var json = System.Text.Json.JsonDocument.Parse(FleetDashboard.Json(m)).RootElement;
        Check("dashboard json", json.GetProperty("fleet").GetProperty("hosts").GetInt32() == 3 && json.GetProperty("drift").GetArrayLength() == 2);
        var empty = FleetDashboard.Build(new[] { Path.Combine(root, "aix01", "nothing-here-" + Guid.NewGuid().ToString("N")[..4]) is var e && Directory.CreateDirectory(e) != null ? e : e });
        Check("dashboard empty", empty.Hosts.Count == 0 && empty.FleetScore == null && FleetDashboard.Html(empty).Contains("No results files were found"));
    }
    finally { Directory.Delete(root, true); }
});

// patch planner: valid kits round-trip through the rules importer; unsafe input is refused
Case("patch planner", () =>
{
    foreach (var pm in new[] { "dnf", "yum", "apt", "zypper" })
    {
        var plan = PatchPlanner.Plan(new PatchOptions("linux", pm, "security", Reboot: "if-needed"));
        var rep = RuleImporter.FromCsv(PatchPlanner.Csv(plan), "patch.csv");
        Check($"patch {pm}: every step imports", rep.Rules.Count == plan.Count && rep.Rules.All(r => r.Remediation.Length > 0), rep.ToText());
        Check($"patch {pm}: commands survive the CSV", rep.Rules.Select(r => r.Remediation).SequenceEqual(plan.Select(r => r.Fix)));
        Check($"patch {pm}: prechecks first", plan[0].Id == "PATCH-LNX-01" && plan[1].Id == "PATCH-LNX-02");
        Check($"patch {pm}: no blocking problems", !Validator.Blocking(ScriptBuilder.ApplyItems(rep.Rules)).Any(), string.Join("; ", Validator.Blocking(ScriptBuilder.ApplyItems(rep.Rules))));
    }
    Check("patch dnf: undo uses the recorded transaction", PatchPlanner.Plan(new PatchOptions("linux", "dnf")).Any(r => r.Undo.Contains("history undo") && r.Fix.Contains("/var/lib/scriptix/patch_txn")));
    Check("patch apt: no fake undo", PatchPlanner.Plan(new PatchOptions("linux", "apt")).All(r => r.Undo.Length == 0));
    var aix = PatchPlanner.Plan(new PatchOptions("aix", Source: "/mnt/lpp/73", Level: "7300-03-01-2446", Ifixes: new[] { "/tmp/IJ1s1a.1.epkg.Z", "/tmp/x.epkg.Z=IJ2s2b" }, AltDisk: "hdisk1"));
    Check("patch aix: ifix labels", aix.Any(r => r.Undo == "emgr -r -L IJ1s1a") && aix.Any(r => r.Undo == "emgr -r -L IJ2s2b"));
    Check("patch aix: clone before the update", aix.FindIndex(r => r.Id == "PATCH-AIX-05") < aix.FindIndex(r => r.Id == "PATCH-AIX-11"));
    Check("patch aix: re-runnable", aix.Single(r => r.Id == "PATCH-AIX-11").Fix.StartsWith("oslevel -s | grep -q") && aix.Where(r => r.Id.StartsWith("PATCH-AIX-IF-")).All(r => r.Fix.StartsWith("emgr -l -L")));
    Check("patch aix: verify and reboot last", aix[^2].Id == "PATCH-AIX-90" && aix[^1].Id == "PATCH-AIX-95");
    var aixRep = RuleImporter.FromCsv(PatchPlanner.Csv(aix), "p.csv");
    Check("patch aix: imports", aixRep.Rules.Count == aix.Count && aixRep.Rules.All(r => r.Target == OsTarget.AIX));
    void Bad(string name, PatchOptions o) { try { PatchPlanner.Plan(o); Check(name, false, "accepted"); } catch (ArgumentException) { Check(name, true); } }
    Bad("patch refuses shell characters in --source", new PatchOptions("aix", Source: "/x;rm -rf /", Level: "7300-01-01"));
    Bad("patch refuses shell characters in --ifix", new PatchOptions("aix", Ifixes: new[] { "/tmp/a$(id).epkg.Z" }));
    Bad("patch refuses a bad label", new PatchOptions("aix", Ifixes: new[] { "/tmp/a.epkg.Z=x y" }));
    Bad("patch refuses --source without --level", new PatchOptions("aix", Source: "/mnt/x"));
    Bad("patch refuses a bad --alt-disk", new PatchOptions("aix", Ifixes: new[] { "/tmp/a.epkg.Z" }, AltDisk: "/dev/sda"));
    Bad("patch refuses an unknown package manager", new PatchOptions("linux", "pacman"));
    Bad("patch refuses AIX options on Linux", new PatchOptions("linux", "dnf", Ifixes: new[] { "/tmp/a.epkg.Z" }));
    Bad("patch refuses an unknown os", new PatchOptions("solaris"));
    var rb = PatchPlanner.Runbook(new PatchOptions("linux", "apt"), PatchPlanner.Plan(new PatchOptions("linux", "apt")), "patch_plan.csv");
    Check("patch runbook: waves, approval, rollback", rb.Contains("## Waves") && rb.Contains("scriptix-cli approve") && rb.Contains("no transaction undo"));
});

// approval in C#: written by Approve, read by Verify; refuses the author's key, other scripts and expiry
Case("approval", () =>
{
    var d = Path.Combine(Path.GetTempPath(), "sx-appr-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(d);
    try
    {
        var s = Path.Combine(d, "a.sh"); File.WriteAllText(s, "#!/bin/sh\necho hi\n");
        ScriptSigner.GenerateKeyPair(Path.Combine(d, "author.key"), Path.Combine(d, "author.pem"));
        ScriptSigner.GenerateKeyPair(Path.Combine(d, "appr.key"), Path.Combine(d, "appr.pem"));
        ScriptSigner.Sign(s, Path.Combine(d, "author.key"), signer: "author");
        var (path, info) = ScriptApproval.Approve(s, Path.Combine(d, "appr.key"), "CHG-1", "Pat Q", TimeSpan.FromHours(2));
        Check("approval written", File.Exists(path) && info.Ticket == "CHG-1");
        var v = ScriptApproval.Verify(s, Path.Combine(d, "appr.pem"));
        Check("approval verifies", v.Approver == "Pat Q" && v.KeyId == info.KeyId);
        Throws("approval: wrong key", () => ScriptApproval.Verify(s, Path.Combine(d, "author.pem")), "not signed by this key");
        Throws("approval: expired", () => ScriptApproval.Verify(s, Path.Combine(d, "appr.pem"), nowUtc: DateTime.UtcNow.AddHours(3)), "expired");
        File.AppendAllText(s, "echo more\n");
        Throws("approval: script changed", () => ScriptApproval.Verify(s, Path.Combine(d, "appr.pem")), "another script");
        try { ScriptApproval.Approve(s, Path.Combine(d, "author.key"), "", "me", TimeSpan.FromHours(1)); Check("approval: author key refused", false, "accepted"); }
        catch (InvalidOperationException e) { Check("approval: author key refused", e.Message.Contains("second person")); }
        try { ScriptApproval.Approve(s, Path.Combine(d, "appr.key"), "CHG 1;x", "me", TimeSpan.FromHours(1)); Check("approval: bad ticket refused", false, "accepted"); }
        catch (ArgumentException) { Check("approval: bad ticket refused", true); }
        Check("approval validity parsing", ScriptApproval.ParseValidity("90m") == TimeSpan.FromMinutes(90) && ScriptApproval.ParseValidity("3d") == TimeSpan.FromDays(3) && ScriptApproval.ParseValidity("8") == TimeSpan.FromHours(8));
    }
    finally { Directory.Delete(d, true); }
});

Console.WriteLine($"{checks} checks, {failures.Count} failed");
foreach (var f in failures) Console.WriteLine("FAIL " + f);
return failures.Count == 0 ? 0 : 1;

// a long text broken into lines of at most `width` characters wherever that falls (as report generators do); a space on a break is lost
static IEnumerable<string> Wrap(string text, int width)
{
    foreach (var para in text.Split('\n'))
    {
        var t = para;
        while (t.Length > width) { yield return t[..width]; t = t[width..].TrimStart(' '); }
        if (t.Length > 0) yield return t;
    }
}

/// <summary>Builds a simple multi-page PDF: body text in Helvetica (or Courier), commands in Courier, a running header and page numbers.</summary>
sealed class Pdf
{
    readonly PdfDocumentBuilder b = new();
    readonly PdfDocumentBuilder.AddedFont body, bold, code;
    readonly string? header;
    PdfPageBuilder page = null!;
    double y;
    int number;

    public Pdf(string? header = "Test Hardening Benchmark - running header", bool mono = false)
    {
        this.header = header;
        body = b.AddStandard14Font(mono ? Standard14Font.Courier : Standard14Font.Helvetica);
        bold = b.AddStandard14Font(mono ? Standard14Font.CourierBold : Standard14Font.HelveticaBold);
        code = b.AddStandard14Font(Standard14Font.Courier);
        NewPage();
    }

    void NewPage()
    {
        page = b.AddPage(PageSize.A4);
        number++;
        y = 770;
        if (header != null) page.AddText(header, 8, new PdfPoint(50, 812), body);
        page.AddText($"Page {number}", 8, new PdfPoint(280, 25), body);
    }

    Pdf Line(string text, PdfDocumentBuilder.AddedFont font, double size, double x, double shift = 0)
    {
        if (y < 70) NewPage();
        if (text.Length > 0)
        {
            page.AddText(text, size, new PdfPoint(x, y), font);
            if (shift > 0) page.AddText(text, size, new PdfPoint(x + shift, y), font);
        }
        y -= size + 5;
        return this;
    }

    public Pdf P(string text, double size = 8) => Line(text, body, size, 50);
    public Pdf B(string text, double size = 11) => Line(text, bold, size, 50);
    public Pdf C(string text) => Line(text, code, 8, 60);
    public Pdf Twice(string text) => Line(text, bold, 11, 50, 0.3);
    public byte[] Build() => b.Build();
}
