using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using static LumaDock.Ink;
namespace LumaDock
{
    internal partial class Dock
    {
        ClipItem detail,keyboardItem;
        void SyncClipSelection()
        {
            if(page==Page.Clips&&keyboardItem!=null){
                int newIndex=Filtered().IndexOf(keyboardItem);
                if(newIndex>=0){
                    selected=newIndex;
                    clipOffset=Math.Max(selected-3,Math.Min(clipOffset,selected));
                    return;
                }
            }
            selected=clipOffset=0;keyboardItem=null;
        }
        TextBox preview;
        void EnableHistory()
        {
            if(cfg.Stream)return;
            cfg.History=!clips.Enabled;
            clips.Enabled=cfg.History;
            Mark();Save();Redraw();
        }
        List<ClipItem> Filtered()
        {
            string query=search.Text.Trim();
            return clips.Items.Where(c=>(filter==0||(filter==1&&c.Pinned)||(filter==2&&c.Kind=="text")||
                (filter==3&&c.Kind=="image")||(filter==4&&c.Kind=="files"))&&
                (query.Length==0||c.Text.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
        }
        void SelectClip(int delta)
        {
            if(detail!=null||confirmClear)return;
            List<ClipItem> view=Filtered();
            selected=Math.Max(0,Math.Min(view.Count-1,selected+delta));
            keyboardItem=view.Count==0?null:view[selected];
            clipOffset=Math.Max(selected-3,Math.Min(selected,clipOffset));pop.Invalidate();
        }
        void ScrollClips(int delta)
        {
            List<ClipItem> view=Filtered();
            clipOffset=Math.Max(0,Math.Min(view.Count-4,clipOffset+delta));
            selected=clipOffset;keyboardItem=view.Count==0?null:view[selected];pop.Invalidate();
        }
        void CopyAtSelection()
        {
            if(confirmClear)return;
            if(detail!=null){Put(detail);return;}
            var list=Filtered();if(selected>=0&&selected<list.Count)Put(list[selected]);
        }
        void Put(ClipItem item)
        {
            if(cfg.Stream)return;
            if(!clips.Copy(item)){Notify("Буфер занят. Попробуй ещё раз");return;}
            if(cfg.CloseAfterCopy)ReturnAfterSelection();
            Notify("Скопировано");
        }
        void ResetDetail()
        {
            detail=null;
            if(preview!=null){preview.Visible=false;preview.Clear();}
        }
        void Inspect(ClipItem item)
        {
            if(item==null){
                ResetDetail();search.Visible=true;search.Focus();
            }else{
                if(!clips.Items.Contains(item))return;
                detail=item;search.Visible=false;
                if(item.Image==null){
                    if(preview==null){preview=Editor(true);preview.ReadOnly=true;pop.Controls.Add(preview);}
                    PlaceEditor(preview,37,96,405,272,15);
                    preview.Text=item.Text;preview.Visible=true;preview.Focus();preview.Select(0,0);
                }
            }
            pop.Invalidate();
        }
        void DrawDetail(Graphics g)
        {
            var c=detail;
            pop.Button(g,"Назад",321,16,92,34,()=>Inspect(null),false,"left");
            Rect(g,Tile,20,76,440,317,15);
            if(c.Image!=null){
                float scale=Math.Min(420f/c.Image.Width,297f/c.Image.Height);
                float w=c.Image.Width*scale,h=c.Image.Height*scale;
                g.DrawImage(c.Image,240-w/2,234-h/2,w,h);
            }
            Txt(g,c.Time.ToString("d MMMM, HH:mm",Ru),22,415,214,54,14,Sub);
            pop.Button(g,"Копировать",238,418,221,49,()=>Put(c),true,"files");
        }
        void DrawClips(Graphics g)
        {
            if(detail!=null){DrawDetail(g);return;}
            if(confirmClear){
                Glyph(g,"trash",240,150,46,Pink);
                Txt(g,"Очистить историю?",28,190,424,45,22,Fg,true,1);
                Txt(g,"Закреплённые записи тоже исчезнут.",20,242,440,26,15,Sub,false,1);
                Txt(g,"Текущий буфер Windows сохранится.",20,271,440,26,15,Sub,false,1);
                pop.Button(g,"Отмена",40,355,194,50,()=>ClearDecision(false));
                pop.Button(g,"Очистить всё",246,355,194,50,()=>ClearDecision(true),true);return;
            }
            pop.Btn(g,"shield",302,33,33,18,cfg.Expiry>0?A:Sub,"Режим стрима и автоочистка",()=>ShowPage(Page.Privacy));
            pop.Btn(g,clips.Enabled?"pause":"play",347,33,35,17,clips.Enabled?A:Sub,clips.Enabled?"Приостановить запись":"Начать запись",EnableHistory);
            pop.Btn(g,"trash",395,33,35,19,Sub,"Очистить историю",()=>{
                if(clips.Items.Count>0){confirmClear=true;search.Visible=false;pop.Invalidate();}
            });
            Rect(g,Tile,20,67,440,43,12);
            Glyph(g,"search",40,89,18,Sub);
            if(search.Text.Length>0)pop.Btn(g,"x",440,89,30,16,Sub,"Сбросить поиск",()=>{search.Clear();search.Focus();});
            else if(clips.Enabled)Dot(g,A,438,89,4);
            var names=new[]{"Все","Важное","Текст","Фото","Файлы"};
            int[] widths={63,101,78,78,88};
            int off=20;
            for(int i=0;i<5;i++){
                int k=i;bool on=filter==k;
                if(on||pop.Hot(off,121,widths[i],32))Rect(g,on?Color.FromArgb(30,A):Hover,off,121,widths[i],32,10);
                Txt(g,names[i],off,121,widths[i],32,14,on?A:Sub,on,1);
                pop.Hit(off,121,widths[i],32,null,()=>Crossfade(()=>{filter=k;selected=clipOffset=0;keyboardItem=null;}));off+=widths[i]+8;
            }
            var list=Filtered();
            if(list.Count==0){
                bool empty=clips.Items.Count==0;
                Glyph(g,empty?"clip":"search",240,230,46,A);
                Txt(g,!empty?"Ничего не найдено":clips.Enabled?"История включена":"История выключена",20,268,440,38,21,Fg,true,1);
                Txt(g,!empty?"Попробуй другой запрос или фильтр":clips.Enabled?"Скопируй текст, файл или снимок экрана":"Сохранять новые копии до выхода из Luma Dock?",22,310,436,29,15,Sub,false,1);
                if(!clips.Enabled&&empty)pop.Button(g,"Включить историю",121,363,238,47,EnableHistory,true);
                else if(!empty)pop.Button(g,"Сбросить поиск",130,363,220,43,()=>{filter=0;search.Clear();pop.Invalidate();});
                Txt(g,"Записи хранятся в памяти. Выбор запомнится.",12,446,456,35,13,Dim,false,1);
                return;
            }
            clipOffset=Math.Max(0,Math.Min(list.Count-4,clipOffset));
            selected=Math.Min(selected,list.Count-1);
            for(int j=0;j<4&&clipOffset+j<list.Count;j++){
                int index=clipOffset+j,y=165+71*j;
                ClipItem item=list[index];
                Color c=item.Kind=="text"?Blue:item.Kind=="files"?Gold:Lilac;
                Rect(g,pop.Hot(20,y,440,63)?Hover:Tile,20,y,440,63,14);
                if(index==selected)Outline(g,Color.FromArgb(132,A),20.5f,y+.5f,439,62,14);
                if(item.Image!=null)Picture(g,item.Thumb??item.Image,32,y+12,39,39,9);
                else{Rect(g,Color.FromArgb(27,c),32,y+12,39,39,10);Glyph(g,item.Kind=="files"?"folder":"text",51.5f,y+31,21,c);}
                string name=item.Text,kind="Текст";
                if(item.Kind=="image"){name="Изображение   "+item.Text;kind="Снимок";}
                else if(item.Kind=="files"){
                    name=item.Files[0].TrimEnd(new[]{'\\'});int i=name.LastIndexOf('\\');
                    if(i>=0)name=name.Substring(i+1);
                    if(item.Files.Length>1)name+="  +"+(item.Files.Length-1);
                    kind="Файлы";
                }
                if(name.Length>180)name=name.Substring(0,180);
                name=name.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ').Trim();
                Txt(g,name.Length>0?name:"Пробелы",84,y+7,282,26,15,Fg,true);
                Txt(g,(item.Pinned?"Закреплено":kind)+"   ·   "+item.Time.ToString("HH:mm"),84,y+32,283,21,12,item.Pinned?A:Sub);
                pop.Hit(20,y,353,63,"Нажми, чтобы скопировать. ПКМ для просмотра",()=>Put(item),()=>Inspect(item));
                pop.Btn(g,"pin",393,y+31,34,19,item.Pinned?A:Sub,item.Pinned?"Открепить":"Закрепить",()=>{
                    if(!clips.TogglePin(item))Notify("Достигнут лимит закреплённых записей");
                });
                pop.Btn(g,"x",433,y+31,32,17,Dim,"Удалить запись",()=>clips.Remove(item));
            }
            Txt(g,clips.Enabled?"Enter — копировать    ПКМ — просмотр":"Запись на паузе",22,453,302,33,12,clips.Enabled?Sub:Gold);
            Txt(g,(clipOffset+1)+"–"+Math.Min(list.Count,clipOffset+4)+" / "+list.Count,311,453,76,33,12,Dim,false,2);
            pop.Btn(g,"left",409,470,30,17,clipOffset>0?Fg:Dim,"Назад",()=>ScrollClips(-4));
            pop.Btn(g,"right",444,470,30,17,clipOffset+4<list.Count?Fg:Dim,"Далее",()=>ScrollClips(4));
        }
        void ClearDecision(bool accept)
        {
            if(accept)clips.Clear();
            confirmClear=false;search.Visible=true;search.Focus();pop.Invalidate();
        }
    }
}
