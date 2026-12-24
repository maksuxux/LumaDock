using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace LumaDock
{
    // Opaque sRGB colours only. This object lives in the dock, never in Config.
    internal sealed class PaletteSession
    {
        public const int Limit = 10;
        public Color Current {get; private set;}
        readonly List<Color> saved = new List<Color>();
        public int Count {get{return saved.Count;}}
        public Color Recent(int i){return saved[i];}
        public void Clear(){saved.Clear();}
        public PaletteSession(){Current=Color.FromArgb(108,235,191);}

        public static string Hex(Color c)
        {
            return "#"+(c.ToArgb()&0xffffff).ToString("X6",CultureInfo.InvariantCulture);
        }
        public static string Rgb(Color c)
        {
            return String.Format(CultureInfo.InvariantCulture,"rgb({0}, {1}, {2})",c.R,c.G,c.B);
        }
        public static Color FromPixel(uint value)
        {
            // GDI COLORREF stores the red channel in the least significant byte.
            if(value>0xffffff)return Color.Empty;
            return Color.FromArgb((int)(value&255),(int)((value>>8)&255),(int)(value>>16));
        }
        public static Color SetChannel(Color c,int channel,int value)
        {
            value=Math.Max(0,Math.Min(255,value));
            return Color.FromArgb(channel==0?value:c.R,channel==1?value:c.G,channel==2?value:c.B);
        }
        public void Adjust(int channel,double fraction)
        {
            if(Double.IsNaN(fraction))return;
            int value=(int)Math.Round(Math.Min(1,Math.Max(0,fraction))*255);
            Current=SetChannel(Current,channel,value);
        }
        public void Choose(Color c)
        {
            if(c.IsEmpty)return;
            Current=Color.FromArgb(c.R,c.G,c.B);
            saved.RemoveAll(item=>item.ToArgb()==Current.ToArgb());
            saved.Insert(0,Current);
            if(saved.Count>Limit)saved.RemoveAt(Limit);
        }

        // Relative luminance in linear sRGB and the higher-contrast text colour.
        static double Linear(int channel)
        {
            double v=channel/255d;
            return v<=.04045?v/12.92:Math.Pow((v+.055)/1.055,2.4);
        }
        public static Color TextColor(Color c,out double ratio)
        {
            double l=.2126*Linear(c.R)+.7152*Linear(c.G)+.0722*Linear(c.B);
            double dark=(l+.05)/.05,light=1.05/(l+.05);
            ratio=Math.Max(dark,light);
            return dark>=light?Color.Black:Color.White;
        }
        // Keep hue and saturation, moving from paper white to ink black.
        public static Color Shade(Color c,int index)
        {
            double l=1-Math.Max(0,Math.Min(9,index))/9d;
            double h=c.GetHue()/60d;
            double chroma=(1-Math.Abs(2*l-1))*c.GetSaturation();
            double x=chroma*(1-Math.Abs(h%2-1)),m=l-chroma/2;
            double r=h<1||h>=5?chroma:h<2||h>=4?x:0;
            double g=h<1?x:h<3?chroma:h<4?x:0;
            double b=h<2?0:h<3?x:h<5?chroma:x;
            return Color.FromArgb((int)Math.Round((r+m)*255),(int)Math.Round((g+m)*255),(int)Math.Round((b+m)*255));
        }
    }
}
