using System;
using System.Windows;
using System.Windows.Threading;
using SoundScreenScheduler.Services;

namespace SoundScreenScheduler
{
    public partial class App : Application
    {
        /// <summary>开机自启带上它，登录后只在托盘守时，不弹窗口。</summary>
        public const string MinimizedArg = "--minimized";

        /// <summary>命令行退出：让后台实例自己收摊，托盘图标不会残留。</summary>
        public const string ExitArg = "--exit";

        InstanceGuard _guard;
        MainWindow _window;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            if (HasArg(e.Args, ExitArg))
            {
                InstanceGuard.Signal(InstanceGuard.ExitEventName);
                // 没建过窗口，Shutdown 之后消息循环还会挂着，直接退出进程
                Environment.Exit(0);
                return;
            }

            _guard = new InstanceGuard();
            if (!_guard.IsFirstInstance)
            {
                InstanceGuard.Signal(InstanceGuard.ShowEventName);
                Environment.Exit(0);
                return;
            }

            DispatcherUnhandledException += OnUnhandledException;

            try
            {
                AppPaths.MigrateLegacyConfig();
            }
            catch (Exception ex)
            {
                Logger.Write("旧配置迁移失败：" + ex.Message);
            }

            Logger.Write("程序启动");

            _window = new MainWindow();
            _guard.ShowRequested += ShowExistingWindow;
            _guard.ExitRequested += RequestExit;
            _guard.StartListening();
            _window.Show();

            if (HasArg(e.Args, MinimizedArg))
            {
                _window.HideToTray(true);
                _window.NotifyBackgroundStart();
            }
        }

        static bool HasArg(string[] args, string expected)
        {
            foreach (string arg in args)
            {
                if (string.Equals(arg, expected, StringComparison.OrdinalIgnoreCase)) { return true; }
            }
            return false;
        }

        void ShowExistingWindow()
        {
            if (_window == null) { return; }
            _window.Dispatcher.BeginInvoke(new Action(() => _window.RestoreFromTray()));
        }

        void RequestExit()
        {
            if (_window == null) { return; }
            _window.Dispatcher.BeginInvoke(new Action(() => _window.ExitProgrammatically()));
        }

        void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Logger.Write("未处理异常：" + e.Exception);
            MessageBox.Show(
                "出了点问题：" + e.Exception.Message + Environment.NewLine + Environment.NewLine +
                "程序会继续在后台守时，详情见日志 app.log。",
                "定时静音 · 熄屏助手",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            e.Handled = true;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (_guard != null)
            {
                _guard.Dispose();
                _guard = null;
            }
            Logger.Write("程序退出");
            base.OnExit(e);
        }
    }
}
