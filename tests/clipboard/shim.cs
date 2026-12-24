using System; using LumaDock; using System.Runtime.InteropServices; using System.Threading; using System.Windows.Forms;
class Demo {
 [DllImport("libclipshim.so", CharSet=CharSet.Unicode, ExactSpelling=true)] static extern void SetMockText(string s,uint policy=0,uint value=0,uint busy=0,uint delay=0);
 [DllImport("libclipshim.so")] static extern void Externalize();
 [DllImport("libclipshim.so")] static extern void ForceFallback();
 [DllImport("libclipshim.so")] static extern void RenderBehavior(uint nulls,uint seqChange,uint secret);
 static int n;
 static void Check(bool state,string msg) {if (!state) throw new Exception(msg); Console.WriteLine(++n+" "+msg);}
 static void Pump(int ms) {
  var t=System.Diagnostics.Stopwatch.StartNew();
  while(t.ElapsedMilliseconds<ms) {Application.DoEvents();Thread.Sleep(6);}
 }
 static bool WaitFor(Func<bool> ready,int ms){
  var t=System.Diagnostics.Stopwatch.StartNew();
  while(!ready() && t.ElapsedMilliseconds<ms) Pump(20);
  return ready();
 }
 [STAThread] static void Main() {
  using(var owner=new Form()) using(var store=new ClipStore(owner)) {
   owner.Show(); SetMockText("before"); store.Enabled=true; store.OnUpdate(); Pump(100);
   Check(store.Items.Count==0,"baseline excluded");
   // Wait for the worker result instead of guessing when the UI thread is scheduled.
   SetMockText("Тест 🎵"); store.OnUpdate();
   Check(WaitFor(()=>store.Items.Count==1,2000) && store.Items[0].Text=="Тест 🎵","native Unicode");
   for(uint k=501;k<=505;k++){
    SetMockText("omit"+k,k); store.OnUpdate(); Pump(150); Check(store.Items.Count==1,"privacy flag "+k);
   }
   SetMockText("accepted",504,1); store.OnUpdate();
   Check(WaitFor(()=>store.Items.Count==2,2000),"history flag 1");
   SetMockText("busy",0,0,3); store.OnUpdate();
   Check(WaitFor(()=>store.Items.Count==3,2000) && store.Items[0].Text=="busy","busy retry");
   SetMockText("stale",0,0,0,250); store.OnUpdate(); Pump(80); store.Clear(); Pump(400);
   Check(store.Items.Count==0,"clear while busy");
   SetMockText("late-secret"); RenderBehavior(0,1,1); store.OnUpdate(); Pump(200);
   Check(store.Items.Count==0,"delayed renderer privacy flag");
   SetMockText("race",0,0,0,250); RenderBehavior(0,1,0); store.OnUpdate(); Pump(90); store.Clear(); Pump(400);
   store.OnUpdate(); Pump(350);
   Check(store.Items.Count==0,"late sequence after clearing does not repopulate history");
   SetMockText("rendered"); RenderBehavior(2,0,0); store.OnUpdate();
   Check(WaitFor(()=>store.Items.Count==1,1200) && store.Items[0].Text=="rendered","transient null handle retry");
   store.Clear();
   SetMockText("busy-long",0,0,9); store.OnUpdate();
   Check(WaitFor(()=>store.Items.Count==1,9500) && store.Items[0].Text=="busy-long","long contention retry");
   store.Clear();
   SetMockText("busy-old",0,0,20); store.OnUpdate(); Pump(350);
   SetMockText("busy-new",0,0,2); store.OnUpdate();
   Check(WaitFor(()=>store.Items.Count==1,650) && store.Items[0].Text=="busy-new","new sequence gets fresh retries");
   store.Clear();
   SetMockText("paused"); store.Enabled=false; SetMockText("paused again"); store.Enabled=true;store.OnUpdate();Pump(200);
   Check(store.Items.Count==0,"paused copies excluded");
   store.Add(new ClipItem{Kind="text",Text="Hi!"}); Check(store.Copy(store.Items[0]),"text write");
   store.OnUpdate();Pump(250); Check(store.Items.Count==1,"no self echo");
   store.Clear(); Externalize();store.OnUpdate();Check(WaitFor(()=>store.Items.Count==1,2000)&&store.Items[0].Text=="Hi!","text readback");
   store.Add(new ClipItem{Kind="files",Files=new[]{@"C:\Тест.txt", @"D:\audio.flac"}});
   Check(store.Copy(store.Items[0]),"files write");
   store.Clear();Externalize();store.OnUpdate();
   Check(WaitFor(()=>store.Items.Count==1,2000)&&store.Items[0].Kind=="files"&&store.Items[0].Files.Length==2&&store.Items[0].Files[0]==@"C:\Тест.txt"&&store.Items[0].Files[1]==@"D:\audio.flac","files readback");
   ForceFallback(); store.Enabled=false;store.Enabled=true;SetMockText("poll");
   Check(WaitFor(()=>store.Items.Count==2,2400) && store.Items[0].Text=="poll","fallback polling");
   store.Dispose();
  }
 }
}
