using ScriptIX.Mvvm;

namespace ScriptIX.ViewModels;

/// <summary>Independent, opt-in configuration backup workflow. It does not alter normal script generation.</summary>
public sealed class BackupViewModel : ViewModelBase
{
    readonly IReadOnlyList<string> profiles = BackupPackageBuilder.TargetProfiles;
    string profile = "Auto";
    bool fullConfig, includeEtc = true, includeSecurity, includeNetwork, includeServices, includeCron = true, includePackageState;
    string customPaths = "", createdFolder = "", preview = "";
    bool pathsValid = true;

    public IReadOnlyList<string> Profiles => profiles;
    public RelayCommand CreateKitCommand { get; }
    public RelayCommand SaveScriptOnlyCommand { get; }
    public RelayCommand CopyDryRunCommand { get; }
    public RelayCommand CopyBackupCommand { get; }
    public RelayCommand CopyVerifyCommand { get; }
    public RelayCommand CopyDiffCommand { get; }
    public RelayCommand CopyRestoreCommand { get; }
    public RelayCommand CopyApplyRestoreCommand { get; }
    public RelayCommand OpenKitCommand { get; }

    public BackupViewModel(AppServices services) : base(services)
    {
        CreateKitCommand = new RelayCommand(() => Safe("creating the backup kit", CreateKit), () => pathsValid);
        SaveScriptOnlyCommand = new RelayCommand(() => Safe("saving the standalone backup script", SaveScriptOnly), () => pathsValid);
        CopyDryRunCommand = new RelayCommand(() => Copy("sh scriptix-backup.sh backup --dry-run", "Backup dry-run command copied."));
        CopyBackupCommand = new RelayCommand(() => Copy("sh scriptix-backup.sh backup", "Backup command copied."));
        CopyVerifyCommand = new RelayCommand(() => Copy("sh scriptix-backup.sh verify ./scriptix_backup_HOST_TIMESTAMP", "Snapshot verification command template copied."));
        CopyDiffCommand = new RelayCommand(() => Copy("sh scriptix-backup.sh diff ./scriptix_backup_HOST_TIMESTAMP", "Diff command template copied."));
        CopyRestoreCommand = new RelayCommand(() => Copy("sh scriptix-backup.sh restore ./scriptix_backup_HOST_TIMESTAMP", "Restore preview command copied. Add --apply only after reviewing it."));
        CopyApplyRestoreCommand = new RelayCommand(() => Copy("sh scriptix-backup.sh restore ./scriptix_backup_HOST_TIMESTAMP --apply", "Restore apply command copied. It creates a pre-restore backup first; verify the snapshot path before running."));
        OpenKitCommand = new RelayCommand(() => { if (createdFolder.Length > 0 && Directory.Exists(createdFolder)) S.Shell.OpenFolder(createdFolder); }, () => createdFolder.Length > 0);
        RefreshPreview();
    }

    public string Profile { get => profile; set { if (Set(ref profile, value ?? "Auto")) RefreshPreview(); } }
    public bool FullConfig { get => fullConfig; set { if (!Set(ref fullConfig, value)) return; if (value) { includeEtc = true; includeSecurity = true; includeNetwork = true; includeServices = true; includeCron = true; includePackageState = true; NotifySelections(); } RefreshPreview(); } }
    public bool IncludeEtc { get => includeEtc; set { if (!Set(ref includeEtc, value)) return; if (fullConfig) { fullConfig = false; OnPropertyChanged(nameof(FullConfig)); } RefreshPreview(); } }
    public bool IncludeSecurity { get => includeSecurity; set { if (!Set(ref includeSecurity, value)) return; if (fullConfig) { fullConfig = false; OnPropertyChanged(nameof(FullConfig)); } RefreshPreview(); } }
    public bool IncludeNetwork { get => includeNetwork; set { if (!Set(ref includeNetwork, value)) return; if (fullConfig) { fullConfig = false; OnPropertyChanged(nameof(FullConfig)); } RefreshPreview(); } }
    public bool IncludeServices { get => includeServices; set { if (!Set(ref includeServices, value)) return; if (fullConfig) { fullConfig = false; OnPropertyChanged(nameof(FullConfig)); } RefreshPreview(); } }
    public bool IncludeCron { get => includeCron; set { if (!Set(ref includeCron, value)) return; if (fullConfig) { fullConfig = false; OnPropertyChanged(nameof(FullConfig)); } RefreshPreview(); } }
    public bool IncludePackageState { get => includePackageState; set { if (!Set(ref includePackageState, value)) return; if (fullConfig) { fullConfig = false; OnPropertyChanged(nameof(FullConfig)); } RefreshPreview(); } }
    public string CustomPaths { get => customPaths; set { if (Set(ref customPaths, value ?? "")) RefreshPreview(); } }
    public string CreatedFolder { get => createdFolder; private set { if (Set(ref createdFolder, value)) OpenKitCommand.RaiseCanExecuteChanged(); } }
    public string ScriptPreview { get => preview; private set => Set(ref preview, value); }
    public string SelectedPathsText { get; private set; } = "";
    /// <summary>True while the selection cannot produce a script (no paths, or an invalid custom path); the view shows the message in red.</summary>
    public bool HasPathError => !pathsValid;
    public string BackupCommandText => "sh scriptix-backup.sh backup";

    BackupPlan CurrentPlan() => new(Profile, IncludeEtc, IncludeSecurity, IncludeNetwork, IncludeServices, IncludeCron, IncludePackageState, FullConfig, CustomPaths);

    void RefreshPreview()
    {
        try
        {
            var paths = BackupPackageBuilder.ResolvePaths(CurrentPlan());
            SelectedPathsText = paths.Count == 0 ? "No paths selected" : string.Join(Environment.NewLine, paths);
            ScriptPreview = BackupPackageBuilder.Build(CurrentPlan());
            SetPathsValid(true);
            OnPropertyChanged(nameof(SelectedPathsText));
        }
        catch (FormatException ex)
        {
            SelectedPathsText = ex.Message;
            ScriptPreview = "# Select valid absolute paths to preview the generated script.";
            SetPathsValid(false);
            OnPropertyChanged(nameof(SelectedPathsText));
        }
    }

    void SetPathsValid(bool ok)
    {
        if (pathsValid == ok) return;
        pathsValid = ok;
        OnPropertyChanged(nameof(HasPathError));
        CreateKitCommand.RaiseCanExecuteChanged();
        SaveScriptOnlyCommand.RaiseCanExecuteChanged();
    }

    void NotifySelections()
    {
        OnPropertyChanged(nameof(IncludeEtc)); OnPropertyChanged(nameof(IncludeSecurity));
        OnPropertyChanged(nameof(IncludeNetwork)); OnPropertyChanged(nameof(IncludeServices));
        OnPropertyChanged(nameof(IncludeCron)); OnPropertyChanged(nameof(IncludePackageState));
    }

    void SaveScriptOnly()
    {
        var script = BackupPackageBuilder.Build(CurrentPlan());
        var path = S.Dialogs.PickSavePath("scriptix-backup.sh", "POSIX shell script (*.sh)|*.sh");
        if (path == null) return;
        S.Files.WriteAllText(path, script);
        Status($"Saved standalone backup script to {path}. It has not run and no server data has been backed up.");
    }

    void CreateKit()
    {
        var paths = BackupPackageBuilder.ResolvePaths(CurrentPlan());
        var script = BackupPackageBuilder.Build(CurrentPlan());
        var parent = S.Dialogs.PickFolder("Choose where to create the ScriptIX backup kit");
        if (parent == null) return;
        var folder = Path.Combine(parent, "scriptix_backup_kit_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(folder);
        S.Files.WriteAllText(Path.Combine(folder, "scriptix-backup.sh"), script);
        S.Files.WriteAllText(Path.Combine(folder, "README.txt"), BackupPackageBuilder.Readme(CurrentPlan(), paths));
        S.Files.WriteAllText(Path.Combine(folder, "selected_paths.txt"), string.Join(Environment.NewLine, paths) + Environment.NewLine);
        CreatedFolder = folder;
        S.Shell.OpenFolder(folder);
        Status($"Backup kit created with {paths.Count} selected path(s). No server files were backed up; run the script explicitly on the target host.");
    }

    void Copy(string text, string status)
    {
        S.Clipboard.SetText(text);
        Status(status);
    }
}
