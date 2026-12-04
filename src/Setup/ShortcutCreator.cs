using System;

namespace SoundScreenScheduler.Setup
{
    /// <summary>用系统自带的 WScript.Shell 创建 .lnk，不引入 COM 引用、不落临时脚本。</summary>
    internal static class ShortcutCreator
    {
        public static void Create(string lnkPath, string target, string workingDir,
                                  string iconLocation, string description)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
            {
                throw new InvalidOperationException("这台机器上没有 WScript.Shell，无法创建快捷方式");
            }

            dynamic shell = Activator.CreateInstance(shellType);
            try
            {
                dynamic link = shell.CreateShortcut(lnkPath);
                link.TargetPath = target;
                link.WorkingDirectory = workingDir;
                link.IconLocation = iconLocation;
                link.Description = description;
                link.Save();
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
            }
        }
    }
}
