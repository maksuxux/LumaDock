using System;
using System.Drawing;
using static LumaDock.Ink;
namespace LumaDock
{
    internal partial class Dock
    {
        MixerItem[] Sessions()
        {
#if PREVIEW
            if(demo)return new[]{
                new MixerItem{Name="Discord",Id="d",Volume=86},
                new MixerItem{Name="Firefox",Id="f",Volume=34},
                new MixerItem{Name="Minecraft",Id="m",Volume=48},
                new MixerItem{Name="OBS Studio",Id="o",Volume=75,Muted=true},
                new MixerItem{Name="Spotify",Id="s",Volume=62}
            };
#endif
            return mixer.Items;
        }
        void MoveSessions(int delta)
        {
            mixerOffset=Math.Max(0,Math.Min(Sessions().Length-5,mixerOffset+delta));
            pop.Invalidate();
        }
        void DrawMixer(Graphics g)
        {
            pop.Button(g,"Плеер",299,16,115,34,()=>ShowPage(Page.Music),false,"music");
            Rect(g,Color.FromArgb(23,A),20,68,440,75,15);
            pop.Btn(g,media.Muted?"mute":"vol",51,105,42,24,media.Muted?Pink:A,"Общий звук",media.ToggleMute);
            Txt(g,"Общая громкость",85,74,249,31,15,Fg,true);
            if(volume>=0){
                Txt(g,volume+" %",341,74,96,31,14,media.Muted?Pink:A,true,2);
                Slider(g,85,119,350,volume/100d,media.Muted?Dim:A,f=>media.SetVolume((int)Math.Round(f*100)));
            }else Txt(g,"Измени колёсиком над плеером",85,105,345,24,13,Sub);
            var rows=Sessions();
            mixerOffset=Math.Max(0,Math.Min(rows.Length-5,mixerOffset));
            if(rows.Length==0){
                Glyph(g,"equal",240,254,45,Dim);
                Txt(g,String.IsNullOrEmpty(mixer.Error)?"Нет активных приложений":mixer.Error,25,289,430,34,18,Fg,true,1);
                Txt(g,"Включи звук в приложении и подожди секунду.",23,326,434,28,14,Sub,false,1);
            }
            for(int j=0;j<5&&mixerOffset+j<rows.Length;j++){
                MixerItem row=rows[mixerOffset+j];int y=155+58*j;
                Rect(g,Tile,20,y,440,51,13);
                pop.Btn(g,row.Muted?"mute":"vol",49,y+25,40,20,row.Muted?Pink:Sub,row.Muted?"Включить звук":"Выключить звук",()=>mixer.ToggleMute(row.Id));
                Txt(g,row.Name,80,y+2,283,24,14,Fg,true);
                Txt(g,row.Volume+" %",365,y+2,72,24,13,row.Muted?Dim:Sub,false,2);
                Slider(g,82,y+36,354,row.Volume/100d,row.Muted?Dim:A,f=>mixer.SetVolume(row.Id,(int)Math.Round(f*100)));
            }
            pop.Button(g,"Микшер Windows",20,452,187,34,()=>Builtin(4));
            if(rows.Length>5){
                Txt(g,(mixerOffset+1)+"–"+(mixerOffset+5)+" / "+rows.Length,231,452,135,34,13,Sub,false,2);
                pop.Btn(g,"left",397,469,30,17,mixerOffset>0?Fg:Dim,"Предыдущие",()=>MoveSessions(-5));
                pop.Btn(g,"right",441,469,30,17,mixerOffset+5<rows.Length?Fg:Dim,"Далее",()=>MoveSessions(5));
            }else Txt(g,"Активные сеансы  ·  "+rows.Length,217,452,238,34,13,Dim,false,2);
        }
        void DrawGraphicsCard(Graphics g)
        {
            Rect(g,Tile,20,318,440,85,14);
            if(!gpu.Available&&!demo){
                Glyph(g,"chart",50,360,25,Dim);
                Txt(g,"Датчики NVIDIA",80,330,354,28,15,Fg,true);
                Txt(g,"Показатели пока недоступны",80,358,354,25,13,Sub);
                return;
            }
            string name=demo?"GeForce RTX 3070 Ti":gpu.Name.Replace("NVIDIA ","");
            int load=demo?57:gpu.Load,temp=demo?62:gpu.Temperature;
            double used=demo?4.7:gpu.UsedGB,total=demo?8:gpu.TotalGB;
            Txt(g,string.IsNullOrWhiteSpace(name)?"NVIDIA":name,35,327,326,25,15,Fg,true);
            Txt(g,temp<0?"—":temp+" °C",353,327,90,25,15,Gold,true,2);
            Txt(g,"GPU    "+Pct(load),35,353,146,23,13,Sub,true);
            Txt(g,used<0||total<=0?"VRAM    —":"VRAM    "+used.ToString("0.0",Ru)+" / "+total.ToString("0.#",Ru)+" ГБ",206,353,238,23,13,Sub,true,2);
            Rect(g,Edge,35,382,409,5,3);
            Rect(g,Gold,35,382,409*Math.Max(0,Math.Min(100,load))/100f,5,3);
        }
    }
}
