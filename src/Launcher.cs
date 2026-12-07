using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Serialization;

public enum AppKind { Agy, CodexCli, CodexDesktop, AntigravityIde, Custom }

public sealed class AppProfile
{
    public AppKind Kind { get; set; }
    public string Name { get; set; }
    public string Executable { get; set; }
    public string Directory { get; set; }
    public string Arguments { get; set; }
    public bool ChromiumProxy { get; set; }

    public override string ToString() { return Name; }
}

public sealed class LauncherSettings
{
    public int Port { get; set; }
    public int SelectedIndex { get; set; }
    public List<AppProfile> Profiles { get; set; }

    // Read profiles saved by versions released as MyProxyer.
    private static readonly string ConfigFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyProxyer", "settings.xml");
    private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(LauncherSettings));

    public static LauncherSettings Defaults()
    {
        return new LauncherSettings {
            Port = 7897,
            SelectedIndex = 2,
            Profiles = new List<AppProfile> {
                new AppProfile { Kind = AppKind.Agy, Name = "AGY CLI" },
                new AppProfile { Kind = AppKind.CodexCli, Name = "Codex CLI" },
                new AppProfile { Kind = AppKind.CodexDesktop, Name = "Codex / ChatGPT 桌面版", ChromiumProxy = true },
                new AppProfile { Kind = AppKind.AntigravityIde, Name = "Antigravity IDE", ChromiumProxy = true },
            },
        };
    }

    public static LauncherSettings Load()
    {
        if (!File.Exists(ConfigFile)) return Defaults();

        using (var file = File.OpenRead(ConfigFile))
        {
            var settings = (LauncherSettings)Serializer.Deserialize(file);
            if (settings.Port < 1 || settings.Port > 65535 || settings.Profiles == null ||
                settings.Profiles.Count == 0 || settings.Profiles.Any(profile => profile == null))
                throw new InvalidDataException("代理端口或程序列表无效。");
            return settings;
        }
    }

    public void Save()
    {
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(ConfigFile));
        string temporaryFile = ConfigFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = File.Create(temporaryFile)) Serializer.Serialize(file, this);
            if (File.Exists(ConfigFile)) File.Replace(temporaryFile, ConfigFile, null);
            else File.Move(temporaryFile, ConfigFile);
        }
        finally { File.Delete(temporaryFile); }
    }
}

internal static class Launcher
{
    internal static string FindExecutable(AppKind kind)
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        switch (kind)
        {
            case AppKind.Agy:
                return FirstExisting(Path.Combine(local, "agy", "bin", "agy.exe"), FindOnPath("agy.exe"));
            case AppKind.CodexCli:
                return FirstExisting(FindCodexPackageFile(@"app\resources\codex.exe"), FindOnPath("codex.exe"));
            case AppKind.CodexDesktop:
                return FindCodexPackageFile(@"app\ChatGPT.exe");
            case AppKind.AntigravityIde:
                return FirstExisting(
                    Path.Combine(local, "Programs", "Antigravity IDE", "Antigravity IDE.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Antigravity IDE", "Antigravity IDE.exe"));
            default:
                return "";
        }
    }

    private static string FirstExisting(params string[] paths)
    {
        return paths.FirstOrDefault(File.Exists) ?? "";
    }

    private static string FindOnPath(string name)
    {
        var entries = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator);
        foreach (string entry in entries)
        {
            string directory = entry.Trim().Trim('"');
            if (directory.Length == 0 || directory.IndexOfAny(Path.GetInvalidPathChars()) >= 0) continue;
            string path = Path.Combine(directory, name);
            if (File.Exists(path)) return path;
        }
        return "";
    }

    internal static ProcessStartInfo StartInfo(AppProfile profile, int port)
    {
        string executable = profile.Executable;
        if (String.IsNullOrWhiteSpace(executable) || !Path.IsPathRooted(executable) ||
            !String.Equals(Path.GetExtension(executable), ".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(executable))
            throw new InvalidOperationException("请选择可用的 .exe 文件。");

        string directory = NormalizeDirectory(profile.Directory);
        if (directory.Length == 0) directory = DefaultDirectory(profile.Kind, executable);
        if (!Path.IsPathRooted(directory) || !Directory.Exists(directory))
            throw new InvalidOperationException(profile.Kind == AppKind.Agy
                ? "项目目录不存在，请选择有效的文件夹。" : "工作目录不存在，请重新选择。");

        string url = "http://127.0.0.1:" + port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string arguments = profile.Arguments ?? "";
        if (profile.Kind == AppKind.CodexCli) arguments = "--no-daemon " + arguments;
        if (profile.ChromiumProxy) arguments = "--proxy-server=" + url + " " + arguments;

        var start = new ProcessStartInfo(executable, arguments) {
            UseShellExecute = false,
            WorkingDirectory = directory,
        };
        start.EnvironmentVariables["HTTP_PROXY"] = url;
        start.EnvironmentVariables["HTTPS_PROXY"] = url;
        start.EnvironmentVariables["ALL_PROXY"] = url;
        start.EnvironmentVariables["NO_PROXY"] = "localhost,127.0.0.1,::1";
        return start;
    }

    internal static string DefaultDirectory(AppKind kind, string executable)
    {
        return kind == AppKind.Agy || kind == AppKind.CodexCli
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            : Path.GetDirectoryName(executable);
    }

    internal static string NormalizeDirectory(string directory)
    {
        return (directory ?? "").Trim().Trim('"');
    }

    internal static bool IsRunning(string executable)
    {
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable));
        try
        {
            foreach (var process in processes)
            {
                try
                {
                    if (String.Equals(process.MainModule.FileName, executable, StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch (System.ComponentModel.Win32Exception) { }
                catch (InvalidOperationException) { }
            }
            return false;
        }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    internal static async Task CheckPort(int port)
    {
        using (var client = new TcpClient())
        {
            Task connection = client.ConnectAsync(IPAddress.Loopback, port);
            try
            {
                if (await Task.WhenAny(connection, Task.Delay(1500)) != connection)
                    throw new TimeoutException();
                await connection;
            }
            catch (SocketException) { throw new InvalidOperationException(PortError(port)); }
            catch (TimeoutException) { throw new InvalidOperationException(PortError(port)); }
        }
    }

    private static string PortError(int port)
    {
        return "无法连接 127.0.0.1:" + port + "。请确认 Clash 正在运行，并检查混合端口。";
    }

    private static string FindCodexPackageFile(string relativePath)
    {
        const string family = "OpenAI.Codex_2p2nqsd0c76g0";
        const int insufficientBuffer = 122;
        uint count = 0;
        uint length = 0;
        if (GetPackagesByPackageFamily(family, ref count, null, ref length, IntPtr.Zero) != insufficientBuffer)
            return "";

        var names = new IntPtr[count];
        var buffer = Marshal.AllocHGlobal(checked((int)length * sizeof(char)));
        try
        {
            if (GetPackagesByPackageFamily(family, ref count, names, ref length, buffer) != 0) return "";
            for (int index = 0; index < count; index++)
            {
                string name = Marshal.PtrToStringUni(names[index]);
                uint pathLength = 0;
                if (GetPackagePathByFullName(name, ref pathLength, null) != insufficientBuffer) continue;
                var path = new StringBuilder((int)pathLength);
                if (GetPackagePathByFullName(name, ref pathLength, path) != 0) continue;
                string executable = Path.Combine(path.ToString(), relativePath);
                if (File.Exists(executable)) return executable;
            }
            return "";
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetPackagesByPackageFamily(string name, ref uint count,
        [Out] IntPtr[] names, ref uint length, IntPtr buffer);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetPackagePathByFullName(string name, ref uint length, StringBuilder path);
}
