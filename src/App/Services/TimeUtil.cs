using System;
using System.Globalization;

namespace SoundScreenScheduler.Services
{
    internal static class TimeUtil
    {
        public static bool TryParse(string text, out int hour, out int minute)
        {
            hour = 0;
            minute = 0;
            if (text == null) { return false; }

            string t = text.Trim();
            if (t.Length != 5 || t[2] != ':') { return false; }

            int h, m;
            if (!int.TryParse(t.Substring(0, 2), NumberStyles.None, CultureInfo.InvariantCulture, out h)) { return false; }
            if (!int.TryParse(t.Substring(3, 2), NumberStyles.None, CultureInfo.InvariantCulture, out m)) { return false; }
            if (h < 0 || h > 23 || m < 0 || m > 59) { return false; }

            hour = h;
            minute = m;
            return true;
        }

        public static bool IsValid(string text)
        {
            int h, m;
            return TryParse(text, out h, out m);
        }

        public static string Format(int hour, int minute)
        {
            return hour.ToString("00", CultureInfo.InvariantCulture) + ":" +
                   minute.ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>非法时间按 00:00 处理，与旧版一致。</summary>
        public static DateTime At(DateTime day, string hhmm)
        {
            int h, m;
            if (!TryParse(hhmm, out h, out m)) { return day.Date; }
            return day.Date.AddHours(h).AddMinutes(m);
        }

        /// <summary>起点晚于终点视为跨夜；两者相同表示该计划不生效。</summary>
        public static bool InWindow(DateTime now, string start, string end)
        {
            DateTime s = At(now, start);
            DateTime e = At(now, end);
            if (s == e) { return false; }
            if (s < e) { return now >= s && now < e; }
            return now >= s || now < e;
        }

        public static string DescribeDelta(TimeSpan span)
        {
            if (span.TotalSeconds < 60) { return "不到 1 分钟"; }
            if (span.TotalDays >= 1)
            {
                return (int)span.TotalDays + " 天 " + span.Hours + " 小时";
            }
            if (span.TotalHours >= 1)
            {
                return (int)span.TotalHours + " 小时 " + span.Minutes + " 分";
            }
            return span.Minutes + " 分";
        }

        public static string DayName(DayOfWeek value)
        {
            switch (value)
            {
                case DayOfWeek.Sunday: return "周日";
                case DayOfWeek.Monday: return "周一";
                case DayOfWeek.Tuesday: return "周二";
                case DayOfWeek.Wednesday: return "周三";
                case DayOfWeek.Thursday: return "周四";
                case DayOfWeek.Friday: return "周五";
                default: return "周六";
            }
        }
    }
}
