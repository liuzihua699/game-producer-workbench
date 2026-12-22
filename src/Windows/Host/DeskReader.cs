using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace GameProducerWorkbench;

// Only a trusted installation path enters the process arguments. Project selection
// is transmitted as data over the private pipe, never as a directory.
internal sealed class DeskReader(string runtimeRoot) : IDisposable
{
    private readonly SemaphoreSlim _queue = new(1, 1);
    private readonly object _lifetime = new();
    private Process? _child;
    private bool _disposed;

    internal sealed record Reply(JsonObject Fields, byte[] Bytes);

    public Task<Reply> ReadAsync(object request) => Task.Run(async () =>
    {
        await _queue.WaitAsync().ConfigureAwait(false);
        try
        {
            var child = GetWorker();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var stop = timeout.Token.Register(() => Terminate(child));
            Reply reply;
            try
            {
                reply = await ExchangeAsync(child, request).ConfigureAwait(false);
            }
            catch (Exception failure) when (failure is IOException or InvalidOperationException
                or InvalidDataException or JsonException or Win32Exception)
            {
                Disconnect();
                string reason = timeout.IsCancellationRequested
                    ? "读取项目资料超时，请检查本机文件。"
                    : "本机读取进程已断开，正在重连。";
                throw new InvalidOperationException(reason, failure);
            }
            if (reply.Fields["error"] is JsonNode error)
                throw new InvalidOperationException(error.GetValue<string>());
            return reply;
        }
        finally
        {
            _queue.Release();
        }
    });

    private static async Task<Reply> ExchangeAsync(Process child, object request)
    {
        // 请求为单行 JSON。响应由小端头长、UTF-8 JSON 和可选的原件字节构成。
        // 原件不经文本转码，不在管道或临时目录里保存额外副本。
        await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request)).ConfigureAwait(false);
        var output = child.StandardOutput.BaseStream;
        var prefix = new byte[4];
        await output.ReadExactlyAsync(prefix).ConfigureAwait(false);
        int size = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (size <= 0 || size > Array.MaxLength) throw new InvalidDataException();
        var header = new byte[size];
        await output.ReadExactlyAsync(header).ConfigureAwait(false);
        var fields = JsonNode.Parse(header)?.AsObject() ?? throw new InvalidDataException();
        int length = fields["length"]?.GetValue<int>() ?? 0;
        if (length < 0 || length > Array.MaxLength) throw new InvalidDataException();
        var bytes = length == 0 ? Array.Empty<byte>() : new byte[length];
        if (length > 0) await output.ReadExactlyAsync(bytes).ConfigureAwait(false);
        return new Reply(fields, bytes);
    }

    private Process GetWorker()
    {
        lock (_lifetime)
        {
            if (_disposed) throw new InvalidOperationException("工作台已关闭。");
            if (_child != null && !_child.HasExited) return _child;
            _child?.Dispose();
            _child = null;
        }

        using var stream = typeof(DeskReader).Assembly.GetManifestResourceStream("GameProducerWorkbench.reader.py")
            ?? throw new InvalidOperationException("程序缺少内嵌读取器，请重新生成工作台。");
        using var source = new StreamReader(stream, Encoding.UTF8);
        var options = new ProcessStartInfo
        {
            FileName = PythonPath(),
            WorkingDirectory = runtimeRoot,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            ArgumentList = { "-I", "-B", "-S", "-X", "utf8", "-c", source.ReadToEnd(), runtimeRoot }
        };

        lock (_lifetime)
        {
            if (_disposed) throw new InvalidOperationException("工作台已关闭。");
            try
            {
                _child = Process.Start(options)
                    ?? throw new InvalidOperationException("无法启动本机读取进程。");
                _child.BeginErrorReadLine(); // 避免诊断流堵塞。界面只显示经过处理的错误。
                return _child;
            }
            catch (Win32Exception failure)
            {
                throw new InvalidOperationException("无法启动读取器，请检查 Python 3.12 与工作台安装目录。", failure);
            }
        }
    }

    private static string PythonPath()
    {
        foreach (string path in PythonCandidates())
            if (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' &&
                Path.IsPathFullyQualified(path) && new DriveInfo(path[..3]).DriveType is DriveType.Fixed or DriveType.Removable &&
                File.Exists(path))
                return path;
        throw new InvalidOperationException("未找到 Python 3.12，请检查本机安装和 PATH。");
    }

    private static IEnumerable<string> PythonCandidates()
    {
        const string key = @"\Software\Python\PythonCore\3.12\InstallPath";
        foreach (string hive in new[] { "HKEY_CURRENT_USER", "HKEY_LOCAL_MACHINE" })
        {
            if (Registry.GetValue(hive + key, "ExecutablePath", null) is string exe) yield return exe;
            if (Registry.GetValue(hive + key, "", null) is string path)
                yield return Path.Combine(path, "python.exe");
        }

        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "Python", "Python312", "python.exe");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Python312", "python.exe");
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            if (dir.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase)) continue;
            yield return Path.Combine(dir.Trim('"'), "python.exe");
        }
    }

    private static void Terminate(Process child)
    {
        try
        {
            if (!child.HasExited) child.Kill();
        }
        catch (InvalidOperationException) { } // 已正常结束。
        catch (Win32Exception) { }            // 关闭输入管道亦会使读取器退出。
    }

    private void Disconnect()
    {
        lock (_lifetime)
        {
            if (_child == null) return;
            Terminate(_child);
            _child.Dispose();
            _child = null;
        }
    }

    public void Dispose()
    {
        lock (_lifetime) _disposed = true;
        Disconnect();
    }
}
