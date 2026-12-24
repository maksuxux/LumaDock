using System;
using System.IO;
using LumaDock;
internal class ModelTests
{
    static int checks;
    static void Check(bool condition, string msg) { if(!condition)throw new Exception(msg); checks++; }
    static void Main(){
        var c=new Config();
        Check(!c.History&&c.Hotkeys&&c.HideGames&&c.CloseAfterCopy,"safe defaults");
        c.History=true;c.AutoHide=true;c.CloseAfterCopy=false;c.Note="Тест \r\n с символами = ; 🌓 ";
        c.Accent=2;c.X=.7132;c.Scale=115;c.ScreenName=@"\\.\DISPLAY2";c.Paths.Add(@"C:\Клипы\монтаж.lnk");
        Config q=Config.Parse(c.Lines());
        Check(c.Note==q.Note,"note");Check(q.History&&q.AutoHide&&!q.CloseAfterCopy,"flags");
        Check(q.Accent==2&&q.Scale==115&&q.X==c.X,"appearance");
        Check(q.Paths.Count==1&&q.Paths[0]==c.Paths[0]&&q.ScreenName==c.ScreenName,"paths");
        q=Config.Parse(new[]{"LUMA-1","x=NaN","theme=-1","size=12003","history=Yes","note=%%%","link=dGVzdA==","bad"});
        Check(q.X==.5&&q.Accent==0&&q.Scale==100,"numeric checks");Check(q.Note==""&&q.Paths.Count==0&&!q.History,"recover");
        Check(!Config.ValidTarget(null)&&!Config.ValidTarget(@"\\remote\example")&&!Config.ValidTarget("cmd:foo")&&!Config.ValidTarget(@"C:\fol:der")
            &&Config.ValidTarget(@"D:\Игры"),"local only");
        Check(!Config.Parse(new[]{"LUMA-2","history=True"}).History,"version check");
        string dir=Path.Combine(Path.GetTempPath(),"lumadock-profile-"+Guid.NewGuid().ToString("N"));
        string profile=Path.Combine(dir,"dock.cfg");
        try{
            Check(!Config.LoadFrom(dir).Unreadable,"no profile on first run");
            Directory.CreateDirectory(dir);
            var old=new[]{"LUMA-1","history=True","theme=1","size=115","x=0.25",
                          "screen="+Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(@"\\.\DISPLAY2")),
                          "note="+Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("Первая заметка! 🪴\r\nСохранить")),
                          "link="+Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(@"C:\Music"))};
            File.WriteAllLines(profile,old);
            var loaded=Config.LoadFrom(dir);
            Check(loaded.NoteIndex==0&&loaded.Notes[0]=="Первая заметка! 🪴\r\nСохранить","v1.0 import");
            Check(loaded.Paths[0]==@"C:\Music"&&loaded.Scale==115&&loaded.Accent==1&&loaded.X==.25&&loaded.Collect,"old settings");
            Check(!loaded.Stream&&loaded.Expiry==0&&loaded.Notes[1]=="","non-invasive defaults");
            Check(loaded.Motion==2&&loaded.CycleWheel&&loaded.Agenda.Count==0,"legacy 1.0 motion defaults");
            var old11=Config.Parse(new[]{"LUMA-1","note=YQ==","note2=Yg==","tab=2","ttl=15","stream=True"});
            Check(old11.Motion==2&&old11.Notes[2]=="b"&&old11.NoteIndex==2&&old11.Expiry==15&&old11.Stream,"import 1.1");
            var date=new DateTime(2026,12,17);
            loaded.Agenda.Add(date,"Музыка",true);loaded.Agenda.Add(date,"Игры");
            loaded.Motion=0;loaded.CycleWheel=false;
            loaded.Stream=true; loaded.NoteIndex=3; loaded.Expiry=15; loaded.Notes[3]="Новая запись\r\n#3";
            Check(!loaded.Collect&&loaded.History,"pause without losing preference");
            loaded.Paths.Add(@"C:\Apps\Blender.exe");
            Check(loaded.Reorder(1,-1)&&loaded.Paths[0].EndsWith("exe"),"reorder");
            Check(!loaded.Reorder(0,-1)&&!loaded.Reorder(0,2)&&!loaded.Reorder(1,1),"invalid move");
            Check(loaded.SaveTo(dir),"atomic replacement");
            var newer=Config.LoadFrom(dir);
            Check(newer.Stream&&!newer.Collect&&newer.Expiry==15&&newer.NoteIndex==3,"stream and ttl persistence");
            Check(newer.Agenda.Count==2&&newer.Agenda.Pending(date)==1&&newer.Agenda.ForDay(date)[1].Text=="Игры","tasks kept");
            Check(newer.Motion==0&&!newer.CycleWheel,"motion preferences kept");
            Check(Config.Parse(new[]{"LUMA-1","motion=10"}).Motion==2,"invalid speed");
            Check(Config.Parse(new[]{"LUMA-1","agenda=broken"}).Unreadable,"bad task");
            Check(newer.Note==loaded.Note&&newer.Notes[3]==loaded.Notes[3],"note slots isolated");
            Check(newer.Paths[1]==@"C:\Music","order persisted");
            Check(Directory.GetFiles(dir).Length==1,"clean transaction");
            newer.Stream=false;Check(newer.Collect,"resume user preference");
            for(int i=0;i<4;i++)newer.Notes[i]=new string('漢',12000);
            newer.Paths.Clear();
            for(int i=0;i<24;i++)newer.Paths.Add(@"D:\"+i+new string('字',1000));
            for(int i=2;i<120;i++)newer.Agenda.Add(date,new string('漢',180));
            Check(newer.SaveTo(dir),"large settings saved");
            var big=Config.LoadFrom(dir);
            Check(big.Notes[3].Length==12000&&big.Paths.Count==24&&big.Agenda.Count==120&&!big.Unreadable,"large settings reloaded");
            File.WriteAllText(profile,"LUMA-FUTURE\r\nnote=example");
            var future=Config.LoadFrom(dir);
            Check(future.Unreadable&&!future.SaveTo(dir)&&File.ReadAllText(profile).Contains("example"),"unknown profile untouched");
            var malformed=Config.Parse(new[]{"LUMA-1","ttl=6","tab=-1"});
            Check(malformed.NoteIndex==0&&malformed.Expiry==0,"invalid tab and expiry");
            foreach(string malformedNote in new[]{"note=not!base64","note=//8=","theme=2","note=YWJj\nnote2=%%%"}){
                string damaged="LUMA-1\nhistory=True\n"+malformedNote;
                File.WriteAllText(profile,damaged);
                var protection=Config.LoadFrom(dir);
                Check(protection.Unreadable&&!protection.Collect&&!protection.SaveTo(dir)&&File.ReadAllText(profile)==damaged,"protect damaged profile");
            }
            File.Delete(profile);
            Check(loaded.SaveTo(dir)&&File.Exists(profile),"first-run save");
        }finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}
        var t=new Countdown();Check(t.Display(1000)=="25:00","initial");
        t.Toggle(200);Check(t.Display(250)=="25:00"&&t.Display(1200)=="24:59","ticks");
        t.Toggle(1250);Check(!t.Running&&t.Remaining(10000000)==1498950,"pause");
        t.Toggle(20000000);Check(t.Running&&!t.Update(20000001),"resume");
        Check(t.Update(21498950)&&!t.Update(21498951)&&t.Finished,"finish exactly once");
        t.Toggle(22000000);Check(t.Display(22000000)=="25:00"&&!t.Finished,"restart");
        t.Set(-6);Check(t.Display(0)=="01:00","lower bound");
        t.Set(9999999);Check(t.Display(0)=="180:00"&&!t.Running,"upper bound");
        t.Set(300);t.Toggle(10);t.Reset();Check(!t.Running&&t.Display(20)=="05:00","reset");
        Console.WriteLine("Model checks: "+checks);
    }
}
