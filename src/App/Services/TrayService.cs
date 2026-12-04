using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SoundScreenScheduler.Services
{
    /// <summary>托盘图标 + 右键菜单，图标随系统静音状态切换。</summary>
    internal sealed class TrayService : IDisposable
    {
        const string NormalResource = "SSS.tray-normal.png";
        const string MutedResource = "SSS.tray-muted.png";
        const string DefaultTip = "定时静音 · 熄屏助手";
        const int MaxTipLength = 63;

        readonly NotifyIcon _icon;
        readonly ToolStripMenuItem _muteItem;
        readonly Icon _normalIcon;
        readonly Icon _mutedIcon;

        public event EventHandler OpenRequested;
        public event EventHandler ExitRequested;
        public event EventHandler ToggleMuteRequested;
        public event EventHandler ScreenOffRequested;

        public TrayService()
        {
            _normalIcon = LoadIcon(NormalResource);
            _mutedIcon = LoadIcon(MutedResource);

            var menu = new ContextMenuStrip();
            menu.Items.Add(CreateItem("显示主界面", OpenRequested));

            _muteItem = new ToolStripMenuItem("切换静音");
            _muteItem.Click += (s, e) => Raise(ToggleMuteRequested);
            menu.Items.Add(_muteItem);

            menu.Items.Add(CreateItem("立即熄屏", ScreenOffRequested));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(CreateItem("退出", ExitRequested));

            _icon = new NotifyIcon
            {
                Icon = _normalIcon,
                Text = DefaultTip,
                ContextMenuStrip = menu,
                Visible = true
            };
            _icon.DoubleClick += (s, e) => Raise(OpenRequested);
        }

        public void ShowBalloon(string title, string text)
        {
            _icon.BalloonTipTitle = title;
            _icon.BalloonTipText = text;
            _icon.ShowBalloonTip(1500);
        }

        public void UpdateState(bool muted, string tooltip)
        {
            _icon.Icon = muted ? _mutedIcon : _normalIcon;
            _muteItem.Text = muted ? "取消静音" : "切换静音";
            _icon.Text = string.IsNullOrEmpty(tooltip) ? DefaultTip : Truncate(tooltip);
        }

        static string Truncate(string text)
        {
            return text.Length <= MaxTipLength ? text : text.Substring(0, MaxTipLength);
        }

        ToolStripMenuItem CreateItem(string text, EventHandler handler)
        {
            var item = new ToolStripMenuItem(text);
            item.Click += (s, e) => Raise(handler);
            return item;
        }

        void Raise(EventHandler handler)
        {
            if (handler != null) { handler(this, EventArgs.Empty); }
        }

        public void Dispose()
        {
            _icon.Visible = false;
            _icon.Dispose();
            _normalIcon.Dispose();
            _mutedIcon.Dispose();
        }

        static Icon LoadIcon(string resourceName)
        {
            byte[] bytes;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException("缺少内嵌图标资源：" + resourceName);
                }
                bytes = ReadAll(stream);
            }

            // Bitmap 会持有这个流，不能提前释放
            using (var source = new Bitmap(new MemoryStream(bytes)))
            {
                int edge = SystemInformation.SmallIconSize.Width;
                using (var scaled = Rescale(source, edge))
                {
                    IntPtr handle = scaled.GetHicon();
                    try
                    {
                        using (var fromHandle = Icon.FromHandle(handle))
                        {
                            return (Icon)fromHandle.Clone();
                        }
                    }
                    finally
                    {
                        DestroyIcon(handle);
                    }
                }
            }
        }

        static Bitmap Rescale(Bitmap source, int edge)
        {
            var target = new Bitmap(edge, edge, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(target))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                g.DrawImage(source, new Rectangle(0, 0, edge, edge));
            }
            return target;
        }

        static byte[] ReadAll(Stream stream)
        {
            var buffer = new MemoryStream();
            byte[] chunk = new byte[8192];
            int read;
            while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
            {
                buffer.Write(chunk, 0, read);
            }
            return buffer.ToArray();
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool DestroyIcon(IntPtr handle);
    }
}
