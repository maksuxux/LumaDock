using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using System.Diagnostics;
using System.IO;
using System.Threading;

// Show the unmodified release forms in an isolated virtual display on Linux.
// Calling the constructor directly avoids invoking the Windows-only entry point.
internal class ReleaseTests
{
    static int checks;
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static void Check(bool state,string text){if(!state)throw new Exception(text);checks++;}
    static void Pump()
    {
        for(int i=0;i<8;i++){ Application.DoEvents();Thread.Sleep(10); }
    }
    [STAThread] static void Main(string[] args)
    {
        if(Environment.OSVersion.Platform==PlatformID.Win32NT)throw new Exception("Use an isolated Linux test display");
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException+=(s,e)=>{Console.Error.WriteLine(e.Exception);Environment.Exit(1);};
        var assembly=Assembly.LoadFrom(Path.GetFullPath(args[0]));
        var version=assembly.GetName().Version;
        Check(version.Major==1&&version.Minor==2&&version.Build==1,"assembly version");
        Check(assembly.EntryPoint!=null,"entry point");
        var dock=assembly.GetType("LumaDock.Dock",true);
        var page=assembly.GetType("LumaDock.Page",true);
        var show=dock.GetMethod("ShowPage",Flags);
        using(var form=(Form)Activator.CreateInstance(dock,true)){
            form.Show();Pump();
            var pop=(Form)dock.GetField("pop",Flags).GetValue(form);
            Check(form.Visible&&!pop.Visible,"initial state");
            foreach(var p in Enum.GetValues(page)){
                if(p.ToString()=="None")continue;
                show.Invoke(form,new object[]{p});Pump();
                Check(pop.Visible&&dock.GetField("page",Flags).GetValue(form).Equals(p),"show "+p);
                Check(Screen.PrimaryScreen.WorkingArea.Contains(pop.Bounds)&&
                    !form.Bounds.IntersectsWith(pop.Bounds),"bounds "+p);
            }
            show.Invoke(form,new object[]{Enum.Parse(page,"Apps")});
            var query=(TextBox)dock.GetField("query",Flags).GetValue(form);
            query.Text="(1024 * 3) / 2";Pump();
            Check((string)dock.GetField("answer",Flags).GetValue(form)=="1536","release calculator");
            dock.GetMethod("ToggleStream",Flags).Invoke(form,null);Pump();
            Check(!pop.Visible&&query.TextLength==0,"shield");
            form.Close();Pump();
        }
        Console.WriteLine("Release window checks: "+checks+" on "+Screen.PrimaryScreen.Bounds.Size);
    }
}
