using System;
using System.Collections.Generic;
using System.Linq;

namespace SoundScreenScheduler.Services
{
    internal sealed class PlannedAction
    {
        public string Key;
        public string Label;
        public string Time;

        public bool Run()
        {
            switch (Key)
            {
                case "Mute": return DeviceActions.Mute(true);
                case "Unmute": return DeviceActions.Mute(false);
                case "ScreenOff": return DeviceActions.ScreenOff();
                case "ScreenOn": return DeviceActions.ScreenOn();
                default: return false;
            }
        }
    }

    internal sealed class NextEvent
    {
        public PlannedAction Action;
        public DateTime When;
        public TimeSpan Until;
    }

    /// <summary>按分钟匹配计划；同一天同一动作只触发一次。</summary>
    internal sealed class Scheduler
    {
        readonly AppConfig _cfg;
        readonly HashSet<string> _fired = new HashSet<string>();

        public event Action<PlannedAction, bool> Executed;

        public Scheduler(AppConfig cfg)
        {
            _cfg = cfg;
        }

        public void Reset()
        {
            _fired.Clear();
        }

        public IEnumerable<PlannedAction> Plan()
        {
            if (_cfg.MuteEnabled)
            {
                yield return new PlannedAction { Key = "Mute", Label = "静音", Time = _cfg.MuteTime };
                yield return new PlannedAction { Key = "Unmute", Label = "恢复声音", Time = _cfg.UnmuteTime };
            }
            if (_cfg.ScreenEnabled)
            {
                yield return new PlannedAction { Key = "ScreenOff", Label = "熄屏", Time = _cfg.ScreenOffTime };
                yield return new PlannedAction { Key = "ScreenOn", Label = "亮屏", Time = _cfg.ScreenOnTime };
            }
        }

        public bool DayAllowed(DayOfWeek day)
        {
            bool weekend = day == DayOfWeek.Saturday || day == DayOfWeek.Sunday;
            if (_cfg.Days == 1) { return !weekend; }
            if (_cfg.Days == 2) { return weekend; }
            return true;
        }

        public bool InMuteWindow(DateTime now)
        {
            return _cfg.MuteEnabled && TimeUtil.InWindow(now, _cfg.MuteTime, _cfg.UnmuteTime);
        }

        public void Tick(DateTime now)
        {
            string today = now.ToString("yyyy-MM-dd");
            foreach (string stale in _fired.Where(k => !k.StartsWith(today, StringComparison.Ordinal)).ToList())
            {
                _fired.Remove(stale);
            }

            if (!DayAllowed(now.DayOfWeek)) { return; }

            string hhmm = now.ToString("HH:mm");
            foreach (PlannedAction action in Plan())
            {
                if (!string.Equals(action.Time, hhmm, StringComparison.Ordinal)) { continue; }
                if (!_fired.Add(today + "|" + action.Key)) { continue; }

                Logger.Write("触发 " + action.Key + " @ " + hhmm);
                bool ok = action.Run();
                if (Executed != null) { Executed(action, ok); }
            }
        }

        public NextEvent PeekNext(DateTime now)
        {
            NextEvent best = null;
            foreach (PlannedAction action in Plan())
            {
                DateTime candidate = TimeUtil.At(now, action.Time);
                int guard = 0;
                while ((candidate <= now || !DayAllowed(candidate.DayOfWeek)) && guard < 14)
                {
                    candidate = candidate.AddDays(1);
                    guard++;
                }
                if (best == null || candidate < best.When)
                {
                    best = new NextEvent { Action = action, When = candidate };
                }
            }
            if (best == null) { return null; }

            best.Until = best.When - now;
            return best;
        }

        /// <summary>启动时按当前时段校正静音状态，返回给用户看的一句话。</summary>
        public string SyncMuteState(DateTime now)
        {
            if (!_cfg.SyncOnStart || !_cfg.MuteEnabled) { return null; }

            bool? current = DeviceActions.ReadMuted();
            if (current == null) { return null; }

            bool inWindow = TimeUtil.InWindow(now, _cfg.MuteTime, _cfg.UnmuteTime);
            if (inWindow && current == false)
            {
                DeviceActions.Mute(true);
                Logger.Write("启动校正：当前处于静音时段，已静音");
                return "启动校正：处于静音时段，已静音";
            }
            if (!inWindow && current == true)
            {
                DeviceActions.Mute(false);
                Logger.Write("启动校正：当前不在静音时段，已恢复声音");
                return "启动校正：不在静音时段，已恢复声音";
            }
            return null;
        }
    }
}
