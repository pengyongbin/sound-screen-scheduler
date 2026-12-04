using System;
using System.Runtime.InteropServices;

namespace SoundScreenScheduler.Native
{
    /// <summary>显示器电源广播：只关屏幕，不影响程序继续守时。</summary>
    internal static class MonitorPower
    {
        const uint WM_SYSCOMMAND = 0x0112;
        const int SC_MONITORPOWER = 0xF170;
        static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        static extern bool SendNotifyMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);

        public static void Off()
        {
            // 异步投递：跨线程窗口只入队不等待，某个窗口无响应不会卡住本程序
            SendNotifyMessage(HWND_BROADCAST, WM_SYSCOMMAND, new IntPtr(SC_MONITORPOWER), new IntPtr(2));
        }

        public static void On()
        {
            SendNotifyMessage(HWND_BROADCAST, WM_SYSCOMMAND, new IntPtr(SC_MONITORPOWER), new IntPtr(-1));
            // 部分机型只发广播唤不醒，补一个 1 像素位移触发唤醒
            mouse_event(0x0001, 1, 0, 0, UIntPtr.Zero);
            mouse_event(0x0001, -1, 0, 0, UIntPtr.Zero);
        }
    }
}
