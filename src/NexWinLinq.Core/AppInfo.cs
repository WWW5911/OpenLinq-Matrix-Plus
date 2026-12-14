namespace NexWinLinq.Core;

/// <summary>The application's name and where it keeps its data (one definition for every part of it).</summary>
public static class AppInfo
{
    /// <summary>The name people see: window titles, the tray, Task Manager, Start-with-Windows.</summary>
    public const string Name = "OpenLinq Matrix Plus";

    /// <summary>The name without spaces, for files, folders and system object names.</summary>
    public const string Id = "OpenLinqMatrixPlus";

    /// <summary>Folder used before the rename; its contents are moved over once.</summary>
    private const string LegacyFolderName = "NexWinLinq";

    private static readonly Lazy<string> DataDirectoryLazy = new(ResolveDataDirectory);

    /// <summary>%LOCALAPPDATA%\OpenLinqMatrixPlus: settings, session and 我的畫面.</summary>
    public static string DataDirectory => DataDirectoryLazy.Value;

    private static string ResolveDataDirectory()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string current = Path.Combine(root, Id);
        MigrateLegacy(Path.Combine(root, LegacyFolderName), current);
        return current;
    }

    /// <summary>
    /// Carries settings, session and the library over from the pre-rename folder the
    /// first time the new one is needed. Moves the folder when it can; if something
    /// still holds a file open there, copies what it can instead. Never overwrites.
    /// </summary>
    public static void MigrateLegacy(string legacy, string current)
    {
        try
        {
            if (!Directory.Exists(legacy) || Directory.Exists(current)) return;
            try
            {
                Directory.Move(legacy, current);
                return;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            foreach (string file in Directory.EnumerateFiles(legacy, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(current, Path.GetRelativePath(legacy, file));
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    if (!File.Exists(target)) File.Copy(file, target);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
