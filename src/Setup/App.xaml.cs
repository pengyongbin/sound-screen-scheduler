using System;
using System.Windows;
using System.Windows.Threading;

namespace SoundScreenScheduler.Setup
{
    public partial class App : Application
    {
        /// <summary>不弹界面直接执行，供脚本或想一步到位的人用：退出码 0 成功、1 失败。</summary>
        const string QuietArg = "--quiet";

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += OnUnhandledException;

            bool uninstallMode = false;
            bool purge = false;
            bool quiet = false;
            string targetDir = null;

            for (int i = 0; i < e.Args.Length; i++)
            {
                string arg = e.Args[i];
                if (string.Equals(arg, InstallerEngine.UninstallArg, StringComparison.OrdinalIgnoreCase))
                {
                    uninstallMode = true;
                }
                else if (string.Equals(arg, InstallerEngine.PurgeArg, StringComparison.OrdinalIgnoreCase))
                {
                    purge = true;
                }
                else if (string.Equals(arg, QuietArg, StringComparison.OrdinalIgnoreCase))
                {
                    quiet = true;
                }
                else if (string.Equals(arg, InstallerEngine.TargetArg, StringComparison.OrdinalIgnoreCase) &&
                         i + 1 < e.Args.Length)
                {
                    targetDir = e.Args[++i];
                }
            }

            if (quiet)
            {
                RunQuiet(uninstallMode, targetDir, purge);
                return;
            }

            var window = new SetupWindow(uninstallMode, targetDir, purge);
            window.Show();
        }

        void RunQuiet(bool uninstallMode, string targetDir, bool purge)
        {
            string dir = string.IsNullOrWhiteSpace(targetDir)
                ? (uninstallMode
                    ? InstallerEngine.FindInstalledDir() ?? InstallerEngine.DefaultInstallDir
                    : InstallerEngine.DefaultInstallDir)
                : targetDir.Trim().Trim('"');

            try
            {
                if (uninstallMode)
                {
                    if (InstallerEngine.Uninstall(dir, purge, null)) { return; }
                }
                else
                {
                    InstallerEngine.Install(dir, false, null);
                }
                Shutdown();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    (uninstallMode ? "卸载失败：" : "安装失败：") + ex.Message,
                    InstallerEngine.DisplayName, MessageBoxButton.OK, MessageBoxImage.Error);
                Environment.ExitCode = 1;
                Shutdown();
            }
        }

        void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)        {
            MessageBox.Show(
                "安装程序出错了：" + e.Exception.Message,
                InstallerEngine.DisplayName,
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            e.Handled = true;
        }
    }
}
