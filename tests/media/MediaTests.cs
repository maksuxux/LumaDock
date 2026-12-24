using System;
using System.Runtime.InteropServices;
using System.Threading;
using LumaDock;

class Test {
    [DllImport("fake")] public static extern void Enable(int n);
    [DllImport("fake")] public static extern void Fail(int n);
    [DllImport("fake")] public static extern void AudioFail(int n);
    [DllImport("fake")] public static extern void SetTitle(int n);
    [DllImport("fake")] public static extern void SetPlayer(int n);
    [DllImport("fake")] public static extern void SetDuration(int n);
    [DllImport("fake")] public static extern int Seeks();
    [DllImport("fake")] public static extern int RefCount();
    [DllImport("fake")] public static extern int Clicks();
    [DllImport("fake")] public static extern int Opens();
    [DllImport("fake")] public static extern int Polls();
    [DllImport("fake")] public static extern int Ver();
    [DllImport("fake")] public static extern int Vol();
    [DllImport("fake")] public static extern int Muted();
    [DllImport("fake")] public static extern int Playing();
    static void Check(string name, Func<bool> test)
    {
        for(int i=0;i<200;i++) {
           if(test()){Console.WriteLine("OK "+name);return;}
           Thread.Sleep(10);
        }
        throw new Exception(name+" refs="+RefCount()+" clicks="+Clicks()+" opens="+Opens()+" polls="+Polls()+" ver="+Ver()+" volume="+Vol());
    }
    static void Main(){
        Enable(1);
        using (Media m = new Media()) {
            int changes=0; m.Changed += delegate { Interlocked.Increment(ref changes); };
            Thread.Sleep(100);
            Console.WriteLine("Session {0} playing {1}, [{2}] by [{3}] progress {4} canSeek {5} volume {6}",m.HasSession,m.Playing,m.Title,m.Artist,m.Progress,m.CanSeek,m.Volume);
            Check("read session",()=>m.HasSession&&m.Playing&&m.Title=="Hi 0"&&m.Artist=="Me"&&m.Volume==42);
            Check("read thumbnail",()=>m.Art!=null&&m.Art.Length==16&&m.Art[15]==15&&Opens()==1);
            Check("timeline",()=>m.CanSeek&&m.Progress==0.5);
            m.Seek(.6);
            Check("seek",()=>m.Progress==.6&&Opens()==1);
            m.PlayPause();
            Check("toggle",()=>!m.Playing&&Playing()==0&&Clicks()==0);
            m.Next();
            Check("next",()=>m.Title=="Hi 1"&&m.Art[15]==16&&Opens()==2&&Clicks()==0);
            m.Previous();
            Check("previous",()=>m.Title=="Hi 0"&&Ver()==0&&Clicks()==0);
            m.ToggleMute();
            Check("mute",()=>m.Muted&&Muted()==1);
            m.SetVolume(65);
            Check("unmute and set",()=>!m.Muted&&m.Volume==65&&Vol()==65);
            m.Adjust(-5);
            Check("wheel",()=>m.Volume==60);
            m.SetVolume(123);
            Check("bound",()=>m.Volume==100);
            for (int i=0;i<1000;i++) m.SetVolume(i%100);
            Check("drag",()=>m.Volume==99);
            Thread.Sleep(50);
            Check("drag settled",()=>m.Volume==99);
            Fail(1);
            m.Next();
            Check("false fallback",()=>m.Title=="Hi 1"&&Clicks()==1);
            Fail(2);
            m.Next();
            Check("failed HRESULT fallback",()=>m.Title=="Hi 2"&&Clicks()==2);
            Fail(0);
            Enable(0);
            m.Poll();
            Check("no session",()=>!m.HasSession&&!m.Playing&&m.Title==""&&m.Art==null&&!m.CanSeek&&m.Progress==-1);
            m.Next();
            Check("no session fallback",()=>Clicks()==3&&Ver()==3);
            AudioFail(1);
            m.Adjust(-4);
            Check("no device fallback",()=>m.Volume==-1&&Clicks()==5&&Vol()==95);
            m.ToggleMute();
            Check("no mute fallback",()=>Clicks()==6&&Muted()==1);
            AudioFail(0);Enable(1);m.Poll();
            Check("audio restored",()=>m.Muted&&m.Volume==95&&m.HasSession);
            var previousDrag=m.SeekGesture();
            SetTitle(9);
            m.Seek(.9);
            Check("ignore seek after external track change",()=>m.Title=="Hi 9"&&m.Progress==.6&&Seeks()==1);
            int oldPolls=Polls();
            previousDrag(.1);
            Check("ignore continued pointer drag on a new track",()=>Polls()>oldPolls&&m.Title=="Hi 9"&&Seeks()==1);
            byte[] art=m.Art;
            SetPlayer(2);
            m.Seek(.9);
            Check("ignore seek and reload cover for new source",()=>m.Art!=null&&m.Art!=art&&m.Progress==.6&&Seeks()==1);
            SetDuration(240);
            m.Seek(.9);
            Check("ignore seek after timeline change",()=>m.Progress==.3&&Seeks()==1);
            m.Seek(.8);
            Check("seek on refreshed timeline",()=>m.Progress==.8&&Seeks()==2);
            Check("events",()=>changes>=10);
        }
        Check("no leaks",()=>RefCount()==0);
    }
}
