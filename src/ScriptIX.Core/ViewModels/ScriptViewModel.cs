using System.Collections.ObjectModel;
using ScriptIX.Mvvm;
using ScriptIX.Packaging;

namespace ScriptIX.ViewModels;

public sealed class ScriptViewModel : ViewModelBase
{
    readonly List<ScriptJob> jobs = new();
    GeneratedScript? selected;
    bool stopOnFail, redact = true, aixStrict, maxCompatibility;
    string maxCompatibilityProfile = "Auto";
    int timeoutSeconds = 60;
    IReadOnlyList<RunStep> steps = Array.Empty<RunStep>();

    public ObservableCollection<GeneratedScript> Scripts { get; } = new();
    public ObservableCollection<string> Notes { get; } = new();
    public IReadOnlyList<int> TimeoutChoices { get; } = new[] { 0, 10, 30, 60, 120, 300, 600, 1800 };
    public IReadOnlyList<string> MaxCompatibilityProfiles { get; } = new[] {
        "Auto", "AIX", "Ubuntu", "Debian", "RHEL", "CentOS", "Rocky Linux", "AlmaLinux", "Oracle Linux", "Amazon Linux", "Fedora", "Alpine",
        "SUSE Linux Enterprise", "openSUSE", "Solaris", "Illumos", "FreeBSD", "OpenBSD", "NetBSD", "Generic POSIX Unix"
    };

    public RelayCommand SaveCommand { get; }
    public RelayCommand SaveAllCommand { get; }
    public RelayCommand SavePackagesCommand { get; }
    public RelayCommand CopyCommand { get; }
    public RelayCommand CopyHashCommand { get; }
    public RelayCommand CopyPasteBlockCommand { get; }
    public RelayCommand HandoffCommand { get; }
    public RelayCommand EmailCommand { get; }
    public RelayCommand EmailFillCommand { get; }
    public RelayCommand EmailOpenCommand { get; }
    public RelayCommand EmailSaveCommand { get; }
    public RelayCommand EmailMailToCommand { get; }
    public RelayCommand EmailCloseCommand { get; }
    public RelayCommand CopyTextCommand { get; }

    public RelayCommand SshCommand { get; }
    public RelayCommand SshRunCommand { get; }
    public RelayCommand SshKeyCommand { get; }
    public RelayCommand SshResultsCommand { get; }
    public RelayCommand SshCloseCommand { get; }

    public event EventHandler? OptionsChanged;
    /// Raised with the results file an SSH run brought back.
    public event Action<string>? ResultsReady;

    public ScriptViewModel(AppServices s) : base(s)
    {
        SaveCommand = new RelayCommand(() => Safe("saving the script", () => SaveOne(SelectedScript)), () => SelectedScript != null);
        SaveAllCommand = new RelayCommand(SaveAllToFolder, () => Scripts.Count > 0);
        SavePackagesCommand = new RelayCommand(SavePackages);
        CopyCommand = new RelayCommand(() => Copy(SelectedScript?.Content, "Script copied. Paste it into a file on the server with LF line endings."), () => SelectedScript != null);
        CopyHashCommand = new RelayCommand(() => Copy(SelectedScript?.Sha256, "SHA-256 copied."), () => SelectedScript != null);
        CopyTextCommand = new RelayCommand(p => Copy(p as string, "Command copied."));
        CopyPasteBlockCommand = new RelayCommand(CopyPasteBlock, () => SelectedScript != null);
        HandoffCommand = new RelayCommand(() => Safe("making the hand-carry folder", MakeHandoff), () => SelectedScript != null);
        EmailCommand = new RelayCommand(() => { SshOpen = false; if (!EmailOpen && emailAuto) FillEmail(); EmailOpen = !EmailOpen; }, () => SelectedScript != null);
        EmailFillCommand = new RelayCommand(FillEmail);
        EmailOpenCommand = new RelayCommand(() => Safe("creating the e-mail", OpenEmail), () => Scripts.Count > 0);
        EmailSaveCommand = new RelayCommand(() => Safe("saving the e-mail", SaveEmail), () => Scripts.Count > 0);
        EmailMailToCommand = new RelayCommand(() => Safe("opening your mail app", () =>
        {
            S.Shell.OpenFile(EmailDraft.MailTo(EmailTo, EmailSubject, EmailBody));
            Status("Mail app opened without the attachment (links can't carry files). Attach the saved .sh yourself, or use Open in mail app.");
        }));
        EmailCloseCommand = new RelayCommand(() => EmailOpen = false);
        SshCommand = new RelayCommand(() => { EmailOpen = false; SshOpen = !SshOpen; }, () => SelectedScript != null);
        SshCloseCommand = new RelayCommand(() => SshOpen = false);
        SshKeyCommand = new RelayCommand(() => { if (S.Dialogs.PickFile("All files|*.*", "Pick your private key file") is { } p) SshKey = p; });
        SshRunCommand = new RelayCommand(() => Safe("starting ssh", RunSsh), () => SelectedScript != null);
        SshResultsCommand = new RelayCommand(() => Safe("opening the results", OpenSshResults), () => sshFolder.Length > 0);
    }

    public GeneratedScript? SelectedScript
    {
        get => selected;
        set
        {
            if (!Set(ref selected, value)) return;
            Steps = value == null ? Array.Empty<RunStep>() : BuildSteps(value);
            OnPropertyChanged(nameof(HasScript));
            SaveCommand.RaiseCanExecuteChanged();
            CopyCommand.RaiseCanExecuteChanged();
            CopyHashCommand.RaiseCanExecuteChanged();
            CopyPasteBlockCommand.RaiseCanExecuteChanged();
            HandoffCommand.RaiseCanExecuteChanged();
            EmailCommand.RaiseCanExecuteChanged();
            SshCommand.RaiseCanExecuteChanged();
            SshRunCommand.RaiseCanExecuteChanged();
        }
    }

    // ---------- run over SSH: ssh runs in a console window; passwords are typed there and never seen here ----------
    bool sshOpen, sshSudo;
    string sshHosts = "", sshUser = "root", sshPort = "22", sshKey = "", sshFolder = "", sshJump = "", sshOptions = "", sshScriptArguments = "";
    bool sshPutty;
    public bool SshOpen { get => sshOpen; set { if (Set(ref sshOpen, value)) OnPropertyChanged(nameof(ShowSteps)); } }
    public string SshHosts { get => sshHosts; set => Set(ref sshHosts, value ?? ""); }
    public string SshUser { get => sshUser; set => Set(ref sshUser, value ?? ""); }
    public string SshPort { get => sshPort; set => Set(ref sshPort, value ?? ""); }
    public string SshKey { get => sshKey; set => Set(ref sshKey, value ?? ""); }
    public bool SshSudo { get => sshSudo; set => Set(ref sshSudo, value); }
    public string SshJump { get => sshJump; set => Set(ref sshJump, value ?? ""); }
    public string SshOptions { get => sshOptions; set => Set(ref sshOptions, value ?? ""); }
    /// <summary>Supplied by the main window: the --collect options of the destinations that are switched on (empty = none).</summary>
    public Func<string>? DeliveryArguments { get; set; }
    public string SshScriptArguments { get => sshScriptArguments; set => Set(ref sshScriptArguments, value ?? ""); }
    public bool SshPutty { get => sshPutty; set => Set(ref sshPutty, value); }

    internal static bool IsCheck(GeneratedScript g) => g.Kind is "check" or "oscap";

    void RunSsh()
    {
        var g = SelectedScript;
        if (g == null) return;
        int.TryParse(sshPort.Trim(), out var port);
        var target = new SshTarget(sshHosts, sshUser.Trim(), port, sshKey.Trim(), sshSudo, SshTransfer.Auto, sshJump.Trim(), sshOptions.Trim(), sshPutty ? SshClient.Putty : SshClient.OpenSsh);
        SshRun.Check(target);
        if (target.KeyFile.Length > 0 && !S.Files.Exists(target.KeyFile)) throw new FormatException("The key file is missing.");
        var delivery = DeliveryArguments?.Invoke() ?? "";
        var scriptArgs = (SshRun.ParseScriptArguments(SshScriptArguments) + " " + SshRun.ParseScriptArguments(delivery)).Trim();
        var argTokens = scriptArgs.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool asksNoSnapshot = argTokens.Contains("--no-snapshot", StringComparer.Ordinal) && !argTokens.Contains("--dry-run", StringComparer.Ordinal);
        bool asksNoRollback = (g.Content.Contains("ROLLBACK='off'", StringComparison.Ordinal) || argTokens.Contains("--rollback=off", StringComparer.Ordinal)) && !IsCheck(g) && !argTokens.Contains("--dry-run", StringComparer.Ordinal);
        if ((asksNoSnapshot || asksNoRollback) && !IsCheck(g) && !S.Dialogs.ConfirmTypedTwice(
            "EXTREME RISK — disable recovery protection?",
            "EXTREMELY RISKY: you are requesting to disable the pre-change configuration snapshot and/or automatic rollback. This can make recovery impossible. Type exact uppercase YES in both fields to send the request. The target server will ask for separate YES-twice confirmations again; -y cannot bypass them.",
            "YES")) return;
        var hosts = SshRun.Hosts(sshHosts);
        if (!IsCheck(g) && !S.Dialogs.Confirm($"{g.FileName} changes the server. It will run on:\n\n{string.Join("\n", hosts.Take(15))}" +
            (hosts.Count > 15 ? $"\n... and {hosts.Count - 15} more" : "") + "\n\nThe script asks again in the window before it changes anything. Continue?")) return;
        var pick = SshTransfers.Ask(S.Dialogs, hosts.Count, false);
        if (pick == null) return;
        target = target with { Transfer = pick.Value.Method };
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var dir = Path.Combine(global::ScriptIX.AppPaths.DataDir, "ssh", stamp);
        S.Files.WriteAllText(Path.Combine(dir, g.FileName), g.Content);
        string signature;
        try { signature = ScriptSigner.SignIfConfigured(Path.Combine(dir, g.FileName)); }
        catch (Exception e) when (e is IOException or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            S.Dialogs.Message("The script could not be signed: " + e.Message + "\n\nNothing was sent. Fix the signing key in " + ScriptSigner.ConfigPath + ", or remove that file to send an unsigned script.");
            return;
        }
        var bat = Path.Combine(dir, "run.cmd");
        S.Files.WriteAllText(bat, SshRun.Batch(target, g.FileName, IsCheck(g), stamp, scriptArgs, signature));
        sshFolder = dir;
        SshResultsCommand.RaiseCanExecuteChanged();
        S.Shell.RunInWindow(bat);
        Status("ssh runs in its own window. Type the password there. When it has finished, press Open the results.");
    }

    // ---------- no connection from this PC: a folder to carry, paste parts for a console, or a download from this PC ----------
    void MakeHandoff()
    {
        var g = SelectedScript;
        if (g == null) return;
        var pick = S.Dialogs.Pick("Without a connection",
            "ScriptIX makes one folder with the script, run.sh (checks the script, runs it and keeps the results), instructions, and the same files as small parts to paste into a console (HMC, iDRAC, serial).\n\nHow big should one paste part be?",
            new[]
            {
                new ChoiceOption("Normal (12 KB)", "Good for most consoles and ssh sessions."),
                new ChoiceOption("Small (4 KB)", "For a slow or lossy console, such as an HMC virtual terminal."),
                new ChoiceOption("Smaller text (gzip)", "Compressed. The server needs gzip, which AIX does not have unless installed."),
            }, 0);
        if (pick is not { } p) return;
        var root = S.Dialogs.PickFolder("Pick a folder to put the hand-carry folder in");
        if (root == null) return;
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var opt = new HandoffOptions(stamp, p.Index == 2, p.Index == 1 ? 4 : 12);
        var files = Handoff.Build(SshRun.Script(g.FileName, IsCheck(g)), new System.Text.UTF8Encoding(false).GetBytes(g.Content), opt);
        var dir = Path.Combine(root, "scriptix_handoff_" + stamp);
        foreach (var (name, data) in files) S.Files.WriteAllBytes(Path.Combine(dir, name.Replace('/', Path.DirectorySeparatorChar)), data);
        S.Shell.OpenFolder(dir);
        Status($"Hand-carry folder ready ({files.Count} files). Open README.txt in it. Bring the results_*.csv back and drop it on this window.");
        var cli = Path.Combine(AppContext.BaseDirectory, "scriptix-cli.exe");
        if (S.Files.Exists(cli) && S.Dialogs.Confirm("Let the servers download these files from this PC now?\n\nA window opens, prints the commands to type on the server and serves the folder for 30 minutes. It is plain http: use it on a network you trust."))
        {
            var bat = Path.Combine(global::ScriptIX.AppPaths.DataDir, "ssh", stamp, "serve.cmd");
            S.Files.WriteAllText(bat, $"@echo off\r\n\"{cli}\" serve \"{dir}\" --port 8080 --minutes 30\r\npause\r\n");
            S.Shell.RunInWindow(bat);
        }
    }

    void OpenSshResults()
    {
        var found = Directory.Exists(sshFolder) ? Directory.GetFiles(sshFolder, "results_*.csv") : Array.Empty<string>();
        if (found.Length == 0) { S.Dialogs.Message("No results yet. Wait until the ssh window says Finished."); return; }
        if (found.Length == 1) { ResultsReady?.Invoke(found[0]); return; }
        S.Shell.OpenFolder(sshFolder);
        Status($"{found.Length} results files are in the folder. Drop one on the window to open it.");
    }

// ---------- e-mail ----------
    bool emailOpen, emailAll = true, emailAsTxt, emailAuto = true;   // emailAuto: subject/body untouched by the user
    string emailTo = "", emailSubject = "", emailBody = "";
    public bool EmailOpen { get => emailOpen; set { if (Set(ref emailOpen, value)) OnPropertyChanged(nameof(ShowSteps)); } }
    public bool ShowSteps => !emailOpen && !sshOpen;
    public string EmailTo { get => emailTo; set => Set(ref emailTo, value ?? ""); }
    public string EmailSubject { get => emailSubject; set { if (Set(ref emailSubject, value ?? "")) emailAuto = false; } }
    public string EmailBody { get => emailBody; set { if (Set(ref emailBody, value ?? "")) emailAuto = false; } }
    /// <summary>Attach every script (apply, check, undo), not just the selected one.</summary>
    public bool EmailAll { get => emailAll; set { if (Set(ref emailAll, value) && emailAuto) FillEmail(); } }
    /// <summary>Attach as name.sh.txt: strict mail filters drop .sh attachments.</summary>
    public bool EmailAsTxt { get => emailAsTxt; set { if (Set(ref emailAsTxt, value) && emailAuto) FillEmail(); } }

    IReadOnlyList<GeneratedScript> EmailScripts() =>
        emailAll ? Scripts.ToList() : SelectedScript != null ? new[] { SelectedScript } : Array.Empty<GeneratedScript>();

    void FillEmail()
    {
        var list = EmailScripts();
        EmailSubject = EmailDraft.AutoSubject(list);
        EmailBody = EmailDraft.AutoBody(list, emailAsTxt);
        emailAuto = true;
    }

    string WriteEml(string path)
    {
        var list = EmailScripts();
        S.Files.WriteAllText(path, EmailDraft.Build(EmailTo, EmailSubject, EmailBody, list, emailAsTxt));
        return path;
    }

    void OpenEmail()
    {
        if (EmailScripts().Count == 0) return;
        var dir = Path.Combine(Path.GetTempPath(), "ScriptIX", "mail");
        var path = WriteEml(Path.Combine(dir, $"ScriptIX_{DateTime.Now:yyyyMMdd_HHmmss}.eml"));
        try { S.Shell.OpenFile(path); }
        catch (System.ComponentModel.Win32Exception)
        {
            S.Dialogs.Message("No mail app is set up to open .eml files on this PC.\n\nUse Save .eml and open it in your mail app, or use Open without attachment.");
            return;
        }
        Status("Draft opened in your mail app with the script(s) attached. Check it and press Send there. ScriptIX sends nothing itself.");
    }

    void SaveEmail()
    {
        if (EmailScripts().Count == 0) return;
        var path = S.Dialogs.PickSavePath($"ScriptIX_{DateTime.Now:yyyyMMdd_HHmm}.eml", "E-mail draft (*.eml)|*.eml");
        if (path == null) return;
        WriteEml(path);
        Status($"Saved {Path.GetFileName(path)}. Open it in Outlook, Thunderbird or Mail to send it.");
    }

    public IReadOnlyList<RunStep> Steps { get => steps; private set => Set(ref steps, value); }
    public bool HasScript => selected != null;
    public bool IsEmpty => Scripts.Count == 0;
    public bool HasNotes => Notes.Count > 0;
    public bool HasUnsaved => Scripts.Any(x => !x.Saved);

    // ---------- production safety (written into apply scripts; check scripts never get it) ----------
    public sealed record RollbackOption(string Code, string Text);
    public IReadOnlyList<RollbackOption> RollbackChoices { get; } = new[]
    {
        new RollbackOption("off", "Off (EXTREME RISK — two YES confirmations required)"),
        new RollbackOption("health", "If the health check fails"),
        new RollbackOption("fail", "If a command fails or the health check fails"),
    };
    public IReadOnlyList<int> ConfirmChoices { get; } = new[] { 0, 60, 120, 300, 600 };
    bool prodMode;
    string rollbackMode = "fail", healthCommand = "", snapshotPaths = "";
    int confirmSeconds;

    /// <summary>Every modifying script takes a pre-change configuration snapshot. Read-only scripts do not.</summary>
    public bool SnapshotOn => true;
    /// <summary>Production guard: stop at the first failure and require the host name before applying changes.</summary>
    public bool ProdMode
    {
        get => prodMode;
        set
        {
            if (!Set(ref prodMode, value)) return;
            if (value && rollbackMode == "off") { rollbackMode = "fail"; OnPropertyChanged(nameof(RollbackMode)); }
            Regenerate();
        }
    }
    public bool SnapshotEditable => false;
    public string RollbackMode
    {
        get => rollbackMode;
        set
        {
            var next = (value ?? "fail").Trim().ToLowerInvariant();
            if (next == "off" && rollbackMode != "off" && !S.Dialogs.ConfirmTypedTwice(
                "EXTREME RISK — disable automatic rollback?",
                "If a command fails, ScriptIX will not automatically restore the pre-change configuration snapshot and its recorded helper changes. The snapshot remains enabled. Only continue if you have an independent verified backup and a tested recovery plan. The target server will ask you to type YES twice again.",
                "YES"))
            {
                OnPropertyChanged(nameof(RollbackMode));
                return;
            }
            if (Set(ref rollbackMode, next)) Regenerate();
        }
    }
    public int ConfirmSeconds { get => confirmSeconds; set { if (Set(ref confirmSeconds, Math.Clamp(value, 0, 86400))) Regenerate(); } }
    public string HealthCommand { get => healthCommand; set { if (Set(ref healthCommand, value ?? "")) Regenerate(); } }
    public string SnapshotPaths { get => snapshotPaths; set { if (Set(ref snapshotPaths, value ?? "")) Regenerate(); } }

    SafetyOptions Safety() => new(true, prodMode, rollbackMode, confirmSeconds, healthCommand.Trim(), snapshotPaths.Trim());

    public bool StopOnFail { get => stopOnFail; set { if (Set(ref stopOnFail, value)) Regenerate(); } }
    public bool Redact { get => redact; set { if (Set(ref redact, value)) Regenerate(); } }
    public bool AixStrict { get => aixStrict; set { if (Set(ref aixStrict, value)) Regenerate(); } }
    public bool MaxCompatibility { get => maxCompatibility; set { if (Set(ref maxCompatibility, value)) Regenerate(); } }
    public string MaxCompatibilityProfile { get => maxCompatibilityProfile; set { if (Set(ref maxCompatibilityProfile, value ?? "Auto")) Regenerate(); } }
    public int TimeoutSeconds { get => timeoutSeconds; set { if (Set(ref timeoutSeconds, Math.Clamp(value, 0, 86400))) Regenerate(); } }

    public void SetOptions(bool stop, int timeout, bool red, bool strictAix = false, bool maxCompat = false, string maxProfile = "Auto")
    {
        stopOnFail = stop; timeoutSeconds = Math.Clamp(timeout, 0, 86400); redact = red; aixStrict = strictAix; maxCompatibility = maxCompat; maxCompatibilityProfile = maxProfile;
        OnPropertyChanged(nameof(StopOnFail)); OnPropertyChanged(nameof(TimeoutSeconds));
        OnPropertyChanged(nameof(Redact)); OnPropertyChanged(nameof(AixStrict));
        OnPropertyChanged(nameof(MaxCompatibility)); OnPropertyChanged(nameof(MaxCompatibilityProfile));
    }

    public void Show(IEnumerable<ScriptJob> newJobs, IEnumerable<string> notes)
    {
        jobs.Clear();
        jobs.AddRange(newJobs);
        Notes.Clear();
        foreach (var n in notes) Notes.Add(n);
        OnPropertyChanged(nameof(HasNotes));
        Build(null);
    }

    void Regenerate()
    {
        OptionsChanged?.Invoke(this, EventArgs.Empty);
        if (jobs.Count == 0) return;
        Safe("rebuilding the script", () => Build(SelectedScript?.FileName));
        Status("Script rebuilt with the new options. Save it again before copying it to the server.");
    }

    void Build(string? keepSelected)
    {
        Scripts.Clear();
        var safety = Safety();
        foreach (var j in jobs)
            Scripts.Add(ScriptBuilder.Build(j, new ScriptOptions(j.Kind, stopOnFail || prodMode, j.RequireRoot, timeoutSeconds, redact, j.ReadOnly, aixStrict, maxCompatibility, maxCompatibilityProfile), safety));
        SelectedScript = Scripts.FirstOrDefault(x => x.FileName == keepSelected) ?? Scripts.FirstOrDefault();
        if (SelectedScript != null) Steps = BuildSteps(SelectedScript);
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasUnsaved));
        SaveAllCommand.RaiseCanExecuteChanged();
        EmailOpenCommand.RaiseCanExecuteChanged();
        EmailSaveCommand.RaiseCanExecuteChanged();
        if (emailAuto && emailSubject.Length > 0) FillEmail();   // keep the auto text in step with new scripts
    }

    static IReadOnlyList<RunStep> BuildSteps(GeneratedScript g)
    {
        var f = g.FileName;
        var steps = new List<(string What, string Cmd)>
        {
            ("Copy to the server", $"scp {f} root@SERVER:/root/"),
            ("Verify", $"sh {f} --verify"),
            ("Self-test (first time on a new OS)", $"sh {f} --selftest"),
        };
        if (IsCheck(g))
            steps.Add(("Run the checks", $"sh {f} -y"));
        else
        {
            steps.Add(("Config backup only (no change)", $"sh {f} --snapshot-only"));
            steps.Add(("Preview", $"sh {f} --dry-run"));
            steps.Add(("Apply", $"sh {f}"));
            steps.Add(("Undo the recorded changes", $"sh {f} --undo scriptix_{g.Kind}_*/changes_*.manifest"));
            steps.Add(("Put every config file back", $"sh {f} --restore-snapshot scriptix_{g.Kind}_*/snapshot"));
        }
        steps.Add(("Bring the results back", $"scp root@SERVER:/root/scriptix_{g.Kind}_*/results_*.csv ."));
        return steps.Select((s, i) => new RunStep((i + 1).ToString(), s.What, s.Cmd)).ToList();
    }

void CopyPasteBlock()
    {
        var g = SelectedScript;
        if (g == null) return;
        var warn = PasteBlock.Warnings(g);
        var msg = $"Ready to paste: in your SSH session (in the folder you want, as root or with sudo -s) paste it. It writes {g.FileName}, checks its hash" +
                  (IsCheck(g) ? "." : " and runs --dry-run. Nothing is changed.");
        if (warn.Count > 0) msg += $" Careful: {string.Join("; ", warn)}. If --verify fails, use Save .sh and scp instead.";
        Copy(PasteBlock.Build(g), msg);
    }

    void Copy(string? text, string message)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (Safe("copying to the clipboard", () => S.Clipboard.SetText(text))) Status(message);
    }

    bool SaveOne(GeneratedScript? sc)
    {
        if (sc == null) return true;
        var path = S.Dialogs.PickSavePath(sc.FileName, "Shell script (*.sh)|*.sh");
        if (path == null) return false;
        S.Files.WriteAllText(path, sc.Content);   // LF endings, UTF-8 without BOM
        sc.Saved = true;
        OnPropertyChanged(nameof(HasUnsaved));
        Status($"Saved {Path.GetFileName(path)}  (SHA-256 {sc.Sha256[..12]}...)");
        return true;
    }

    void SaveAllToFolder() => Safe("saving the scripts", () =>
    {
        var dir = S.Dialogs.PickFolder("Pick a folder for the scripts");
        if (dir == null) return;
        var existing = Scripts.Where(x => S.Files.Exists(Path.Combine(dir, x.FileName))).Select(x => x.FileName).ToList();
        if (existing.Count > 0 && !S.Dialogs.Confirm($"These files already exist and will be replaced:\n\n{string.Join("\n", existing)}\n\nContinue?")) return;
        foreach (var sc in Scripts)
        {
            S.Files.WriteAllText(Path.Combine(dir, sc.FileName), sc.Content);
            sc.Saved = true;
        }
        OnPropertyChanged(nameof(HasUnsaved));
        Status($"Saved {Scripts.Count} script(s) to {dir}");
        S.Shell.OpenFolder(dir);
    });

    // .deb, .rpm and the AIX installer, with every script on this page inside
    /// <summary>The SCAP file that is open on the Rules page, or "".</summary>
    public Func<string>? OpenScapPath { get; set; }

    /// <summary>Asks whether the open SCAP file goes into the packages. null = cancelled.</summary>
    public List<(string Name, byte[] Data)>? AskContent()
    {
        var path = OpenScapPath?.Invoke() ?? "";
        if (path.Length == 0 || !S.Files.Exists(path)) return new();
        return S.Dialogs.AskYesNoCancel($"Put {Path.GetFileName(path)} in the package too?\n\nThe server can then scan with it: scriptix eval --profile NAME") switch
        {
            Choice.Yes => Packages.ContentFiles(path, S.Files.OpenRead, S.Files.Exists),
            Choice.No => new(),
            _ => null
        };
    }

    void SavePackages() => Safe("making the packages", () =>
    {
        var dir = S.Dialogs.PickFolder("Pick a folder for the packages");
        if (dir == null) return;
        if (AskContent() is not { } content) return;
        var made = new Packages(Scripts.ToList(), DateTime.UtcNow, content).Build(Packages.Kinds);
        var sums = Path.Combine(dir, "SHA256SUMS");
        if (S.Files.Exists(sums) && !S.Dialogs.Confirm("There is a SHA256SUMS file in this folder already. Replace it?")) return;
        foreach (var (name, data) in made) S.Files.WriteAllBytes(Path.Combine(dir, name), data);
        Status(Scripts.Any(IsCheck) ? $"Packages saved to {dir}" : $"Packages saved to {dir}. The basic checks are inside.");
        S.Shell.OpenFolder(dir);
    });

    public bool SaveAll()
    {
        bool ok = true;
        Safe("saving the scripts", () => { foreach (var sc in Scripts.Where(x => !x.Saved).ToList()) ok &= SaveOne(sc); });
        return ok;
    }
}
