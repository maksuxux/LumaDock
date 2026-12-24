using System;
using System.Runtime.InteropServices;
using System.Threading;
using LumaDock;

internal static class MicTests
{
    const string Mock = "mockmic";
    [DllImport(Mock)] static extern void Device(int i);
    [DllImport(Mock)] static extern void External(int i, int muted);
    [DllImport(Mock)] static extern void Hold(int n);
    [DllImport(Mock)] static extern void Fail(int n);
    [DllImport(Mock)] static extern void SwitchAfterRead(int device);
    [DllImport(Mock)] static extern void SwitchAfterWrite(int device);
    [DllImport(Mock)] static extern int Refs();
    [DllImport(Mock)] static extern int Inits();
    [DllImport(Mock)] static extern int Writes();
    [DllImport(Mock)] static extern int Reads();
    [DllImport(Mock)] static extern int Begun();
    [DllImport(Mock)] static extern int Invalid();
    [DllImport(Mock)] static extern int Mute(int i);

    static int checks, events;
    static void Check(string name, Func<bool> test)
    {
        for(int i=0; i<300; ++i)
        {
            if(test()){ ++checks;return; }
            Thread.Sleep(8);
        }
        throw new Exception(name+" failed, reads="+Reads()+" writes="+Writes()+" updates="+events+
            " inits="+Inits()+" refs="+Refs()+" invalid="+Invalid());
    }

    static void Main()
    {
        var mic = new Mic();
        mic.Changed += delegate { Interlocked.Increment(ref events); };
        Check("idle by default",()=>!mic.Available && !mic.Busy && Begun()==0);
        mic.Poll();
        Check("poll does not write",()=>events==1 && mic.Available && !mic.Muted && Writes()==0);
        Check("releases COM after request",()=>Inits()==0 && Refs()==0);
        int start=Begun();
        Thread.Sleep(65);
        Check("no internal polling",()=>Begun()==start);

        Hold(1);
        int n=Reads();
        mic.Toggle();
        Check("non-blocking toggle",()=>mic.Busy && Reads()>n);
        for(int i=0;i<1000;++i){mic.Toggle();mic.Poll();}
        Hold(0);
        Check("one mute for duplicate pending clicks",()=>!mic.Busy && mic.Muted && Mute(0)==1 && Writes()==1);
        mic.Toggle();
        Check("unmute",()=>!mic.Busy && !mic.Muted && Mute(0)==0 && Writes()==2);
        External(0,1);
        mic.Toggle();
        Check("do not undo external mute",()=>!mic.Busy && mic.Muted && Writes()==2);
        External(0,0);
        mic.Poll();
        Check("notice external unmute",()=>mic.Available && !mic.Muted && Writes()==2);

        Device(1);
        External(1,1);
        mic.Toggle();
        Check("device changed before click",()=>!mic.Busy && mic.Muted && Writes()==2);
        SwitchAfterRead(0);
        mic.Toggle();
        Check("switch during verification",()=>!mic.Busy && !mic.Muted && Writes()==2 && Mute(1)==1);
        External(1,0);
        SwitchAfterWrite(1);
        mic.Toggle();
        Check("reread actual default after write",()=>!mic.Busy && !mic.Muted && Mute(0)==1 && Mute(1)==0 && Writes()==3);

        Hold(1);n=Reads();start=Begun();
        mic.Poll();
        Check("background poll started",()=>Reads()>n && !mic.Busy);
        for(int i=0;i<200;++i)mic.Poll();
        mic.Toggle();mic.Toggle();
        Hold(0);
        Check("single toggle after coalesced polls",()=>!mic.Busy && mic.Muted && Mute(1)==1 && Writes()==4 && Begun()==start+2);

        foreach(int failure in new[]{1,2,3,6,7,8})
        {
            Fail(failure);
            mic.Poll();
            Check("fail closed "+failure,()=>!mic.Available && !mic.Muted && !mic.Busy && Inits()==0 && Refs()==0);
            Fail(0);
            mic.Poll();
            Check("recover "+failure,()=>mic.Available && mic.Muted && Writes()==4);
        }
        Fail(4);mic.Toggle();
        Check("failed write not retried",()=>!mic.Busy && !mic.Available && Writes()==5 && Mute(1)==1);
        Fail(5);mic.Poll();
        Check("refresh after denied write",()=>mic.Available && mic.Muted);
        mic.Toggle();
        Check("no optimistic state",()=>!mic.Busy && mic.Muted && Mute(1)==1 && Writes()==6);
        Fail(0);Hold(1);n=Reads();mic.Toggle();
        Check("hold in-flight request",()=>Reads()>n && mic.Busy);
        int callbacks=events;
        mic.Dispose();mic.Dispose();
        Hold(0);
        Check("dispose cancels before write",()=>!mic.Busy && !mic.Available && Refs()==0 && Inits()==0 && Writes()==6);
        start=Begun();
        mic.Poll();mic.Toggle();
        Thread.Sleep(30);
        Check("ignore calls after disposal",()=>events==callbacks && Begun()==start && Writes()==6);
        using(var fresh=new Mic())
        {
            fresh.Toggle();
            Check("unknown state only refreshes",()=>!fresh.Busy && fresh.Available && fresh.Muted && Writes()==6);
            fresh.Toggle();
            Check("next explicit command changes verified endpoint",()=>!fresh.Busy && fresh.Available && !fresh.Muted && Writes()==7);
        }
        Check("native lifetime and arguments",()=>Inits()==0 && Refs()==0 && Invalid()==0);
        Console.WriteLine("Mic: "+checks+" checks passed.");
    }
}
