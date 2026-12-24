using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Drawing.Drawing2D;
using static LumaDock.Ink;

namespace LumaDock
{
    internal partial class Dock
    {
        #if PREVIEW
        bool demo;
#else
        static bool demo {get{return false;}}
#endif
        bool playing {get{return demo||media.Playing;}}
        bool hasTrack {get{return demo||media.HasSession;}}
        int volume {get{return demo?64:media.Volume;}}
        string title {get{return cfg.Stream?"Режим стрима":demo?"Afterglow":!string.IsNullOrWhiteSpace(media.Title)?media.Title:hasTrack?"Медиаплеер":"Музыка";}}
        string artist {get{return cfg.Stream?"Данные скрыты":demo?"Northern Lights":!string.IsNullOrWhiteSpace(media.Artist)?media.Artist:hasTrack?"Системный плеер":"Нет трека";}}
        DateTime LocalNow {get{return demo?new DateTime(2026,12,17,21,48,30):DateTime.Now;}}
        double progress {get{return demo?.394:media.Progress;}}
        void Volume(int delta){media.Adjust(delta);}
        void Nav(Graphics g,Page to,string icon,int cx,string tip)
        {
            bool active=to==page||(to==Page.Timer&&page==Page.Laps)||(to==Page.System&&page==Page.Palette);
            int y=36;
            if(active||Hot(cx-22,13,44,46))Rect(g,active?Color.FromArgb(30,A):Hover,cx-22,14,44,44,13);
            Glyph(g,icon,cx,y,25,active?A:C(0xd7dfea));
            if(to==Page.Clips&&clips.Enabled&&clips.Items.Count>0)Dot(g,A,cx+11,y-11,3.3f);
            long remaining=timer.Remaining(Now);
            if(to==Page.Timer&&timer.Running&&remaining>0){
                using(var p=new Pen(A,2))g.DrawArc(p,cx-17,y-17,34,34,-90,360f*remaining/(timer.Duration*1000f));
            }
            if(to==Page.Timer&&LapsRunning)Dot(g,A,cx-11,y-10,3);
            if(to==Page.Timer&&timer.Finished)Dot(g,Gold,cx+10,y-10,4);
            if(cfg.Stream&&PrivatePage(to))tip="Скрыто во время стрима";
            if(cfg.Stream&&to==Page.System)tip="Нагрузка на ПК";
            Hit(cx-23,12,46,48,tip,()=>Switch(to),to==Page.Timer?(Action)(()=>Switch(Page.Laps)):to==Page.System?(Action)(()=>Switch(Page.Palette)):to==Page.Note?(Action)OpenToday:null);
        }
        void PlayButton(Surface v,Graphics g,int cx,int cy,int d)
        {
            bool hover=v.Hot(cx-d/2,cy-d/2,d,d);
            Dot(g,hover?ControlPaint.Light(A,.35f):A,cx,cy,d/2f);
            Glyph(g,playing?"pause":"play",cx,cy,d*.55f,Dark);
            v.Hit(cx-d/2,cy-d/2,d,d,"Воспроизведение / пауза",media.PlayPause);
        }
        void DrawBar(Graphics g)
        {
            if(thin){Rect(g,A,28,3,48,4,2);return;}
            Glyph(g,"grip",14,36,17,Dim);
            Rect(g,Hot(26,12,48,48)?ControlPaint.Light(A,.3f):A,27,15,42,42,13);
            Glyph(g,cfg.Stream?"shield":"luma",48,36,28,Dark);
            Hit(26,12,48,48,cfg.Stream?"Режим стрима":"Поиск и быстрый запуск",()=>Switch(cfg.Stream?Page.Privacy:Page.Apps));
            L(g,Edge,86,19,86,53);
            Nav(g,Page.Clips,"clip",117,"Буфер обмена");
            Nav(g,Page.Timer,"timer",166,"Таймер • ПКМ открывает секундомер");
            Nav(g,Page.Note,"note",215,"Заметки • ПКМ открывает дела на сегодня");
            Nav(g,Page.System,"chart",264,"Нагрузка на ПК • ПКМ открывает палитру");
            L(g,Edge,294,19,294,53);
            bool playingHere=page==Page.Music||page==Page.Mixer;
            Rect(g,playingHere?Color.FromArgb(22,A):C(0x1e222b),307,9,306,54,16);
            if(Hot(309,10,166,52))Rect(g,Hover,309,10,166,52,15);
            if(!string.IsNullOrEmpty(notice))DrawNotice(g);
            else{
                Picture(g,cfg.Stream?cover:artwork??cover,314,16,40,40,10);
                if(playing)Glyph(g,"equal",335,36,20,Color.White);
                Txt(g,title,365,14,110,23,14,Fg,true);
                Txt(g,artist,365,36,110,19,12,Sub);
            }
            Hit(307,9,170,54,notice??"Открыть плеер",()=>Switch(Page.Music));
            Btn(g,"prev",495,36,35,20,Fg,"Предыдущий трек",media.Previous,true);
            PlayButton(this,g,539,36,40);
            Btn(g,"next",583,36,35,20,Fg,"Следующий трек",media.Next,true);
            Btn(g,media.Muted||volume==0?"mute":"vol",643,36,43,23,media.Muted?Pink:Sub,
                cfg.Stream?"Звук • колесо меняет громкость":"Звук • колесо меняет громкость • ПКМ открывает микшер",media.ToggleMute,false,()=>Switch(Page.Mixer));
            MicButton(g);
            L(g,Edge,718,19,718,53);
            if(Hot(727,9,70,54)||page==Page.Calendar||page==Page.Agenda)Rect(g,Hover,727,9,70,54,12);
            Txt(g,LocalNow.ToString("HH:mm"),726,11,72,27,18,Fg,true,1);
            Txt(g,timer.Running?timer.Display(Now):LocalNow.ToString("d MMM",Ru).TrimEnd(new[]{'.'}),725,37,74,20,12,timer.Running?A:Sub,false,1);
            Hit(726,9,72,54,cfg.Stream?"Календарь":"Календарь • ПКМ открывает дела на сегодня",()=>Switch(Page.Calendar),OpenToday);
            if(!cfg.Stream&&cfg.Agenda.Pending(Today)>0)Dot(g,Gold,793,47,3);
            DrawIndicator(g);
            Btn(g,"gear",820,36,40,23,page==Page.Settings||page==Page.Privacy||page==Page.ControlsPage?A:Sub,"Настройки • ПКМ открывает приватность",()=>Switch(Page.Settings),false,()=>Switch(Page.Privacy));
        }
        void DrawPage(Graphics g)
        {
            if(page==Page.None)return;
            var names=new[]{"","Быстрый запуск","Буфер обмена","Таймер","Заметки","Система","Музыка","Календарь","Настройки","Секундомер","Приватность","Микшер","Дела","Палитра","Управление"};
            var signs=new[]{"","grid","clip","timer","note","chart","music","calendar","gear","timer","shield","equal","list","palette","tune"};
            Glyph(g,signs[(int)page],34,33,23,A);
            Txt(g,names[(int)page],56,10,245,46,20,Fg,true);
            pop.Btn(g,"x",445,33,35,21,Sub,"Закрыть  ·  Esc",Dismiss);
            switch(page){
                case Page.Clips:DrawClips(g);break;
                case Page.Music:DrawMusic(g);break;
                case Page.Apps:DrawApps(g);break;
                case Page.Note:DrawNote(g);break;
                case Page.Timer:DrawTimer(g);break;
                case Page.System:DrawStats(g);break;
                case Page.Calendar:DrawCalendar(g);break;
                case Page.Settings:DrawSettings(g);break;
                case Page.Privacy:DrawPrivacy(g);break;
                case Page.Mixer:DrawMixer(g);break;
                case Page.Laps:DrawLaps(g);break;
                case Page.Agenda:DrawAgenda(g);break;
                case Page.Palette:DrawPalette(g);break;
                case Page.ControlsPage:DrawControls(g);break;
            }
        }
        // Keep transient feedback away from popup buttons and native editors.
        void DrawNotice(Graphics g)
        {
            Rect(g,Color.FromArgb(32,A),311,12,162,48,12);
            using(var f=new StringFormat(StringFormat.GenericTypographic))
            using(var b=new SolidBrush(Fg)){
                f.LineAlignment=StringAlignment.Center;
                f.Alignment=StringAlignment.Center;
                f.Trimming=StringTrimming.EllipsisWord;
                g.DrawString(notice,FontOf(notice.Length>27?12:13,true),b,new RectangleF(315,13,154,46),f);
            }
        }
        void DrawMusic(Graphics g)
        {
            if(!cfg.Stream)pop.Button(g,"Микшер",287,16,127,34,()=>ShowPage(Page.Mixer),false,"equal");
            Image coverImage=cfg.Stream?cover:artwork??cover;
            Picture(g,coverImage,22,68,436,177,19);
            using(var border=Round(22,68,436,177,19))
            using(var glass=new LinearGradientBrush(new Point(19,66),new Point(463,250),Color.FromArgb(160,Bg),Color.FromArgb(246,Bg)))
            {
                glass.WrapMode=WrapMode.TileFlipXY;
                g.FillPath(glass,border);
            }
            Outline(g,Color.FromArgb(46,Fg),22,68,436,177,19);
            Picture(g,coverImage,39,92,128,128,15);
            Color status=playing?A:Sub;
            Glyph(g,"equal",197,102,18,status);
            Txt(g,playing?"СЕЙЧАС ИГРАЕТ":hasTrack?"ПАУЗА":"МЕДИАКЛАВИШИ",214,89,224,26,12,status,true);
            Txt(g,title,187,120,255,36,23,Fg,true);
            Txt(g,artist,188,157,254,26,16,Color.FromArgb(207,217,231));
            if(progress>=0){
                Slider(g,189,207,244,progress,A,media.SeekGesture());
            }else Txt(g,hasTrack?"Позиция недоступна":"Запусти музыку или видео",188,193,253,27,13,Sub);
            pop.Btn(g,"prev",150,296,49,26,Fg,"Предыдущий трек",media.Previous,true);
            PlayButton(pop,g,240,296,60);
            pop.Btn(g,"next",330,296,49,26,Fg,"Следующий трек",media.Next,true);
            Rect(g,Tile,22,347,436,57,15);
            pop.Btn(g,media.Muted||volume==0?"mute":"vol",49,375,39,22,media.Muted?Pink:Fg,"Включить / выключить звук",media.ToggleMute);
            pop.Btn(g,"minus",91,375,31,17,Sub,"Тише",()=>Volume(-4));
            if(volume>=0){
                Slider(g,118,375,221,volume/100d,media.Muted?Dim:A,f=>media.SetVolume((int)Math.Round(f*100)));
                Txt(g,volume+" %",385,360,63,30,14,Sub,true,1);
            }else Txt(g,"Системная громкость",114,357,226,36,14,Sub,false,1);
            pop.Btn(g,"plus",365,375,31,17,Sub,"Громче",()=>Volume(4));
            DrawMicCard(g);
        }
        void Slider(Graphics g,int x,int y,int w,double f,Color color,Action<double> set)
        {
            int fill=(int)Math.Round(Math.Min(1,Math.Max(0,f))*w);
            Rect(g,Edge,x,y-3,w,6,3);Rect(g,color,x,y-3,fill,6,3);
            if(set!=null||demo){
                Dot(g,Fg,x+fill,y,pop.Hot(x,y-14,w,28)?8:6);
                if(set!=null)pop.Hit(x,y-14,w,28,null,null,null,set);
            }
        }
        void ScrollPage(int delta,Point pos)
        {
            int dir=-Math.Sign(delta);
            if(page==Page.Clips&&!confirmClear&&detail==null)ScrollClips(dir);
            if(page==Page.Music)Volume(-4*dir);
            if(page==Page.Laps)ScrollLaps(dir);
            if(page==Page.Mixer)MoveSessions(dir);
            if(page==Page.Apps){
                if(query.Text.Trim().Length==0)MoveApps(dir);else PageResults(dir);
            }
            if(page==Page.Calendar)ChangeMonth(dir);
            if(page==Page.Agenda)ScrollAgenda(dir);
        }
        void ChangeMonth(int offset)
        {
            int month=(calendar.Year-1000)*12+calendar.Month-1+offset;
            if(month>=0&&month<9000*12)Crossfade(()=>calendar=calendar.AddMonths(offset));
            pop.Invalidate();
        }
        void DrawCalendar(Graphics g)
        {
            pop.Button(g,"Сегодня",315,17,97,32,()=>Crossfade(()=>calendar=new DateTime(Today.Year,Today.Month,1)));
            Txt(g,Ru.TextInfo.ToTitleCase(calendar.ToString("MMMM yyyy",Ru)),24,64,300,42,23,Fg,true);
            pop.Btn(g,"left",392,85,34,20,Sub,"Предыдущий месяц",()=>ChangeMonth(-1));
            pop.Btn(g,"right",438,85,34,20,Sub,"Следующий месяц",()=>ChangeMonth(1));
            for(int i=0;i<7;i++)Txt(g,new[]{"Пн","Вт","Ср","Чт","Пт","Сб","Вс"}[i],23+i*62,115,62,32,13,i<5?Dim:Lilac,true,1);
            int first=((int)calendar.DayOfWeek+6)%7;
            for(int i=0;i<42;i++){
                long ticks=calendar.Ticks+TimeSpan.TicksPerDay*(i-first);
                if(ticks<AgendaBook.First.Ticks||ticks>DateTime.MaxValue.Ticks)continue;
                var d=new DateTime(ticks);
                int x=23+i%7*62,y=153+i/7*44;
                if(!cfg.Stream&&pop.Hot(x,y,62,44))Rect(g,Hover,x+10,y+1,42,42,14);
                if(d==Today)Dot(g,A,x+31,y+22,19);
                if(!cfg.Stream){
                    if(cfg.Agenda.Pending(d)>0)Dot(g,d==Today?Dark:Gold,x+31,y+36,2.4f);
                    pop.Hit(x,y,62,44,"Дела на "+d.ToString("d MMMM",Ru),()=>{agendaDay=d;ShowPage(Page.Agenda);});
                }
                Txt(g,d.Day.ToString(),x,y,62,44,16,d==Today?Dark:d.Month==calendar.Month?(i%7>=5?Lilac:Fg):C(0x5d6370),d==Today,1);
            }
            if(cfg.Stream)Txt(g,"Список дел скрыт во время стрима",24,439,432,60,14,Sub,false,1);
            else{
                int count=cfg.Agenda.Pending(Today);
                Rect(g,pop.Hot(20,436,440,67)?Hover:Tile,20,436,440,67,16);
                Glyph(g,"list",51,469,24,A);
                Txt(g,"Дела на сегодня",78,444,270,26,16,Fg,true);
                Txt(g,count==0?"Выбери день в календаре":"Осталось выполнить   "+count,78,469,312,24,13,Sub);
                Glyph(g,"right",430,469,18,Sub);
                pop.Hit(20,436,440,67,keys[7]?"Ctrl + Alt + J":"Открыть дела на сегодня",OpenToday);
            }
        }
        void OpenToday(){if(!cfg.Stream)agendaDay=Today;ShowPage(Page.Agenda);}
        static string Pct(int v){return v<0?"—":v+" %";}
        static string Rate(double v)
        {return v<0?"—":v>=1048576?(v/1048576).ToString("0.0",Ru)+" МБ/с":(v/1024).ToString("0",Ru)+" КБ/с";}
        void DrawStats(Graphics g)
        {
            if(!cfg.Stream)pop.Button(g,"Палитра",287,16,127,34,()=>ShowPage(Page.Palette),false,"palette");
            int cpu=demo?28:stats.Cpu, ram=demo?47:stats.Ram, disk=demo?59:stats.Disk;
            int[] used={cpu,ram,disk};
            var labels=new[]{"Процессор","Память","Диск "+(demo?"C:":stats.Drive)};
            var data=new[]{"Загрузка ЦП",demo?"11,3 из 24 ГБ":stats.TotalGB<0?"Нет данных":stats.UsedGB.ToString("0.0",Ru)+" из "+stats.TotalGB.ToString("0",Ru)+" ГБ",demo?"Своб. 196 ГБ":stats.FreeDiskGB<0?"Нет данных":"Своб. "+stats.FreeDiskGB.ToString("0",Ru)+" ГБ"};
            for(int i=0;i<3;i++){
                int x=20+150*i;
                Rect(g,Tile,x,69,140,126,15);
                Txt(g,labels[i],x+13,81,116,22,14,Sub,true);
                Txt(g,Pct(used[i]),x+13,103,116,42,26,Fg,true);
                Rect(g,Edge,x+14,150,112,5,2.5f);Rect(g,Tones[i],x+14,150,112*Math.Max(0,used[i])/100f,5,2.5f);
                Txt(g,data[i],x+13,161,116,23,12,Sub);
            }
            Rect(g,Tile,20,206,440,110,15);
            Txt(g,"Загрузка процессора",34,214,220,22,13,Sub,true);
            Txt(g,"обновление 2 с",255,214,191,22,12,Dim,false,2);
            for(int i=0;i<54;i++){
                int index=readings.Count-54+i;
                int v=demo?(int)(28+17*Math.Sin(i*.73)+9*Math.Cos(i*.3)+5*Math.Sin(i*2.7)):index>=0?readings[index]:-1;
                float ht=Math.Max(3,v*.60f);
                Rect(g,v>=0?A:Edge,35+i*7.65f,300-ht,4.7f,ht,2.4f);
            }
            DrawGraphicsCard(g);
            Glyph(g,"down",32,431,18,A);Txt(g,Rate(demo?12840000:stats.Down),47,415,158,32,15,Fg,true);
            Glyph(g,"up",244,431,18,Blue);Txt(g,Rate(demo?415500:stats.Up),260,415,188,32,15,Fg,true);
            var t=demo?TimeSpan.FromHours(4.2):stats.Uptime;
            Txt(g,"В работе  "+(int)t.TotalHours+" ч "+t.Minutes+" мин",23,461,208,37,13,Sub);
            pop.Button(g,"Диспетчер задач",234,460,225,39,()=>Builtin(5),false,"chart");
        }
    }
}
