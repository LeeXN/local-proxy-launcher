using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Local Proxy Launcher")]
[assembly: System.Reflection.AssemblyProduct("Local Proxy Launcher")]

internal sealed class LauncherForm : Form
{
    private readonly ComboBox apps = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "程序" };
    private readonly TextBox executable = new TextBox { AccessibleName = "可执行文件" };
    private readonly TextBox workDirectory = new TextBox { AccessibleName = "工作目录" };
    private readonly Button browseDirectory = new Button { Text = "选择…", AutoSize = true };
    private readonly Label directoryLabel;
    private readonly TextBox arguments = new TextBox { AccessibleName = "启动参数" };
    private readonly CheckBox chromium = new CheckBox { Text = "同时设置 Chromium / Electron 代理", AutoSize = true };
    private readonly NumericUpDown port = new NumericUpDown { Minimum = 1, Maximum = 65535, Width = 86, AccessibleName = "混合代理端口" };
    private readonly Button start = new Button { Text = "代理启动" };
    private readonly Button remove = new Button { Text = "移除预设", AutoSize = true };
    private readonly Label status = new Label { AutoSize = true, AccessibleName = "启动状态" };
    private readonly LauncherSettings settings;
    private AppProfile current;
    private string discoveredPath;
    private bool changed;

    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new LauncherForm());
    }

    private LauncherForm()
    {
        string loadError = null;
        try { settings = LauncherSettings.Load(); }
        catch (Exception error)
        {
            if (!(error is IOException || error is InvalidDataException || error is InvalidOperationException ||
                error is UnauthorizedAccessException)) throw;
            settings = LauncherSettings.Defaults();
            loadError = "无法读取已保存的设置。当前使用默认设置。";
        }

        Text = "Local Proxy Launcher";
        Icon = SystemIcons.Application;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Microsoft YaHei UI", 10F);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(600, 460);
        ClientSize = new Size(650, 435);
        BackColor = Color.FromArgb(247, 249, 252);
        ForeColor = Color.FromArgb(21, 32, 51);
        MaximizeBox = false;

        var layout = new TableLayoutPanel {
            Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(22), AutoScroll = true,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        Controls.Add(layout);

        var title = new Label { Text = "应用代理启动器", Font = new Font(Font.FontFamily, 16F, FontStyle.Bold), AutoSize = true };
        AddWideRow(layout, title, 0, 32);
        AddWideRow(layout, new Label { Text = "通过本机 Clash 的 HTTP 或混合端口启动程序。", AutoSize = true, ForeColor = Color.DimGray }, 1, 33);

        var add = new Button { Text = "添加程序…", AutoSize = true };
        var browseFile = new Button { Text = "浏览…", AutoSize = true };
        AddField(layout, "程序", apps, add, 2);
        AddField(layout, "可执行文件", executable, browseFile, 3);
        directoryLabel = AddField(layout, "工作目录", workDirectory, browseDirectory, 4);
        AddField(layout, "启动参数", arguments, null, 5);
        AddField(layout, "混合端口", port, null, 6);
        layout.Controls.Add(chromium, 1, 7);
        layout.SetColumnSpan(chromium, 2);
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        start.Size = new Size(110, 33);
        start.FlatStyle = FlatStyle.Flat;
        start.FlatAppearance.BorderSize = 0;
        start.BackColor = Color.FromArgb(10, 83, 177);
        start.ForeColor = Color.White;
        remove.Height = 33;
        actions.Controls.Add(start);
        actions.Controls.Add(remove);
        AddWideRow(layout, actions, 8, 44);
        AddWideRow(layout, status, 9, 50);

        port.Value = settings.Port;
        foreach (var profile in settings.Profiles) apps.Items.Add(profile);
        apps.SelectedIndexChanged += delegate { SelectProfile(); };
        apps.SelectedIndex = Math.Max(0, Math.Min(settings.SelectedIndex, apps.Items.Count - 1));
        changed = false;
        if (loadError != null) SetStatus(loadError, true);

        executable.TextChanged += delegate { changed = true; };
        workDirectory.TextChanged += delegate { changed = true; };
        workDirectory.DragEnter += delegate(object sender, DragEventArgs e)
        {
            if (DroppedDirectory(e.Data) != null) e.Effect = DragDropEffects.Copy;
        };
        workDirectory.DragDrop += delegate(object sender, DragEventArgs e)
        {
            string directory = DroppedDirectory(e.Data);
            if (directory != null) workDirectory.Text = directory;
        };
        arguments.TextChanged += delegate { changed = true; };
        port.ValueChanged += delegate { changed = true; };
        chromium.CheckedChanged += delegate { changed = true; };
        add.Click += delegate { BrowseExecutable(true); };
        browseFile.Click += delegate { BrowseExecutable(false); };
        browseDirectory.Click += delegate { BrowseDirectory(); };
        remove.Click += delegate { RemoveProfile(); };
        start.Click += async delegate { await StartSelected(); };
        FormClosing += delegate
        {
            if (changed) SaveSettings();
        };
    }

    private static void AddWideRow(TableLayoutPanel layout, Control control, int row, int height)
    {
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.Controls.Add(control, 0, row);
        layout.SetColumnSpan(control, 3);
    }

    private static Label AddField(TableLayoutPanel layout, string label, Control control, Button button, int row)
    {
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        var caption = new Label { Text = label, AutoSize = true, Margin = new Padding(3, 7, 12, 0) };
        layout.Controls.Add(caption, 0, row);
        control.Anchor = control is NumericUpDown ? AnchorStyles.Left : AnchorStyles.Left | AnchorStyles.Right;
        layout.Controls.Add(control, 1, row);
        if (button == null) layout.SetColumnSpan(control, 2);
        else
        {
            button.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            layout.Controls.Add(button, 2, row);
        }
        return caption;
    }

    private void SelectProfile()
    {
        CaptureFields();
        current = (AppProfile)apps.SelectedItem;
        if (current == null) return;

        discoveredPath = Launcher.FindExecutable(current.Kind);
        executable.Text = current.Executable ?? discoveredPath;
        bool isAgy = current.Kind == AppKind.Agy;
        directoryLabel.Text = isAgy ? "项目目录" : "工作目录";
        workDirectory.AccessibleName = directoryLabel.Text;
        workDirectory.AllowDrop = isAgy;
        browseDirectory.Text = isAgy ? "选项目…" : "选择…";
        workDirectory.Text = Launcher.NormalizeDirectory(current.Directory);
        if (isAgy && workDirectory.Text.Length == 0)
            workDirectory.Text = Launcher.DefaultDirectory(current.Kind, executable.Text);
        arguments.Text = current.Arguments ?? "";
        chromium.Checked = current.ChromiumProxy;
        remove.Enabled = current.Kind == AppKind.Custom;
        changed = true;

        if (executable.Text.Length == 0) SetStatus("未找到安装位置，请浏览选择程序。", false);
        else if (isAgy)
            SetStatus("选择、粘贴或拖入项目文件夹，AGY 会在该目录启动。", false);
        else if (current.Kind == AppKind.CodexCli)
            SetStatus("启动后会打开程序自己的控制台窗口。", false);
        else SetStatus("如果程序已在运行，请先完全退出，再从这里启动。", false);
    }

    private void CaptureFields()
    {
        if (current == null) return;
        string path = executable.Text.Trim();
        current.Executable = path.Length == 0 || path == discoveredPath ? null : path;
        current.Directory = Launcher.NormalizeDirectory(workDirectory.Text);
        current.Arguments = arguments.Text;
        current.ChromiumProxy = chromium.Checked;
    }

    private void BrowseExecutable(bool addProfile)
    {
        using (var dialog = new OpenFileDialog { Title = "选择程序", Filter = "可执行文件 (*.exe)|*.exe", RestoreDirectory = true })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (!addProfile) { executable.Text = dialog.FileName; return; }
            var profile = new AppProfile {
                Kind = AppKind.Custom,
                Name = Path.GetFileNameWithoutExtension(dialog.FileName),
                Executable = dialog.FileName,
            };
            settings.Profiles.Add(profile);
            apps.SelectedIndex = apps.Items.Add(profile);
        }
    }

    private void BrowseDirectory()
    {
        using (var dialog = new FolderBrowserDialog {
            Description = current.Kind == AppKind.Agy ? "选择 AGY CLI 的项目文件夹" : "选择程序的工作目录",
            SelectedPath = Launcher.NormalizeDirectory(workDirectory.Text),
        })
            if (dialog.ShowDialog(this) == DialogResult.OK) workDirectory.Text = dialog.SelectedPath;
    }

    private static string DroppedDirectory(IDataObject data)
    {
        var paths = data.GetData(DataFormats.FileDrop) as string[];
        return paths != null && paths.Length == 1 && Directory.Exists(paths[0]) ? paths[0] : null;
    }

    private void RemoveProfile()
    {
        if (current == null || current.Kind != AppKind.Custom) return;
        int index = apps.SelectedIndex;
        current = null;
        settings.Profiles.RemoveAt(index);
        apps.Items.RemoveAt(index);
        apps.SelectedIndex = Math.Min(index, apps.Items.Count - 1);
    }

    private bool SaveSettings()
    {
        CaptureFields();
        settings.Port = (int)port.Value;
        settings.SelectedIndex = apps.SelectedIndex;
        try { settings.Save(); changed = false; return true; }
        catch (Exception error)
        {
            if (!(error is IOException || error is UnauthorizedAccessException)) throw;
            SetStatus("无法保存预设。" + error.Message, true);
            return false;
        }
    }

    private async System.Threading.Tasks.Task StartSelected()
    {
        if (current == null) return;
        start.Enabled = false;
        try
        {
            string name = current.Name;
            string path = executable.Text.Trim();
            int proxyPort = (int)port.Value;
            var profile = new AppProfile {
                Kind = current.Kind, Executable = path, Directory = workDirectory.Text,
                Arguments = arguments.Text, ChromiumProxy = chromium.Checked,
            };
            var info = Launcher.StartInfo(profile, proxyPort);
            if ((profile.Kind == AppKind.CodexDesktop || profile.Kind == AppKind.AntigravityIde) && Launcher.IsRunning(path))
                throw new InvalidOperationException("程序已在运行。请先完全退出（包括托盘图标），再代理启动。");

            SetStatus("正在检查本机代理端口…", false);
            await Launcher.CheckPort(proxyPort);
            if (IsDisposed) return;

            using (var process = Process.Start(info))
                if (process == null) throw new InvalidOperationException("Windows 未能启动所选程序。");
            if (SaveSettings())
            {
                string message = "已启动 " + name + "，使用本机代理 " + proxyPort + "。";
                if (profile.Kind == AppKind.Agy) message += Environment.NewLine + "项目目录 " + info.WorkingDirectory;
                SetStatus(message, false);
            }
        }
        catch (Exception error)
        {
            if (!(error is InvalidOperationException || error is ArgumentException || error is IOException ||
                error is System.ComponentModel.Win32Exception || error is UnauthorizedAccessException)) throw;
            if (!IsDisposed) SetStatus(error.Message, true);
        }
        finally { if (!IsDisposed) start.Enabled = true; }
    }

    private void SetStatus(string message, bool error)
    {
        status.MaximumSize = new Size(ClientSize.Width - 48, 0);
        status.Text = message;
        status.ForeColor = error ? Color.FromArgb(160, 35, 35) : Color.FromArgb(64, 80, 102);
    }
}
