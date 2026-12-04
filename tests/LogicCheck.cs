using System;
using System.Collections.Generic;
using SoundScreenScheduler.Services;

static class LogicCheck
{
    static int failed;

    static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name);
        if (!ok) { failed++; }
    }

    static int Main()
    {
        // 1. 旧版 PowerShell ConvertTo-Json 生成的配置能直接读
        string legacy = "{\r\n    \"muteEnabled\":  false,\r\n    \"muteTime\":  \"22:15\",\r\n" +
                        "    \"unmuteTime\":  \"06:45\",\r\n    \"screenEnabled\":  true,\r\n" +
                        "    \"screenOffTime\":  \"23:50\",\r\n    \"screenOnTime\":  \"07:30\",\r\n" +
                        "    \"days\":  2,\r\n    \"autoStart\":  true,\r\n    \"syncOnStart\":  false\r\n}";
        var map = JsonConfig.Parse(legacy);
        Check("legacy parse muteEnabled", JsonConfig.GetBool(map, "muteEnabled", true) == false);
        Check("legacy parse muteTime", JsonConfig.GetString(map, "muteTime", "00:00", TimeUtil.IsValid) == "22:15");
        Check("legacy parse days", JsonConfig.GetInt(map, "days", 0) == 2);
        Check("legacy parse syncOnStart", JsonConfig.GetBool(map, "syncOnStart", true) == false);

        // 2. 写出的 JSON 能原样读回
        var values = new List<KeyValuePair<string, object>>
        {
            new KeyValuePair<string, object>("muteEnabled", true),
            new KeyValuePair<string, object>("muteTime", "23:00"),
            new KeyValuePair<string, object>("days", 1)
        };
        var back = JsonConfig.Parse(JsonConfig.Write(values));
        Check("round trip bool", JsonConfig.GetBool(back, "muteEnabled", false));
        Check("round trip string", JsonConfig.GetString(back, "muteTime", "x", TimeUtil.IsValid) == "23:00");
        Check("round trip int", JsonConfig.GetInt(back, "days", 0) == 1);

        // 3. 坏值退回默认，不让手改坏的配置文件把程序带崩
        var broken = JsonConfig.Parse("{ \"muteTime\": \"25:99\", \"days\": 7, \"muteEnabled\": \"yes\" }");
        Check("bad time falls back", JsonConfig.GetString(broken, "muteTime", "23:00", TimeUtil.IsValid) == "23:00");
        Check("bad bool falls back", JsonConfig.GetBool(broken, "muteEnabled", true));

        // 4. 时间解析
        int h, m;
        Check("parse 09:05", TimeUtil.TryParse("09:05", out h, out m) && h == 9 && m == 5);
        Check("reject 9:05", !TimeUtil.TryParse("9:05", out h, out m));
        Check("reject 24:00", !TimeUtil.TryParse("24:00", out h, out m));
        Check("reject empty", !TimeUtil.TryParse("", out h, out m));
        Check("reject null", !TimeUtil.TryParse(null, out h, out m));
        Check("format pads zero", TimeUtil.Format(7, 3) == "07:03");

        // 5. 时间窗：同日、跨夜、两点相同
        var noon = new DateTime(2026, 12, 3, 12, 0, 0);
        Check("window inside same day", TimeUtil.InWindow(noon, "12:00", "13:30"));
        Check("window outside same day", !TimeUtil.InWindow(noon, "13:00", "14:00"));
        Check("cross-midnight before start", !TimeUtil.InWindow(noon, "23:00", "07:00"));
        var lateNight = new DateTime(2026, 12, 3, 23, 30, 0);
        Check("cross-midnight after start", TimeUtil.InWindow(lateNight, "23:00", "07:00"));
        var earlyMorning = new DateTime(2026, 12, 3, 6, 0, 0);
        Check("cross-midnight before end", TimeUtil.InWindow(earlyMorning, "23:00", "07:00"));
        Check("equal times disable plan", !TimeUtil.InWindow(noon, "12:00", "12:00"));

        // 6. 生效日
        var cfg = new AppConfig { Days = 1 };
        var scheduler = new Scheduler(cfg);
        Check("workday mode allows wednesday", scheduler.DayAllowed(DayOfWeek.Wednesday));
        Check("workday mode blocks saturday", !scheduler.DayAllowed(DayOfWeek.Saturday));
        cfg.Days = 2;
        Check("weekend mode allows sunday", scheduler.DayAllowed(DayOfWeek.Sunday));
        Check("weekend mode blocks monday", !scheduler.DayAllowed(DayOfWeek.Monday));
        cfg.Days = 0;
        Check("everyday mode allows all", scheduler.DayAllowed(DayOfWeek.Tuesday) && scheduler.DayAllowed(DayOfWeek.Saturday));

        // 7. 计划构成与开关
        cfg.MuteEnabled = true;
        cfg.ScreenEnabled = false;
        int count = 0;
        foreach (PlannedAction ignored in scheduler.Plan()) { count++; }
        Check("plan skips disabled group", count == 2);

        // 8. 下一次事件：当天未到 = 今天
        var thursdayEvening = new DateTime(2026, 12, 3, 22, 46, 0); // 周四
        cfg.MuteEnabled = true;
        cfg.MuteTime = "23:00";
        cfg.UnmuteTime = "07:00";
        cfg.ScreenEnabled = true;
        cfg.ScreenOffTime = "23:10";
        cfg.ScreenOnTime = "07:00";
        cfg.Days = 0;
        NextEvent next = scheduler.PeekNext(thursdayEvening);
        Check("next is the soonest action", next != null && next.Action.Label == "静音" &&
              next.When == thursdayEvening.Date.AddHours(23));
        Check("next delta is 14 minutes", Math.Abs(next.Until.TotalMinutes - 14) < 0.001);

        // 9. 周六 + 工作日模式：要跳到下周一
        var saturdayEvening = new DateTime(2026, 12, 5, 22, 46, 0);
        cfg.Days = 1;
        next = scheduler.PeekNext(saturdayEvening);
        Check("weekend waits for weekday", next != null && next.When.Day == 7 &&
              next.When.DayOfWeek == DayOfWeek.Monday);

        // 10. 已过当天所有时点：顺延到明天
        var saturdayLate = new DateTime(2026, 12, 5, 23, 58, 0);
        cfg.Days = 0;
        next = scheduler.PeekNext(saturdayLate);
        Check("rolls over to next day", next != null && next.When > saturdayLate &&
              next.Action.Label == "恢复声音");

        // 11. 全部关闭时没有下一次
        cfg.MuteEnabled = false;
        cfg.ScreenEnabled = false;
        Check("no plan yields null", scheduler.PeekNext(saturdayLate) == null);

        // 12. 倒计时描述
        Check("describe minutes", TimeUtil.DescribeDelta(TimeSpan.FromMinutes(7)) == "7 分");
        Check("describe hours", TimeUtil.DescribeDelta(TimeSpan.FromMinutes(92)) == "1 小时 32 分");
        Check("describe days", TimeUtil.DescribeDelta(TimeSpan.FromMinutes(1500)) == "1 天 1 小时");
        Check("describe under a minute", TimeUtil.DescribeDelta(TimeSpan.FromSeconds(30)) == "不到 1 分钟");

        Console.WriteLine(failed == 0 ? "全部通过" : (failed + " 项失败"));
        return failed == 0 ? 0 : 1;
    }
}
