using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Threading;
namespace LumaDock
{
    internal partial class Dock
    {
        static int assertions;
        static void Verify(bool value,string label)
        {
            if(!value)throw new Exception(label);
            assertions++;
        }
        static void WaitUi(int milliseconds)
        {
            var watch=Stopwatch.StartNew();
            do{Application.DoEvents();Thread.Sleep(3);}while(watch.ElapsedMilliseconds<milliseconds);
        }
        void Settled()
        {
            var watch=Stopwatch.StartNew();
            while(nextFrame!=null&&watch.ElapsedMilliseconds<2500)WaitUi(10);
            WaitUi(15);
            Verify(nextFrame==null&&previousFrame==null&&parked==null&&pop.PaintMotion==null&&!motionTimer.Enabled,"motion cleanup "+page);
        }
        static void Inject(string cmd)
        {
            using(var p=Process.Start(new ProcessStartInfo("xdotool",cmd){UseShellExecute=false})){
                while(!p.HasExited)WaitUi(10);
                Verify(p.ExitCode==0,"input");
            }
            WaitUi(30);
        }
        static void SendText(TextBox box,string value)
        {
            // Xvfb has no window manager to assign focus to newly mapped
            // windows. Check WinForms focus first, then let X finish mapping
            // before sending the first key. Keep the transition active.
            Verify(box.Focused,"intended editor is focused");
            WaitUi(12);
            Inject("type --delay 22 "+value);
            var until=Stopwatch.StartNew();
            while(box.Text!=value&&until.ElapsedMilliseconds<800)WaitUi(12);
        }
        void ExerciseMotion()
        {
            Show();WaitUi(100);
            double[] sample={0,.1,.2,.4,.6,.7,.9,1};
            Verify(Glide.Ease(-1)==0&&Glide.Ease(0)==0&&Glide.Ease(1)==1&&Glide.Ease(2)==1,"clamp");
            Verify(sample.Zip(sample.Skip(1),(a,b)=>Glide.Ease(a)<Glide.Ease(b)).All(b=>b),"strictly increasing");
            using(var first=new Bitmap(320,180))
            using(var second=new Bitmap(320,180))
            using(var blend=new Bitmap(320,180)){
                using(var g=Graphics.FromImage(first))g.Clear(Color.Red);
                using(var g=Graphics.FromImage(second))g.Clear(Color.Blue);
                using(var g=Graphics.FromImage(blend)){
                    foreach(int dir in new[]{1,-1,0}){
                        Glide.Paint(g,first,second,dir,0);
                        Verify(blend.GetPixel(10,30).R==255,"starts from previous");
                        Glide.Paint(g,first,second,dir,.5);
                        var l=blend.GetPixel(18,30);var r=blend.GetPixel(300,30);
                        if(dir==0)Verify(l.R>110&&l.B>110&&l==r,"inline fade");
                        else Verify(dir>0?l.R>0&&r.B>0:l.B>0&&r.R>0,"direction");
                        Glide.Paint(g,first,second,dir,1);
                        Verify(blend.GetPixel(10,30).B==255,"ends on target");
                    }
                }
            }
            cfg.Motion=3;
            ShowPage(Page.Apps);
            Verify(motionTimer.Enabled&&nextFrame!=null&&parked==query&&query.Focused,"open with immediate focus");
            // The previous X client may have exited with no keyboard target.
            // There is no WM in Xvfb. Point XTEST at the actual popup XID.
            Inject("windowfocus "+pop.Handle.ToInt64());
            Verify(query.Focused,"search focus after XTEST routing");
            SendText(query,"blender");
            Verify(query.Text=="blender"&&parked==null&&query.Left==pop.Px(58),"first input restored, text="+query.Text+" left="+query.Left+" parked="+(parked!=null)+" page="+page+" focus="+query.Focused);
            Rectangle size=pop.Bounds;
            ShowPage(Page.Note);
            Verify(nextFrame!=null&&previousFrame!=null&&parked==note&&moveDirection==1,"slide to editor");
            displayed=.10;
            Verify(!VisibleHit(new Point(pop.Px(430),pop.Px(483))),"hidden trash button rejected");
            displayed=.999;
            Verify(VisibleHit(new Point(pop.Px(430),pop.Px(483))),"visible trash button recognized");
            Verify(nextFrame.GetPixel(150,185).ToArgb()==Ink.Tile.ToArgb(),"editor rendered");
            if(Environment.GetEnvironmentVariable("DUMP_LUMA_FRAMES")=="yes"){
                nextFrame.Save("motion-note.png");previousFrame.Save("motion-query.png");
                using(var screen=new Bitmap(pop.Width,pop.Height)){
                    using(var g=Graphics.FromImage(screen))Glide.Paint(g,previousFrame,nextFrame,1,.43);
                    screen.Save("motion-mid.png");
                }
            }
            SendText(note,"abc");Verify(note.Text=="abc"&&cfg.Note=="abc","type through transition");
            ChooseNote(1);
            Verify(parked==note&&moveDirection==0&&note.TextLength==0,"fade on tab");
            SendText(note,"X");Verify(cfg.Notes[1]=="X"&&cfg.Note=="abc","second tab input");
            ShowPage(Page.System);ShowPage(Page.Clips);
            Verify(moveDirection==-1&&previousFrame!=null&&parked==search,"reverse midflight");
            ToggleStream();
            Verify(page==Page.None&&!pop.Visible&&!motionTimer.Enabled&&!note.Visible&&!search.Visible,"stream cancels animation");
            ShowPage(Page.Agenda);
            Verify(page==Page.Privacy&&previousFrame==null,"agenda behind shield");
            for(int i=0;i<14;i++){Cycle(1);Verify(!PrivatePage(page),"private section skipped");}
            ToggleStream();Settled();
            ShowPage(Page.Music);Settled();
            // Hiding the private popup above also released its X focus.
            Inject("windowfocus "+pop.Handle.ToInt64());
            Inject("key ctrl+Tab");
            Verify(page==Page.Mixer,"Ctrl Tab");
            Inject("key ctrl+shift+Tab");
            Verify(page==Page.Music,"Ctrl Shift Tab");
            Settled();
            ShowPage(Page.Agenda);SendText(agendaInput,"test");Inject("key Return");
            Verify(cfg.Agenda.Pending(agendaDay)==1&&agendaInput.TextLength==0,"enter adds task");
            agendaInput.Text="draft";
            SelectAgendaDate(Today.AddDays(1));Verify(agendaInput.TextLength==0,"separate drafts");
            SelectAgendaDate(Today);Verify(agendaInput.Text=="draft","restore draft");
            agendaInput.Clear();ToggleAgendaItem(cfg.Agenda.ForDay(Today)[0]);
            Verify(cfg.Agenda.Pending(Today)==0,"check task");
            ShowPage(Page.Calendar);Settled();
            calendar=new DateTime(9999,12,1);ChangeMonth(1);pop.Refresh();Verify(calendar.Year==9999,"last month");
            calendar=new DateTime(1000,1,1);ChangeMonth(-1);pop.Refresh();Verify(calendar.Year==1000,"first month");
            ShowPage(Page.Timer);
            pop.BeforePointer();
            pop.At(new Point(230,465)).Run();
            Verify(focus.Enabled&&nextFrame!=null&&!timer.Running,"focus enters");
            ToggleTimer();Verify(timer.Running,"start focus");
            ShowPage(Page.Music);Verify(timer.Running&&focus.Enabled,"focus continues");
            for(int i=0;i<42;i++){
                var expected=Sections[i%Sections.Length];ShowPage(expected);
                Verify(pop.Bounds==size&&page==expected&&pop.Visible,"stable viewport "+expected);
                Verify(nextFrame!=null&&motionTimer.Enabled,"interrupted "+expected);
                if(parked!=null)Verify(parked.Left>=pop.ClientSize.Width,"native input parked");
                if(i%6==0)WaitUi(22);
            }
            Dismiss();Settled();
            Verify(!pop.Visible&&page==Page.None&&query.Left==pop.Px(58)&&note.Left==pop.Px(36)&&agendaInput.Left==pop.Px(34),"no live frames");
            cfg.Motion=0;
            foreach(Page wanted in Sections){
                ShowPage(wanted);pop.Update();
                Verify(nextFrame==null&&previousFrame==null&&parked==null&&page==wanted,"instant mode "+wanted);
            }
            ShowPage(Page.Clips);Scrolled(-120,new Point(117,35));Verify(page==Page.Timer,"wheel cycles");
            cfg.CycleWheel=false;Scrolled(-120,new Point(117,35));Verify(page==Page.Timer,"wheel disabled");
            cfg.Motion=1;ShowPage(Page.Note);
            Verify(note.Visible&&nextFrame!=null,"before shutdown");
            Close();WaitUi(40);
            Verify(pop.IsDisposed&&previousFrame==null&&nextFrame==null,"safe shutdown");
            Console.WriteLine("Motion and interaction checks: "+assertions);
        }
        internal static void TestMotion(){using(var d=new Dock()){d.ExerciseMotion();}}
    }
    class MotionTests
    {
        [STAThread] static void Main(){
            if(Ink.Windows)throw new InvalidOperationException("Run only inside an isolated X display");
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException+=(s,e)=>{Console.Error.WriteLine(e.Exception);Environment.Exit(1);};
            Dock.TestMotion();
        }
    }
}
