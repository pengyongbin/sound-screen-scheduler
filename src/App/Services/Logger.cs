using System;
using System.IO;
using System.Text;

namespace SoundScreenScheduler.Services
{
    internal static class Logger
    {
        const long MaxBytes = 256 * 1024;
        const int KeepLines = 500;
        static readonly object Gate = new object();

        public static void Write(string message)
        {
            try
            {
                lock (Gate)
                {
                    AppPaths.EnsureDataDir();
                    TrimIfNeeded();
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message;
                    File.AppendAllText(AppPaths.LogPath, line + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch
            {
                // 日志写不进去不该影响守时
            }
        }

        static void TrimIfNeeded()
        {
            var info = new FileInfo(AppPaths.LogPath);
            if (!info.Exists || info.Length < MaxBytes) { return; }

            string[] lines = File.ReadAllLines(AppPaths.LogPath, Encoding.UTF8);
            if (lines.Length <= KeepLines) { return; }

            string[] tail = new string[KeepLines];
            Array.Copy(lines, lines.Length - KeepLines, tail, 0, KeepLines);
            File.WriteAllLines(AppPaths.LogPath, tail, Encoding.UTF8);
        }
    }
}
