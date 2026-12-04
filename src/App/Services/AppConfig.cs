using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SoundScreenScheduler.Services
{
    internal sealed class AppConfig
    {
        public bool MuteEnabled = true;
        public string MuteTime = "23:00";
        public string UnmuteTime = "07:00";
        public bool ScreenEnabled = true;
        public string ScreenOffTime = "23:10";
        public string ScreenOnTime = "07:00";
        public int Days = 0;
        public bool AutoStart = false;
        public bool SyncOnStart = true;

        public static readonly string[] DayModeNames = { "每天", "工作日", "周末" };

        public string DayModeName
        {
            get
            {
                if (Days < 0 || Days >= DayModeNames.Length) { return DayModeNames[0]; }
                return DayModeNames[Days];
            }
        }

        public static AppConfig Load()
        {
            var cfg = new AppConfig();
            if (!File.Exists(AppPaths.ConfigPath)) { return cfg; }

            try
            {
                var map = JsonConfig.Parse(File.ReadAllText(AppPaths.ConfigPath, Encoding.UTF8));
                cfg.MuteEnabled = JsonConfig.GetBool(map, "muteEnabled", cfg.MuteEnabled);
                cfg.MuteTime = JsonConfig.GetString(map, "muteTime", cfg.MuteTime, TimeUtil.IsValid);
                cfg.UnmuteTime = JsonConfig.GetString(map, "unmuteTime", cfg.UnmuteTime, TimeUtil.IsValid);
                cfg.ScreenEnabled = JsonConfig.GetBool(map, "screenEnabled", cfg.ScreenEnabled);
                cfg.ScreenOffTime = JsonConfig.GetString(map, "screenOffTime", cfg.ScreenOffTime, TimeUtil.IsValid);
                cfg.ScreenOnTime = JsonConfig.GetString(map, "screenOnTime", cfg.ScreenOnTime, TimeUtil.IsValid);
                cfg.SyncOnStart = JsonConfig.GetBool(map, "syncOnStart", cfg.SyncOnStart);

                int days = JsonConfig.GetInt(map, "days", cfg.Days);
                if (days < 0 || days > DayModeNames.Length - 1) { days = 0; }
                cfg.Days = days;
            }
            catch (Exception ex)
            {
                Logger.Write("配置读取失败，使用默认值：" + ex.Message);
            }
            return cfg;
        }

        public void Save()
        {
            var values = new List<KeyValuePair<string, object>>
            {
                Pair("muteEnabled", MuteEnabled),
                Pair("muteTime", MuteTime),
                Pair("unmuteTime", UnmuteTime),
                Pair("screenEnabled", ScreenEnabled),
                Pair("screenOffTime", ScreenOffTime),
                Pair("screenOnTime", ScreenOnTime),
                Pair("days", Days),
                Pair("autoStart", AutoStart),
                Pair("syncOnStart", SyncOnStart)
            };

            AppPaths.EnsureDataDir();
            File.WriteAllText(AppPaths.ConfigPath, JsonConfig.Write(values), Encoding.UTF8);
        }

        static KeyValuePair<string, object> Pair(string key, object value)
        {
            return new KeyValuePair<string, object>(key, value);
        }
    }
}
