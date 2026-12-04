using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace SoundScreenScheduler.Setup
{
    /// <summary>
    /// 当前用户范围的安装/卸载：不写机器级注册表、不要管理员权限，
    /// 文件落在 %LOCALAPPDATA%\Programs\SoundScreenScheduler。
    /// </summary>
    internal static class InstallerEngine
    {
        public const string DisplayName = "定时静音 · 熄屏助手";
        public const string ShortcutFileName = "定时静音 · 熄屏助手.lnk";
        public const string FolderName = "SoundScreenScheduler";
        public const string AppExeName = "SoundScreenScheduler.exe";
        public const string UninstallerExeName = "uninstall.exe";
        public const string AppProcessName = "SoundScreenScheduler";

        public const string UninstallArg = "--uninstall";
        public const string TargetArg = "--target";
        public const string PurgeArg = "--purge";

        const string AppExeResource = "SSS.Setup.App.exe";
        const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValueName = "SoundScreenScheduler";
        const string UninstallKeyPath =
            @"Software\Microsoft\Windows\CurrentVersion\Uninstall\SoundScreenScheduler";
        const string ExitEventName = @"Local\SoundScreenScheduler.ExitRequest";

        public static string DefaultInstallDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs", FolderName);
            }
        }

        public static string UserDataDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), FolderName);
            }
        }

        public static string SelfPath
        {
            get { return Assembly.GetExecutingAssembly().Location; }
        }

        public static string VersionText
        {
            get
            {
                Version version = Assembly.GetExecutingAssembly().GetName().Version;
                return version.Major + "." + version.Minor + "." + version.Build;
            }
        }

        public static string InstalledExePath(string installDir)
        {
            return Path.Combine(installDir, AppExeName);
        }

        public static string UninstallerPath(string installDir)
        {
            return Path.Combine(installDir, UninstallerExeName);
        }

        // ===================== 安装 =====================

        public static void Install(string installDir, bool desktopShortcut, Action<string> report)
        {
            report = report ?? NoProgress;
            if (string.IsNullOrWhiteSpace(installDir)) { throw new ArgumentException("安装目录不能为空"); }
            if (!Path.IsPathRooted(installDir)) { throw new ArgumentException("请填写绝对路径"); }

            string exePath = InstalledExePath(installDir);

            report("正在关闭正在运行的实例…");
            StopRunningInstances(exePath);

            report("正在复制主程序…");
            Directory.CreateDirectory(installDir);
            File.WriteAllBytes(exePath, EmbeddedReader.ReadBytes(AppExeResource));

            report("正在写入卸载程序…");
            string uninstaller = UninstallerPath(installDir);
            if (!PathsEqual(SelfPath, uninstaller))
            {
                File.Copy(SelfPath, uninstaller, true);
            }

            report("正在创建快捷方式…");
            ShortcutCreator.Create(StartMenuShortcutPath(), exePath, installDir, exePath, DisplayName);
            if (desktopShortcut)
            {
                ShortcutCreator.Create(DesktopShortcutPath(), exePath, installDir, exePath, DisplayName);
            }

            report("正在登记卸载信息…");
            WriteUninstallEntry(installDir, exePath, uninstaller);
        }

        // ===================== 卸载 =====================

        /// <summary>返回 true 表示已转交临时副本继续执行，当前进程可以直接退出。</summary>
        public static bool Uninstall(string installDir, bool purgeUserData, Action<string> report)
        {
            if (IsPathUnder(installDir, SelfPath))
            {
                RelaunchFromTemp(installDir, purgeUserData);
                return true;
            }

            DoUninstall(installDir, purgeUserData, report);
            return false;
        }

        static void DoUninstall(string installDir, bool purgeUserData, Action<string> report)
        {
            report = report ?? NoProgress;
            report("正在退出正在运行的程序…");
            StopRunningInstances(InstalledExePath(installDir));

            report("正在移除开机自启…");
            RemoveAutoStart();

            report("正在删除快捷方式…");
            TryDelete(StartMenuShortcutPath());
            TryDelete(DesktopShortcutPath());

            report("正在删除程序文件…");
            DeleteDirectoryWithRetry(installDir);

            report("正在移除卸载信息…");
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(UninstallKeyPath, false);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("移除卸载信息失败：" + ex.Message, ex);
            }

            if (purgeUserData)
            {
                report("正在删除配置与日志…");
                TryDeleteDirectory(UserDataDir);
            }
        }

        static void RelaunchFromTemp(string installDir, bool purgeUserData)
        {
            string tempCopy = Path.Combine(
                Path.GetTempPath(), "sss-uninstall-" + Guid.NewGuid().ToString("N") + ".exe");
            File.Copy(SelfPath, tempCopy, true);

            string args = UninstallArg + " " + Quote(TargetArg) + " " + Quote(installDir);
            if (purgeUserData) { args += " " + PurgeArg; }

            var info = new ProcessStartInfo(tempCopy, args) { UseShellExecute = false };
            Process.Start(info);
        }

        // ===================== 已安装信息 =====================

        public static string FindInstalledDir()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(UninstallKeyPath))
                {
                    if (key != null)
                    {
                        string location = key.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(location) && Directory.Exists(location)) { return location; }
                    }
                }
            }
            catch
            {
            }

            return File.Exists(InstalledExePath(DefaultInstallDir)) ? DefaultInstallDir : null;
        }

        public static bool IsInstalled()
        {
            return FindInstalledDir() != null;
        }

        // ===================== 辅助 =====================

        static void NoProgress(string message)
        {
        }

        static string StartMenuShortcutPath()
        {
            string programs = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs");
            return Path.Combine(programs, ShortcutFileName);
        }

        static string DesktopShortcutPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutFileName);
        }

        static void WriteUninstallEntry(string installDir, string exePath, string uninstaller)
        {
            long sizeKb = 0;
            foreach (string file in Directory.GetFiles(installDir))
            {
                sizeKb += new FileInfo(file).Length / 1024;
            }

            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallKeyPath))
            {
                key.SetValue("DisplayName", DisplayName);
                key.SetValue("DisplayVersion", VersionText);
                key.SetValue("Publisher", FolderName);
                key.SetValue("InstallLocation", installDir);
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
                key.SetValue("DisplayIcon", exePath);
                key.SetValue("UninstallString", "\"" + uninstaller + "\" " + UninstallArg);
                key.SetValue("EstimatedSize", (int)Math.Max(1, sizeKb), RegistryValueKind.DWord);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        static void RemoveAutoStart()
        {
            try
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (run == null) { return; }
                    string value = run.GetValue(RunValueName) as string;
                    if (string.IsNullOrEmpty(value)) { return; }
                    // 新旧两条自启项共用同一个值名（旧版指向 ps1），卸载时一并清掉
                    run.DeleteValue(RunValueName, false);
                }
            }
            catch
            {
                // 自启项没清干净不影响卸载主体，留给用户手动处理
            }
        }

        static void StopRunningInstances(string exePath)
        {
            if (RequestGracefulExit(3000)) { return; }

            foreach (Process process in Process.GetProcessesByName(AppProcessName))
            {
                using (process)
                {
                    string path = null;
                    try
                    {
                        if (process.MainModule != null) { path = process.MainModule.FileName; }
                    }
                    catch
                    {
                    }
                    if (path == null || !PathsEqual(path, exePath)) { continue; }

                    try
                    {
                        process.Kill();
                        process.WaitForExit(2000);
                    }
                    catch
                    {
                    }
                }
            }
        }

        /// <summary>让实例自己退出，托盘图标不会残留；没有实例在监听时返回 false。</summary>
        static bool RequestGracefulExit(int waitMs)
        {
            EventWaitHandle handle;
            if (!EventWaitHandle.TryOpenExisting(ExitEventName, out handle)) { return false; }

            using (handle)
            {
                handle.Set();
                DateTime deadline = DateTime.Now.AddMilliseconds(waitMs);
                while (DateTime.Now < deadline && Process.GetProcessesByName(AppProcessName).Length > 0)
                {
                    Thread.Sleep(150);
                }
            }
            return Process.GetProcessesByName(AppProcessName).Length == 0;
        }

        static void DeleteDirectoryWithRetry(string dir)
        {
            if (!Directory.Exists(dir)) { return; }

            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    Directory.Delete(dir, true);
                    return;
                }
                catch (IOException)
                {
                    Thread.Sleep(400);
                }
            }
            throw new InvalidOperationException("部分文件仍被占用，请稍后手动删除目录：" + dir);
        }

        static void TryDeleteDirectory(string dir)
        {
            try
            {
                if (Directory.Exists(dir)) { Directory.Delete(dir, true); }
            }
            catch
            {
            }
        }

        static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) { File.Delete(path); }
            }
            catch
            {
            }
        }

        static bool PathsEqual(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) { return false; }
            try
            {
                return string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar),
                                     Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar),
                                     StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>判断 child 是否位于 parent 目录下（用于卸载时判断自身位置）。</summary>
        static bool IsPathUnder(string parent, string child)
        {
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(child)) { return false; }

            string parentFull = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar) +
                                Path.DirectorySeparatorChar;
            string childFull = Path.GetFullPath(child);
            return childFull.StartsWith(parentFull, StringComparison.OrdinalIgnoreCase);
        }

        static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }
    }
}
