using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using LumaDock;

internal static class SearchTests
{
    static int checks;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("Search check failed: " + label);
        checks++;
    }
    static void MathResult(string input, string expected)
    {
        string output;
        bool ok = QuickSearch.Calculate(input, out output);
        Check(ok && output == expected, input + " -> " + output + " expected " + expected);
    }
    static void Invalid(string input)
    {
        string output;
        Check(!QuickSearch.Calculate(input, out output) && !string.IsNullOrEmpty(output), input);
    }
    static void SearchOnly(string input)
    {
        string output;
        Check(!QuickSearch.Calculate(input, out output) && output == "", input);
    }
    static void MathCases()
    {
        MathResult("2*(3+4)", "14");
        MathResult("  15,5 / 2  ", "7,75");
        MathResult("-3 + 5^2", "22");
        MathResult("−2^2", "-4");
        MathResult("(-2)^2", "4");
        MathResult("2^3^2", "512");
        MathResult("2^-2", "0,25");
        MathResult("2^0", "1");
        MathResult("1+2*3^2", "19");
        MathResult("1/2*4", "2");
        MathResult("2*(3-1)-3", "1");
        MathResult("1--1", "2");
        MathResult("0.1+0.2", "0,3");
        MathResult("1,1-1.10", "0");
        MathResult("3*(1/2)", "1,5");
        MathResult("1500 × 15%", "225");
        MathResult("2 ÷ .25", "8");
        MathResult("=0,0100", "0,01");
        MathResult("=001000.0000", "1000");
        MathResult("=.0000000000000000000000000001", "0,0000000000000000000000000001");
        MathResult("=79228162514264337593543950335", "79228162514264337593543950335");
        MathResult("1/3", "0,3333333333333333333333333333");
        MathResult("=(.0)", "0");
        MathResult("=0", "0");
        MathResult("=10.", "10");
        MathResult("99+1", "100");
        foreach (var q in new[] {"=0.", "=.0", "=0.000", "=00.00", "=00.", "=0.0"}) MathResult(q, "0");
        foreach (var q in new[] {null, "", "   ", "7-Zip", "7", "C++", "3D Builder", "Лето 2026", "C:\\calc.exe", "cmd /c echo 1", "x^2", "+"}) SearchOnly(q);
        foreach (var q in new[] {"1/0", "0^-2", "1.2.3+4", "=true", "=1e3", "2*()", "2(3+4)", "3 +", "2*/2", "3^0.5", "2^2000", "10%%", "2+3)", "5/0.0", "=(23", "=   ", "=.00000000000000000000000000001", "5^200", "10^-29", "0.0000000000000000000000000001/100", "=10000000000000000000000000000000", "1,2+1 2", new string('1', 257), new string('-', 80) + "1", new string('(', 40)+"1"+new string(')',40)}) Invalid(q);
    }

    [DllImport("libc", EntryPoint="symlink")] static extern int Symlink(string target, string link);
    static string Link(string root, string relative)
    {
        string p = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(p));
        File.WriteAllText(p, "");
        return p;
    }

    static void IndexCases()
    {
        string root = Path.Combine(Path.GetTempPath(), "luma-search-" + Guid.NewGuid().ToString("N"));
        string user = Path.Combine(root, "user"), common = Path.Combine(root, "common");
        Directory.CreateDirectory(root);
        try
        {
            string zip = Link(user, "7-Zip/7-Zip File Manager.lnk");
            string code = Link(user, "Microsoft/Visual Studio Code.LNK");
            Link(common, "Microsoft/Visual Studio Code.lnk");
            Link(user, "VS/Visual Studio Community.lnk");
            Link(user, "ignored.exe");
            Link(user, "ignored.url");
            Link(common, "Блокнот.lnk");
            Link(common, "Настройки/Калькулятор.lnk");
            Link(common, "Программа Ёж.lnk");
            Link(common, "OBS Studio.lnk");
            Link(user, "1/2/3/4/5/6/7/8/9/deep.lnk");
            string elsewhere = Path.Combine(root, "elsewhere");
            string outside = Link(elsewhere, "hidden.lnk");
            if (Environment.OSVersion.Platform == PlatformID.Unix)
            {
                Check(Symlink(elsewhere, Path.Combine(user, "external")) == 0, "symlink directory");
                Check(Symlink(outside, Path.Combine(user, "bypass.lnk")) == 0, "symlink file");
                Check(Symlink(user, Path.Combine(user, "cycle")) == 0, "link cycle");
            }
            var s = new QuickSearch(user, common);
            using (var done = new AutoResetEvent(false))
            {
                s.Changed += () => done.Set();
                Check(s.Find(null, null).Count == 0, "initial state");
                s.Refresh();
                Check(done.WaitOne(5000) && !s.Busy, "index notified");
                var items = s.Find("", null);
                Check(items.Count == 7, "only valid shortcut files: " + string.Join(", ", items.Select(x=>x.Path)));
                Check(s.Find("7zip",null).Single().Path == zip, "compact");
                Check(s.Find("code",null).Single().Path == code, "user shortcut first");
                Check(s.Find("VISUAL",null).Count == 2, "case");
                Check(s.Find("code visual",null).Single().Path == code, "unordered terms");
                Check(s.Find("vsc",null).Any(x=>x.Path==code), "initials");
                Check(s.Find("еж",null).Single().Name == "Программа Ёж", "yo normalization");
                Check(s.Find(",kjryjn",null).Single().Name == "Блокнот", "EN layout");
                Check(s.Find("щыи",null).Count == 0, "no approximate typo");
                Check(s.Find("щИЫ",null).Single().Name == "OBS Studio", "RU layout");
                Check(s.Find("OBS Studio",null).Single().Name == "OBS Studio", "direct exact");
                string[] fav = { @"C:\Program Files\Blender\Blender.exe", @"D:\Заметки\", code, code.ToUpperInvariant(), @"c:\Program Files\Blender\blender.EXE", null };
                Check(s.Find("",fav).Count == 9, "favorite dedup");
                var f = s.Find("studio",fav);
                Check(f.Count == 3 && f[0].Path == code && f[0].Favorite, "favorites rank");
                Check(s.Find("зАм",fav).Single().Name == "Заметки", "directory");
                Check(s.Find("blender",fav).Single().Name == "Blender", "exe");
                Check(s.Find("http://nonexistent",fav).Count == 0, "no command parsing");
                Check(s.Find(new string('t', 5000), fav).Count == 0, "long query");
                items.Clear();
                Check(s.Find("",null).Count==7, "independent results");
                File.Delete(zip);
                s.Refresh();
                Check(done.WaitOne(5000) && !s.Busy && s.Find("7zip",null).Count==0, "refresh");
            }
        }
        finally { Directory.Delete(root, true); }
    }

    public static void Main()
    {
        var old = Thread.CurrentThread.CurrentCulture;
        try
        {
            foreach (string culture in new[] { "ru-RU", "en-US" })
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                MathCases();
            }
            IndexCases();
        }
        finally { Thread.CurrentThread.CurrentCulture = old; }
        Console.WriteLine("Search and calculator: " + checks + " checks passed.");
    }
}
