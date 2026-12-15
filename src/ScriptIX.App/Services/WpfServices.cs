using System.Diagnostics;
using System.Windows;
using Microsoft.Win32;

namespace ScriptIX.App.Services;

public sealed class WpfDialogService : IDialogService
{
    static Window? Owner => Application.Current?.MainWindow is { IsVisible: true } w ? w : null;

    public string? PickFile(string filter, string title = "Open")
    {
        var dlg = new OpenFileDialog { Filter = filter, Title = title };
        return dlg.ShowDialog(Owner) == true ? dlg.FileName : null;
    }

    public string? PickSavePath(string suggestedName, string filter)
    {
        var dlg = new SaveFileDialog { Filter = filter, FileName = suggestedName, OverwritePrompt = true };
        return dlg.ShowDialog(Owner) == true ? dlg.FileName : null;
    }

    public string? PickFolder(string title)
    {
        var dlg = new OpenFolderDialog { Title = title };
        return dlg.ShowDialog(Owner) == true ? dlg.FolderName : null;
    }

    public void Message(string text) => Show(text, MessageBoxButton.OK, MessageBoxImage.Information);

    public bool Confirm(string text) =>
        Show(text, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public bool ConfirmTypedTwice(string title, string warning, string exactToken)
    {
        var panel = new System.Windows.Controls.StackPanel { Margin = new Thickness(18), Width = 460 };
        panel.Children.Add(new System.Windows.Controls.TextBlock
        {
            Text = warning, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14), FontSize = 14
        });
        panel.Children.Add(new System.Windows.Controls.TextBlock { Text = $"Type {exactToken} exactly (confirmation 1 of 2):", FontWeight = FontWeights.SemiBold });
        var first = new System.Windows.Controls.TextBox { Margin = new Thickness(0, 5, 0, 12), MinHeight = 30 };
        panel.Children.Add(first);
        panel.Children.Add(new System.Windows.Controls.TextBlock { Text = $"Type {exactToken} exactly again (confirmation 2 of 2):", FontWeight = FontWeights.SemiBold });
        var second = new System.Windows.Controls.TextBox { Margin = new Thickness(0, 5, 0, 0), MinHeight = 30 };
        panel.Children.Add(second);
        var ok = new System.Windows.Controls.Button
        {
            Content = "I understand — continue", IsDefault = true, IsEnabled = false,
            MinWidth = 150, Margin = new Thickness(0, 16, 8, 0), Padding = new Thickness(8, 5, 8, 5)
        };
        var cancel = new System.Windows.Controls.Button
        {
            Content = "Keep protection", IsCancel = true, MinWidth = 120,
            Margin = new Thickness(0, 16, 0, 0), Padding = new Thickness(8, 5, 8, 5)
        };
        void Validate(object? sender, System.Windows.Controls.TextChangedEventArgs e) =>
            ok.IsEnabled = first.Text == exactToken && second.Text == exactToken;
        first.TextChanged += Validate;
        second.TextChanged += Validate;
        var actions = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        actions.Children.Add(ok);
        actions.Children.Add(cancel);
        panel.Children.Add(actions);
        var win = new Window
        {
            Title = title,
            Content = panel,
            SizeToContent = SizeToContent.Height,
            Width = 520,
            MaxHeight = 680,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false
        };
        if (Owner is { } owner) win.Owner = owner; else win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ok.Click += (_, _) => win.DialogResult = first.Text == exactToken && second.Text == exactToken;
        return win.ShowDialog() == true;
    }

    public Choice AskYesNoCancel(string text) =>
        Show(text, MessageBoxButton.YesNoCancel, MessageBoxImage.Question) switch
        {
            MessageBoxResult.Yes => Choice.Yes,
            MessageBoxResult.No => Choice.No,
            _ => Choice.Cancel
        };

    public Picked? Pick(string title, string text, IReadOnlyList<ChoiceOption> options, int defaultIndex = 0, string? rememberText = null)
    {
        var panel = new System.Windows.Controls.StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new System.Windows.Controls.TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12), FontSize = 14 });
        var radios = new List<System.Windows.Controls.RadioButton>();
        for (int i = 0; i < options.Count; i++)
        {
            var box = new System.Windows.Controls.StackPanel();
            box.Children.Add(new System.Windows.Controls.TextBlock { Text = options[i].Name, FontWeight = FontWeights.SemiBold, FontSize = 14 });
            box.Children.Add(new System.Windows.Controls.TextBlock { Text = options[i].Help, TextWrapping = TextWrapping.Wrap, Opacity = 0.75, FontSize = 12.5 });
            var r = new System.Windows.Controls.RadioButton
            {
                Content = box, GroupName = "pick", IsChecked = i == defaultIndex, Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(6, 0, 0, 0)
            };
            System.Windows.Automation.AutomationProperties.SetName(r, options[i].Name);
            radios.Add(r);
            panel.Children.Add(r);
        }
        System.Windows.Controls.CheckBox? remember = null;
        if (rememberText != null)
        {
            remember = new System.Windows.Controls.CheckBox { Content = rememberText, Margin = new Thickness(0, 6, 0, 0), IsChecked = false };
            panel.Children.Add(remember);
        }
        var ok = new System.Windows.Controls.Button { Content = "OK", IsDefault = true, MinWidth = 88, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(8, 4, 8, 4) };
        var cancel = new System.Windows.Controls.Button { Content = "Cancel", IsCancel = true, MinWidth = 88, Padding = new Thickness(8, 4, 8, 4) };
        panel.Children.Add(new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0), Children = { ok, cancel }
        });
        var win = new Window
        {
            Title = title, Content = new System.Windows.Controls.ScrollViewer { Content = panel, VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto },
            Width = 520, SizeToContent = SizeToContent.Height, MaxHeight = 640, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false
        };
        if (Owner is { } o) win.Owner = o; else win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ok.Click += (_, _) => win.DialogResult = true;
        if (win.ShowDialog() != true) return null;
        var at = radios.FindIndex(r => r.IsChecked == true);
        return new Picked(at < 0 ? defaultIndex : at, remember?.IsChecked == true);
    }

    static MessageBoxResult Show(string text, MessageBoxButton b, MessageBoxImage i) =>
        Owner is { } o ? MessageBox.Show(o, text, AppInfo.Name, b, i) : MessageBox.Show(text, AppInfo.Name, b, i);
}

public sealed class WpfClipboardService : IClipboardService
{
    public void SetText(string text) => Clipboard.SetDataObject(text, true);
}

/// Opens Explorer or the default app. Only for files ScriptIX itself wrote or its own folders.
public sealed class WindowsShell : IShell
{
    public void OpenFolder(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path }, UseShellExecute = false });

    public void OpenFile(string path) =>
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

    public void RunInWindow(string batchFile) =>
        Process.Start(new ProcessStartInfo(batchFile) { UseShellExecute = true, WorkingDirectory = System.IO.Path.GetDirectoryName(batchFile)! });

    /// Edge ships with Windows; Chrome works the same way. The page is our own HTML: no scripts, no external links.
    public byte[] HtmlToPdf(string html, CancellationToken ct)
    {
        var exe = new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData }
            .SelectMany(f => new[] { @"Microsoft\Edge\Application\msedge.exe", @"Google\Chrome\Application\chrome.exe" }
                .Select(x => System.IO.Path.Combine(Environment.GetFolderPath(f), x)))
            .FirstOrDefault(System.IO.File.Exists)
            ?? throw new FormatException("PDF export needs Microsoft Edge or Google Chrome on this PC. Export as Word or HTML instead.");

        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ScriptIX", "pdf_" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        try
        {
            var page = System.IO.Path.Combine(dir, "report.html");
            var pdf = System.IO.Path.Combine(dir, "report.pdf");
            System.IO.File.WriteAllText(page, html, new System.Text.UTF8Encoding(false));
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in new[] { "--headless", "--disable-gpu", "--disable-extensions", "--no-first-run", "--no-default-browser-check",
                                      "--no-pdf-header-footer", "--print-to-pdf-no-header", "--user-data-dir=" + System.IO.Path.Combine(dir, "profile"),
                                      "--print-to-pdf=" + pdf, new Uri(page).AbsoluteUri })
                psi.ArgumentList.Add(a);
            using var p = Process.Start(psi) ?? throw new FormatException("The browser could not be started to make the PDF. Export as Word or HTML instead.");
            var until = DateTime.UtcNow.AddSeconds(120);
            while (!p.WaitForExit(200))
            {
                if (!ct.IsCancellationRequested && DateTime.UtcNow < until) continue;
                try { p.Kill(true); } catch (InvalidOperationException) { }
                ct.ThrowIfCancellationRequested();
                throw new FormatException("Making the PDF took too long. Export as Word or HTML instead.");
            }
            var data = System.IO.File.Exists(pdf) ? System.IO.File.ReadAllBytes(pdf) : Array.Empty<byte>();
            if (data.Length < 5 || data[0] != '%' || data[1] != 'P')
                throw new FormatException("The browser did not make a PDF (company settings may block it). Export as Word or HTML instead.");
            return data;
        }
        finally
        {
            // the browser can hold its profile for a moment after it exits
            for (int i = 0; i < 10 && System.IO.Directory.Exists(dir); i++)
                try { System.IO.Directory.Delete(dir, true); }
                catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { Thread.Sleep(200); }
        }
    }
}
