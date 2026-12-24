using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace LumaDock
{
    // All timestamps are in milliseconds from the same monotonic clock.
    // Only completed intervals are accumulated when pausing, so UI frame
    // rate and time spent on other dock pages do not affect the result.
    internal sealed class LapWatch
    {
        public const int Limit = 999;
        private readonly List<long> totals = new List<long>();
        private long accumulated, startedAt;
        public bool Running { get; private set; }
        public bool Active { get { return Running || accumulated > 0; } }
        public int Count { get { return totals.Count; } }
        public int Fastest { get; private set; }

        public LapWatch() { Reset(); }

        public void Reset()
        {
            totals.Clear();
            Fastest = -1;
            accumulated = startedAt = 0;
            Running = false;
        }

        public long Elapsed(long now)
        {
            return accumulated + (Running ? Math.Max(0, now - startedAt) : 0);
        }

        public long Total(int index) { return totals[index]; }

        public long Split(int index)
        {
            return totals[index] - (index == 0 ? 0 : totals[index - 1]);
        }

        public long CurrentSplit(long now)
        {
            return Math.Max(0, Elapsed(now) - (Count == 0 ? 0 : totals[Count - 1]));
        }

        public void Toggle(long now)
        {
            if (Running) accumulated = Elapsed(now);
            else startedAt = now;
            Running = !Running;
        }

        public bool Mark(long now)
        {
            if (!Running || Count >= Limit || CurrentSplit(now) == 0) return false;
            totals.Add(Elapsed(now));
            if (Fastest < 0 || Split(Count - 1) < Split(Fastest)) Fastest = Count - 1;
            return true;
        }

        public static string Format(long ms)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00},{3:000}",
                                 ms / 3600000, ms / 60000 % 60, ms / 1000 % 60, ms % 1000);
        }

        public string Results(long now)
        {
            var result = new StringBuilder();
            if (Count > 0)
            {
                result.Append("Круг\tОтрезок\tВсего\r\n");
                for (int i = 0; i < Count; ++i)
                    result.Append(i + 1).Append('\t').Append(Format(Split(i))).Append('\t')
                          .Append(Format(Total(i))).Append("\r\n");
                if (CurrentSplit(now) > 0)
                    result.Append("Текущий\t").Append(Format(CurrentSplit(now))).Append('\t')
                          .Append(Format(Elapsed(now))).Append("\r\n");
            }
            return result.Append("Общее время\t").Append(Format(Elapsed(now))).ToString();
        }
    }
}
