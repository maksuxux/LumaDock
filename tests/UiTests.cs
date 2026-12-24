using System;
using System.Windows.Forms;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using static LumaDock.Ink;
namespace LumaDock {
    internal partial class Dock {
        static int tests;
        static void Expect(bool value,string label){if(!value)throw new Exception(label);tests++;}
        static void Pump(int ms=40){
            var t=Stopwatch.StartNew();
            do{Application.DoEvents();System.Threading.Thread.Sleep(5);}while(t.ElapsedMilliseconds<ms);
        }
        static void Input(string cmd){
            using(var p=Process.Start(new ProcessStartInfo("xdotool",cmd){UseShellExecute=false})){
                while(!p.HasExited)Pump(10);Expect(p.ExitCode==0,"xdotool "+cmd);
            }
            Pump(75);
        }
        static void Tap(Surface s,int x,int y,int button=1){
            var wait=Stopwatch.StartNew();
            while(s.PaintMotion!=null&&wait.ElapsedMilliseconds<2500)Pump(12);
            if(s.PaintMotion!=null)throw new TimeoutException("The view did not settle");
            Input("mousemove "+(s.Left+s.Px(x))+" "+(s.Top+s.Px(y))+" click "+button);
        }
        void UiChecks()
        {
            Show();Pump(100);
            Expect(Visible&&pop.Visible==false&&page==Page.None,"initial");
            Tap(this,117,36);Expect(page==Page.Clips&&pop.Visible&&search.Visible,"clips open");
            Tap(pop,236,389);Expect(clips.Enabled,"enable");
            for(int i=1;i<=8;i++)clips.Add(new ClipItem{Kind="text",Text="hello "+i,Time=DateTime.Now.AddSeconds(i)});
            Pump();
            Expect(Filtered().Count==8,"collected");
            Tap(pop,391,197);Expect(clips.Items.First().Pinned,"pin");
            Tap(pop,444,470);Expect(clipOffset==4,"scroll");
            Tap(pop,142,135);Expect(Filtered().Count==1&&filter==1,"pins filter");
            Tap(pop,48,135);
            Tap(pop,150,197,3);Expect(detail!=null&&preview.Visible,"detail");
            Input("key Escape");Expect(detail==null&&page==Page.Clips,"back");
            Tap(pop,133,91);
            Input("type 5");Expect(Filtered().Count==1,"search via keyboard");
            Tap(pop,440,89);Expect(Filtered().Count==8,"clear query");
            Input("key Down");Expect(selected==1,"arrow selection");
            var kept=Filtered()[selected];
            clips.Add(new ClipItem{Kind="text",Text="a different old copy",Time=DateTime.Now.AddHours(-2)});
            clips.Expire(DateTime.Now.AddHours(-1));Pump();
            Expect(Filtered()[selected]==kept,"selection retained across expiry");
            Tap(pop,433,267);Expect(clips.Items.Count==7,"delete");
            Tap(pop,395,32);Expect(confirmClear,"confirm clear");
            Tap(pop,120,377);Expect(!confirmClear&&clips.Items.Count==7,"cancel clear");
            Tap(pop,395,32);Tap(pop,331,377);Expect(clips.Items.Count==0,"clear");
            Input("key Escape");Expect(!pop.Visible&&page==Page.None,"escape");
            Tap(this,166,35);Expect(page==Page.Timer,"timer open");
            Tap(pop,57,317);Tap(pop,119,389);Expect(timer.Running&&timer.Duration==300,"timer start");
            Tap(pop,119,389);Expect(!timer.Running,"pause");
            Tap(pop,339,33);Expect(page==Page.Laps,"stopwatch link");
            Tap(pop,102,180);Expect(LapsRunning,"stopwatch started");
            Pump(200);Tap(pop,265,185);Expect(laps.Count==1&&laps.Split(0)>0,"record lap");
            Tap(pop,101,179);Expect(!LapsRunning&&LapsActive,"stopwatch paused");
            Tap(pop,355,33);Expect(page==Page.Timer&&timer.Duration==300,"timer state preserved");
            Tap(this,166,35,3);Expect(page==Page.Laps&&laps.Count==1,"right click stopwatch");
            Tap(this,215,35);Expect(page==Page.Note&&note.Visible,"note open");
            Tap(pop,72,160);Input("type hello");Expect(cfg.Note=="hello","note editing");
            Tap(pop,171,83);Expect(cfg.NoteIndex==1&&note.TextLength==0,"new tab");
            Input("type second");Expect(cfg.Notes[1]=="second"&&cfg.Note=="hello","independent sheets");
            Input("key ctrl+1");Expect(cfg.NoteIndex==0&&note.Text=="hello","jump note");
            Input("key ctrl+4");Expect(cfg.NoteIndex==3&&note.TextLength==0,"jump empty");
            Tap(pop,58,85);Expect(cfg.NoteIndex==0&&note.Text=="hello","restore first note");
            Tap(this,264,35);Expect(page==Page.System,"system open");
            Tap(this,400,35);Expect(page==Page.Music,"player open");
            Tap(pop,343,34);Expect(page==Page.Mixer,"mixer from player");
            Tap(pop,363,33);Expect(page==Page.Music,"player from mixer");
            Tap(this,643,36,3);Expect(page==Page.Mixer,"speaker right click");
            Tap(this,761,35);Expect(page==Page.Calendar,"calendar open");
            DateTime d=calendar;Tap(pop,439,85);Expect(calendar==d.AddMonths(1),"next month");
            Tap(this,48,35);Expect(page==Page.Apps,"launcher open");
            cfg.Paths.AddRange(new[]{@"C:\Apps\Blender.exe",@"C:\Apps\Blender Test.lnk",@"D:\Music"});
            Input("type blend");Expect(matches.Count==2&&matches[0].Name=="Blender","live search");
            Input("key Down");Expect(resultIndex==1,"arrow selection launch");
            Requery(true);Expect(resultIndex==1,"selection retained during asynchronous refresh");
            Input("key Escape");Expect(page==Page.Apps&&query.TextLength==0,"cancel search");
            query.Text="(1024*12)/3";Pump();Expect(validAnswer&&answer=="4096","calculator");
            query.Text="12/0";Pump();Expect(!validAnswer&&answer.Length!=0,"division error");
            query.Text="идутвук";Pump();Expect(matches.Count==2&&matches[0].Name=="Blender","wrong keyboard");
            Tap(pop,440,88);Expect(query.TextLength==0&&matches.Count==0,"reset search");
            Tap(pop,389,303);Expect(editApps,"arrange mode");
            Tap(pop,212,350);Expect(cfg.Paths[1].EndsWith("Blender.exe"),"move favorite");
            Tap(pop,39,352);Expect(cfg.Paths.Count==2&&cfg.Paths[0].EndsWith("Blender.exe"),"remove favorite");
            Tap(pop,391,301);Expect(!editApps,"done arranging");
            Tap(this,820,35);Expect(page==Page.Settings,"settings open");
            Tap(pop,343,33);Expect(page==Page.Privacy,"privacy");
            Tap(pop,175,368);Expect(cfg.Expiry==5,"TTL");
            clips.Add(new ClipItem{Kind="text",Text="old",Time=DateTime.Now.AddHours(-2)});
            clips.Add(new ClipItem{Kind="text",Text="pin",Pinned=true,Time=DateTime.Now.AddHours(-2)});
            ExpireOld();Expect(clips.Items.Count==1&&clips.Items[0].Pinned,"expire only non-pins");
            Tap(pop,370,111);Expect(cfg.Stream&&cfg.History&&!clips.Enabled&&title=="Режим стрима","stream enabled");
            foreach(var sensitive in new[]{Page.Clips,Page.Note,Page.Apps,Page.Mixer}){
                ShowPage(sensitive);Pump();
                Expect(page==Page.Privacy&&!note.Visible&&!search.Visible&&!query.Visible&&!preview.Visible,"shield "+sensitive);
            }
            Tap(this,365,31);Expect(page==Page.Music&&cfg.Stream&&artRef==null,"private media");
            Tap(this,820,35,3);Expect(page==Page.Privacy,"right click privacy");
            Tap(pop,375,116);Expect(!cfg.Stream&&clips.Enabled,"resume");
            ShowPage(Page.Clips);Pump();Tap(pop,138,196,3);Expect(detail!=null&&preview.Visible,"clipboard detail");
            ToggleStream();Pump();Expect(page==Page.None&&!pop.Visible&&!preview.Visible&&detail==null,"close sensitive detail");
            ToggleStream();ShowPage(Page.Apps);query.Text="hello";Pump();ToggleStream();Pump();
            Expect(!pop.Visible&&query.TextLength==0&&matches.Count==0,"clear sensitive query");
            ToggleStream();EnableHistory();ToggleStream();ToggleStream();
            Expect(!clips.Enabled&&!cfg.History,"user pause preserved");
            ShowPage(Page.Settings);Pump();
            Tap(pop,180,86);Expect(cfg.Accent==2,"color");
            Tap(pop,405,85);Expect(cfg.Scale==115,"scale");
            Tap(pop,314,85);Expect(cfg.AtTop&&pop.Top>Bottom,"top placement");
            Tap(pop,445,33);Expect(!pop.Visible,"close");
            Tap(this,820,35);Tap(pop,223,480);Expect(hidden&&!Visible,"hide");
            ToggleDock();Pump();Expect(Visible&&!hidden,"restore");
            cfg.AtTop=false;cfg.X=0;cfg.AutoHide=true;lastSeen=Now-3000;PositionDock();
            Input("mousemove 100 130");Tick(null,null);Pump();Expect(thin,"auto hide");
            Input("mousemove "+(Left+Width/2)+" "+(Top+Height/2));Tick(null,null);Pump();Expect(!thin,"auto show");
            cfg.AutoHide=false;
            foreach(int z in new[]{85,100,115,130}){
              cfg.Scale=z;
              foreach(Page p in Enum.GetValues(typeof(Page))){
                if(p==Page.None)continue;
                ShowPage(p);Pump();
                Expect(work.Contains(Bounds)&&work.Contains(pop.Bounds),"fits "+p+"/"+z);
                Expect(pop.Targets.Count>=2&&pop.Targets.All(x=>x.Bounds.Left>=0&&x.Bounds.Top>=0&&x.Bounds.Right<=pop.W&&x.Bounds.Bottom<=pop.H),"hit regions "+p+"/"+z);
              }
            }
            Dismiss();cfg.Motion=0;cfg.Hotkeys=false;Register();
            ShowPage(Page.Note);Pump();
            Notify("Текст скопирован");Pump();
            Expect(pop.At(new Point(430,483)).Tip=="Очистить этот лист","feedback leaves trash button clear");
            Expect(pop.At(new Point(323,482)).Bounds.Width==121,"feedback leaves copy button clear");
            ShowPage(Page.Calendar);Pump();
            Expect(pop.At(new Point(230,466)).Tip=="Открыть дела на сегодня","no inactive hotkey in hint");
            ToggleStream();ShowPage(Page.Music);Pump();
            Expect(pop.At(new Point(342,34))==null&&At(new Point(117,36)).Tip=="Скрыто во время стрима","no misleading controls under shield");
            ToggleStream();
            foreach(Page destination in new[]{Page.Music,Page.Timer,Page.Settings}){
                Balloon(destination,1000,"Тест",ToolTipIcon.Info);OpenBalloon();
                Expect(page==destination&&balloonPage==Page.None,"notification opens "+destination);
            }
            ToggleMic();Expect(!micPending&&!mic.Busy,"unknown microphone stays unchanged");
            Dismiss();Close();Pump();
            Console.WriteLine("UI checks: "+tests);
        }
        internal static void Smoke(){using(var d=new Dock()){d.UiChecks();}}
    }
    class UiTests
    {
        [STAThread] static void Main(){
            if(Windows)throw new Exception("Test in an isolated Linux virtual display only");
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException+=(s,e)=>{Console.Error.WriteLine(e.Exception);Environment.Exit(1);};
            Dock.Smoke();
        }
    }
}
