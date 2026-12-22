using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GameProducerWorkbench;

internal static class Program
{
    internal const string Title = "制作人工作台";

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            var (key, route) = Options(args);
            // The executable's folder is the only installation root. A missing runtime must
            // never cause a search up the directory tree or a fallback to a selected game.
            string root = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
            if (root.Length < 3 || root[1] != ':' ||
                new DriveInfo(Path.GetPathRoot(root)!).DriveType is not (DriveType.Fixed or DriveType.Removable))
                throw new DirectoryNotFoundException("请从本机安装目录打开制作人工作台。");

            // Plain launches activate the existing window. Explicit project links get an
            // independent session so they never replace what a user is already reading.
            using var activate = Activation(root, key, out bool first);
            if (!first)
            {
                activate!.Set();
                return 0;
            }

            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            using var session = new DeskSession(root, route, key);
            var window = new DeskShell(session);
            window.Icon ??= BitmapFrame.Create(new Uri("pack://application:,,,/GameProducerWorkbench;component/Shell/App.ico"));
            app.MainWindow = window;
            var watch = activate == null ? null : ThreadPool.RegisterWaitForSingleObject(activate, (_, _) =>
            {
                if (app.Dispatcher.HasShutdownStarted) return;
                app.Dispatcher.InvokeAsync(() =>
                {
                    if (window.WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(window);
                    window.Activate();
                }, DispatcherPriority.Normal);
            }, null, Timeout.Infinite, false);
            try
            {
                return app.Run(window);
            }
            finally
            {
                watch?.Unregister(null);
            }
        }
        catch (Exception error)
        {
            MessageBox.Show("工作台未能启动。\n\n" + error.Message, Title,
                MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }

    private static EventWaitHandle? Activation(string root, string key, out bool first)
    {
        first = true;
        if (key.Length != 0) return null;
        byte[] id = SHA256.HashData(Encoding.UTF8.GetBytes(root.ToUpperInvariant()));
        return new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\GameProducerWorkbench." + Convert.ToHexString(id), out first);
    }

    internal static (string Key, string Route) Options(string[] args)
    {
        string key = "", route = "";
        for (int i = 0; i < args.Length; i += 2)
        {
            if (i + 1 < args.Length)
            {
                var value = args[i + 1];
                if (args[i] == "--project" && key == "" && Regex.IsMatch(value, @"\A[A-Za-z0-9][A-Za-z0-9_-]{0,79}\z"))
                {
                    key = value;
                    continue;
                }
                if (args[i] == "--view" && route == "" && Regex.IsMatch(value,
                    @"\A(?:home|tasks(?:/[a-z]+)?|activity|results|task/[A-Z][A-Z0-9_]*-[0-9]+|team|role/[a-z_0-9]+|memory(?:/[a-z_0-9]+)?|iterations|discussions(?:/discussion|/decision)?|changes|record/[A-Z]+-[0-9]+|archive|maintenance-tasks|maintenance-activity|guide)\z"))
                {
                    route = value;
                    continue;
                }
            }
            throw new ArgumentException("支持直接双击，或用 --project 项目代号 和 --view 页面 打开指定内容。");
        }
        return (key, route == "" ? "home" : route);
    }
}
