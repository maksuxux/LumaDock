using System;
using System.Drawing;
using System.Windows.Forms;
using static LumaDock.Ink;
namespace LumaDock
{
    internal partial class Dock
    {
        static bool PrivatePage(Page p)
        {
            return p==Page.Clips||p==Page.Note||p==Page.Apps||p==Page.Mixer||p==Page.Agenda||p==Page.Palette;
        }
        void ToggleStream()
        {
            if(modal||shutting)return;
            EndMotion();CancelPalettePick();cfg.Stream=!cfg.Stream;
            if(cfg.Stream&&PrivatePage(page))Dismiss();
            notice=null;
            ClearHits();pop.ClearHits();
            streamMenu.Checked=cfg.Stream;
            clips.Enabled=cfg.Collect;
            RefreshMedia();
            Mark();Save();Redraw();
            if(cfg.Stream){Update();if(pop.Visible)pop.Update();}
        }
        void ExpireOld()
        {
            expiryTick=Now;
            if(cfg.Expiry>0)clips.Expire(DateTime.Now.AddMinutes(-cfg.Expiry));
        }
        void Retain(int minutes)
        {
            if(minutes==cfg.Expiry)return;
            var cutoff=DateTime.Now.AddMinutes(-minutes);
            if(minutes>0&&!cfg.Stream&&clips.Items.Exists(i=>!i.Pinned&&i.Time<cutoff)&&
                !Ask("Убрать из истории незакреплённые записи старше "+minutes+" мин?"))return;
            cfg.Expiry=minutes;ExpireOld();Mark();pop.Invalidate();
        }
        void DrawPrivacy(Graphics g)
        {
            pop.Button(g,"Настройки",294,16,119,34,()=>ShowPage(Page.Settings));
            Color tone=cfg.Stream?Gold:A;
            Rect(g,Color.FromArgb(21,tone),20,68,440,92,16);
            Glyph(g,"shield",51,113,29,tone);
            Txt(g,"Режим стрима",80,83,205,29,18,Fg,true);
            Txt(g,keys[5]?"Ctrl + Alt + F9":"Из меню в трее",80,110,191,25,13,Sub);
            Rect(g,tone,300,93,144,42,12);
            Txt(g,cfg.Stream?"Выключить":"Включить",300,93,144,42,14,Dark,true,1);
            pop.Hit(300,93,144,42,null,ToggleStream);
            Txt(g,"В этом режиме док не собирает новые копии.",24,175,432,25,14,Fg);
            Txt(g,"Скрыты копии, задачи, заметки, программы",24,200,432,24,14,Sub);
            Txt(g,"и треки. Другие окна остаются видны.",24,224,432,24,14,Sub);
            L(g,Edge,23,263,457,263);
            Txt(g,"Автоочистка истории",24,277,430,33,17,Fg,true);
            Txt(g,"Закреплённые записи останутся до выхода.",24,309,430,25,13,Sub);
            for(int i=0;i<Config.RetentionMinutes.Length;i++){
                int m=Config.RetentionMinutes[i],x=20+112*i;
                if(cfg.Stream){
                    Rect(g,Tile,x,348,104,42,12);
                    Txt(g,m==0?"Выкл.":m+" мин",x,348,104,42,14,m==cfg.Expiry?Gold:Dim,true,1);
                }else pop.Button(g,m==0?"Выкл.":m+" мин",x,348,104,42,()=>Retain(m),cfg.Expiry==m);
            }
            Txt(g,cfg.Stream?"Менять срок можно после стрима.":"Очистка действует только в Luma Dock.",22,423,436,29,13,Sub,false,1);
            Txt(g,"Буфер и история Windows управляются отдельно.",22,452,436,22,12,Dim,false,1);
        }

        void ChooseNote(int index)
        {
            if(index<0||index>=cfg.Notes.Length||cfg.Stream)return;
            if(index!=cfg.NoteIndex){
                Crossfade(()=>{
                    switchingNote=true;
                    try{
                        cfg.NoteIndex=index;note.Text=cfg.Notes[index];
                        note.ClearUndo();note.SelectionStart=note.TextLength;note.SelectionLength=0;
                    }finally{switchingNote=false;}
                    Mark();pop.Invalidate();
                });
            }
            note.Focus();
        }
        void DrawNote(Graphics g)
        {
            for(int i=0;i<4;i++){
                int slot=i,x=20+i*112;
                bool active=cfg.NoteIndex==slot;
                Rect(g,active?Color.FromArgb(30,A):pop.Hot(x,66,104,39)?Hover:Tile,x,66,104,39,11);
                Txt(g,"Лист "+(slot+1),x,66,104,39,14,active?A:Sub,true,1);
                if(cfg.Notes[i].Length>0)Dot(g,active?A:Dim,x+89,85,2.6f);
                pop.Hit(x,66,104,39,"Ctrl + "+(slot+1),()=>ChooseNote(slot));
            }
            Rect(g,Tile,20,121,440,337,15);
            Txt(g,(writeFailed?"Ошибка записи":dirty?"Сохранение…":"На этом ПК")+"   ·   "+note.Text.Length+" / 12 000",22,462,237,40,12,writeFailed?Pink:Sub);
            pop.Button(g,"Копировать",268,465,121,37,()=>{
                if(note.TextLength==0)return;
                try{Clipboard.SetText(note.Text);Notify("Текст скопирован");}catch{Notify("Буфер обмена занят");}
            });
            pop.Btn(g,"trash",430,483,38,19,Pink,"Очистить этот лист",()=>{
                if(note.TextLength>0&&Ask("Очистить лист "+(cfg.NoteIndex+1)+"?"))note.Clear();
            });
        }
    }
}
