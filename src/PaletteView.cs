using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static LumaDock.Ink;

namespace LumaDock
{
    internal partial class Dock
    {
        readonly PaletteSession palette = new PaletteSession();
        PalettePicker palettePicker;
        bool paletteRecent;
        static readonly int[] paintBox={0xff657b,0xff945c,0xffce58,0xb6ed69,0x6cebbf,0x51d5ed,0x60a4ff,0x927eff,0xca83ff,0xfb87ce};

        void SelectPaint(Color c)
        {
            if(cfg.Stream||page!=Page.Palette)return;
            palette.Choose(c);
            pop.Invalidate();
        }

        void PaintValue(Graphics g,int y,string caption,string value)
        {
            bool over=pop.Hot(164,y,294,46);
            Rect(g,over?Hover:Tile,164,y,294,46,12);
            Txt(g,caption,178,y,42,46,12,Sub,true);
            Txt(g,value,222,y,194,46,17,Fg,true);
            Glyph(g,"files",433,y+23,19,over?A:Sub);
            pop.Hit(164,y,294,46,"Скопировать "+caption,()=>{
                if(cfg.Stream||page!=Page.Palette)return;
                try{
                    Clipboard.SetText(value);
                    SelectPaint(palette.Current);
                    Notify(caption+" скопирован",1200);
                }catch{Notify("Буфер обмена занят");}
            });
        }

        void PaintChannel(Graphics g,int channel,int y,int value,Color label)
        {
            Color c=palette.Current;
            Txt(g,"RGB"[channel].ToString(),23,y-13,24,26,14,label,true,1);
            using(var path=Round(59,y-5,332,10,5))
            using(var brush=new LinearGradientBrush(new Point(59,y),new Point(391,y),
                  PaletteSession.SetChannel(c,channel,0),PaletteSession.SetChannel(c,channel,255)))
                g.FillPath(brush,path);
            float x=59+332*value/255f;
            Dot(g,Bg,x,y,10);
            Dot(g,Fg,x,y,8.5f);
            Dot(g,c,x,y,5.5f);
            Txt(g,value.ToString(),408,y-13,44,26,14,Fg,true,2);
            pop.Hit(59,y-14,332,28,null,null,null,f=>{
                if(cfg.Stream||page!=Page.Palette)return;
                palette.Adjust(channel,f);pop.Invalidate();
            });
        }

        void PaintChip(Graphics g,int i,int y,Color c)
        {
            int x=22+44*i;
            Rect(g,c.IsEmpty?Tile:c,x,y,40,35,10);
            if(c.IsEmpty)return;
            bool over=pop.Hot(x,y,40,35);
            if(over||c.ToArgb()==palette.Current.ToArgb())
                Outline(g,Fg,x-1,y-1,42,37,11,1.5f);
            if(c.ToArgb()==palette.Current.ToArgb()){
                double ignored;
                Glyph(g,"ok",x+20,y+17,19,PaletteSession.TextColor(c,out ignored));
            }
            pop.Hit(x,y,40,35,PaletteSession.Hex(c),()=>SelectPaint(c));
        }

        void DrawPalette(Graphics g)
        {
            pop.Button(g,"Система",293,16,121,34,()=>ShowPage(Page.System),false,"chart");
            if(cfg.Stream)return;
            Color c=palette.Current;
            double ratio;
            Color ink=PaletteSession.TextColor(c,out ratio);
            Rect(g,c,22,66,130,100,16);
            Txt(g,"Aa",22,73,130,55,37,ink,true,1);
            Txt(g,ratio.ToString("0.0",Ru)+" : 1",22,126,130,26,14,ink,true,1);
            pop.Hit(22,66,130,100,"Контраст с "+(ink==Color.Black?"чёрным":"белым")+" текстом • добавить в недавние",
                ()=>{SelectPaint(c);paletteRecent=true;});
            PaintValue(g,66,"HEX",PaletteSession.Hex(c));
            PaintValue(g,120,"RGB",PaletteSession.Rgb(c));
            PaintChannel(g,0,193,c.R,Pink);
            PaintChannel(g,1,224,c.G,Tones[0]);
            PaintChannel(g,2,255,c.B,Blue);
            for(int i=0;i<10;i++)PaintChip(g,i,281,C(paintBox[i]));

            for(int i=0;i<2;i++){
                bool recent=i==1,active=recent==paletteRecent;
                int x=recent?130:22,w=recent?143:100;
                if(active||pop.Hot(x,326,w,32))Rect(g,active?Color.FromArgb(25,A):Hover,x,326,w,32,10);
                Txt(g,recent?"Недавние  ·  "+palette.Count:"Оттенки",x,326,w,32,14,active?A:Sub,true,1);
                pop.Hit(x,326,w,32,null,()=>{paletteRecent=recent;pop.Invalidate();});
            }
            if(paletteRecent&&palette.Count>0)
                pop.Btn(g,"trash",394,342,32,18,Sub,"Очистить недавние цвета",()=>{palette.Clear();pop.Invalidate();});
            pop.Btn(g,"plus",439,342,34,21,A,"Добавить в недавние",()=>{SelectPaint(c);paletteRecent=true;});
            if(paletteRecent&&palette.Count==0)
                Txt(g,"Нажми «+», чтобы запомнить цвет до выхода.",23,369,434,35,14,Sub,false,1);
            else for(int i=0;i<10;i++)
                PaintChip(g,i,369,paletteRecent?(i<palette.Count?palette.Recent(i):Color.Empty):PaletteSession.Shade(c,i));
            Rect(g,pop.Hot(22,420,436,49)?ControlPaint.Light(A,.35f):A,22,420,436,49,14);
            DropperIcon(g,146,444,Dark);
            Txt(g,"Взять цвет с экрана",166,420,191,49,16,Dark,true,1);
            pop.Hit(22,420,436,49,"Пипетка • Esc отменяет выбор",StartPalettePick);
        }

        internal static void DropperIcon(Graphics g,int x,int y,Color color)
        {
            using(var p=new Pen(color,1.9f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round}){
                g.DrawLines(p,new[]{new Point(x-2,y-3),new Point(x-9,y+4),new Point(x-10,y+9),
                    new Point(x-5,y+8),new Point(x+2,y+1)});
                g.DrawLine(p,x-4,y-5,x+4,y+3);
                p.Width=5;
                g.DrawLine(p,x+2,y-3,x+7,y-8);
            }
        }

        void CancelPalettePick()
        {
            PalettePicker picker=palettePicker;
            palettePicker=null;
            if(picker!=null&&!picker.IsDisposed)picker.Close();
        }
        void StartPalettePick()
        {
            if(shutting||cfg.Stream||page!=Page.Palette||palettePicker!=null)return;
            if(!Windows){Notify("Пипетка доступна в Windows");return;}
            try{
                var picker=new PalettePicker(pop.Zoom);
                palettePicker=picker;
                picker.FormClosed+=delegate{
                    if(palettePicker!=picker)return;
                    palettePicker=null;
                    if(shutting||IsDisposed||page!=Page.Palette)return;
                    if(!picker.ResumePalette||cfg.Stream||!Visible){Dismiss();return;}
                    if(!picker.Result.IsEmpty)SelectPaint(picker.Result);
                    ShowPage(Page.Palette);
                    if(picker.Failed)Notify("Этот пиксель недоступен");
                };
                pop.Hide();
                picker.Show(this);
            }catch{
                CancelPalettePick();
                if(!shutting&&!cfg.Stream){ShowPage(Page.Palette);Notify("Пипетка недоступна");}
            }
        }
    }

    // Only the small instruction window is created. Mouse capture ends on
    // deactivation, capture loss or cancellation. No global input hook.
    internal sealed class PalettePicker : Form
    {
        readonly float zoom;
        bool active,pressed;
        public bool ResumePalette {get; private set;}
        public bool Failed {get; private set;}
        public Color Result {get; private set;}

        public PalettePicker(float scale)
        {
            zoom=scale;
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;
            ShowInTaskbar=false;
            BackColor=Bg;
            TopMost=true;
            KeyPreview=true;
            Cursor=Cursors.Cross;
            DoubleBuffered=true;
            ClientSize=new Size((int)Math.Ceiling(396*zoom),(int)Math.Ceiling(50*zoom));
            using(var shape=Round(0,0,ClientSize.Width,ClientSize.Height,15*zoom))Region=new Region(shape);
            PositionHint();
        }
        void PositionHint()
        {
            Point p=Cursor.Position;
            Rectangle work=Screen.FromPoint(p).WorkingArea;
            int x=work.Left+(work.Width-Width)/2;
            int y=work.Top+16;
            if(p.Y<y+Height+18)y=work.Bottom-Height-16;
            if(Left!=x||Top!=y)Location=new Point(x,y);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g=e.Graphics;
            Setup(g);g.ScaleTransform(zoom,zoom);
            LumaDock.Dock.DropperIcon(g,25,25,A);
            Txt(g,"Пипетка",46,0,84,50,16,Fg,true);
            Txt(g,"ЛКМ — выбрать",137,0,132,50,14,Sub);
            Txt(g,"Esc — отмена",277,0,111,50,14,A,true);
            Outline(g,Edge,1,1,394,48,14);
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if(IsDisposed||Disposing||!Visible)return;
            Activate();Focus();
            Capture=true;
            Cursor.Current=Cursors.Cross;
            active=true;
            if(!Capture||GetForegroundWindow()!=Handle)Finish(false);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if(!active)return;
            Cursor.Current=Cursors.Cross;
            PositionHint();
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(!active||!Capture||e.Button!=MouseButtons.Left||GetForegroundWindow()!=Handle)return;
            pressed=true;
            Result=Bounds.Contains(Cursor.Position)?Color.Empty:ReadPixel();
            Failed=Result.IsEmpty;
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if(!active)return;
            if(!pressed||e.Button!=MouseButtons.Left){Result=Color.Empty;Failed=false;}
            Finish(GetForegroundWindow()==Handle);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keys)
        {
            if(keys==Keys.Escape){Result=Color.Empty;Failed=false;Finish(true);return true;}
            return base.ProcessCmdKey(ref msg,keys);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if(e.KeyCode==Keys.Escape){
                e.SuppressKeyPress=true;Result=Color.Empty;Failed=false;Finish(true);return;
            }
            base.OnKeyDown(e);
        }
        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if(active)Finish(false);
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if(active&&!Capture)Finish(false);
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            active=false;
            if(Capture)Capture=false;
            Cursor.Current=Cursors.Default;
            base.OnFormClosing(e);
        }
        void Finish(bool resume)
        {
            if(!active)return;
            active=false;
            ResumePalette=resume;
            Close();
        }

        static Color ReadPixel()
        {
            try{
                // Keep WinForms at its original DPI. The DC and the position
                // use physical pixels, including negative monitor coordinates.
                IntPtr previous=SetThreadDpiAwarenessContext(new IntPtr(-4));
                if(previous==IntPtr.Zero)return Color.Empty;
                try{
                    Point p;
                    if(!GetPhysicalCursorPos(out p)||MonitorFromPoint(p,0)==IntPtr.Zero)return Color.Empty;
                    IntPtr dc=GetDC(IntPtr.Zero);
                    if(dc==IntPtr.Zero)return Color.Empty;
                    try{return PaletteSession.FromPixel(GetPixel(dc,p.X,p.Y));}
                    finally{ReleaseDC(IntPtr.Zero,dc);}
                }finally{SetThreadDpiAwarenessContext(previous);}
            }catch{return Color.Empty;}
        }
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")]static extern bool GetPhysicalCursorPos(out Point p);
        [DllImport("user32.dll")]static extern IntPtr MonitorFromPoint(Point p,uint flags);
        [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
        [DllImport("gdi32.dll")]static extern uint GetPixel(IntPtr dc,int x,int y);
    }
}
