using System;
using LumaDock;

internal static class FocusTests
{
    const long Work = 25 * 60000L, Rest = 5 * 60000L;
    static int checks;
    static void Check(bool good, string description)
    {
        if (!good) throw new Exception("Focus check failed: " + description);
        checks++;
    }

    static void Ordinary()
    {
        var f = new FocusCycle();
        var original = f.Current;
        Check(!f.Enabled && !f.Started && !original.Running && original.Duration == 1500, "ordinary initial state");
        original.Set(0);
        Check(original.Duration == 60, "one minute minimum");
        original.Set(999999);
        Check(original.Duration == 10800, "three hours maximum");
        original.Set(300);
        Check(f.Toggle(410) == TimerSignal.None && original.Running, "ordinary start");
        Check(!f.Enter() && original.Running && original == f.Current, "never steal a running countdown");
        Check(f.Toggle(1411) == TimerSignal.None && !original.Running, "ordinary pause");
        long paused = original.Remaining(1411);
        Check(paused == 298999, "preserve milliseconds");
        Check(f.Enter() && f.Enabled && !f.Started && f.Round == 1, "choose mode without starting");
        Check(!f.Current.Running && f.Current.Duration == 1500, "ready duration");
        Check(f.Update(50000000) == TimerSignal.None && !f.Started, "never start without user action");
        f.Leave();
        Check(original == f.Current && !original.Running && original.Remaining(50000000)==paused, "return before start");
        f.Enter();
        f.Toggle(51000000);
        f.Update(51000000 + Work + 100);
        Check(!f.Enter() && f.Resting && f.Completed == 1, "repeated enter leaves session unchanged");
        f.Leave();
        Check(original == f.Current && !f.Enabled && !f.Started && !f.Resting && f.Completed==0, "cancel from break");
        Check(f.Current.Remaining(60000000)==paused && !f.Current.Running, "ordinary paused during focus");
        f.Toggle(60000000);
        Check(f.Update(60000000+paused-1)==TimerSignal.None, "ordinary not early");
        Check(f.Update(60000000+paused)==TimerSignal.OrdinaryDone && original.Finished, "ordinary done");
        Check(f.Update(90000000)==TimerSignal.None, "single ordinary notification");
        f.Enter();f.Leave();
        Check(original.Finished && !original.Running, "ordinary done state stays intact");
        f.Toggle(90000000);
        Check(f.Current.Running && f.Current.Display(90000000)=="05:00", "ordinary replay");
        Check(f.Toggle(90300000)==TimerSignal.OrdinaryDone && !f.Current.Running, "toggle on exact expiry");
    }

    static void Sequence()
    {
        var f = new FocusCycle();
        long now = 3705;
        f.Enter();
        f.Toggle(now);
        for (int i=1; i<=4; i++)
        {
            Check(f.Round==i && f.Completed==i-1 && !f.Resting && f.Current.Running, "round " + i);
            Check(f.Current.Remaining(now)==Work && f.Current.Display(now)=="25:00", "work duration");
            now += Work;
            Check(f.Update(now-1)==TimerSignal.None && f.Current.Display(now-1)=="00:01", "work final millisecond");
            if (i==4) break;
            Check(f.Update(now)==TimerSignal.Rest && f.Resting && f.Current.Running, "rest auto-start");
            Check(f.Round==i && f.Completed==i && f.Current.Remaining(now)==Rest, "rest duration");
            Check(f.Update(now)==TimerSignal.None, "no duplicate signal");
            now += Rest;
            Check(f.Update(now-1)==TimerSignal.None && f.Current.Display(now-1)=="00:01", "rest final millisecond");
            Check(f.Update(now)==TimerSignal.Work, "next work");
        }
        Check(now==3705+115*60000L, "four work rounds and three rests");
        Check(f.Update(now)==TimerSignal.CycleDone && !f.Resting && f.Completed==4 && f.Round==4, "no fourth rest");
        Check(f.Current.Finished && !f.Current.Running && f.Current.Display(now)=="00:00", "finished");
        Check(f.Update(now+Work)==TimerSignal.None && f.Completed==4, "stay finished");
        f.Toggle(now+Work);
        Check(f.Round==1 && f.Completed==0 && !f.Current.Finished && f.Current.Running, "repeat whole cycle");
        Check(f.Current.Remaining(now+Work)==Work, "replay initial time");
        f.Leave();
        Check(!f.Current.Running && f.Update(now+3*Work)==TimerSignal.None, "no ghost notification");
    }

    static void DelaysAndPauses()
    {
        var f = new FocusCycle();
        f.Enter();f.Toggle(0);
        Check(f.Update(Work+93)==TimerSignal.Rest && f.Current.Remaining(Work+93)==Rest-93, "delayed tick does not shift break");
        Check(f.Update(Work+Rest+230)==TimerSignal.Work && f.Current.Remaining(Work+Rest+230)==Work-230, "no drift");
        long t = Work+Rest+9007;
        f.Toggle(t);
        Check(f.Started && !f.Resting && !f.Current.Running && f.Current.Remaining(t)==Work-9007, "work paused");
        t += 80000000;
        Check(f.Update(t)==TimerSignal.None && f.Completed==1 && f.Current.Remaining(t)==Work-9007, "pause unaffected by clock");
        f.Toggle(t);
        t += Work-9007;
        Check(f.Toggle(t)==TimerSignal.Rest && f.Resting && !f.Current.Running, "pause at exact transition");
        Check(f.Current.Remaining(t+80000000)==Rest, "new phase remains paused");
        t += 80000000;
        f.Toggle(t);
        f.Toggle(t+16003);
        Check(f.Current.Remaining(t+20000)==Rest-16003, "rest paused");
        t += 450000;
        f.Toggle(t);
        t += Rest-16003;
        Check(f.Update(t)==TimerSignal.Work && f.Round==3, "resumed rest finished");
        Check(f.Update(t+2*Work+Rest)==TimerSignal.CycleDone && f.Completed==4, "late wake skips obsolete notifications");
        f.Toggle(t+2*Work+Rest+1);
        Check(f.Update(9000000000L)==TimerSignal.CycleDone && f.Update(9000000001L)==TimerSignal.None, "one signal after sleep");
        f.Toggle(10000000000L);
        Check(f.Update(10000000000L + 3*(Work+Rest)+123)==TimerSignal.Work && f.Round==4, "late wake into last interval");
        Check(f.Current.Remaining(10000000000L + 3*(Work+Rest)+123)==Work-123, "remaining time of active interval");
        Check(f.Toggle(10000000000L + 4*Work + 3*Rest)==TimerSignal.CycleDone && !f.Current.Running, "toggle does not restart at expiry");
        f.Leave();
        f.Enter();
        Check(!f.Started && !f.Current.Finished && f.Round==1, "new cycle after leaving");
    }

    public static void Main()
    {
        Ordinary();
        Sequence();
        DelaysAndPauses();
        Console.WriteLine("Focus checks: " + checks);
    }
}
