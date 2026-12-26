using System.Security.Principal;
using TeamProgress.Core;

namespace TeamProgress;

internal static class Program
{
    internal static string StorageDirectory(string baseDirectory, string localData)
    {
        var portable = new DirectoryInfo(Path.Combine(baseDirectory, "UserData"));
        if (!portable.Exists) return Path.Combine(localData, "TeamProgress");
        // An explicitly relocated portable profile can be a directory junction.
        // Give the WebView2 subprocesses a single canonical profile path.
        return portable.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? portable.FullName;
    }

    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        var instance = @"Local\TeamProgress_" + WindowsIdentity.GetCurrent().User!.Value;
        using var open = new EventWaitHandle(false, EventResetMode.AutoReset, instance, out bool first);
        if (!first)
        {
            open.Set();
            return;
        }
        // A pre-created UserData folder opts this copy into portable storage.
        // The registry remains the user's existing read-only project registry.
        var folder = StorageDirectory(AppContext.BaseDirectory, ProjectSource.LocalData);
        using var window = new DesktopWindow(new ProjectSource(ProjectSource.DefaultRegistry), folder);
        var activation = ThreadPool.RegisterWaitForSingleObject(open, (_, _) => window.RequestActivation(),
            null, Timeout.Infinite, false);
        try { Application.Run(window); }
        finally { activation.Unregister(null); }
    }
}

internal sealed class Preferences(string directory)
{
    private readonly string filename = Path.Combine(directory, "last-project.txt");
    private string? stored;

    internal string Load()
    {
        try
        {
            if (File.Exists(filename) && new FileInfo(filename).Length <= 1024)
                stored = File.ReadAllText(filename).Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return stored ?? "";
    }
    internal void Save(string id)
    {
        if (id == stored || id == "") return;
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(filename + ".tmp", id);
            File.Move(filename + ".tmp", filename, true);
            stored = id;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
