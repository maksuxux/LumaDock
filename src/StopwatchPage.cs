using System;
using System.Drawing;
using System.Windows.Forms;
using static LumaDock.Ink;

namespace LumaDock
{
    internal partial class Dock
    {
        readonly LapWatch laps = new LapWatch();
        const int VisibleLaps = 6;
        int lapOffset;

        bool LapsRunning { get { return laps.Running; } }
        bool LapsActive { get { return laps.Active; } }

        void ToggleLaps()
        {
            laps.Toggle(Now);
            Redraw();
        }

        void RecordLap()
        {
            if (!laps.Mark(Now)) return;
            lapOffset = 0;
            Redraw();
        }

        void ResetLaps()
        {
            if (laps.Count > 0 && !Ask("Сбросить секундомер и удалить все отметки кругов?")) return;
            laps.Reset();
            lapOffset = 0;
            Redraw();
        }

        void ScrollLaps(int delta)
        {
            lapOffset = Math.Max(0, Math.Min(laps.Count - VisibleLaps, lapOffset + delta));
            pop.Invalidate();
        }

        void CopyLaps()
        {
            try
            {
                Clipboard.SetText(laps.Results(Now));
                Notify("Результаты скопированы", 1500);
            }
            catch (Exception) { Notify("Буфер обмена занят"); }
        }

        void DrawLaps(Graphics g)
        {
            long now = Now;
            pop.Button(g,"Таймер",310,16,104,34,()=>ShowPage(Page.Timer));
            string full = LapWatch.Format(laps.Elapsed(now));
            // Paint whole seconds in fixed-width cells to keep the clock still
            // when the selected system font has proportional digits.
            string seconds = full.Substring(0,full.Length-4);
            int digitWidth = seconds.Length <= 9 ? 29 : 23;
            int x = (480-(seconds.Length-2)*digitWidth-28-68)/2;
            foreach(char ch in seconds)
            {
                int w = ch == ':' ? 14 : digitWidth;
                Txt(g,ch.ToString(),x,61,w,60,digitWidth==29?45:36,Fg,true,1);
                x += w;
            }
            Txt(g,full.Substring(full.Length-4),x+2,74,68,42,28,LapsRunning?A:Sub,true);
            string state = !LapsActive ? "Пробел запускает секундомер" :
                (!LapsRunning ? "Пауза" : "Текущий круг") + "    " + LapWatch.Format(laps.CurrentSplit(now));
            Txt(g,state,20,119,440,28,14,LapsRunning?A:Sub,false,1);

            pop.Button(g,LapsRunning?"Пауза":LapsActive?"Продолжить":"Старт",
                       20,158,188,47,ToggleLaps,true,LapsRunning?"pause":"play");
            if (LapsRunning && laps.Count < LapWatch.Limit)
                pop.Button(g,"Круг",218,158,118,47,RecordLap);
            else
            {
                Rect(g,Color.FromArgb(140,Tile),218,158,118,47,12);
                Txt(g,laps.Count==LapWatch.Limit?"Лимит кругов":"Круг",218,158,118,47,14,Dim,true,1);
            }
            if (LapsActive) pop.Button(g,"Сброс",346,158,114,47,ResetLaps,false,"reset");
            else
            {
                Rect(g,Color.FromArgb(140,Tile),346,158,114,47,12);
                Txt(g,"Сброс",346,158,114,47,14,Dim,true,1);
            }

            Rect(g,Tile,20,221,440,244,15);
            if (laps.Count == 0)
            {
                Glyph(g,"timer",240,302,32,A);
                Txt(g,"Здесь появится время кругов",30,327,420,32,17,Fg,true,1);
                Txt(g,"Во время отсчёта нажми «Круг»",30,362,420,26,14,Sub,false,1);
            }
            else
            {
                Txt(g,"Круг",38,227,72,26,13,Sub,true);
                Txt(g,"Отрезок",110,227,147,26,13,Sub,true,2);
                Txt(g,"Всего",265,227,176,26,13,Sub,true,2);
                L(g,Edge,37,258,443,258);
                for (int j=0; j<VisibleLaps && j+lapOffset<laps.Count; ++j)
                {
                    int i = laps.Count-1-j-lapOffset, y = 261+j*33;
                    bool best = laps.Count>1 && i==laps.Fastest;
                    Txt(g,(i+1).ToString("00"),38,y,58,32,14,Sub,true);
                    if (best) Dot(g,A,90,y+16,3.5f);
                    Txt(g,LapWatch.Format(laps.Split(i)),104,y,153,32,15,best?A:Fg,true,2);
                    Txt(g,LapWatch.Format(laps.Total(i)),265,y,176,32,15,Fg,false,2);
                }
            }

            if (LapsActive)
                pop.Button(g,"Копировать",20,478,177,39,CopyLaps,false,"files");
            else
                Txt(g,"Секундомер продолжит отсчёт в других разделах",21,477,438,40,13,Dim,false,1);
            if (laps.Count > VisibleLaps)
            {
                int last = laps.Count-lapOffset;
                Txt(g,(last-VisibleLaps+1)+"–"+last+" / "+laps.Count,202,478,168,39,13,Sub,false,2);
                pop.Btn(g,"left",398,497,34,18,lapOffset>0?Fg:Dim,"Более новые круги",()=>ScrollLaps(-VisibleLaps));
                pop.Btn(g,"right",441,497,34,18,last>VisibleLaps?Fg:Dim,"Более ранние круги",()=>ScrollLaps(VisibleLaps));
            }
            else if (laps.Count>1)
            {
                Dot(g,A,282,497,3.5f);
                Txt(g,"Лучший отрезок",296,478,162,39,13,Sub);
            }
        }
    }
}
