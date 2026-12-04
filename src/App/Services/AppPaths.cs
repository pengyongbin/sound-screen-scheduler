using System;
using System.IO;
using System.Reflection;

namespace SoundScreenScheduler.Services
{
    /// <summary>
    /// 配置与日志放在 %APPDATA%\SoundScreenScheduler，安装到只读目录后依然可写。
    /// 首次运行时把 exe 同目录的旧 config.json 迁移过来。
    /// </summary>
    internal static class AppPaths
    {
        public static string DataDir { get; private set; }
        public static string ConfigPath { get; private set; }
        public static string LogPath { get; private set; }
        public static string ExePath { get; private set; }
        public static string ExeDir { get; private set; }

        static AppPaths()
        {
            DataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SoundScreenScheduler");
            ConfigPath = Path.Combine(DataDir, "config.json");
            LogPath = Path.Combine(DataDir, "app.log");
            ExePath = Assembly.GetExecutingAssembly().Location;
            ExeDir = Path.GetDirectoryName(ExePath) ?? Environment.CurrentDirectory;
        }

        public static string LegacyConfigPath
        {
            get { return Path.Combine(ExeDir, "config.json"); }
        }

        public static void EnsureDataDir()
        {
            Directory.CreateDirectory(DataDir);
        }

        public static void MigrateLegacyConfig()
        {
            string legacy = LegacyConfigPath;
            if (string.Equals(Path.GetFullPath(legacy), Path.GetFullPath(ConfigPath),
                    StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            if (File.Exists(ConfigPath) || !File.Exists(legacy)) { return; }

            EnsureDataDir();
            File.Copy(legacy, ConfigPath, false);
            Logger.Write("已迁移旧配置：" + legacy);
        }
    }
}
