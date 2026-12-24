using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Media;
using System.Windows.Forms;
using static LumaDock.Ink;

namespace LumaDock
{
    internal partial class Dock
    {
        readonly FocusCycle focus = new FocusCycle();

        void TickTimer(long now)
        {
            TimerSignal signal = focus.Update(now);
            if (signal != TimerSignal.None) AnnounceTimer(signal);
        }

        void AnnounceTimer(TimerSignal signal)
        {
            string brief, message;
            switch (signal)
            {
                case TimerSignal.Work:
                    brief = "Фокус " + focus.Round + "/4";
                    message = "Начался рабочий интервал " + focus.Round + " из 4.";
                    break;
                case TimerSignal.Rest:
                    brief = "Перерыв";
                    message = "Пора отдохнуть. До следующего интервала " + timer.Display(Now) + ".";
                    break;
                case TimerSignal.CycleDone:
                    brief = "Фокус готов";
                    message = "Пройдено 4 интервала. Всего 100 минут работы.";
                    break;
                case TimerSignal.OrdinaryDone:
                    brief = "Время вышло";
                    message = "Таймер завершён. Время сделать перерыв.";
                    break;
                default: return;
            }
            if (Windows)
            {
                try { SystemSounds.Asterisk.Play(); } catch { }
                Balloon(Page.Timer,7000,message,ToolTipIcon.Info);
            }
            if (page == Page.None) Notify(brief, 6500);
            else Redraw();
        }

        void ToggleTimer()
        {
            TimerSignal signal = focus.Toggle(Now);
            if (signal != TimerSignal.None) AnnounceTimer(signal);
            else Redraw();
        }

        void Preset(int minutes)
        {
            if (focus.Enabled) return;
            int seconds = Math.Max(1, Math.Min(180, minutes)) * 60;
            if (timer.Running && !Ask("Остановить отсчёт и установить " + (seconds / 60) + " мин?")) return;
            timer.Set(seconds);
            Redraw();
        }

        void ChooseFocus()
        {
            if (focus.Enabled) return;
            if (timer.Running)
            {
                if (!Ask("Поставить обычный таймер на паузу и перейти в режим фокусировки?")) return;
                if (timer.Running) ToggleTimer();
            }
            Crossfade(()=>{ if (focus.Enter()) pop.ClearHits(); });
        }

        void LeaveFocus()
        {
            if (!focus.Enabled) return;
            if (focus.Started && !timer.Finished && !Ask("Завершить цикл фокусировки и вернуться к обычному таймеру?")) return;
            Crossfade(()=>{focus.Leave();pop.ClearHits();});
        }

        void DrawTimer(Graphics g)
        {
            pop.Button(g,"Секундомер",275,16,139,34,()=>ShowPage(Page.Laps),LapsRunning);
            long now = Now;
            double f = timer.Remaining(now) / (timer.Duration * 1000d);
            bool paused = !timer.Running && !timer.Finished && (focus.Enabled ? focus.Started : f < 1);
            Color tone = timer.Finished ? Gold : focus.Resting ? Blue : A;
            using (var track = new Pen(Tile,10)) g.DrawEllipse(track,142,72,196,196);
            if (f > 0)
                using (var p = new Pen(tone,10){StartCap=LineCap.Round,EndCap=LineCap.Round})
                    g.DrawArc(p,142,72,196,196,-90,(float)(360*f));
            Txt(g,timer.Display(now),148,121,184,68,timer.Duration >= 6000 ? 37 : 42,Fg,true,1);
            if (focus.Enabled) DrawFocus(g,tone,paused,f);
            else DrawOrdinary(g,paused);

            string text = timer.Finished ? "Ещё раз" : timer.Running ? "Пауза" :
                          paused ? "Продолжить" : focus.Enabled ? "Начать фокус" : "Запустить";
            pop.Button(g,text,22,359,280,56,ToggleTimer,true,timer.Running?"pause":"play");
            if (focus.Enabled)
                pop.Button(g,focus.Started && !timer.Finished ? "Отмена" : "К таймеру",314,359,144,56,LeaveFocus,false,"left");
            else
                pop.Button(g,"Сброс",314,359,144,56,()=>{timer.Reset();Redraw();},false,"reset");
        }

        void DrawOrdinary(Graphics g, bool paused)
        {
            Txt(g,timer.Finished?"Готово":timer.Running?"Осталось":paused?"На паузе":"Минуты и секунды",149,184,182,28,13,Sub,false,1);
            pop.Btn(g,"minus",70,170,46,25,Sub,"На минуту меньше",()=>Preset(timer.Duration/60-1),true);
            pop.Btn(g,"plus",410,170,46,25,Sub,"На минуту больше",()=>Preset(timer.Duration/60+1),true);
            int i = 0;
            foreach (int mins in new[]{5,15,25,45,60})
            {
                int v = mins;
                pop.Button(g,mins+" мин",22+89*i++,299,80,40,()=>Preset(v),timer.Duration==mins*60);
            }
            Rect(g,pop.Hot(22,431,436,74)?Hover:Tile,22,431,436,74,15);
            Rect(g,Color.FromArgb(26,A),35,447,42,42,13);
            Glyph(g,"timer",56,468,24,A);
            Txt(g,"Фокус 25 / 5",91,440,317,27,17,Fg,true);
            Txt(g,"4 раза по 25 мин с перерывами по 5 мин",91,467,331,25,13,Sub);
            Glyph(g,"right",433,468,18,Sub);
            pop.Hit(22,431,436,74,"Открыть интервальный таймер",ChooseFocus);
        }

        void DrawFocus(Graphics g, Color tone, bool paused, double fraction)
        {
            string phase = timer.Finished ? "ГОТОВО" : focus.Resting ? "ПЕРЕРЫВ" : "ФОКУС";
            string counter = focus.Resting ? "Перерыв " + focus.Round + " из 3" : "Интервал " + focus.Round + " из 4";
            Txt(g,phase,164,97,152,26,13,tone,true,1);
            Txt(g,timer.Finished?"100 минут работы":paused?"На паузе":counter,152,185,176,26,14,Sub,false,1);

            Txt(g,"Рабочие интервалы",23,286,300,28,14,Fg,true);
            Txt(g,focus.Completed+" из 4",326,286,130,28,14,Sub,true,2);
            for (int i=0; i<FocusCycle.Rounds; i++)
            {
                int x = 22 + i*111;
                bool active = i == focus.Completed && !focus.Resting;
                Rect(g,active?Color.FromArgb(65,A):Edge,x,323,103,7,3.5f);
                if (i < focus.Completed) Rect(g,A,x,323,103,7,3.5f);
                else if (active) Rect(g,A,x,323,Math.Max(7,(float)((1-fraction)*103)),7,3.5f);
            }

            string detail = timer.Finished ? "Цикл завершён. Отдохни перед новым." :
                            !focus.Started ? "Работа и отдых чередуются автоматически." :
                            focus.Resting ? "Затем начнётся интервал " + (focus.Round+1) + " из 4." :
                            focus.Round == FocusCycle.Rounds ? "Последний интервал завершит цикл." :
                            "Затем начнётся пятиминутный перерыв.";
            Rect(g,Tile,22,431,436,74,15);
            Glyph(g,timer.Finished?"ok":"timer",51,468,24,tone);
            Txt(g,"25 мин работы   ·   5 мин отдыха",80,440,360,27,15,Fg,true);
            Txt(g,detail,80,467,370,26,13,Sub);
        }
    }
}
