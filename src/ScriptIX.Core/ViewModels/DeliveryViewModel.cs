using System.Collections.ObjectModel;
using ScriptIX.Mvvm;

namespace ScriptIX.ViewModels;

/// <summary>One tick box of "what to send".</summary>
public sealed class DeliveryCategory : ObservableObject
{
    bool on;
    public DeliveryCategory(string key, string label, string hint, bool on) { Key = key; Label = label; Hint = hint; this.on = on; }
    public string Key { get; }
    public string Label { get; }
    public string Hint { get; }
    public bool IsOn { get => on; set => Set(ref on, value); }
}

/// <summary>
/// Destinations where the servers send verified copies of a run's reports and logs, and the state of the last delivery of the
/// results that are open. The copying itself is done by the generated script on the server (--collect), so what this page
/// shows for a run is what the server wrote to delivery_status.txt, never a guess.
/// </summary>
public sealed class DeliveryViewModel : ViewModelBase
{
    readonly DeliveryProfileStore store;
    string name = "", destination = "", dir = "", group = "", keyFile = "", knownHosts = "", problems = "", statusText = "", previewText = "";
    bool onlyFailed, allowUnverified, isOpen;
    DeliveryProfile? selected;
    string resultsFolder = "";

    public ObservableCollection<DeliveryProfile> Profiles { get; } = new();
    public ObservableCollection<DeliveryCategory> Categories { get; } = new();
    public ObservableCollection<DeliveryRecord> Records { get; } = new();

    public RelayCommand OpenCommand { get; }
    public RelayCommand DoneCommand { get; }
    public RelayCommand SaveProfileCommand { get; }
    public RelayCommand RemoveProfileCommand { get; }
    public RelayCommand NewProfileCommand { get; }
    public RelayCommand ToggleEnabledCommand { get; }
    public RelayCommand PickFolderCommand { get; }
    public RelayCommand CopyRetryCommand { get; }
    public RelayCommand RefreshCommand { get; }

    public DeliveryViewModel(AppServices s, DeliveryProfileStore? store = null) : base(s)
    {
        this.store = store ?? new DeliveryProfileStore(s.Files);
        foreach (var p in this.store.Load()) Profiles.Add(p);
        foreach (var (k, l, h) in new[]
        {
            ("reports", "Reports", "report files: *.html, *.xml, *.pdf"),
            ("csv", "Results table", "results_*.csv"),
            ("summary", "Summary", "summary_*.json: state, exit code, counts"),
            ("logs", "Run log", "run_*.txt: every command and its output"),
            ("audit", "Audit trail", "audit_*.txt: who ran what"),
            ("debug", "Debug files", "only when the run used --debug"),
            ("changes", "Change report", "what changed on the server"),
        }) { var c = new DeliveryCategory(k, l, h, true); c.PropertyChanged += (_, _) => RefreshPreview(); Categories.Add(c); }

        OpenCommand = new RelayCommand(() => { RefreshStatus(); IsOpen = true; });
        DoneCommand = new RelayCommand(() => IsOpen = false);
        NewProfileCommand = new RelayCommand(Clear);
        SaveProfileCommand = new RelayCommand(SaveProfile);
        RemoveProfileCommand = new RelayCommand(RemoveProfile, () => selected != null);
        ToggleEnabledCommand = new RelayCommand(p => { if (p is DeliveryProfile d) { d.Enabled = !d.Enabled; Persist(); Raise(); } });
        PickFolderCommand = new RelayCommand(() => { var f = S.Dialogs.PickFolder("Folder that receives the copies (a path as the server sees it, for example an NFS mount)"); if (f != null) Status("Type the path as the server sees it, for example /mnt/reports. This PC's path " + f + " is not what the server uses."); });
        CopyRetryCommand = new RelayCommand(CopyRetry, () => FailedCount > 0);
        RefreshCommand = new RelayCommand(RefreshStatus);
        RefreshPreview();
    }

    public bool IsOpen { get => isOpen; set => Set(ref isOpen, value); }
    public string Name { get => name; set { if (Set(ref name, value ?? "")) RefreshPreview(); } }
    public string Destination { get => destination; set { if (Set(ref destination, (value ?? "").Trim())) RefreshPreview(); } }
    public string Dir { get => dir; set { if (Set(ref dir, (value ?? "").Trim())) RefreshPreview(); } }
    public string Group { get => group; set { if (Set(ref group, (value ?? "").Trim())) RefreshPreview(); } }
    public string KeyFile { get => keyFile; set { if (Set(ref keyFile, (value ?? "").Trim())) RefreshPreview(); } }
    public string KnownHosts { get => knownHosts; set { if (Set(ref knownHosts, (value ?? "").Trim())) RefreshPreview(); } }
    public bool OnlyWhenFailed { get => onlyFailed; set { if (Set(ref onlyFailed, value)) RefreshPreview(); } }
    public bool AllowUnverified { get => allowUnverified; set { if (Set(ref allowUnverified, value)) RefreshPreview(); } }
    public string Problems { get => problems; private set { if (Set(ref problems, value)) OnPropertyChanged(nameof(HasProblems)); } }
    public bool HasProblems => problems.Length > 0;
    /// <summary>What would be sent, in words, before anything is sent.</summary>
    public string Preview { get => previewText; private set => Set(ref previewText, value); }
    public string StatusText { get => statusText; private set => Set(ref statusText, value); }
    public bool HasProfiles => Profiles.Count > 0;
    public int EnabledCount => Profiles.Count(p => p.Enabled);
    public string Summary => Profiles.Count == 0 ? "No destination set up. Reports stay on each server and on this PC only."
        : $"{EnabledCount} of {Profiles.Count} destination(s) switched on. Each run on a server also sends verified copies there.";
    public DeliveryProfile? Selected
    {
        get => selected;
        set
        {
            if (!Set(ref selected, value)) return;
            if (value != null) Load(value);
            RemoveProfileCommand.RaiseCanExecuteChanged();
        }
    }
    public int FailedCount => Records.Count(r => !r.Delivered);

    string SelectedCategories
    {
        get
        {
            var on = Categories.Where(c => c.IsOn).Select(c => c.Key).ToList();
            return on.Count == Categories.Count ? "all" : string.Join(",", on);
        }
    }

    DeliveryProfile Current() => new()
    {
        Name = name.Trim(), Destination = destination, Categories = SelectedCategories.Length == 0 ? "" : SelectedCategories,
        Dir = dir, Group = group, KeyFile = keyFile, KnownHostsFile = knownHosts, OnlyWhenFailed = onlyFailed, AllowUnverified = allowUnverified, Enabled = true,
    };

    void RefreshPreview()
    {
        var p = Current();
        var bad = p.Problems();
        Problems = string.Join("\n", bad);
        if (destination.Length == 0 && name.Length == 0) { Preview = "Fill in a destination to see what will be sent."; return; }
        var what = SelectedCategories == "all" ? "everything except snapshots and backups" : string.Join(", ", Categories.Where(c => c.IsOn).Select(c => c.Label.ToLowerInvariant()));
        Preview = bad.Count > 0 ? "" :
            $"After each run, copies of {what} go to {(p.IsFolder ? "the folder " + destination : destination)}" +
            (OnlyWhenFailed ? ", only when something failed" : "") +
            $", into {(dir.Length > 0 ? dir : "ScriptIX-Collection")}/{(group.Length > 0 ? group + "/" : "")}HOST/YYYY/MM/DD/RUN-ID/ with a manifest. " +
            "Nothing is overwritten, the originals stay on the server, and the copy is checked (size and SHA-256) at the destination." +
            (AllowUnverified ? " WARNING: if the server has no SHA-256 tool, only the size is checked." : "");
    }

    void Clear()
    {
        selected = null; OnPropertyChanged(nameof(Selected));
        (name, destination, dir, group, keyFile, knownHosts, onlyFailed, allowUnverified) = ("", "", "", "", "", "", false, false);
        foreach (var c in Categories) c.IsOn = true;
        foreach (var n in new[] { nameof(Name), nameof(Destination), nameof(Dir), nameof(Group), nameof(KeyFile), nameof(KnownHosts), nameof(OnlyWhenFailed), nameof(AllowUnverified) }) OnPropertyChanged(n);
        RemoveProfileCommand.RaiseCanExecuteChanged();
        RefreshPreview();
    }

    void Load(DeliveryProfile p)
    {
        (name, destination, dir, group, keyFile, knownHosts, onlyFailed, allowUnverified) = (p.Name, p.Destination, p.Dir, p.Group, p.KeyFile, p.KnownHostsFile, p.OnlyWhenFailed, p.AllowUnverified);
        var on = p.Categories == "all" ? DeliveryProfile.AllCategories : p.Categories.Split(',');
        foreach (var c in Categories) c.IsOn = on.Contains(c.Key);
        foreach (var n in new[] { nameof(Name), nameof(Destination), nameof(Dir), nameof(Group), nameof(KeyFile), nameof(KnownHosts), nameof(OnlyWhenFailed), nameof(AllowUnverified) }) OnPropertyChanged(n);
        RefreshPreview();
    }

    void SaveProfile()
    {
        var p = Current();
        var bad = p.Problems();
        if (bad.Count > 0) { S.Dialogs.Message("This destination cannot be saved yet:\n\n" + string.Join("\n", bad)); return; }
        if (selected != null && Profiles.Contains(selected)) { Profiles[Profiles.IndexOf(selected)] = p; }
        else if (Profiles.Any(x => string.Equals(x.Name, p.Name, StringComparison.OrdinalIgnoreCase))) { S.Dialogs.Message("A destination with this name exists. Pick it in the list to change it, or use another name."); return; }
        else if (Profiles.Count >= DeliveryProfile.MaxPerRun * 4) { S.Dialogs.Message("That is more destinations than ScriptIX can keep. Remove one first."); return; }
        else Profiles.Add(p);
        selected = p; OnPropertyChanged(nameof(Selected));
        Persist(); Raise();
        RemoveProfileCommand.RaiseCanExecuteChanged();
        Status("Destination saved: " + p.Name);
    }

    void RemoveProfile()
    {
        if (selected == null || !S.Dialogs.Confirm($"Remove the destination '{selected.Name}'? Copies already delivered stay where they are.")) return;
        Profiles.Remove(selected);
        Persist(); Clear(); Raise();
    }

    void Persist() => Safe("saving the destinations", () => store.Save(Profiles));

    void Raise()
    {
        foreach (var n in new[] { nameof(HasProfiles), nameof(EnabledCount), nameof(Summary) }) OnPropertyChanged(n);
    }

    /// <summary>
    /// The script arguments for the switched-on destinations, for the SSH run. Empty when there is none.
    /// Throws FormatException (shown as a message) when more than five are on or a saved value is no longer valid.
    /// </summary>
    public string ArgumentsForRun() => DeliveryProfile.BuildArguments(Profiles);

    // ---------- the state of the open results ----------
    /// <summary>Called when results are opened: looks for delivery_status.txt next to them (the folder the server wrote it to).</summary>
    public void ResultsOpened(string path)
    {
        resultsFolder = "";
        try { var f = Path.GetDirectoryName(path); if (!string.IsNullOrEmpty(f)) resultsFolder = f; }
        catch (ArgumentException) { }
        RefreshStatus();
    }

    void RefreshStatus()
    {
        Records.Clear();
        var file = resultsFolder.Length > 0 ? Path.Combine(resultsFolder, "delivery_status.txt") : "";
        try
        {
            if (file.Length > 0 && S.Files.Exists(file))
                foreach (var r in DeliveryRecord.Parse(S.Files.ReadAllText(file))) Records.Add(r);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { StatusText = "Could not read " + file + ": " + ex.Message; return; }
        StatusText = Records.Count == 0
            ? "No delivery was recorded for the open results. Add a destination, then run the script again, or on the server run: scriptix collect NAME --to DEST"
            : FailedCount == 0 ? "Every destination received a verified copy." : $"{FailedCount} destination(s) did not receive a verified copy. The originals are safe on the server. Fix the cause, then retry.";
        OnPropertyChanged(nameof(FailedCount));
        CopyRetryCommand.RaiseCanExecuteChanged();
    }

    void CopyRetry()
    {
        if (Safe("copying the retry command", () => S.Clipboard.SetText("scriptix collect --retry")))
            Status("Copied. On the server run it as root (it re-sends only the destinations that failed, without scanning again).");
    }
}
