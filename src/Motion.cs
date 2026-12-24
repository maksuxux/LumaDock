using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static LumaDock.Ink;

namespace LumaDock
{
    // All coordinates here are physical pixels. No resizing of live forms
    // while animating, no desktop capture, and no animation thread.
    internal static class Glide
    {
        public static double Ease(double t)
        {
            if(t<=0)return 0;
            if(t>=1)return 1;
            double rest=1-t;
            return 1-rest*rest*rest*(1+2.55*t);
        }
        public static void Paint(Graphics g,Bitmap from,Bitmap to,int direction,double progress)
        {
            int w=to.Width,h=to.Height;
            if(progress>=1){g.DrawImageUnscaled(to,0,0);return;}
            if(direction==0&&from!=null){
                // Blend matching layouts once. Their static chrome stays still.
                g.DrawImageUnscaled(from,0,0);
                using(var attr=new ImageAttributes()){
                    attr.SetColorMatrix(new ColorMatrix{Matrix33=(float)progress});
                    g.DrawImage(to,new Rectangle(0,0,w,h),0,0,w,h,GraphicsUnit.Pixel,attr);
                }
                return;
            }
            if(from==null){
                int y=(int)Math.Round((1-progress)*h*.044*direction);
                g.Clear(Bg);
                g.DrawImageUnscaled(to,0,y);
                using(var shade=new SolidBrush(Color.FromArgb((int)(210*(1-progress)),Bg)))
                    g.FillRectangle(shade,0,0,w,h);
                return;
            }
            if(progress<=0){g.DrawImageUnscaled(from,0,0);return;}
            int next=direction*(int)Math.Round((1-progress)*w);
            int last=-direction*(int)Math.Round(progress*w*.32);
            g.DrawImageUnscaled(from,last,0);
            using(var shade=new SolidBrush(Color.FromArgb((int)(150*progress),Bg)))g.FillRectangle(shade,0,0,w,h);
            g.DrawImageUnscaled(to,next,0);
            int edge=next+(direction<0?w:0);
            if(edge>0&&edge<w){
                var zone=new Rectangle(direction>0?edge-22:edge,0,22,h);
                Color shadow=Color.FromArgb((int)(84*Math.Sin(progress*Math.PI)),0,0,0);
                Color clearShadow=Color.FromArgb(0,0,0,0);
                using(var grad=new LinearGradientBrush(zone,direction>0?clearShadow:shadow,direction>0?shadow:clearShadow,0f))
                    g.FillRectangle(grad,zone);
            }
        }
    }

    internal partial class Dock
    {
        static readonly Page[] Sections={Page.Apps,Page.Clips,Page.Timer,Page.Laps,Page.Note,Page.System,Page.Palette,
            Page.Music,Page.Mixer,Page.Calendar,Page.Agenda,Page.Settings,Page.ControlsPage,Page.Privacy};
        static readonly int[] Durations={0,145,235,350};
        static readonly string[] Speeds={"Выкл.","Быстро","Плавно","Медленно"};
        readonly Timer motionTimer=new Timer{Interval=15};
        Bitmap previousFrame,nextFrame;
        int transitionMs,moveDirection,editorX;
        float oldCenter;
        long transitionAt;
        double displayed;
        TextBox parked;
        [DllImport("user32.dll",EntryPoint="SystemParametersInfoW")]
        static extern bool ReadAnimation(uint action,uint unused,out int enabled,uint flags);
        bool MotionAllowed()
        {
            if(cfg.Motion==0)return false;
            if(!Windows)return true;
            int value;
            return !SystemInformation.HighContrast&&(!ReadAnimation(0x1042,0,out value,0)||value!=0);
        }
        void InitMotion()
        {
            motionTimer.Tick+=delegate{
                if(nextFrame==null||shutting||!pop.Visible||page==Page.None||Now-transitionAt>=transitionMs)
                    EndMotion();
                else Redraw();
            };
            pop.AcceptPress=VisibleHit;
            pop.BeforePointer=delegate{
                if(nextFrame==null)return;
                EndMotion();
                if(pop.Visible)pop.Update();
            };
            foreach(TextBox editor in new[]{agendaInput,note,query,search})
                editor.TextChanged+=delegate{if(parked==editor)EndMotion();};
        }

        // Snapshot only our own painted controls. The focused editor stays
        // live until a key or click ends the transition, even for IME input.
        Bitmap Frame(bool composite)
        {
            Bitmap surface=null;
            try{
                // WM_PRINT can emit zero alpha on Windows. The frame is opaque.
                surface=new Bitmap(pop.ClientSize.Width,pop.ClientSize.Height,PixelFormat.Format32bppRgb);
                using(var g=Graphics.FromImage(surface)){
                    if(composite&&nextFrame!=null){PaintFrame(g);return surface;}
                    pop.PaintScene(g);
                }
                foreach(Control c in pop.Controls)
                    if(c is TextBox&&c.Visible&&c.Left>=0&&c.Right<=surface.Width&&c.Bottom<=surface.Height)
                        c.DrawToBitmap(surface,c.Bounds);
                return surface;
            }catch(ArgumentException){}
             catch(ExternalException){}
             catch(OutOfMemoryException){}
             catch(InvalidOperationException){}
             catch(NotSupportedException){}
            if(surface!=null)surface.Dispose();
            return null;
        }
        Bitmap StartSwitch(Page destination)
        {
            Bitmap old=null;
            if(page!=Page.None&&page!=destination&&pop.Visible&&MotionAllowed())
                old=Frame(true);
            EndMotion();
            return old;
        }
        void Crossfade(Action change)
        {
            if(page==Page.None||!pop.Visible||!MotionAllowed()){change();Redraw();return;}
            Page original=page;
            Bitmap prior=Frame(true);
            EndMotion();
            try{
                change();
                if(original==page&&prior!=null)BeginMotion(ref prior,0,Center(page),false);
                Redraw();
            }finally{if(prior!=null)prior.Dispose();}
        }
        void BeginMotion(ref Bitmap prior,int direction,float start,bool opening)
        {
            if(!MotionAllowed()||!pop.Visible||(!opening&&(prior==null||prior.Size!=pop.ClientSize)))return;
            nextFrame=Frame(false);
            if(nextFrame==null)return;
            previousFrame=prior;prior=null;
            moveDirection=opening?(cfg.AtTop?-1:1):direction;
            transitionMs=direction==0?Durations[cfg.Motion]*2/3:opening?Durations[cfg.Motion]*3/4:Durations[cfg.Motion];
            oldCenter=opening?Center(page):start;
            transitionAt=Now;displayed=0;
            pop.PaintMotion=PaintFrame;
            foreach(Control c in pop.Controls)if(c is TextBox&&c.Visible){
                parked=(TextBox)c;editorX=c.Left;c.Left=pop.ClientSize.Width+10;break;
            }
            motionTimer.Start();
        }
        void EndMotion()
        {
            if(nextFrame==null)return;
            motionTimer.Stop();pop.PaintMotion=null;
            if(previousFrame!=null){previousFrame.Dispose();previousFrame=null;}
            nextFrame.Dispose();nextFrame=null;
            if(parked!=null){
                TextBox editor=parked;parked=null;
                if(!editor.IsDisposed)editor.Left=editorX;
            }
            if(!shutting)Redraw();
        }
        double Progress {get{return nextFrame==null?1:Glide.Ease((Now-transitionAt)/(double)transitionMs);}}
        void PaintFrame(Graphics g)
        {
            displayed=Progress;
            Glide.Paint(g,previousFrame,nextFrame,moveDirection,displayed);
        }
        // A release over an incoming action should never execute a button
        // seen on the outgoing page. Compare the last painted and final locations.
        bool VisibleHit(Point pointer)
        {
            if(nextFrame==null||displayed>=1)return true;
            if(moveDirection==0)return displayed>=.7;
            Point shifted=pointer;
            if(previousFrame==null)
                shifted.Y-=(int)Math.Round((1-displayed)*nextFrame.Height*.044*moveDirection);
            else shifted.X-=moveDirection*(int)Math.Round((1-displayed)*nextFrame.Width);
            var hit=pop.At(pop.Local(pointer));
            return hit!=null&&pop.ClientRectangle.Contains(shifted)&&
                ReferenceEquals(hit,pop.At(pop.Local(shifted)))&&
                (hit.Slide==null||Math.Abs(shifted.X-pointer.X)<=pop.Px(2));
        }
        static float Center(Page p)
        {
            switch(p){
                case Page.Apps:return 48;
                case Page.Clips:return 117;
                case Page.Timer:case Page.Laps:return 166;
                case Page.Note:return 215;
                case Page.System:case Page.Palette:return 264;
                case Page.Music:return 389;
                case Page.Mixer:return 643;
                case Page.Calendar:case Page.Agenda:return 762;
                default:return 820;
            }
        }
        float Indicator()
        {
            return nextFrame==null?Center(page):oldCenter+(Center(page)-oldCenter)*(float)Progress;
        }
        void DrawIndicator(Graphics g)
        {
            if(page==Page.None)return;
            float x=Indicator(),stretch=nextFrame==null||moveDirection==0?0:(float)Math.Sin(Progress*Math.PI)*8;
            Rect(g,A,x-10-stretch,63,20+stretch*2,3,1.5f);
        }
        void Cycle(int direction)
        {
            if(modal||shutting||direction==0||palettePicker!=null)return;
            int i=Array.IndexOf(Sections,page);
            if(i<0)i=direction>0?-1:0;
            for(int j=0;j<Sections.Length;j++){
                i=(i+direction+Sections.Length)%Sections.Length;
                if(cfg.Stream&&PrivatePage(Sections[i]))continue;
                Navigate(Sections[i],direction);return;
            }
        }
        string MotionLabel(){return cfg.Motion==0?"Без анимации":Speeds[cfg.Motion];}
        void DrawControls(Graphics g)
        {
            pop.Button(g,"Настройки",294,16,119,34,()=>ShowPage(Page.Settings));
            Txt(g,"Скорость переходов",23,66,280,34,17,Fg,true);
            Txt(g,cfg.Motion==0?"Мгновенно":MotionAllowed()?Durations[cfg.Motion]+" мс":"Отключено в ОС",282,66,174,34,13,Sub,false,2);
            for(int i=0;i<4;i++){
                int k=i;
                pop.Button(g,Speeds[i],20+112*i,110,104,41,()=>{
                    cfg.Motion=k;Mark();pop.Invalidate();
                },cfg.Motion==k);
            }
            Option(g,"Переключать разделы колёсиком",167,cfg.CycleWheel,()=>cfg.CycleWheel=!cfg.CycleWheel);
            Txt(g,"Наведи курсор на значки слева. Над плеером",25,204,440,23,14,Sub);
            Txt(g,"колёсико всегда регулирует громкость.",25,227,440,23,14,Sub);
            Rect(g,Tile,20,269,440,66,14);
            Txt(g,"Следующий раздел",35,275,250,27,14,Fg);
            Txt(g,"Ctrl + Tab",268,275,175,27,14,A,true,2);
            Txt(g,"Предыдущий раздел",35,302,250,27,14,Fg);
            Txt(g,"Ctrl + Shift + Tab",255,302,188,27,14,A,true,2);
            Txt(g,"Глобальные клавиши",24,351,330,31,16,Fg,true);
            Txt(g,cfg.Hotkeys?"Ctrl + Alt":"Выкл.",340,351,114,31,14,cfg.Hotkeys?A:Dim,true,2);
            string[] codes={"Пробел","V","M","N","K","F9","F8","J"};
            string[] names={"Панель","Буфер","Плеер","Заметки","Поиск","Режим стрима","Микрофон","Дела"};
            for(int i=0;i<8;i++){
                int x=22+224*(i%2),y=389+30*(i/2);
                Rect(g,Tile,x,y,69,26,8);
                Txt(g,codes[i],x,y,69,26,13,keys[i]?A:cfg.Hotkeys?Pink:Dim,true,1);
                Txt(g,names[i],x+80,y,136,26,14,keys[i]?Fg:cfg.Hotkeys?Pink:Dim);
            }
        }
    }
}
