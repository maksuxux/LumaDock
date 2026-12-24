using System;
using LumaDock;

internal static class LapTests
{
    static int checks;
    static void Check(bool state, string msg)
    {
        if (!state) throw new Exception(msg);
        ++checks;
    }

    static void Main()
    {
        var t = new LapWatch();
        Check(!t.Running && !t.Active && t.Count==0 && t.Fastest==-1,"initial");
        Check(!t.Mark(500),"idle marker");
        t.Toggle(500);
        Check(t.Active && t.Running && t.Elapsed(500)==0,"start");
        Check(!t.Mark(500) && !t.Mark(499),"no empty lap");
        Check(t.Mark(2250) && t.Split(0)==1750 && t.Total(0)==1750,"first lap");
        Check(!t.Mark(2250) && t.Count==1,"no duplicate");
        t.Toggle(2300);
        Check(t.Active && !t.Running && t.Elapsed(7000)==1800,"pause preserves total");
        Check(t.CurrentSplit(7000)==50 && !t.Mark(7000),"pause preserves split");
        t.Toggle(15000);
        Check(t.Elapsed(15100)==1900 && t.CurrentSplit(15100)==150,"resume");
        Check(t.Mark(15100) && t.Split(1)==150 && t.Total(1)==1900 && t.Fastest==1,"fastest");
        Check(t.Mark(15250) && t.Fastest==1 && t.Total(2)==2050,"equal split");
        string result=t.Results(15251);
        Check(result.Contains("2\t00:00:00,150\t00:00:01,900\r\n"),"table export");
        Check(result.Contains("Текущий\t00:00:00,001\t00:00:02,051") && result.EndsWith("00:00:02,051"),"partial split");
        Check(!t.Results(15250).Contains("Текущий"),"skip empty partial");
        Check(LapWatch.Format(86400000L+62003)=="24:01:02,003","no day rollover");
        Check(LapWatch.Format(360000000L+999)=="100:00:00,999","hours");
        t.Reset();
        Check(!t.Active && !t.Running && t.Count==0 && t.Fastest==-1 && t.Elapsed(30000)==0,"reset");
        t.Toggle(40000);
        Check(t.Results(41001)=="Общее время\t00:00:01,001","export without marks");
        for (int i=1;i<=LapWatch.Limit;++i)
            if(!t.Mark(40000+i))throw new Exception("capacity");
        Check(t.Count==LapWatch.Limit && !t.Mark(50000),"bounded");
        Check(t.Elapsed(50000)==10000 && t.Running,"continues after cap");
        t.Reset();
        t.Toggle(10000000000L);t.Toggle(10000000001L);
        Check(t.Elapsed(11000000000L)==1,"long clock");
        Console.WriteLine("Stopwatch checks: "+checks);
    }
}
