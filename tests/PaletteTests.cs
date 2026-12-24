using System;
using System.Drawing;
using LumaDock;

internal static class PaletteTests
{
    static int checks;
    public static void Check(bool ok,string label)
    {
        if(!ok)throw new Exception("Palette: "+label);
        checks++;
    }

    [STAThread] static void Main()
    {
        var p=new PaletteSession();
        Check(p.Count==0&&p.Current.A==255,"initial state");
        Check(PaletteSession.Hex(Color.FromArgb(8,15,168))=="#080FA8","zero padding");
        Check(PaletteSession.Rgb(Color.FromArgb(8,15,168))=="rgb(8, 15, 168)","CSS RGB");
        Check(PaletteSession.FromPixel(uint.MaxValue).IsEmpty,"GDI error");
        Check(PaletteSession.Hex(PaletteSession.FromPixel(0x10AAEE))=="#EEAA10","BGR");
        p.Adjust(0,-1); p.Adjust(1,.5); p.Adjust(2,2);
        Check(PaletteSession.Hex(p.Current)=="#0080FF"&&p.Count==0,"channel sliders");
        p.Adjust(1,double.NaN);
        Check(p.Current.G==128,"invalid fraction");
        p.Choose(Color.Empty);
        Check(p.Count==0&&p.Current.G==128,"ignored failed pick");
        for(int i=1;i<=13;i++)p.Choose(Color.FromArgb(i,7,9));
        Check(p.Count==10&&p.Recent(0).R==13&&p.Recent(9).R==4,"history limit");
        p.Choose(Color.FromArgb(5,7,9));
        Check(p.Count==10&&p.Recent(0).R==5&&p.Recent(1).R==13,"deduplication");
        p.Clear();
        Check(p.Count==0&&p.Current.R==5,"history clear");
        double ratio;
        Check(PaletteSession.TextColor(Color.Black,out ratio)==Color.White&&ratio==21,"on black");
        Check(PaletteSession.TextColor(Color.White,out ratio)==Color.Black&&ratio==21,"on white");
        foreach(Color c in new[]{Color.Red,Color.Green,Color.Blue,Color.Cyan,Color.Yellow,
            Color.Magenta,Color.Black,Color.White,Color.FromArgb(139,76,254),Color.FromArgb(84,230,127)}){
            Check(PaletteSession.Hex(PaletteSession.Shade(c,0))=="#FFFFFF","white tint");
            Check(PaletteSession.Hex(PaletteSession.Shade(c,9))=="#000000","black shade");
            float previous=2;
            for(int i=0;i<10;i++){
                var swatch=PaletteSession.Shade(c,i);
                Check(swatch.GetBrightness()<previous,"darkening");
                previous=swatch.GetBrightness();
                PaletteSession.TextColor(swatch,out ratio);
                Check(ratio>4.5&&ratio<=21,"preview contrast");
            }
        }
#if PALETTE_UI
        LumaDock.Dock.PaletteSmoke();
#endif
        Console.WriteLine("Palette: {0} checks passed.",checks);
    }
}

#if PALETTE_UI
namespace LumaDock
{
    internal partial class Dock
    {
        // Run only under an isolated X server on Linux.
        internal static void PaletteSmoke()
        {
            if(Ink.Windows)throw new InvalidOperationException("Use an isolated X server.");
            using(var dock=new Dock()){
                dock.page=Page.Palette;
                Surface p=dock.pop;
                foreach(float scale in new[]{.7f,1f,1.3f,1.8f}){
                    p.SizeFor(480,490,22,scale);
                    using(var bm=new Bitmap(p.Width,p.Height))
                    using(var g=Graphics.FromImage(bm)){
                        g.Clear(Ink.Bg);
                        Ink.Setup(g);
                        g.ScaleTransform(scale,scale);
                        p.ClearHits();
                        dock.DrawPalette(g);
                        foreach(var h in p.Targets)
                            PaletteTests.Check(new Rectangle(0,0,480,490).Contains(h.Bounds),"target bounds");
                        var slide=p.At(new Point(230,193));
                        slide.Slide(.5);
                        PaletteTests.Check(dock.palette.Current.R==128,"slider input");
                        p.At(new Point(38,297)).Run();
                        PaletteTests.Check(dock.palette.Current.R==255,"swatch input");
                        p.At(new Point(200,340)).Run();
                        PaletteTests.Check(dock.paletteRecent&&dock.palette.Count>0,"history input");
                        p.At(new Point(70,344)).Run();
                        PaletteTests.Check(!dock.paletteRecent,"shade input");
                        PaletteTests.Check(p.At(new Point(230,448)).Run!=null,"eyedropper binding");
                        PaletteTests.Check(p.At(new Point(230,87)).Run!=null&&p.At(new Point(230,143)).Run!=null,"copy bindings");
                    }
                }
                dock.pop.Dispose();
            }
        }
    }
}
#endif
