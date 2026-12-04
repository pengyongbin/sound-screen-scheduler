using System;

namespace SoundScreenScheduler.Services
{
    /// <summary>对外的动作入口：统一做日志与异常收口。</summary>
    internal static class DeviceActions
    {
        static string _lastError;

        public static bool Mute(bool muted)
        {
            try
            {
                Native.AudioEndpoint.SetMuted(muted);
                Logger.Write("静音状态设置为 " + muted);
                return true;
            }
            catch (Exception ex)
            {
                Report("静音操作失败", ex);
                return false;
            }
        }

        /// <summary>读不到当前状态时返回 null（例如没有播放设备）。</summary>
        public static bool? ReadMuted()
        {
            try
            {
                return Native.AudioEndpoint.IsMuted();
            }
            catch (Exception ex)
            {
                Report("读取静音状态失败", ex);
                return null;
            }
        }

        public static bool ScreenOff()
        {
            try
            {
                Native.MonitorPower.Off();
                Logger.Write("执行熄屏");
                return true;
            }
            catch (Exception ex)
            {
                Report("熄屏失败", ex);
                return false;
            }
        }

        public static bool ScreenOn()
        {
            try
            {
                Native.MonitorPower.On();
                Logger.Write("执行亮屏");
                return true;
            }
            catch (Exception ex)
            {
                Report("亮屏失败", ex);
                return false;
            }
        }

        /// <summary>同一句错误只记一次，避免没有音频设备时每秒刷满日志。</summary>
        static void Report(string action, Exception ex)
        {
            string message = action + "：" + ex.Message;
            if (string.Equals(message, _lastError, StringComparison.Ordinal)) { return; }
            _lastError = message;
            Logger.Write(message);
        }
    }
}
