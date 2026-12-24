using System;
using System.Runtime.InteropServices;
using System.Threading;
using LumaDock;

internal static class MixerTests
{
    const string Mock = "mockmixer";
    [DllImport(Mock)] static extern void Reverse(int flag);
    [DllImport(Mock)] static extern void Labels(int mode);
    [DllImport(Mock)] static extern void ReplaceMusic(int flag);
    [DllImport(Mock)] static extern void Remove(int index);
    [DllImport(Mock)] static extern void Device(int number);
    [DllImport(Mock)] static extern void FailSession(int index);
    [DllImport(Mock)] static extern void FailGlobal(int flag);
    [DllImport(Mock)] static extern int Vol(int index);
    [DllImport(Mock)] static extern int Muted(int index);
    [DllImport(Mock)] static extern int Polls();
    [DllImport(Mock)] static extern int Writes();
    [DllImport(Mock)] static extern int RefCount();
    [DllImport(Mock)] static extern int InitCount();

    static int checks;
    static void Check(string name, Func<bool> test)
    {
        for (int i = 0; i < 250; ++i)
        {
            if (test()) { ++checks; return; }
            Thread.Sleep(8);
        }
        throw new Exception(name + " failed. Polls=" + Polls() + ", writes=" + Writes() + ", refs=" + RefCount());
    }
    static MixerItem Find(Mixer m, string name)
    {
        return Array.Find(m.Items, item => item.Name == name);
    }
    public static void Main()
    {
        int changes = 0;
        var m = new Mixer();
        using (m)
        {
            m.Changed += delegate { Interlocked.Increment(ref changes); };
            Check("idle background MTA", () => InitCount() == 1 && Polls() == 0);
            m.Poll();
            Check("active only", () => m.Items.Length == 3 && m.Error == "");
            Check("localized system session", () => Find(m, "Системные звуки").Volume == 40);
            Check("labels and values", () => Find(m, "Browser").Volume == 70 && Find(m, "Music").Volume == 25);
            var first = m.Items;
            string music = Find(m, "Music").Id, browser = Find(m, "Browser").Id;
            Check("unique IDs", () => music.Length > 0 && music != browser);
            Reverse(1);
            m.SetVolume(music, 61);
            Check("retarget by instance after reorder", () => Vol(0) == 61 && Vol(1) == 70 && Vol(2) == 40 &&
                Find(m, "Music").Volume == 61 && Find(m, "Music").Id == music);
            Check("earlier snapshot untouched", () => Array.Find(first, row => row.Id == music).Volume == 25);
            m.ToggleMute(browser);
            Check("individual mute", () => Muted(1) == 1 && Muted(0) == 0 && Find(m, "Browser").Muted);
            m.SetVolume(browser, 156);
            Check("preserve mute, upper limit", () => Vol(1) == 100 && Muted(1) == 1);
            m.SetVolume(browser, -1);
            Check("lower limit", () => Vol(1) == 0 && Find(m, "Browser").Volume == 0);
            m.ToggleMute(browser);
            Check("unmute", () => Muted(1) == 0 && !Find(m, "Browser").Muted);
            for (int i = 0; i < 5000; ++i) m.SetVolume(music, i % 100);
            Check("rapid slider drag", () => Vol(0) == 99 && Find(m, "Music").Volume == 99);
            m.SetVolume(music, 53);
            Check("drag settled", () => Vol(0) == 53 && Find(m, "Music").Volume == 53);
            int writes = Writes();
            Remove(0);
            m.ToggleMute(music);
            Check("session vanished", () => m.Items.Length == 2 && Writes() == writes && Find(m, "Music") == null);
            Remove(-1);
            m.Poll();
            Check("session reopened", () => m.Items.Length == 3);
            Device(1);
            m.SetVolume(music, 80);
            Check("old endpoint cannot target new one", () => Find(m, "Music").Id != music && Vol(0) == 53 && Writes() == writes);
            m.SetVolume(music, 22);
            m.SetVolume(null, 22);
            m.ToggleMute("");
            m.ToggleMute("unknown");
            m.ToggleMute(Find(m, "Music").Id);
            Check("reject invalid IDs and target current endpoint", () => Muted(0) == 1 && Find(m, "Music").Muted &&
                Writes() == writes + 1 && Vol(0) == 53);
            FailSession(1);
            m.Poll();
            Check("isolate one failing session", () => m.Items.Length == 2 && Find(m, "Browser") == null && m.Error == "");
            FailGlobal(1);
            m.Poll();
            Check("device loss", () => m.Items.Length == 0 && m.Error.Length > 0);
            FailSession(-1);
            FailGlobal(0);
            m.Poll();
            Check("device recovered", () => m.Items.Length == 3 && m.Error == "");
            string old = Find(m, "Music").Id;
            writes = Writes();
            ReplaceMusic(1);
            m.ToggleMute(old);
            Check("same app and PID, new session", () => Find(m, "Music").Id != old && Writes() == writes);
            Labels(1);
            m.Poll();
            Check("duplicate names", () => Find(m, "Music · 2") != null && Find(m, "Music").Id != Find(m, "Music · 2").Id);
            Labels(2);
            m.Poll();
            Check("missing label and unknown PID", () => Find(m, "Приложение 810001") != null);
            Check("notifications", () => changes >= 10);
            Check("all references released between polls", () => RefCount() == 0);
        }
        Check("MTA shutdown", () => InitCount() == 0 && RefCount() == 0);
        int before = Polls();
        m.Dispose();
        m.Poll();
        m.ToggleMute(m.Items[0].Id);
        Thread.Sleep(20);
        Check("idempotent shutdown", () => Polls() == before && InitCount() == 0);
        Console.WriteLine("Mixer: " + checks + " checks passed.");
    }
}
