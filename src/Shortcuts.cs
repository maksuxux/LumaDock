using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.Diagnostics;
using System.Collections.Generic;
using static LumaDock.Ink;
namespace LumaDock
{
    internal partial class Dock
    {
        bool Ask(string text)
        {
            modal=true;
            try{return MessageBox.Show(pop,text,"Luma Dock",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;}
            finally{modal=false;pop.Activate();}
        }
        void Launch(string path,string args="")
        {
            if(!Windows)return;
            try{
                var pi=new ProcessStartInfo(path,args){UseShellExecute=true};
                if(path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&File.Exists(path))pi.WorkingDirectory=Path.GetDirectoryName(path);
                using(var p=Process.Start(pi)){}
                Dismiss();
            }catch{Notify("Не удалось открыть. Проверь путь и доступ");}
        }
        void Builtin(int i)
        {
            string sys=Environment.SystemDirectory,explorer=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
            switch(i){
                case 0:Launch(explorer);break;
                case 1:Launch(explorer,"shell:Downloads");break;
                case 2:Launch(Path.Combine(sys,"calc.exe"));break;
                case 3:Dismiss();Launch("ms-screenclip:");break;
                case 4:Launch("ms-settings:apps-volume");break;
                case 5:Launch(Path.Combine(sys,"Taskmgr.exe"));break;
                case 6:Launch(Path.Combine(sys,"notepad.exe"));break;
                case 7:Launch("ms-settings:");break;
            }
        }
        void AcceptDrag(object sender,DragEventArgs e)
        {
            if(!cfg.Stream&&e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=(e.AllowedEffect&DragDropEffects.Link)!=0?DragDropEffects.Link:e.AllowedEffect&DragDropEffects.Copy;
        }
        void DropFiles(object sender,DragEventArgs e)
        {
            if(cfg.Stream||!e.Data.GetDataPresent(DataFormats.FileDrop))return;
            var files=e.Data.GetData(DataFormats.FileDrop) as string[];
            if(files==null||files.Length==0)return;
            ShowPage(Page.Apps);AddLinks(files);
        }
        void AddLinks(string[] files)
        {
            if(cfg.Stream)return;
            int added=0;
            foreach(string path in files){
                if(cfg.Paths.Count>=24)break;
                if(!Config.ValidTarget(path)||cfg.Paths.Contains(path,StringComparer.OrdinalIgnoreCase))continue;
                string ext=Path.GetExtension(path).ToLowerInvariant();
                if(!Directory.Exists(path)&&!((ext==".exe"||ext==".lnk")&&File.Exists(path)))continue;
                cfg.Paths.Add(path);added++;
            }
            if(added>0){appOffset=((cfg.Paths.Count-1)/6)*6;editApps=false;Mark();pop.Invalidate();}
            else Notify(cfg.Paths.Count>=24?"Уже добавлено 24 ярлыка":"Добавь новую папку, файл .exe или .lnk");
        }
        void ChooseLink()
        {
            modal=true;
            try{
                using(var f=new OpenFileDialog{Title="Добавить ярлыки",Filter="Программы и ярлыки|*.exe;*.lnk",Multiselect=true,DereferenceLinks=false,RestoreDirectory=true}){
                    if(f.ShowDialog(pop)==DialogResult.OK)AddLinks(f.FileNames);
                }
            }catch{Notify("Перетащи ярлык прямо на панель");}
            finally{modal=false;pop.Activate();}
        }
        void MoveApps(int dir)
        {
            appOffset=Math.Max(0,Math.Min(Math.Max(0,(cfg.Paths.Count-1)/6)*6,appOffset+dir*6));pop.Invalidate();
        }
        void RemoveLink(string path)
        {
            cfg.Paths.Remove(path);requested.Remove(path);Mark();
            if(icons.ContainsKey(path)){icons[path].Dispose();icons.Remove(path);}
            if(cfg.Paths.Count==0)editApps=false;
            MoveApps(0);
        }
        readonly HashSet<string> requested=new HashSet<string>();
        void LoadIcon(string path)
        {
            if(!Windows||!requested.Add(path))return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate{
                Icon ico=null;
                try{
                    if(File.Exists(path))ico=Icon.ExtractAssociatedIcon(path);
                    if(ico==null)return;
                    BeginInvoke((Action)delegate{
                        if(!shutting&&cfg.Paths.Contains(path)&&!icons.ContainsKey(path)){
                            icons[path]=ico;if(page==Page.Apps)pop.Invalidate();
                        }else ico.Dispose();
                    });
                }catch{if(ico!=null)ico.Dispose();}
            });
        }
        void DrawApps(Graphics g)
        {
            if(SearchUI(g))return;
            if(keys[4])Txt(g,"Ctrl + Alt + K",285,17,125,33,13,Dim,false,2);
            string[] labels={"Проводник","Загрузки","Калькулятор","Снимок","Микшер","Процессы","Блокнот","Параметры"};
            string[] ids={"folder","download","calc","screen","vol","chart","note","gear"};
            var colors=new[]{Gold,Blue,Lilac,A,Pink,Blue,Gold,Sub};
            for(int i=0;i<8;i++){
                int k=i,x=20+i%4*112,y=124+i/4*78;
                Rect(g,pop.Hot(x,y,104,70)?Hover:Tile,x,y,104,70,15);
                Glyph(g,ids[i],x+52,y+23,25,colors[i]);
                Txt(g,labels[i],x+1,y+37,102,26,13,Fg,true,1);
                pop.Hit(x,y,104,70,null,()=>{if(k==4)ShowPage(Page.Mixer);else Builtin(k);});
            }
            Txt(g,editApps?"Порядок":"Избранное",22,283,150,38,17,Fg,true);
            if(cfg.Paths.Count>6){
                pop.Btn(g,"left",202,302,31,17,Sub,"Предыдущая страница",()=>MoveApps(-1));
                Txt(g,(1+appOffset/6)+" / "+(1+(cfg.Paths.Count-1)/6),220,286,60,32,12,Sub,false,1);
                pop.Btn(g,"right",297,302,31,17,Sub,"Следующая страница",()=>MoveApps(1));
            }
            if(cfg.Paths.Count>0)pop.Btn(g,editApps?"ok":"note",392,302,34,19,editApps?A:Sub,"Изменить избранное",()=>{editApps=!editApps;pop.Invalidate();});
            pop.Btn(g,"plus",440,302,36,22,A,"Добавить программу или ярлык",ChooseLink);
            if(cfg.Paths.Count==0){
                Rect(g,Tile,20,332,440,148,15);
                Glyph(g,"plus",240,369,26,A);
                Txt(g,"Добавить программу",25,388,430,33,16,Fg,true,1);
                Txt(g,"Можно перетащить сюда папку, .exe или ярлык",25,424,430,29,13,Sub,false,1);
                pop.Hit(20,332,440,148,null,ChooseLink);
            }
            for(int i=0;i<6&&i+appOffset<cfg.Paths.Count;i++){
                string path=cfg.Paths[i+appOffset];
                int x=20+(i%2)*224,y=329+i/2*52;
                Rect(g,pop.Hot(x,y,216,44)?Hover:Tile,x,y,216,44,11);
                if(editApps)pop.Btn(g,"x",x+18,y+22,30,17,Pink,"Убрать из избранного",()=>RemoveLink(path));
                else{
                    LoadIcon(path);
                    if(icons.ContainsKey(path))g.DrawIcon(icons[path],new Rectangle(x+11,y+10,24,24));
                    else Glyph(g,"folder",x+24,y+22,22,Gold);
                }
                string label=path.TrimEnd(new[]{'\\'});label=label.Substring(label.LastIndexOf('\\')+1);
                if(label.Length==0)label=path;
                if(label.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)||label.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))
                    label=Path.GetFileNameWithoutExtension(label);
                if(editApps){
                    Txt(g,label,x+37,y,107,44,13,Fg,true);
                    int at=appOffset+i;
                    pop.Btn(g,"left",x+161,y+22,29,17,at>0?Fg:Dim,"Переместить назад",()=>ReorderLink(path,-1));
                    pop.Btn(g,"right",x+194,y+22,29,17,at<cfg.Paths.Count-1?Fg:Dim,"Переместить вперёд",()=>ReorderLink(path,1));
                }else{
                    Txt(g,label,x+47,y,158,44,14,Fg,true);
                    pop.Hit(x,y,216,44,path,()=>{if(!cfg.Stream&&cfg.Paths.Contains(path))Launch(path);});
                }
            }
        }
        void ChangedSettings()
        {
            A=Tones[cfg.Accent];Mark();
            TopMost=pop.TopMost=cfg.Topmost;
            PositionDock();Redraw();
        }
        void Option(Graphics g,string label,int y,bool on,Action change)
        {
            if(pop.Hot(17,y,446,34))Rect(g,Tile,17,y,446,34,10);
            Txt(g,label,25,y,363,34,14,Fg);
            Rect(g,on?A:Edge,413,y+6,42,22,11);
            Dot(g,on?Dark:Fg,on?444:424,y+17,8);
            pop.Hit(17,y,446,34,null,()=>{change();ChangedSettings();});
        }
        void DrawSettings(Graphics g)
        {
            pop.Button(g,"Приватность",252,16,162,34,()=>ShowPage(Page.Privacy),cfg.Stream,"shield");
            Txt(g,"Цвет",24,66,71,40,14,Sub);
            for(int i=0;i<4;i++){
                int k=i,x=105+i*38;
                Dot(g,Tones[i],x,86,13);
                if(cfg.Accent==i)Glyph(g,"ok",x,86,17,Dark);
                pop.Hit(x-17,68,34,36,null,()=>{cfg.Accent=k;ChangedSettings();});
            }
            pop.Button(g,cfg.AtTop?"Сверху":"Снизу",256,68,100,36,()=>{cfg.AtTop=!cfg.AtTop;ChangedSettings();});
            pop.Button(g,cfg.Scale+" %",365,68,93,36,()=>{
                cfg.Scale=cfg.Scale==85?100:cfg.Scale==100?115:cfg.Scale==115?130:85;
                ChangedSettings();
            });
            L(g,Edge,23,118,457,118);
            Option(g,"Поверх других окон",125,cfg.Topmost,()=>cfg.Topmost=!cfg.Topmost);
            Option(g,"Сворачивать до полоски",160,cfg.AutoHide,()=>cfg.AutoHide=!cfg.AutoHide);
            Option(g,"Скрывать в полноэкранном режиме",195,cfg.HideGames,()=>cfg.HideGames=!cfg.HideGames);
            Option(g,"Запускать вместе с Windows",230,startup,ToggleStartup);
            if(cfg.Stream)Option(g,"Сбор копий на паузе во время стрима",265,false,()=>ShowPage(Page.Privacy));
            else Option(g,"Сохранять новые копии в истории",265,clips.Enabled,EnableHistory);
            Option(g,"Скрывать историю после копирования",300,cfg.CloseAfterCopy,()=>cfg.CloseAfterCopy=!cfg.CloseAfterCopy);
            Option(g,"Глобальные сочетания клавиш",335,cfg.Hotkeys,()=>{cfg.Hotkeys=!cfg.Hotkeys;Register();});
            Rect(g,pop.Hot(21,379,438,71)?Hover:Tile,21,379,438,71,13);
            Glyph(g,"tune",51,414,23,A);
            Txt(g,"Переходы и клавиши",78,385,335,30,15,Fg,true);
            Txt(g,MotionLabel()+"   ·   Ctrl + Tab для переключения",78,412,341,28,13,Sub);
            Glyph(g,"right",433,414,19,Sub);
            pop.Hit(21,379,438,71,null,()=>ShowPage(Page.ControlsPage));
            pop.Button(g,"В центр",21,463,131,43,()=>{cfg.X=.5;cfg.ScreenName=Screen.PrimaryScreen.DeviceName;ChangedSettings();});
            pop.Button(g,"Скрыть",162,463,132,43,ToggleDock,false,"hide");
            pop.Button(g,"Выход",304,463,155,43,Close,false,"power");
        }
    }
}
