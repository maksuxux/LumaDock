using System;
using System.IO;
using System.Linq;
using System.Media;
using System.Drawing;
using System.Globalization;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.Windows.Forms;
using System.Collections.Generic;
using static LumaDock.Ink;

namespace LumaDock
{
    internal static class Entry
    {
        internal static uint Wake;
        [STAThread] static void Main()
        {
            if(!Windows){MessageBox.Show("Luma Dock предназначен для Windows 10 и 11 x64.");return;}
            using(var gate=new System.Threading.Mutex(false,@"Local\LumaDock.4beb4483-83ae-4732-89bc-2668eebc10ab")){
                Wake=RegisterWindowMessage("LumaDock.4beb4483-83ae-4732-89bc-2668eebc10ab");
                bool acquired;
                try{acquired=gate.WaitOne(0);}catch(System.Threading.AbandonedMutexException){acquired=true;}
                if(!acquired){if(Wake!=0)PostMessage((IntPtr)0xffff,Wake,IntPtr.Zero,IntPtr.Zero);return;}
                try{
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using(var dock=new Dock())Application.Run(dock);
                }finally{gate.ReleaseMutex();}
            }
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
    }
    internal enum Page { None,Apps,Clips,Timer,Note,System,Music,Calendar,Settings,Laps,Privacy,Mixer,Agenda,Palette,ControlsPage }
    internal partial class Dock:Surface
    {
        const int BW=848,BH=72,PW=480,PH=526;
        static readonly CultureInfo Ru=CultureInfo.GetCultureInfo("ru-RU");
        static readonly Stopwatch Clock=Stopwatch.StartNew();
        static long Now {get{return Clock.ElapsedMilliseconds;}}
        static DateTime Today {get{return DateTime.Today;}}
        readonly Config cfg;
        internal readonly Surface pop;
        readonly TextBox search,note,query;
        readonly QuickSearch finder=new QuickSearch();
        readonly Gpu gpu=new Gpu();
        readonly Mixer mixer=new Mixer();
        ToolStripMenuItem streamMenu;
        long mixerTick=-2000,expiryTick=-10000,indexedAt=-60000;
        int mixerOffset;
        bool switchingNote;
        int minute=-1;
        string timeShown="";
        readonly ClipStore clips;
        readonly Media media;
        readonly Stats stats;
        Countdown timer {get{return focus.Current;}}
        readonly Timer heartbeat=new Timer{Interval=150};
        readonly NotifyIcon tray;
        Page balloonPage=Page.None;
        readonly ContextMenuStrip menu;
        Icon ownIcon;
        bool hidden,game,thin,shutting,modal,moving,dirty,writeFailed;
        bool[] keys=new bool[8];
        bool startup;
        Page page;
        Point anchor,origin;
        Rectangle work;
        float dpi=1;
        string screen="";
        long lastSeen,mediaTick=-5000,statTick=-5000,gameTick=-5000,noticeEnd,saveAt;
        string notice;
        DateTime calendar=new DateTime(Today.Year,Today.Month,1);
        int filter,clipOffset,selected,appOffset;
        bool confirmClear,editApps;
        readonly Dictionary<string,Icon> icons=new Dictionary<string,Icon>();
        readonly List<int> readings=new List<int>();
        byte[] artRef;Bitmap artwork,cover;
        bool autoStartSim;
        IntPtr returnTo;
        [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessage(IntPtr window,uint code,IntPtr w,string text);
        void ReturnAfterSelection()
        {
            bool ours=Windows&&(GetForegroundWindow()==pop.Handle||GetForegroundWindow()==Handle);
            IntPtr target=returnTo;
            Dismiss();
            if(ours&&target!=IntPtr.Zero&&IsWindowVisible(target))SetForegroundWindow(target);
        }

        public Dock()
        {
            IsBar=true;Text="Luma Dock";
            cfg=Windows?Config.Load():new Config();
            A=Tones[cfg.Accent];
            pop=new Surface{Text="Luma Dock • Панель"};
            note=Editor(true);search=Editor(false);query=Editor(false);
            if(Windows)query.HandleCreated+=delegate{SendMessage(query.Handle,0x1501,(IntPtr)1,"Поиск программ или расчёт, например 125 × 4");};
            query.MaxLength=160;
            query.TextChanged+=delegate{Requery();};
            finder.Changed+=delegate{OnUI(delegate{if(page==Page.Apps&&!cfg.Stream)Requery(true);});};
            gpu.Changed+=delegate{OnUI(delegate{if(page==Page.System)pop.Invalidate();});};
            mixer.Changed+=delegate{OnUI(delegate{if(page==Page.Mixer)pop.Invalidate();});};
            if(Windows)search.HandleCreated+=delegate{SendMessage(search.Handle,0x1501,(IntPtr)1,"Поиск по истории");};
            note.MaxLength=12000;search.MaxLength=256;note.Text=cfg.Notes[cfg.NoteIndex];
            note.TextChanged+=delegate{
                if(switchingNote)return;cfg.Notes[cfg.NoteIndex]=note.Text;Mark();pop.Invalidate();
            };
            search.TextChanged+=delegate{selected=clipOffset=0;keyboardItem=null;pop.Invalidate();};
            pop.Controls.AddRange(new Control[]{note,search,query});
            InitAgenda();InitMotion();InitMic();
            using(var dc=CreateGraphics())dpi=Math.Max(0.75f,dc.DpiX/96f);
            ownIcon=GetIcon();Icon=ownIcon;pop.Icon=ownIcon;
            clips=new ClipStore(this);clips.Enabled=cfg.Collect;
            clips.Changed+=delegate{
                SyncClipSelection();
                if(page==Page.Clips&&detail!=null&&!clips.Items.Contains(detail))Inspect(null);
                if(page==Page.Clips)pop.Invalidate();Invalidate();
            };
            media=new Media();stats=new Stats();
            media.Changed+=delegate{OnUI(RefreshMedia);};
            cover=Scenery.Create(420,420);
            Painter=DrawBar;pop.Painter=DrawPage;
            Scrolled=(delta,pt)=>{
                if(thin||delta==0||modal)return;
                if(pt.X>=292&&pt.X<=666)Volume(Math.Sign(delta)*4);
                else if(cfg.CycleWheel&&pt.X>=25&&pt.X<292)Cycle(-Math.Sign(delta));
            };
            pop.Scrolled=ScrollPage;
            pop.FormClosing+=delegate(object sender,FormClosingEventArgs e){
                if(!shutting&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Dismiss();}
            };
            pop.Deactivate+=delegate{if(!shutting&&!IsDisposed&&IsHandleCreated)BeginInvoke((Action)Outside);};
            Deactivate+=delegate{if(!shutting&&!IsDisposed&&IsHandleCreated)BeginInvoke((Action)Outside);};
            Command=pop.Command=delegate(Keys k){
                if(page==Page.None||modal)return false;
                var args=new KeyEventArgs(k);Keyboard(null,args);return args.Handled;
            };
            KeyDown+=Keyboard;pop.KeyDown+=Keyboard;
            menu=new ContextMenuStrip{ShowImageMargin=false,ShowCheckMargin=true};
            menu.Items.Add("Показать / скрыть",null,delegate{ToggleDock();});
            streamMenu=new ToolStripMenuItem("Режим стрима",null,delegate{ToggleStream();}){Checked=cfg.Stream};
            menu.Items.Add(streamMenu);
            menu.Items.Add("Поиск программ",null,delegate{ShowPage(Page.Apps);});
            menu.Items.Add("Дела на сегодня",null,delegate{OpenToday();});
            menu.Items.Add("Палитра",null,delegate{ShowPage(Page.Palette);});
            menu.Items.Add("Буфер обмена",null,delegate{ShowPage(Page.Clips);});
            menu.Items.Add("Музыка",null,delegate{ShowPage(Page.Music);});
            menu.Items.Add("Настройки",null,delegate{ShowPage(Page.Settings);});
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Выйти из Luma Dock",null,delegate{Close();});
            if(Windows){
                tray=new NotifyIcon{Icon=ownIcon,Text="Luma Dock",ContextMenuStrip=menu,Visible=true};
                tray.MouseClick+=delegate(object s,MouseEventArgs e){if(e.Button==MouseButtons.Left)ToggleDock();};
                tray.BalloonTipClicked+=delegate{OpenBalloon();};
            }
            startup=GetStartup();
            AllowDrop=true;pop.AllowDrop=true;
            DragEnter+=AcceptDrag;pop.DragEnter+=AcceptDrag;
            DragDrop+=DropFiles;pop.DragDrop+=DropFiles;
            TopMost=pop.TopMost=cfg.Topmost;
            PositionDock();
            heartbeat.Tick+=Tick;
        }
        Icon GetIcon(){try{if(Windows){var appIcon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);if(appIcon!=null)return appIcon;}}catch{}return (Icon)SystemIcons.Application.Clone();}
        TextBox Editor(bool multi)
        {
            var box=new TextBox{Multiline=multi,Visible=false,BorderStyle=BorderStyle.None,ForeColor=Fg,BackColor=Tile,
                AcceptsReturn=multi,AcceptsTab=multi,ShortcutsEnabled=true,ScrollBars=multi?ScrollBars.Vertical:ScrollBars.None};
            if(multi&&Windows)box.HandleCreated+=delegate{
                try{if(!SystemInformation.HighContrast)SetWindowTheme(box.Handle,"DarkMode_Explorer",null);}
                catch(EntryPointNotFoundException){}catch(DllNotFoundException){}
            };
            return box;
        }
        [DllImport("uxtheme.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SetWindowTheme(IntPtr window,string theme,string classes);

        void Balloon(Page destination,int duration,string message,ToolTipIcon icon)
        {
            balloonPage=destination;
            if(tray==null||shutting)return;
            try{tray.ShowBalloonTip(duration,"Luma Dock",message,icon);}
            catch(InvalidOperationException){balloonPage=Page.None;}
            catch(System.ComponentModel.Win32Exception){balloonPage=Page.None;}
        }
        void OpenBalloon()
        {
            Page destination=balloonPage;
            balloonPage=Page.None;
            if(destination!=Page.None&&!shutting)ShowPage(destination);
        }
        void PlaceEditor(TextBox t,int x,int y,int w,int h,int font)
        {
            t.Font=FontOf(pop.Px(font));
            t.SetBounds(pop.Px(x),pop.Px(y),pop.Px(w),pop.Px(h));
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);lastSeen=Now;
            Register();heartbeat.Start();Tick(null,null);
            if(cfg.Unreadable){
                writeFailed=true;
                Balloon(Page.Settings,7000,"Настройки не прочитаны. Исходный файл сохранён. Проверь доступ к dock.cfg.",ToolTipIcon.Warning);
            }
        }
        void OnUI(Action update)
        {
            try{
                if(!shutting&&IsHandleCreated&&!IsDisposed)
                    BeginInvoke((Action)delegate{if(!shutting&&!IsDisposed)update();});
            }catch(InvalidOperationException){}
        }
        void Mark(){dirty=true;saveAt=Now+500;}
        void Save()
        {
            if(!dirty)return;
            bool failed=Windows&&!cfg.Save();
            if(failed&&!writeFailed)Notify("Запись не удалась. Повторю через 5 секунд",4200);
            dirty=writeFailed=failed;
            if(failed)saveAt=Now+5000;
            if(page==Page.Note||page==Page.Agenda)pop.Invalidate();
        }
        void Notify(string msg,int duration=2300){notice=msg;noticeEnd=Now+duration;Redraw();}
        void Redraw(){Invalidate();if(pop.Visible)pop.Invalidate();}
        void Outside(){if(!shutting&&!modal&&palettePicker==null&&!ContainsFocus&&!pop.ContainsFocus&&page!=Page.None)Dismiss();}
        void Dismiss()
        {
            CancelPalettePick();EndMotion();
            if(page==Page.None)return;
            page=Page.None;confirmClear=false;keyboardItem=null;
            pop.ClearHits();pop.Hide();ResetDetail();search.Visible=note.Visible=query.Visible=agendaInput.Visible=false;search.Clear();query.Clear();notice=null;lastSeen=Now;Save();Invalidate();
        }
        void Switch(Page p){if(p==page)Dismiss();else ShowPage(p);}
        void ShowPage(Page p){Navigate(p,0);}
        void Navigate(Page p,int direction)
        {
            if(shutting||p==Page.None||modal)return;
            CancelPalettePick();
            if(cfg.Stream&&PrivatePage(p))p=Page.Privacy;
            Page previous=page;
            if(direction==0)direction=Array.IndexOf(Sections,p)>=Array.IndexOf(Sections,page)?1:-1;
            float anchorBefore=Indicator();
            Bitmap prior=StartSwitch(p);
            try{
                if(Windows&&page==Page.None){
                    var foreground=GetForegroundWindow();
                    returnTo=foreground==Handle||foreground==pop.Handle?IntPtr.Zero:foreground;
                }
                Reveal();pop.ClearHits();ResetDetail();page=p;keyboardItem=null;notice=null;editApps=false;confirmClear=false;
                search.Visible=note.Visible=query.Visible=agendaInput.Visible=false;
                search.Clear();query.Clear();filter=clipOffset=selected=appOffset=mixerOffset=0;
                if(page==Page.Clips)ExpireOld();
                if(page==Page.Apps&&Now-indexedAt>=30000){indexedAt=Now;finder.Refresh();}
                if(page==Page.Mixer){mixer.Poll();mixerTick=Now;}
                if(page==Page.System){
                    if(statTick>=0&&Now-statTick>10000)readings.Clear();
                    statTick=-5000;
                }
                if(page==Page.Calendar){
                    DateTime shown=previous==Page.Agenda&&!cfg.Stream?agendaDay:Today;
                    calendar=new DateTime(shown.Year,shown.Month,1);
                }
                PositionDock();
                search.Visible=p==Page.Clips;note.Visible=p==Page.Note;query.Visible=p==Page.Apps;agendaInput.Visible=p==Page.Agenda;
                if(!pop.Visible)pop.Show(this);
                if(Windows&&GetForegroundWindow()!=pop.Handle)SetForegroundWindow(pop.Handle);
                pop.Activate();
                if(p==Page.Note){note.Focus();note.SelectionStart=note.Text.Length;}
                else if(p==Page.Clips)search.Focus();
                else if(p==Page.Apps)query.Focus();
                else if(p==Page.Agenda)agendaInput.Focus();
                else pop.Focus();
                if(p==Page.Music)media.Poll();
                if(previous!=p)BeginMotion(ref prior,direction,anchorBefore,previous==Page.None);
                Redraw();
            }finally{if(prior!=null)prior.Dispose();}
        }
        void Reveal()
        {
            hidden=game=thin=false;lastSeen=Now;
            PositionDock();
            if(!Visible)Show();
            if(cfg.Topmost)BringToFront();
        }
        void ToggleDock()
        {
            if(!Visible||thin){Reveal();return;}
            Dismiss();hidden=true;Hide();
        }
        Screen Monitor()
        {return Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==cfg.ScreenName)??Screen.PrimaryScreen;}
        void PositionDock()
        {
            EndMotion();
            var s=Monitor();work=s.WorkingArea;screen=s.DeviceName;
            float scale=Math.Min(dpi*cfg.Scale/100f,Math.Min((work.Width-12f)/BW,(work.Height-12f)/(PH+BH+25)));
            scale=Math.Max(.45f,scale);
            SizeFor(thin?104:BW,thin?10:BH,thin?5:21,scale);
            int pad=thin?1:Px(12);
            int x=work.Left+(int)Math.Round((work.Width-Px(BW))*cfg.X)+(Px(BW)-Width)/2;
            int y=cfg.AtTop?work.Top+pad:work.Bottom-Height-pad;
            Location=new Point(x,y);
            if(page!=Page.None){
                pop.SizeFor(PW,PH,22,scale);
                int px=Math.Max(work.Left+4,Math.Min(work.Right-pop.Width-4,x+(Width-pop.Width)/2));
                int py=cfg.AtTop?Bottom+Px(10):Top-pop.Height-Px(10);
                pop.Location=new Point(px,py);
                PlaceEditor(search,58,79,363,23,15);
                PlaceEditor(note,36,139,407,302,16);
                LayoutAgenda();
                PlaceEditor(query,58,79,363,23,15);
                if(preview!=null&&detail!=null)PlaceEditor(preview,37,96,405,272,15);
            }
        }
        void RefreshMedia()
        {
            if(shutting)return;
            byte[] incoming=cfg.Stream?null:media.Art;
            if(incoming!=artRef){
                artRef=incoming;
                if(artwork!=null){artwork.Dispose();artwork=null;}
                if(artRef!=null)
                    try{using(var ms=new MemoryStream(artRef))using(var img=Image.FromStream(ms,false,false)){
                        if((long)img.Width*img.Height<=16000000&&img.Width>0&&img.Height>0){
                            int n=Math.Min(512,Math.Max(img.Width,img.Height));var bm=new Bitmap(n,n);
                            try{
                                using(var g=Graphics.FromImage(bm)){Setup(g);Picture(g,img,0,0,n,n,0);}
                                artwork=bm;bm=null;
                            }finally{if(bm!=null)bm.Dispose();}
                        }
                    }}catch{}
            }
            if(page==Page.Music||page==Page.Mixer)pop.Invalidate();
            if(Visible&&!thin)Invalidate();
        }
        void Tick(object sender,EventArgs e)
        {
            long n=Now;
            if(dirty&&n>=saveAt)Save();
            if(cfg.Expiry>0&&n-expiryTick>=5000)ExpireOld();
            TickTimer(n);
            if(n>=noticeEnd&&notice!=null){notice=null;Redraw();}
            if(hidden||modal||moving)return;
            if(n-gameTick>=900){
                gameTick=n;
                var m=Monitor();
                if(work!=m.WorkingArea||screen!=m.DeviceName)PositionDock();
                bool full=cfg.HideGames&&page==Page.None&&n-lastSeen>2200&&IsFullscreen(m);
                if(full!=game){game=full;if(full)Hide();else Show();}
            }
            if(game)return;
            bool over=Bounds.Contains(Cursor.Position);
            if(over||page!=Page.None)lastSeen=n;
            bool slim=cfg.AutoHide&&page==Page.None&&n-lastSeen>2200;
            if(thin!=slim){thin=slim;PositionDock();Invalidate();}
            if(!thin&&n-micTick>=1250){micTick=n;mic.Poll();}
            if(!thin&&n-mediaTick>=(page==Page.Music||page==Page.Mixer?900:1800)){mediaTick=n;media.Poll();}
            if(page==Page.Mixer&&n-mixerTick>=1000){mixerTick=n;mixer.Poll();}
            if(page==Page.Laps&&LapsRunning)pop.Invalidate();
            if(page==Page.System&&n-statTick>=1900){
                if(statTick>=0&&n-statTick>10000)readings.Clear();
                statTick=n;stats.Poll();gpu.Poll();readings.Add(stats.Cpu);if(readings.Count>54)readings.RemoveAt(0);pop.Invalidate();
            }
            int minuteNow=LocalNow.Hour*60+LocalNow.Minute;
            if(minute!=minuteNow){minute=minuteNow;if(!thin)Invalidate();if(page==Page.Calendar||page==Page.Agenda)pop.Invalidate();}
            if(timer.Running){
                string current=timer.Display(n);
                if(timeShown!=current){timeShown=current;if(!thin)Invalidate();if(page==Page.Timer)pop.Invalidate();}
            }
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(thin){Reveal();return;}
            if(e.Button==MouseButtons.Left&&Local(e.Location).X<=25){
                Dismiss();moving=true;Capture=true;anchor=Cursor.Position;origin=Location;
            }
            else if(e.Button==MouseButtons.Right&&At(Local(e.Location))==null)
                menu.Show(this,e.Location);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if(moving&&e.Button==MouseButtons.Left){
                Point cursor=Cursor.Position;
                Location=new Point(origin.X+cursor.X-anchor.X,origin.Y+cursor.Y-anchor.Y);
            }
            if(moving||Local(e.Location).X<25)Cursor=Cursors.SizeAll;
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if(moving){
                moving=false;Capture=false;
                var s=Screen.FromPoint(Cursor.Position);var a=s.WorkingArea;
                cfg.ScreenName=s.DeviceName;
                cfg.X=Math.Max(0,Math.Min(1,(Left-a.Left)/(double)Math.Max(1,a.Width-Width)));
                if(Math.Abs(cfg.X-.5)<.055)cfg.X=.5;
                cfg.AtTop=Top+Height/2<a.Top+a.Height/2;
                lastSeen=Now;PositionDock();Mark();
            }
            base.OnMouseUp(e);
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if(moving&&!Capture&&IsHandleCreated)
                BeginInvoke((Action)delegate{if(moving&&!Capture){moving=false;PositionDock();}});
        }
        void Keyboard(object sender,KeyEventArgs e)
        {
            if(page==Page.None||modal||palettePicker!=null)return;
            if(e.KeyCode==Keys.Tab&&e.Control&&!e.Alt){
                Cycle(e.Shift?-1:1);
                e.Handled=e.SuppressKeyPress=true;return;
            }
            EndMotion();
            if(e.KeyCode==Keys.Escape){
                if(page==Page.Agenda&&agendaEditing!=null)CancelAgendaEdit();
                else if(confirmClear)ClearDecision(false);
                else if(detail!=null)Inspect(null);
                else if(page==Page.Apps&&query.TextLength>0)query.Clear();
                else if(page==Page.Apps&&editApps){editApps=false;pop.Invalidate();}
                else ReturnAfterSelection();
            }
            else if(page==Page.Apps&&query.Text.Trim().Length!=0&&e.KeyCode==Keys.Enter)RunResult();
            else if(page==Page.Apps&&query.Text.Trim().Length!=0&&(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down))
                MoveResult(e.KeyCode==Keys.Up?-1:1);
            else if(page==Page.Agenda&&e.KeyCode==Keys.Enter)AddAgenda();
            else if(page==Page.Note&&e.Control&&e.KeyCode>=Keys.D1&&e.KeyCode<=Keys.D4)ChooseNote(e.KeyCode-Keys.D1);
            else if(page==Page.Laps&&e.KeyCode==Keys.Space)ToggleLaps();
            else if(page==Page.Clips&&e.KeyCode==Keys.Enter)CopyAtSelection();
            else if(page==Page.Clips&&detail==null&&!confirmClear&&(e.KeyCode==Keys.Down||e.KeyCode==Keys.Up))SelectClip(e.KeyCode==Keys.Up?-1:1);
            else if(page==Page.Music&&e.KeyCode==Keys.Space)media.PlayPause();
            else if(page==Page.Timer&&e.KeyCode==Keys.Space)ToggleTimer();
            else if(page==Page.Note&&e.Control&&e.KeyCode==Keys.S){Save();if(!writeFailed)Notify("Заметка сохранена");}
            else return;
            e.Handled=e.SuppressKeyPress=true;
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            CancelPalettePick();EndMotion();Save();
            if(dirty&&writeFailed&&e.CloseReason==CloseReason.UserClosing&&Windows){
                modal=true;
                try{e.Cancel=MessageBox.Show(this,"Изменения не сохранены. Всё равно выйти?","Luma Dock",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes;}
                finally{modal=false;}
            }
            base.OnFormClosing(e);
        }
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            shutting=true;EndMotion();motionTimer.Dispose();heartbeat.Stop();Unregister();mic.Dispose();
            if(tray!=null){tray.Visible=false;tray.Dispose();}
            clips.Dispose();media.Dispose();stats.Dispose();mixer.Dispose();gpu.Dispose();
            if(!pop.IsDisposed)pop.Dispose();
            foreach(var icon in icons.Values)icon.Dispose();
            if(artwork!=null)artwork.Dispose();if(cover!=null)cover.Dispose();
            menu.Dispose();heartbeat.Dispose();base.OnFormClosed(e);
            ownIcon.Dispose();
        }
        void Register()
        {
            Unregister();if(!cfg.Hotkeys)return;
            var codes=new Keys[]{Keys.Space,Keys.V,Keys.M,Keys.N,Keys.K,Keys.F9,Keys.F8,Keys.J};
            for(int i=0;i<codes.Length;i++)keys[i]=!Windows||RegisterHotKey(Handle,120+i,0x4003,(uint)codes[i]);
        }
        void Unregister(){for(int i=0;i<keys.Length;i++){if(keys[i]&&Windows)UnregisterHotKey(Handle,120+i);keys[i]=false;}}
        protected override void WndProc(ref Message m)
        {
            if(!shutting){
                // Clicking transport buttons should leave the editor or game focused.
                if(m.Msg==0x0021&&Windows){m.Result=(IntPtr)3;return;}
                if(m.Msg==0x031D&&clips!=null)clips.OnUpdate();
                if(m.Msg==0x0312&&m.WParam.ToInt64()>=120&&m.WParam.ToInt64()<120+keys.Length){
                    int id=m.WParam.ToInt32()-120;
                    if(!modal&&keys[id]){
                        if(id==0)ToggleDock();
                        else if(id==5)ToggleStream();
                        else if(id==6)ToggleMic();
                        else if(id==7){if(page==Page.Agenda)Dismiss();else OpenToday();}
                        else Switch(new Page[]{Page.None,Page.Clips,Page.Music,Page.Note,Page.Apps}[id]);
                    }
                    return;
                }
                if(Entry.Wake>0&&m.Msg==Entry.Wake&&pop!=null){Reveal();return;}
            }
            base.WndProc(ref m);
        }
        [StructLayout(LayoutKind.Sequential)]struct WinRect{public int Left,Top,Right,Bottom;}
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out WinRect rect);
        [DllImport("user32.dll")]static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,System.Text.StringBuilder result,int n);
        [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
        [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
        bool IsFullscreen(Screen monitor)
        {
            if(!Windows)return false;
            IntPtr h=GetForegroundWindow();WinRect r;
            if(h==IntPtr.Zero||h==Handle||h==pop.Handle||!GetWindowRect(h,out r))return false;
            var a=monitor.Bounds;
            if(r.Left>a.Left||r.Top>a.Top||r.Right<a.Right||r.Bottom<a.Bottom)return false;
            if(IsZoomed(h)&&r.Left<a.Left&&r.Top<a.Top)return false;
            var s=new System.Text.StringBuilder(256);GetClassName(h,s,s.Capacity);
            return s.ToString()!="Progman"&&s.ToString()!="WorkerW"&&s.ToString()!="Shell_TrayWnd";
        }
        const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
        bool GetStartup()
        {
            if(!Windows)return autoStartSim;
            try{using(var k=Registry.CurrentUser.OpenSubKey(RunKey))return k!=null&&string.Equals(k.GetValue("LumaDock") as string,"\""+Application.ExecutablePath+"\"",StringComparison.OrdinalIgnoreCase);}catch{return false;}
        }
        void ToggleStartup()
        {
            try{
                if(Windows){
                    using(var k=Registry.CurrentUser.CreateSubKey(RunKey)){
                        if(startup)k.DeleteValue("LumaDock",false);
                        else k.SetValue("LumaDock","\""+Application.ExecutablePath+"\"");
                    }
                }else autoStartSim=!autoStartSim;
                startup=GetStartup();pop.Invalidate();
            }catch{Notify("Не удалось изменить автозапуск");}
        }
    }
}
