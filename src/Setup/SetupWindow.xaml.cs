using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace SoundScreenScheduler.Setup
{
    public partial class SetupWindow : Window
    {
        readonly bool _uninstallMode;
        string _installDir;
        bool _busy;
        bool _finished;

        public SetupWindow(bool uninstallMode, string targetDir, bool purge)
        {
            InitializeComponent();
            _uninstallMode = uninstallMode;

            TitleIcon.Source = EmbeddedReader.ReadImage("SSS.Setup.icon.png");
            HeaderIcon.Source = TitleIcon.Source;
            VersionText.Text = "v" + InstallerEngine.VersionText + " · 使用系统自带 .NET Framework 4.8，无需另装运行库";

            _installDir = Clean(targetDir) ?? InstallerEngine.FindInstalledDir() ?? InstallerEngine.DefaultInstallDir;

            if (uninstallMode)
            {
                TitleText.Text = "卸载程序";
                PrimaryButton.Content = "卸载";
                InstallPanel.Visibility = Visibility.Collapsed;
                UninstallPanel.Visibility = Visibility.Visible;
                PurgeCheck.IsChecked = purge;
                UninstallInfo.Text = "将删除下面目录里的程序文件，并清理快捷方式、开机自启与卸载登记：\n" +
                                     _installDir + "\n正在运行的程序会先被退出。";
                StatusText.Text = "配置和日志默认保留，需要一起清掉请勾选下面一项。";
            }
            else if (InstallerEngine.IsInstalled())
            {
                PrimaryButton.Content = "覆盖安装";
                StatusText.Text = "检测到已安装版本，点「安装」会覆盖更新，配置不会丢失。";
            }
            else
            {
                StatusText.Text = "安装到当前用户目录，不需要管理员权限。";
            }

            if (!uninstallMode) { PathBox.Text = _installDir; }
        }

        static string Clean(string path)
        {
            return string.IsNullOrWhiteSpace(path) ? null : path.Trim().Trim('"');
        }

        // ===================== 主操作 =====================

        void OnPrimaryClick(object sender, RoutedEventArgs e)
        {
            if (_finished) { Close(); return; }
            if (_busy) { return; }

            if (_uninstallMode)
            {
                StartUninstall();
            }
            else
            {
                StartInstall();
            }
        }

        void StartInstall()
        {
            string dir = Clean(PathBox.Text) ?? InstallerEngine.DefaultInstallDir;
            bool desktop = DesktopCheck.IsChecked == true;
            _installDir = dir;

            RunWork(
                () => InstallerEngine.Install(dir, desktop, Report),
                () =>
                {
                    StatusText.Text = "安装完成。开始菜单里可以搜到「定时静音 · 熄屏助手」，" +
                                      "以后也能在 设置 → 应用 里卸载。";
                    FinishUi(true);
                });
        }

        void StartUninstall()
        {
            string dir = _installDir;
            bool purge = PurgeCheck.IsChecked == true;
            bool relaunched = false;

            RunWork(
                () => relaunched = InstallerEngine.Uninstall(dir, purge, Report),
                () =>
                {
                    // 自己就在安装目录里时已转交临时副本，本窗口退出即可
                    if (relaunched) { Close(); return; }

                    StatusText.Text = purge
                        ? "卸载完成，配置与日志也已删除。"
                        : "卸载完成。配置与日志保留在 %APPDATA%\\SoundScreenScheduler，重装会自动读取。";
                    FinishUi(false);
                });
        }

        void RunWork(Action work, Action onSuccess)
        {
            _busy = true;
            SetBusy(true);

            var thread = new Thread(() =>
            {
                try
                {
                    work();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _busy = false;
                        SetBusy(false);
                        onSuccess();
                    }));
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _busy = false;
                        SetBusy(false);
                        ShowFailure(ex);
                    }));
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }

        void Report(string message)
        {
            Dispatcher.BeginInvoke(new Action(() => StatusText.Text = message));
        }

        void FinishUi(bool installed)
        {
            _finished = true;
            PrimaryButton.Content = "完成";
            CancelButton.Visibility = Visibility.Collapsed;

            if (installed)
            {
                LaunchButton.Visibility = Visibility.Visible;
                InstallPanel.IsEnabled = false;
            }
            else
            {
                UninstallPanel.IsEnabled = false;
            }
        }

        void ShowFailure(Exception ex)
        {
            StatusText.Text = "失败：" + ex.Message;
            MessageBox.Show(
                ( _uninstallMode ? "卸载失败：" : "安装失败：") + ex.Message + Environment.NewLine + Environment.NewLine +
                "常见原因：目标文件正被占用、目录没有写权限，或杀毒软件拦截了快捷方式/注册表写入。",
                InstallerEngine.DisplayName,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        // ===================== 其它交互 =====================

        void OnBrowseClick(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "选择安装位置";
                dialog.ShowNewFolderButton = true;
                if (!string.IsNullOrWhiteSpace(PathBox.Text)) { dialog.SelectedPath = PathBox.Text; }

                var result = dialog.ShowDialog(new WindowHandle(this));
                if (result == System.Windows.Forms.DialogResult.OK)
                {
                    PathBox.Text = dialog.SelectedPath;
                }
            }
        }

        void OnLaunchClick(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo(InstallerEngine.InstalledExePath(_installDir))
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                ShowFailure(ex);
                return;
            }
            Close();
        }

        void OnCancelClick(object sender, RoutedEventArgs e)
        {
            if (_busy) { return; }
            Close();
        }

        void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) { DragMove(); }
        }

        void SetBusy(bool busy)
        {
            Progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            PrimaryButton.IsEnabled = !busy;
            CancelButton.IsEnabled = !busy;
            BrowseButton.IsEnabled = !busy;
        }

        /// <summary>把 WPF 窗口句柄包给 WinForms 对话框当所有者。</summary>
        sealed class WindowHandle : System.Windows.Forms.IWin32Window
        {
            readonly IntPtr _handle;

            public WindowHandle(Window window)
            {
                _handle = new WindowInteropHelper(window).Handle;
            }

            public IntPtr Handle
            {
                get { return _handle; }
            }
        }
    }
}
