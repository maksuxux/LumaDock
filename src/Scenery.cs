using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using static LumaDock.Ink;
namespace LumaDock
{
    internal static class Scenery
    {
        public static Bitmap Create(int w,int h)
        {
            var image=new Bitmap(w,h);
            using(var g=Graphics.FromImage(image)){
                Setup(g);g.ScaleTransform(w/400f,h/400f);
                using(var b=new LinearGradientBrush(new Point(0,0),new Point(0,400),C(0x182350),C(0x4c468a))){
                    b.InterpolationColors=new ColorBlend(5){Colors=new[]{C(0x101947),C(0x6763be),C(0xff978c),C(0xeb797c),C(0x362b56)},Positions=new[]{0f,.32f,.53f,.65f,1f}};
                    g.FillRectangle(b,0,0,400,400);
                }
                var rnd=new Random(412);
                for(int i=0;i<115;i++)Dot(g,Color.FromArgb(rnd.Next(50,235),Color.White),rnd.Next(400),rnd.Next(186),(float)rnd.NextDouble()*1.8f);
                for(int i=0;i<10;i++)Dot(g,Color.FromArgb(7,255,190,145),242,148,62+i*7);
                Dot(g,C(0xffebc3),242,148,59);
                for(int layer=0;layer<5;layer++){
                    var pts=new PointF[204];
                    float roll=0;
                    for(int i=0;i<=200;i++){
                        float x=i*2;
                        roll=roll*.87f+(float)(rnd.NextDouble()-.5)*7;
                        float y=190+layer*31+(float)(Math.Sin(x*.016+layer*1.6)*33+Math.Cos(x*.045+layer)*9)+roll;
                        pts[i]=new PointF(x,y);
                    }
                    pts[201]=new PointF(400,406);pts[202]=new PointF(0,406);pts[203]=pts[0];
                    var col=C(new[]{0xb66886,0x754f88,0x3d3672,0x232452,0x101833}[layer]);
                    using(var brush=new SolidBrush(col)){
                        g.FillPolygon(brush,pts);
                        if(layer>1)for(int i=0;i<200;i++){
                            float x=i*2,y=pts[i].Y+4,ht=7+rnd.Next(6*layer);
                            g.FillPolygon(brush,new[]{new PointF(x-ht*.22f,y),new PointF(x,y-ht),new PointF(x+ht*.22f,y)});
                        }
                    }
                }
                for(int i=0;i<7;i++){
                    int x=55+rnd.Next(102),y=72+rnd.Next(62),d=rnd.Next(3,8);
                    L(g,C(0x322957),x-d,y-d*.5f,x,y,1.8f);L(g,C(0x322957),x,y,x+d,y-d*.5f,1.8f);
                }
            }
            return image;
        }
    }
}
