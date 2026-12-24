using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using static LumaDock.Ink;
namespace LumaDock
{
    internal partial class Dock
    {
        List<QuickItem> matches=new List<QuickItem>();
        int resultTop,resultIndex;
        bool validAnswer;
        string answer="";
        void Requery(bool refresh=false)
        {
            string keep=refresh&&resultIndex>=0&&resultIndex<matches.Count?matches[resultIndex].Path:null;
            resultTop=resultIndex=0;
            validAnswer=false;answer="";
            matches.Clear();
            if(!cfg.Stream&&page==Page.Apps&&!string.IsNullOrWhiteSpace(query.Text)){
                editApps=false;
                validAnswer=QuickSearch.Calculate(query.Text,out answer);
                if(answer.Length==0)matches=finder.Find(query.Text,cfg.Paths);
                if(keep!=null){
                    resultIndex=matches.FindIndex(x=>String.Equals(x.Path,keep,StringComparison.OrdinalIgnoreCase));
                    resultTop=Math.Max(0,resultIndex-4);
                }
            }
            pop.Invalidate();
        }
        void MoveResult(int delta)
        {
            resultIndex=Math.Max(0,Math.Min(matches.Count-1,resultIndex+delta));
            resultTop=Math.Max(resultIndex-4,Math.Min(resultIndex,resultTop));
            pop.Invalidate();
        }
        void PageResults(int delta)
        {
            resultTop=Math.Max(0,Math.Min(matches.Count-5,resultTop+delta));
            resultIndex=resultTop;pop.Invalidate();
        }
        void OpenResult(QuickItem item)
        {
            // Search text is never interpreted as an operating system command.
            if(cfg.Stream||!matches.Contains(item)||!Config.ValidTarget(item.Path))return;
            if(!item.Favorite&&!item.Path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))return;
            Launch(item.Path);
        }
        void RunResult()
        {
            if(cfg.Stream)return;
            if(validAnswer){
                try{Clipboard.SetText(answer);Notify("Результат скопирован",1400);}catch{Notify("Буфер обмена занят");}
            }else if(resultIndex>=0&&resultIndex<matches.Count)OpenResult(matches[resultIndex]);
        }
        void ReorderLink(string path,int step)
        {
            int at=cfg.Paths.IndexOf(path);
            if(!cfg.Reorder(at,step))return;
            appOffset=((at+step)/6)*6;
            Mark();pop.Invalidate();
        }
        bool SearchUI(Graphics g)
        {
            Rect(g,Tile,20,67,440,43,12);
            Glyph(g,answer.Length>0?"calc":"search",40,89,18,answer.Length==0?Sub:A);
            if(query.TextLength>0)pop.Btn(g,"x",440,89,30,16,Sub,"Сбросить поиск",()=>{query.Clear();query.Focus();});
            else if(finder.Busy)Dot(g,Gold,439,88,3);
            if(string.IsNullOrWhiteSpace(query.Text))return false;
            if(answer.Length>0){
                Rect(g,Tile,20,129,440,185,17);
                Txt(g,validAnswer?"РЕЗУЛЬТАТ":"КАЛЬКУЛЯТОР",36,147,408,26,13,Sub,true,1);
                int font=answer.Length>24?19:answer.Length>16?24:33;
                Txt(g,answer,30,180,420,53,font,validAnswer?A:Gold,true,1);
                if(validAnswer)pop.Button(g,"Копировать",130,247,220,43,RunResult,true,"files");
                else Txt(g,"Измени выражение в строке поиска.",36,244,408,35,14,Sub,false,1);
                Txt(g,"Примеры",22,335,436,30,15,Fg,true);
                string[] examples={"1 500 × 15%","(24 + 6) / 3","2 ^ 10"};
                for(int i=0;i<3;i++){
                    string expr=examples[i];
                    pop.Button(g,expr,20+149*i,380,142,40,()=>{
                        query.Text=expr.Replace("1 500","1500");query.Focus();query.SelectionStart=query.TextLength;
                    });
                }
                Txt(g,"Enter копирует результат  ·  Esc очищает строку",20,447,440,35,13,Dim,false,1);
                return true;
            }
            if(matches.Count==0){
                Glyph(g,"search",240,229,42,Sub);
                Txt(g,finder.Busy?"Ищу ярлыки…":"Программа не найдена",20,266,440,40,20,Fg,true,1);
                Txt(g,"Поиск по избранному и ярлыкам в меню «Пуск».",20,313,440,25,14,Sub,false,1);
                Txt(g,"Можно ввести пример или часть названия.",20,339,440,25,14,Sub,false,1);return true;
            }
            for(int j=0;j<5&&resultTop+j<matches.Count;j++){
                int at=resultTop+j,y=124+j*66;
                var m=matches[at];
                Rect(g,pop.Hot(20,y,440,59)?Hover:Tile,20,y,440,59,13);
                if(at==resultIndex)Outline(g,Color.FromArgb(145,A),20.5f,y+.5f,439,58,13);
                var color=m.Favorite?A:Blue;
                Rect(g,Color.FromArgb(23,color),32,y+10,39,39,10);
                Glyph(g,m.Favorite?"pin":"grid",51,y+29,20,color);
                Txt(g,m.Name,83,y+6,316,26,15,Fg,true);
                Txt(g,m.Favorite?"Избранное":"Меню «Пуск»",83,y+31,303,21,12,Sub);
                pop.Hit(20,y,m.Favorite?440:372,59,m.Path,()=>OpenResult(m));
                if(m.Favorite)Glyph(g,"right",430,y+29,18,Sub);
                else pop.Btn(g,"plus",429,y+29,36,21,A,"В избранное",()=>{
                    if(!matches.Contains(m)||cfg.Stream)return;
                    AddLinks(new[]{m.Path});Requery(true);query.Focus();
                });
            }
            Txt(g,"Enter — открыть   ·   Esc — сбросить",22,456,264,34,13,Sub);
            Txt(g,(resultTop+1)+"–"+Math.Min(resultTop+5,matches.Count)+" / "+matches.Count,279,456,105,34,12,Dim,false,2);
            pop.Btn(g,"left",409,473,30,17,resultTop>0?Fg:Dim,"Назад",()=>PageResults(-5));
            pop.Btn(g,"right",444,473,30,17,resultTop+5<matches.Count?Fg:Dim,"Далее",()=>PageResults(5));
            return true;
        }
    }
}
