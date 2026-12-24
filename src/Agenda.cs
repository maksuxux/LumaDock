using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace LumaDock
{
    internal sealed class AgendaItem
    {
        public readonly DateTime Day;
        public string Text { get; internal set; }
        public bool Done { get; internal set; }

        internal AgendaItem(DateTime day, string text, bool done)
        {
            Day = day.Date;
            Text = text;
            Done = done;
        }
    }

    // Dates are local calendar dates. No UTC conversion or culture-dependent
    // parsing should move a task to another day on a different computer.
    internal sealed class AgendaBook
    {
        public const int Limit = 120, TextLimit = 180;
        public static readonly DateTime First = new DateTime(1000, 1, 1);
        public static readonly DateTime Last = new DateTime(9999, 12, 31);
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        readonly List<AgendaItem> items = new List<AgendaItem>();

        public int Count { get { return items.Count; } }

        public static DateTime Step(DateTime day, int offset)
        {
            long index = day.Date.Ticks / TimeSpan.TicksPerDay + offset;
            index = Math.Max(First.Ticks / TimeSpan.TicksPerDay, Math.Min(Last.Ticks / TimeSpan.TicksPerDay, index));
            return new DateTime(index * TimeSpan.TicksPerDay);
        }

        public int Pending(DateTime day)
        {
            int pending = 0;
            DateTime date = day.Date;
            foreach (var item in items)
                if (item.Day == date && !item.Done) ++pending;
            return pending;
        }

        public List<AgendaItem> ForDay(DateTime day)
        {
            DateTime date = day.Date;
            return items.FindAll(item => item.Day == date);
        }

        static bool Valid(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > TextLimit) return false;
            foreach (char ch in text)
                if (char.IsControl(ch) || ch == '\u2028' || ch == '\u2029') return false;
            try { Utf8.GetByteCount(text); }
            catch (EncoderFallbackException) { return false; }
            return true;
        }

        public bool Add(DateTime day, string text, bool done = false)
        {
            if (Count >= Limit || day.Date < First || !Valid(text)) return false;
            items.Add(new AgendaItem(day, text.Trim(), done));
            return true;
        }

        public bool Edit(AgendaItem item, string text)
        {
            if (!items.Contains(item) || !Valid(text)) return false;
            item.Text = text.Trim();
            return true;
        }

        public bool Toggle(AgendaItem item)
        {
            if (!items.Contains(item)) return false;
            item.Done = !item.Done;
            return true;
        }

        public bool Remove(AgendaItem item) { return items.Remove(item); }

        public IEnumerable<string> Lines()
        {
            foreach (AgendaItem item in items)
                yield return "agenda=" + item.Day.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
                     + (item.Done ? ".1." : ".0.") + Convert.ToBase64String(Utf8.GetBytes(item.Text));
        }

        // Import a single value after agenda=. Reject malformed records
        // without changing the existing list or silently truncating data.
        public bool Import(string value)
        {
            if (value == null || value.Length < 15 || value.Length > 11 + TextLimit * 4 ||
                value[8] != '.' || value[10] != '.' || (value[9] != '0' && value[9] != '1')) return false;
            DateTime day;
            if (!DateTime.TryParseExact(value.Substring(0, 8), "yyyyMMdd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out day)) return false;
            try
            {
                string payload = value.Substring(11);
                byte[] bytes = Convert.FromBase64String(payload);
                if (Convert.ToBase64String(bytes) != payload) return false;
                string text = Utf8.GetString(bytes);
                return text.Trim() == text && Add(day, text, value[9] == '1');
            }
            catch (FormatException) { return false; }
            catch (DecoderFallbackException) { return false; }
        }
    }
}
