using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using static LumaDock.Ink;

namespace LumaDock
{
    internal class Surface:Form
    {
        internal class Target
        {
            public Rectangle Bounds;
            public string Tip;
            public Action Run, Right;
            public Action<double> Slide;
        }
        internal readonly List<Target> Targets=new List<Target>();
        internal Action<Graphics> Painter;
        internal Action<Graphics> PaintMotion;
        internal Action BeforePointer;
        internal Func<Point,bool> AcceptPress;
        internal Func<Keys,bool> Command;
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        {
            if(Command!=null&&Command(keyData))return true;
            return base.ProcessCmdKey(ref msg,keyData);
        }
        internal Action<int,Point> Scrolled;
        public float Zoom=1;
        public int W,H;
        protected int radius;
        Point mouse=new Point(-1,-1);
        Target pressing;
        readonly ToolTip hint=new ToolTip(){ShowAlways=true,InitialDelay=380,ReshowDelay=160,AutoPopDelay=4200};
        string shownTip=null;
        internal bool IsBar;
        protected override bool ShowWithoutActivation {get{return IsBar;}}
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle|=0x80;return p;}
        }
        public Surface()
        {
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;
            AutoScaleMode=AutoScaleMode.None;
            BackColor=Bg;
            KeyPreview=true;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        }
        public int Px(int units){return (int)Math.Round(units*Zoom);}
        public void SizeFor(int w,int h,int r,float scale)
        {
            if(W==w&&H==h&&Zoom==scale&&radius==r)return;
            ClearHits();W=w;H=h;Zoom=scale;radius=r;
            ClientSize=new Size(Px(W),Px(H));
            using(var shape=Round(0,0,ClientSize.Width,ClientSize.Height,r*Zoom))
                Region=new Region(shape);
            Invalidate();
        }
        internal Point Local(Point p){return new Point((int)(p.X/Zoom),(int)(p.Y/Zoom));}
        public bool Hot(int x,int y,int w,int h){return new Rectangle(x,y,w,h).Contains(mouse);}
        public void Hit(int x,int y,int w,int h,string tip,Action run,Action right=null,Action<double> slide=null)
        { Targets.Add(new Target{Bounds=new Rectangle(x,y,w,h),Tip=tip,Run=run,Right=right,Slide=slide}); }
        internal Target At(Point p){return Targets.FindLast(t=>t.Bounds.Contains(p));}
        public void Btn(Graphics g,string icon,int cx,int cy,int d,int ic,Color color,string tip,Action run,bool circle=false,Action right=null)
        {
            int x=cx-d/2,y=cy-d/2;
            if(Hot(x,y,d,d))Rect(g,Hover,x,y,d,d,circle?d/2:9);
            Glyph(g,icon,cx,cy,ic,color);
            Hit(x,y,d,d,tip,run,right);
        }
        public void Button(Graphics g,string label,int x,int y,int w,int h,Action run,bool bright=false,string icon=null)
        {
            bool over=Hot(x,y,w,h);
            var col=bright?Dark:Fg;
            Rect(g,bright?(over?ControlPaint.Light(A,.35f):A):(over?Hover:Tile),x,y,w,h,12);
            if(icon!=null)Glyph(g,icon,x+22,y+h/2,19,col);
            Txt(g,label,x+(icon==null?0:24),y,w-(icon==null?0:24),h,14,col,true,1);
            Hit(x,y,w,h,null,run);
        }
        protected override void OnPaintBackground(PaintEventArgs e){}
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g=e.Graphics;
            if(PaintMotion!=null)PaintMotion(g);
            else PaintScene(g);
            var state=g.Save();
            Setup(g);g.ScaleTransform(Zoom,Zoom);
            Outline(g,Edge,.65f,.65f,W-1.3f,H-1.3f,radius-.6f,1.3f);
            g.Restore(state);
            base.OnPaint(e);
        }
        internal void PaintScene(Graphics g)
        {
            var state=g.Save();
            g.Clear(Bg);Setup(g);g.ScaleTransform(Zoom,Zoom);
            Targets.Clear();
            if(Painter!=null)Painter(g);
            g.Restore(state);
        }
        static double Fraction(Target target,Point at)
        {return Math.Max(0,Math.Min(1,(at.X-target.Bounds.X)/(double)target.Bounds.Width));}
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point p=Local(e.Location);
            if(p==mouse)return;
            Target before=At(mouse);mouse=p;Target now=At(mouse);
            if(pressing!=null && pressing.Slide!=null && e.Button==MouseButtons.Left)
                pressing.Slide(Fraction(pressing,p));
            Cursor=now==null?Cursors.Default:Cursors.Hand;
            string tip=now==null?null:now.Tip;
            if(shownTip!=tip){shownTip=tip;hint.SetToolTip(this,tip??"");}
            if(before!=now)Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e)
        {mouse=new Point(-1,-1);shownTip=null;hint.Hide(this);Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e)
        {
            bool safe=AcceptPress==null||AcceptPress(e.Location);
            if(BeforePointer!=null)BeforePointer();
            base.OnMouseDown(e);
            pressing=safe?At(Local(e.Location)):null;hint.Hide(this);
            if(pressing!=null&&pressing.Slide!=null&&e.Button==MouseButtons.Left)
                pressing.Slide(Fraction(pressing,Local(e.Location)));
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            var hit=pressing;pressing=null;
            if(hit==null||!hit.Bounds.Contains(Local(e.Location)))return;
            Action run=e.Button==MouseButtons.Right?hit.Right:e.Button==MouseButtons.Left?hit.Run:null;
            if(run!=null)run();
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {if(BeforePointer!=null)BeforePointer();if(Scrolled!=null)Scrolled(e.Delta,Local(e.Location));base.OnMouseWheel(e);}
        internal void ClearHits()
        {
            mouse=new Point(-1,-1);pressing=null;Targets.Clear();shownTip=null;
            if(IsHandleCreated&&!IsDisposed&&!Disposing){if(Capture)Capture=false;hint.Hide(this);hint.SetToolTip(this,"");}
        }
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if(!Visible){mouse=new Point(-1,-1);pressing=null;Targets.Clear();shownTip=null;}
        }
        protected override void Dispose(bool disposing)
        {if(disposing&&hint!=null)hint.Dispose();base.Dispose(disposing);}
    }
}
