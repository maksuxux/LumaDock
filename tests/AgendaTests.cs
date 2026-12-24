using System;
using System.Linq;
using System.Text;
using System.Globalization;
using LumaDock;

internal static class AgendaTests
{
    static int checks;
    static void Check(bool state, string description)
    {
        if (!state) throw new Exception(description);
        ++checks;
    }

    static string Record(string text)
    {
        return "20261217.0." + Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
    }

    static void Main()
    {
        var b = new AgendaBook();
        var day = new DateTime(2026, 12, 17, 23, 59, 59);
        var next = new DateTime(2026, 12, 18);
        Check(b.Count == 0 && !b.Lines().Any(), "empty");
        Check(AgendaBook.Step(day, 1) == next, "advance from evening");
        Check(AgendaBook.Step(new DateTime(2024, 3, 1), -1).Day == 29, "leap year");
        Check(AgendaBook.Step(AgendaBook.First, -1) == AgendaBook.First, "lower date limit");
        Check(AgendaBook.Step(AgendaBook.Last, 1) == AgendaBook.Last, "upper date limit");
        Check(AgendaBook.Step(day, int.MinValue) == AgendaBook.First &&
              AgendaBook.Step(day, int.MaxValue) == AgendaBook.Last, "extreme movement");
        Check(!b.Add(DateTime.MinValue, "Test"), "date before range");
        Check(b.Add(AgendaBook.First, "Начало") && b.Add(DateTime.MaxValue, "Конец"), "boundary dates");
        Check(!b.Add(day, null) && !b.Add(day, " ") && !b.Add(day, "a\0b"), "blank and null");
        Check(!b.Add(day, "a\rb") && !b.Add(day, "\n") && !b.Add(day, "a\u2029b"), "single line");
        Check(!b.Add(day, "high\ud800") && !b.Add(day, "low\udc00"), "broken surrogates");
        Check(b.Add(day, "  Проверить OBS 🎙️  "), "unicode");
        Check(b.Add(day, "Готово = . ?", true) && b.Add(next, "Следующий день"), "other day");
        var first = b.ForDay(day.Date)[0];
        Check(first.Day == day.Date && first.Text == "Проверить OBS 🎙️", "trim and normalize");
        Check(b.Pending(day) == 1 && b.Pending(next) == 1 && b.ForDay(day).Count == 2, "pending");
        Check(b.Toggle(first) && first.Done && b.Pending(day) == 0 && b.Pending(next) == 1, "toggle");
        Check(b.Toggle(first) && !first.Done, "toggle back");
        Check(!b.Edit(first, "") && first.Text == "Проверить OBS 🎙️", "invalid edit");
        Check(b.Edit(first, "Запуск = 20:30") && first.Text == "Запуск = 20:30", "edit");
        var one = b.ForDay(next)[0];
        Check(b.Remove(one) && !b.Remove(one) && !b.Toggle(one) && !b.Edit(one, "test"), "stale item");
        Check(b.Pending(next) == 0 && b.ForDay(next).Count == 0, "delete");
        string max = new string('界', AgendaBook.TextLimit);
        Check(b.Add(next, max) && !b.Add(next, max + "x"), "text length");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
        var saved = b.Lines().ToArray();
        Check(saved[0].StartsWith("agenda=10000101.0.") && saved[1].StartsWith("agenda=99991231.0."), "invariant");
        var loaded = new AgendaBook();
        Check(saved.All(s => loaded.Import(s.Substring(7))), "valid records");
        Check(loaded.Pending(day) == 1 && loaded.ForDay(day)[1].Done &&
            loaded.ForDay(day)[0].Text == first.Text && loaded.ForDay(next)[0].Text == max, "round trip");
        Check(loaded.Lines().SequenceEqual(saved), "unchanged order");
        string[] corrupt = { null, "", "20261217.0.", "20261217.0.????", "20261217.0./w==",
            "20261217.1.YQ==  ", "20261217.9.YQ==", "20261217_0_YQ==", "20260229.1.YQ==",
            "09991231.1.YQ==", Record("  "), Record("one\ntwo"), Record("Test\0"),
            Record(new string('t', AgendaBook.TextLimit + 1)), Record(" abc ") };
        foreach (string value in corrupt) Check(!loaded.Import(value), "malformed value");
        Check(loaded.Lines().SequenceEqual(saved), "malformed records do not mutate");
        var full = new AgendaBook();
        for (int i = 0; i < AgendaBook.Limit; ++i)
            if (!full.Add(day, max)) throw new Exception("capacity");
        Check(full.Count == AgendaBook.Limit && !full.Add(day, "Extra") && !full.Import(Record("extra")), "profile limit");
        Check(full.Edit(full.ForDay(day)[0], "edited") && full.Toggle(full.ForDay(day)[1]), "edit at limit");
        Check(full.Remove(full.ForDay(day)[1]) && full.Add(next, "slot"), "restore capacity");
        Console.WriteLine("Agenda checks: " + checks);
    }
}
