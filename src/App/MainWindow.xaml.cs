using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SoundScreenScheduler.Services;

namespace SoundScreenScheduler
{
    public partial class MainWindow : Window
    {
        const string BrandResource = "SSS.brand.png";

        readonly AppConfig _cfg;
        readonly Scheduler _scheduler;
        readonly DispatcherTimer _timer;
        TrayService _tray;

        bool _reallyExit;
        bool _uiReady;
        bool _dirty;
        int _tickCount;
        bool? _mutedState;

        public MainWindow()
        {
            InitializeComponent();

            _cfg = AppConfig.Load();
            _scheduler = new Scheduler(_cfg);
            _scheduler.Executed += OnActionExecuted;

            ImageSource brand = LoadBrand();
            TitleIcon.Source = brand;
            Icon = brand;
            VersionText.Text = "v" + ProductVersion();

            MuteStart.TimeChanged += OnTimeChanged;
            MuteEnd.TimeChanged += OnTimeChanged;
            ScreenOffBox.TimeChanged += OnTimeChanged;
            ScreenOnBox.TimeChanged += OnTimeChanged;

            SetupTray();

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += OnTick;

            // 控件模板要等首次布局才实例化，开关状态必须放到 Loaded 之后设置，
            // 否则 ToggleSwitch 动画找不到模板部件。
            Loaded += OnLoaded;
            ContentRendered += OnContentRendered;
            Closing += OnWindowClosing;
        }

        bool _configApplied;

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_configApplied) { return; }
            _configApplied = true;
            ApplyConfigToUi();
        }

        // ===================== 装载 =====================

        void OnContentRendered(object sender, EventArgs e)
        {
            _uiReady = true;
            string note = _scheduler.SyncMuteState(DateTime.Now);
            RefreshLive();
            SetStatus(note ?? "已就绪，后台守时中");
            _timer.Start();
        }

        void ApplyConfigToUi()
        {
            MuteSwitch.IsChecked = _cfg.MuteEnabled;
            ScreenSwitch.IsChecked = _cfg.ScreenEnabled;
            MuteStart.Value = _cfg.MuteTime;
            MuteEnd.Value = _cfg.UnmuteTime;
            ScreenOffBox.Value = _cfg.ScreenOffTime;
            ScreenOnBox.Value = _cfg.ScreenOnTime;
            DayModeRadio(_cfg.Days).IsChecked = true;
            SyncCheck.IsChecked = _cfg.SyncOnStart;
            AutoStartCheck.IsChecked = AutoStartManager.IsEnabled();

            UpdateBodyState();
            UpdateDayChip();
        }

        RadioButton DayModeRadio(int index)
        {
            if (index == 1) { return DayWorkday; }
            if (index == 2) { return DayWeekend; }
            return DayEvery;
        }

        int CurrentDayMode()
        {
            if (DayWorkday.IsChecked == true) { return 1; }
            if (DayWeekend.IsChecked == true) { return 2; }
            return 0;
        }

        // ===================== 实时刷新 =====================

        void OnTick(object sender, EventArgs e)
        {
            try
            {
                DateTime now = DateTime.Now;
                _scheduler.Tick(now);

                _tickCount++;
                if (_tickCount % 2 == 0)
                {
                    _mutedState = DeviceActions.ReadMuted();
                }
                RefreshLive();
            }
            catch (Exception ex)
            {
                Logger.Write("计时器异常：" + ex.Message);
            }
        }

        void RefreshLive()
        {
            DateTime now = DateTime.Now;
            ClockText.Text = now.ToString("HH:mm:ss");
            DateText.Text = now.ToString("yyyy-MM-dd") + "  " + TimeUtil.DayName(now.DayOfWeek);

            bool muted = _mutedState == true;
            ApplyBadge(muted, _mutedState == null);

            NextEvent next = _scheduler.PeekNext(now);
            if (next == null)
            {
                NextText.Text = "未启用任何计划";
                NextSubText.Text = "打开「声音」或「屏幕」开关并设置时间后，这里会显示倒计时。";
            }
            else
            {
                NextText.Text = "距「" + next.Action.Label + "」还有 " + TimeUtil.DescribeDelta(next.Until);
                NextSubText.Text = next.When.ToString("MM-dd HH:mm") + " 执行 · " + DescribePlan();
            }

            if (_tray != null)
            {
                _tray.UpdateState(muted, BuildTrayTip(next));
            }
        }

        void ApplyBadge(bool muted, bool unknown)
        {
            string bgKey, fgKey, text;
            if (unknown)
            {
                bgKey = "BadgeNeutralBgBrush";
                fgKey = "BadgeNeutralFgBrush";
                text = "音量状态未知";
            }
            else if (muted)
            {
                bgKey = "BadgeWarnBgBrush";
                fgKey = "BadgeWarnFgBrush";
                text = "已静音";
            }
            else
            {
                bgKey = "BadgeSoftBgBrush";
                fgKey = "BadgeAccentFgBrush";
                text = "未静音";
            }

            MuteBadge.Background = (Brush)FindResource(bgKey);
            MuteBadgeText.Foreground = (Brush)FindResource(fgKey);
            MuteBadgeText.Text = text;
        }

        string DescribePlan()
        {
            var parts = new List<string>();
            if (_cfg.MuteEnabled) { parts.Add("声音 " + _cfg.MuteTime + "→" + _cfg.UnmuteTime); }
            if (_cfg.ScreenEnabled) { parts.Add("屏幕 " + _cfg.ScreenOffTime + "→" + _cfg.ScreenOnTime); }
            parts.Add(_cfg.DayModeName);
            return string.Join(" · ", parts.ToArray());
        }

        string BuildTrayTip(NextEvent next)
        {
            if (next == null) { return "定时静音 · 熄屏助手（未启用计划）"; }
            return "定时静音 · 熄屏助手｜下次 " + next.Action.Label + " " + next.When.ToString("MM-dd HH:mm");
        }

        void UpdateDayChip()
        {
            DayChipText.Text = AppConfig.DayModeNames[CurrentDayMode()];
        }

        void UpdateBodyState()
        {
            bool soundOn = MuteSwitch.IsChecked == true;
            bool screenOn = ScreenSwitch.IsChecked == true;

            MuteBody.Opacity = soundOn ? 1 : 0.45;
            MuteBody.IsHitTestVisible = soundOn;
            MuteNowButton.IsEnabled = soundOn;

            ScreenBody.Opacity = screenOn ? 1 : 0.45;
            ScreenBody.IsHitTestVisible = screenOn;
            ScreenNowButton.IsEnabled = screenOn;
        }

        // ===================== 交互 =====================

        void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) { DragMove(); }
        }

        void OnSwitchChanged(object sender, RoutedEventArgs e)
        {
            UpdateBodyState();
            MarkDirty();
        }

        void OnDayModeChanged(object sender, RoutedEventArgs e)
        {
            UpdateDayChip();
            MarkDirty();
        }

        void OnTimeChanged(object sender, EventArgs e)
        {
            MarkDirty();
        }

        void OnToggleMuteClick(object sender, RoutedEventArgs e)
        {
            ToggleMute();
        }

        void OnScreenOffClick(object sender, RoutedEventArgs e)
        {
            ScreenOffNow();
        }

        void ScreenOffNow()
        {
            if (DeviceActions.ScreenOff())
            {
                SetStatus("手动：已熄屏");
            }
            else
            {
                SetStatus("熄屏失败，详见日志");
            }
        }

        void ToggleMute()
        {
            bool? current = DeviceActions.ReadMuted();
            if (current == null)
            {
                SetStatus("读不到系统音量，请确认默认播放设备");
                return;
            }

            bool target = current == false;
            if (!DeviceActions.Mute(target))
            {
                SetStatus("静音操作失败，详见日志");
                return;
            }

            _mutedState = target;
            RefreshLive();
            SetStatus(target ? "手动：已静音" : "手动：已恢复声音");
        }

        void OnActionExecuted(PlannedAction action, bool ok)
        {
            if (action.Key == "Mute" || action.Key == "Unmute")
            {
                _mutedState = DeviceActions.ReadMuted();
            }
            RefreshLive();

            if (ok)
            {
                SetStatus("已执行「" + action.Label + "」" + action.Time);
            }
            else
            {
                SetStatus("「" + action.Label + "」执行失败，详见日志");
            }
        }

        void OnSaveClick(object sender, RoutedEventArgs e)
        {
            _cfg.MuteEnabled = MuteSwitch.IsChecked == true;
            _cfg.MuteTime = MuteStart.CommittedValue;
            _cfg.UnmuteTime = MuteEnd.CommittedValue;
            _cfg.ScreenEnabled = ScreenSwitch.IsChecked == true;
            _cfg.ScreenOffTime = ScreenOffBox.CommittedValue;
            _cfg.ScreenOnTime = ScreenOnBox.CommittedValue;
            _cfg.Days = CurrentDayMode();
            _cfg.SyncOnStart = SyncCheck.IsChecked == true;

            bool wantAutoStart = AutoStartCheck.IsChecked == true;
            _cfg.AutoStart = wantAutoStart;
            if (wantAutoStart != AutoStartManager.IsEnabled())
            {
                AutoStartManager.Set(wantAutoStart, StartupCommand());
            }

            try
            {
                _cfg.Save();
            }
            catch (Exception ex)
            {
                Logger.Write("配置保存失败：" + ex.Message);
                SetStatus("保存失败：" + ex.Message);
                return;
            }

            _scheduler.Reset();
            _dirty = false;
            UpdateDayChip();
            RefreshLive();
            SetStatus("配置已保存并生效 · " + DateTime.Now.ToString("HH:mm:ss"));
        }

        static string StartupCommand()
        {
            return "\"" + AppPaths.ExePath + "\" " + App.MinimizedArg;
        }

        void MarkDirty()
        {
            if (!_uiReady || _dirty) { return; }
            _dirty = true;
            SetStatus("有未保存的修改，点「保存并应用」才生效");
        }

        void SetStatus(string message)
        {
            StatusText.Text = message;
        }

        // ===================== 托盘 / 窗口 =====================

        void SetupTray()
        {
            _tray = new TrayService();
            _tray.OpenRequested += (s, e) => RestoreFromTray();
            _tray.ExitRequested += (s, e) => ExitApp();
            _tray.ToggleMuteRequested += (s, e) => ToggleMute();
            _tray.ScreenOffRequested += (s, e) => ScreenOffNow();
        }

        public void RestoreFromTray()
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        public void HideToTray(bool silent)
        {
            Hide();
            if (!silent)
            {
                _tray.ShowBalloon("仍在后台运行", "关闭窗口不会退出，双击托盘图标可重新打开。");
            }
        }

        public void NotifyBackgroundStart()
        {
            _tray.ShowBalloon("已在后台守时", "开机自动启动，双击托盘图标可打开设置窗口。");
        }

        void OnMinimizeClick(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        /// <summary>标题栏叉号和「最小化到托盘」都是收进托盘，不退出。</summary>
        void OnHideClick(object sender, RoutedEventArgs e)
        {
            HideToTray(false);
        }

        void OnWindowClosing(object sender, CancelEventArgs e)
        {
            if (_reallyExit) { return; }
            e.Cancel = true;
            HideToTray(false);
        }

        /// <summary>供外部退出请求调用（安装程序卸载、命令行 --exit）。</summary>
        public void ExitProgrammatically()
        {
            ExitApp();
        }

        void ExitApp()        {
            _reallyExit = true;
            _timer.Stop();
            if (_tray != null)
            {
                _tray.Dispose();
                _tray = null;
            }
            Logger.Write("退出程序");
            Close();
            Application.Current.Shutdown();
        }

        // ===================== 资源 =====================

        static ImageSource LoadBrand()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(BrandResource))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException("缺少内嵌图标资源：" + BrandResource);
                }

                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }

        static string ProductVersion()
        {
            Version version = Assembly.GetExecutingAssembly().GetName().Version;
            return version.Major + "." + version.Minor + "." + version.Build;
        }
    }
}
