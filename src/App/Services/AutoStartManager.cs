using System;
using Microsoft.Win32;

namespace SoundScreenScheduler.Services
{
    internal static class AutoStartManager
    {
        const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "SoundScreenScheduler";

        public static bool IsEnabled()
        {
            try
            {
                using (var run = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    return run != null && run.GetValue(ValueName) != null;
                }
            }
            catch (Exception ex)
            {
                Logger.Write("读取开机自启状态失败：" + ex.Message);
                return false;
            }
        }

        public static void Set(bool enabled, string exePath)
        {
            try
            {
                using (var run = Registry.CurrentUser.OpenSubKey(RunKeyPath, true) ??
                                 Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (enabled)
                    {
                        run.SetValue(ValueName, "\"" + exePath + "\"", RegistryValueKind.String);
                        Logger.Write("已写入开机自启：" + exePath);
                    }
                    else
                    {
                        run.DeleteValue(ValueName, false);
                        Logger.Write("已移除开机自启");
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Write("开机自启设置失败：" + ex.Message);
            }
        }
    }
}
