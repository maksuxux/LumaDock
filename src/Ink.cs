using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Collections.Generic;

namespace LumaDock
{
    internal static class Ink
    {
        public static Color C(int rgb){return Color.FromArgb(unchecked((int)0xff000000)|rgb);}
        public static readonly Color Bg=C(0x15181f),Tile=C(0x20242d),Hover=C(0x2a303b),Edge=C(0x383e4a),Fg=C(0xf4f6fb),Sub=C(0xa6b0c1),Dim=C(0x8995a8),Dark=C(0x10151c),Pink=C(0xff9f9e),Blue=C(0x92c4ff),Gold=C(0xffcd86),Lilac=C(0xc3acff);
        public static readonly Color[] Tones={C(0x80f0c2),Blue,Lilac,Gold};
        public static Color A=Tones[0];
        static Dictionary<string,Font> fonts=new Dictionary<string,Font>();
        internal static bool Windows=Environment.OSVersion.Platform==PlatformID.Win32NT;
        public static Font FontOf(int size,bool bold=false)
        {
            string key=size+(bold?"b":"r");
            if(!fonts.ContainsKey(key))
            {
                string name=Windows?(bold?"Segoe UI Semibold":"Segoe UI"):"Inter";
                fonts.Add(key,new Font(name,size,(!Windows&&bold)?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel));
            }
            return fonts[key];
        }
        public static GraphicsPath Round(float x,float y,float w,float h,float r)
        {
            var p=new GraphicsPath();
            float d=Math.Min(Math.Min(w,h),r*2);
            if(d<=1){p.AddRectangle(new RectangleF(x,y,w,h));return p;}
            p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();return p;
        }
        public static void Rect(Graphics g,Color c,float x,float y,float w,float h,float r=0)
        {
            if(w<=0||h<=0)return;
            using(var b=new SolidBrush(c))using(var p=Round(x,y,w,h,r))g.FillPath(b,p);
        }
        public static void Outline(Graphics g,Color c,float x,float y,float w,float h,float r=0,float width=1)
        {
            using(var p=Round(x,y,w,h,r))using(var pen=new Pen(c,width))g.DrawPath(pen,p);
        }
        public static void Dot(Graphics g,Color c,float x,float y,float r)
        {using(var b=new SolidBrush(c))g.FillEllipse(b,x-r,y-r,2*r,2*r);}
        public static void L(Graphics g,Color c,float x,float y,float xx,float yy,float thick=1)
        {using(var p=new Pen(c,thick){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(p,x,y,xx,yy);}
        public static void Txt(Graphics g,string text,int x,int y,int w,int h,int size,Color c,bool bold=false,int align=0)
        {
            if(string.IsNullOrEmpty(text)||w<1)return;
            using(var f=new StringFormat(StringFormat.GenericTypographic))
            using(var b=new SolidBrush(c)){
                f.FormatFlags=StringFormatFlags.NoWrap;
                f.Trimming=StringTrimming.EllipsisCharacter;
                f.LineAlignment=StringAlignment.Center;
                f.Alignment=(StringAlignment)align;
                g.DrawString(text,FontOf(size,bold),b,new RectangleF(x,y,w,h),f);
            }
        }
        public static void Picture(Graphics g,Image image,float x,float y,float w,float h,float r)
        {
            if(image==null)return;
            var s=g.Save();
            using(var p=Round(x,y,w,h,r)){
                g.SetClip(p,CombineMode.Intersect);
                float factor=Math.Max(w/image.Width,h/image.Height);
                var dest=new RectangleF(x-(image.Width*factor-w)/2,y-(image.Height*factor-h)/2,image.Width*factor,image.Height*factor);
                g.DrawImage(image,dest);
            }
            g.Restore(s);
        }
        public static void Setup(Graphics g)
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        }
        // 24-unit glyph grid. The same paths are used at all zoom levels.
        public static void Glyph(Graphics g,string icon,float cx,float cy,float size,Color c)
        {
            var state=g.Save();
            g.TranslateTransform(cx-size/2,cy-size/2);g.ScaleTransform(size/24,size/24);
            using(var p=new Pen(c,size<18?2f:1.75f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round})
            using(var b=new SolidBrush(c)){
                Action<float,float,float,float> line=(x,y,u,v)=>g.DrawLine(p,x,y,u,v);
                Action<float,float,float,float,float> box=(x,y,w,h,r)=>Outline(g,c,x,y,w,h,r,p.Width);
                Action<float,float,float> dot=(x,y,r)=>Dot(g,c,x,y,r);
                Action<float,float,float> ring=(x,y,r)=>g.DrawEllipse(p,x-r,y-r,r*2,r*2);
                Action<int[]> path=a=>{var pts=new Point[a.Length/2];for(int i=0;i<pts.Length;i++)pts[i]=new Point(a[2*i],a[2*i+1]);g.DrawLines(p,pts);};
                switch(icon){
                    case "shield":path(new[]{12,2,21,6,20,14,17,19,12,22,7,19,4,14,3,6,12,2});path(new[]{8,12,11,15,16,9});break;
                    case "luma":
                        using(var q=new Pen(c,3.8f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
                            g.DrawLine(q,4.2f,15.7f,8.5f,5.7f);g.DrawLine(q,9.4f,19,15.6f,4.7f);g.DrawLine(q,16.3f,18.3f,19.8f,10.3f);
                        }break;
                    case "grip":for(int i=0;i<3;i++){dot(9,5+7*i,1.4f);dot(15,5+7*i,1.4f);}break;
                    case "clip":box(4.5f,4.7f,15,17,2.7f);Rect(g,Bg,8,2,8,5,2);box(8,2,8,5,2);line(9,12,15,12);line(9,16,13,16);break;
                    case "pin":path(new[]{15,3,21,9,18,10,14,15,14,19,5,10,9,10,14,6,15,3});line(9.5f,14.5f,3,21);break;
                    case "note":path(new[]{13,4,6,4,4,6,4,18,6,20,18,20,20,18,20,13});path(new[]{10,11,18,3,21,6,13,14,9,15,10,11});break;
                    case "chart":box(2,4,20,15,3);path(new[]{5,12,8,12,10,8,13,15,15,11,19,11});line(9,22,15,22);break;
                    case "timer":ring(12,13.4f,8.3f);line(10,2,14,2);line(12,10,12,14);line(12,14,15,16);line(18,7,20,5);break;
                    case "calendar":box(3,5,18,16,3);line(3,10,21,10);line(8,3,8,7);line(16,3,16,7);dot(8,15,1);dot(12,15,1);dot(16,15,1);break;
                    case "music":path(new[]{9,17,9,6,20,3,20,15});g.FillEllipse(b,2,15,7.8f,6);g.FillEllipse(b,13,12,7.8f,6);line(9,9,20,6);break;
                    case "play":g.FillPolygon(b,new[]{new PointF(6.7f,3.3f),new PointF(21,12),new PointF(6.7f,20.7f)});break;
                    case "pause":Rect(g,c,5.5f,4,4.6f,16,1.5f);Rect(g,c,13.9f,4,4.6f,16,1.5f);break;
                    case "prev":case "next":
                        if(icon=="prev"){g.TranslateTransform(24,0);g.ScaleTransform(-1,1);}
                        g.FillPolygon(b,new[]{new PointF(4.8f,4),new PointF(16.6f,12),new PointF(4.8f,20)});Rect(g,c,16.8f,4,2.8f,16,1.2f);break;
                    case "vol":case "mute":path(new[]{3,9,7,9,12,5,12,19,7,15,3,15,3,9});
                        if(icon=="vol"){g.DrawArc(p,7,6,11,12,-43,86);g.DrawArc(p,4,2,18,20,-42,84);}else{line(16,10,21,15);line(16,15,21,10);}break;
                    case "gear":
                        ring(12,12,3.2f);
                        PointF[] pts2=new PointF[32];
                        for(int i=0;i<32;i++){double a=i*Math.PI/16-Math.PI/32;double r=i%4<2?10:7.9;pts2[i]=new PointF(12+(float)(Math.Cos(a)*r),12+(float)(Math.Sin(a)*r));}g.DrawPolygon(p,pts2);break;
                    case "search":ring(10.5f,10.5f,7);line(16,16,21,21);break;
                    case "trash":line(4,6,20,6);line(10,3,14,3);path(new[]{6,7,7,21,17,21,18,7});line(10,10,10,17);line(14,10,14,17);break;
                    case "text":line(5,6,19,6);line(5,11,19,11);line(5,16,14,16);break;
                    case "image":box(3,3,18,18,3);dot(8,8,2);path(new[]{4,17,9,13,12,16,16,11,21,16});break;
                    case "files":box(8,8,13,13,2);path(new[]{5,15,3,15,3,3,15,3,15,5});break;
                    case "folder":path(new[]{3,19,3,5,10,5,12,8,21,8,21,19,3,19});line(3,11,21,11);break;
                    case "grid":for(int i=0;i<4;i++)box(3+(i%2)*11,3+(i/2)*11,7,7,1.5f);break;
                    case "calc":box(5,2,14,20,2);line(8,7,16,7);for(int i=0;i<6;i++)dot(9+(i%2)*6,11+(i/2)*3.5f,1);break;
                    case "screen":for(int i=0;i<4;i++){path(new[]{3,8,3,3,8,3});g.TranslateTransform(24,0);g.RotateTransform(90);}box(8,8,8,8,2);break;
                    case "download":line(12,3,12,15);path(new[]{6,10,12,16,18,10});path(new[]{3,16,3,21,21,21,21,16});break;
                    case "palette":
                        g.DrawArc(p,2,2,20,20,88,233);
                        path(new[]{20,6,22,10,21,14,18,15,14,15,13,17,15,20,14,22,12,22});
                        dot(7,9,1.5f);dot(12,6,1.5f);dot(17,9,1.5f);dot(6.5f,14,1.5f);break;
                    case "list":for(int i=0;i<3;i++){int y=5+i*7;line(3,y,5,y+2);line(5,y+2,8,y-2);line(12,y,21,y);}break;
                    case "tune":for(int i=0;i<3;i++){int y=5+i*7,j=i==1?16:8;line(2,y,j-3,y);line(j+3,y,22,y);ring(j,y,2.5f);}break;
                    case "micOff":path(new[]{9,5,11,3,14,3,15,5,15,11});path(new[]{9,11,9,13,11,15,13,15});g.DrawArc(p,5,5,14,14,55,125);line(12,19,12,22);line(3,3,21,21);break;
                    case "mic":box(9,3,6,12,3);g.DrawArc(p,5,5,14,14,0,180);line(12,19,12,22);break;
                    case "equal":for(int i=0;i<5;i++){int v=new[]{3,7,4,9,5}[i];line(4+i*4,12-v,4+i*4,12+v);}break;
                    case "power":g.DrawArc(p,3,3,18,18,-55,290);line(12,2,12,12);break;
                    case "hide":line(5,13,19,13);break;
                    case "plus":line(5,12,19,12);line(12,5,12,19);break;
                    case "minus":line(5,12,19,12);break;
                    case "x":line(6,6,18,18);line(6,18,18,6);break;
                    case "left":path(new[]{15,5,8,12,15,19});break;
                    case "right":path(new[]{9,5,16,12,9,19});break;
                    case "ok":path(new[]{4,12,10,18,20,6});break;
                    case "up":path(new[]{6,10,12,4,18,10});line(12,4,12,20);break;
                    case "down":path(new[]{6,14,12,20,18,14});line(12,4,12,20);break;
                    case "reset":g.DrawArc(p,4,4,16,16,-137,300);path(new[]{5,3,5,9,11,9});break;
                    case "dot":dot(12,12,4);break;
                }
            }
            g.Restore(state);
        }
    }
}
