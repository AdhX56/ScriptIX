namespace ScriptIX;

/// <summary>
/// Where ScriptIX keeps its settings, logs and saved work.
/// Normally this is %LOCALAPPDATA%\ScriptIX. The portable build ships a file named
/// "portable.txt" next to the exe; then everything goes in a "data" folder beside the exe,
/// so the whole folder can be moved or carried on a USB stick. If that folder cannot be
/// written (for example a read-only share), the normal location is used instead.
/// </summary>
public static class AppPaths
{
    public static string DataDir { get; } = Resolve();

    public static bool IsPortable { get; private set; }

    static string Resolve()
    {
        try
        {
            var exeDir = AppContext.BaseDirectory;
            if (File.Exists(Path.Combine(exeDir, "portable.txt")))
            {
                var dir = Path.Combine(exeDir, "data");
                Directory.CreateDirectory(dir);
                var probe = Path.Combine(dir, ".write_test");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                IsPortable = true;
                return dir;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScriptIX");
    }
}
