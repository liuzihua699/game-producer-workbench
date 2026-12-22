using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;

namespace GameProducerWorkbench;

// These are the only three values that cross the boundary to the user's local profile.
internal sealed record DeskAppearance(
    [property: JsonPropertyName("theme")] string Theme,
    [property: JsonPropertyName("font")] string Font,
    [property: JsonPropertyName("size")] int Size)
{
    internal static readonly (string Key, string Name)[] Themes =
        [("pine", "雾松绿"), ("sand", "暖纸色"), ("slate", "夜青灰"), ("classic", "经典浅绿")];

    internal static readonly (int Size, string Name)[] Sizes =
        [(13, "紧凑  ·  13"), (15, "标准  ·  15"), (17, "大号  ·  17")];

    internal static readonly (string Key, string Name)[] Typefaces = AvailableFonts();
    internal static readonly DeskAppearance Default = new("pine", Typefaces[0].Key, 15);

    private static (string, string)[] AvailableFonts()
    {
        // Never use an arbitrary font name (or font URI) from a preferences file.
        (string Key, string Name)[] supported =
        [
            ("Microsoft YaHei UI", "微软雅黑 UI"), ("Microsoft YaHei", "微软雅黑"),
            ("DengXian", "等线"), ("Noto Sans SC", "思源黑体 · Noto Sans SC"),
            ("Noto Serif SC", "思源宋体 · Noto Serif SC"), ("SimSun", "宋体"),
            ("SimHei", "黑体"), ("KaiTi", "楷体"), ("Microsoft JhengHei UI", "微软正黑体 UI")
        ];
        try
        {
            var installed = Fonts.SystemFontFamilies.Select(font => font.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var choices = supported.Where(font => installed.Contains(font.Key)).ToArray();
            if (choices.Length != 0) return choices;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.Runtime.InteropServices.COMException or ArgumentException) { }
        return [("Global User Interface", "系统字体")];
    }

    internal FontFamily Family => new(string.Join(", ",
        new[] { Font, "Microsoft YaHei UI", "Segoe UI", "Global User Interface" }.Distinct()));

    private static string? PreferencesPath()
    {
        string? file = Environment.GetEnvironmentVariable("PRODUCER_DESK_PREFS");
        if (file == null)
        {
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (folder.Length == 0) return null;
            file = Path.Combine(folder, "GameProducerWorkbench", "appearance.json");
        }
        // A bad override must never fall back to the real profile or a network location.
        if (file.Length < 4 || !char.IsAsciiLetter(file[0]) || file[1] != ':' || !Path.IsPathFullyQualified(file)
            || file.AsSpan(2).Contains(':') || !file.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return null;
        file = Path.GetFullPath(file);
        // An accidental override pointing at a ledger or a task must never replace it.
        if (!string.Equals(Path.GetFileName(file), "appearance.json", StringComparison.OrdinalIgnoreCase)) return null;
        if (new DriveInfo(Path.GetPathRoot(file)!).DriveType is not (DriveType.Fixed or DriveType.Removable)) return null;
        for (FileSystemInfo? item = new FileInfo(file); item != null;
             item = item is FileInfo f ? f.Directory : ((DirectoryInfo)item).Parent)
            if (item.Exists && item.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
        return file;
    }

    private static bool PreferenceError(Exception ex) => ex is IOException or UnauthorizedAccessException
        or ArgumentException or NotSupportedException or System.Security.SecurityException or JsonException;

    internal static DeskAppearance Load()
    {
        try
        {
            var file = PreferencesPath();
            if (file == null || !File.Exists(file)) return Default;
            using var input = File.OpenRead(file);
            if (input.Length is 0 or > 8192) return Default;
            var choice = JsonSerializer.Deserialize<DeskAppearance>(input);
            if (choice == null) return Default;
            return new DeskAppearance(
                Themes.Any(item => item.Key == choice.Theme) ? choice.Theme : Default.Theme,
                Typefaces.Any(item => item.Key == choice.Font) ? choice.Font : Default.Font,
                Sizes.Any(item => item.Size == choice.Size) ? choice.Size : Default.Size);
        }
        catch (Exception ex) when (PreferenceError(ex)) { return Default; }
    }

    internal bool Save()
    {
        string? temporary = null;
        try
        {
            string? file = PreferencesPath();
            if (file == null) return false;
            string parent = Path.GetDirectoryName(file)!;
            Directory.CreateDirectory(parent);
            var candidate = Path.Combine(parent, $".appearance-{Guid.NewGuid():N}.tmp");
            using (var output = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                temporary = candidate;
                JsonSerializer.Serialize(output, this);
                output.Flush(true);
            }
            File.Move(temporary, file, overwrite: true);
            temporary = null;
            return true;
        }
        catch (Exception ex) when (PreferenceError(ex)) { return false; }
        finally
        {
            if (temporary != null)
                try { File.Delete(temporary); }
                catch (Exception ex) when (PreferenceError(ex)) { }
        }
    }
}
