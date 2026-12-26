using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;

namespace GameProducerWorkbench;

// 只从本机用户配置中读写主题、字体和字号。
internal sealed record DeskAppearance(
    [property: JsonPropertyName("theme")] string Theme,
    [property: JsonPropertyName("font")] string Font,
    [property: JsonPropertyName("size")] int Size,
    [property: JsonPropertyName("density")] string Density = "relaxed")
{
    internal static readonly (string Key, string Name)[] Densities =
        [("relaxed", "宽松"), ("standard", "标准"), ("compact", "紧凑")];

    internal double Space(double compact, double relaxed) => Density switch
    {
        "compact" => compact,
        "standard" => Math.Round((compact + relaxed) / 2),
        _ => relaxed
    };
    internal static readonly (string Key, string Name)[] Themes =
        [("pine", "雾松绿"), ("sand", "暖纸色"), ("slate", "夜青灰"), ("classic", "经典浅绿")];

    internal static readonly (int Size, string Name)[] Sizes =
        [(13, "13"), (14, "14"), (15, "15  ·  标准"), (16, "16"), (17, "17")];

    // 正文按所选字号排版。导航、时间戳、标签及标题各自分级，避免工具文字与正文抢占同样的空间。
    internal double Scale(double baseline) => baseline switch
    {
        <= 12 => Math.Max(11, Math.Round(baseline + (Size - 13) * .5)),
        <= 12.5 => Math.Round(12.5 + (Size - 13) * .6, MidpointRounding.AwayFromZero),
        <= 13.5 => Size,
        <= 14 => Math.Max(14, Size),
        _ => Math.Max(Size, Math.Round(baseline + (Size - 13) * .5))
    };

    internal static readonly (string Key, string Name)[] Typefaces = AvailableFonts();
    internal static readonly DeskAppearance Default = new("pine", Typefaces[0].Key, 15);

    private static (string, string)[] AvailableFonts()
    {
        // 只允许使用受支持的字体，不能直接采用偏好文件指定的任意字体名或字体 URI。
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
        // 自定义路径无效时，禁止回退到用户实际配置或网络路径。
        if (file.Length < 4 || !char.IsAsciiLetter(file[0]) || file[1] != ':' || !Path.IsPathFullyQualified(file)
            || file.AsSpan(2).Contains(':') || !file.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return null;
        file = Path.GetFullPath(file);
        // 即使自定义路径误指向台账或任务文件，也不能覆盖原件。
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
                Sizes.Any(item => item.Size == choice.Size) ? choice.Size : Default.Size,
                Densities.Any(item => item.Key == choice.Density) ? choice.Density : Default.Density);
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
