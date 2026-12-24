using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using static LumaDock.Ink;

namespace LumaDock
{
    internal partial class Dock
    {
        const int AgendaRows = 5;
        TextBox agendaInput;
        int agendaOffset;
        string agendaProblem;
        AgendaItem agendaEditing;

        // Unsubmitted text stays local to the selected date, including an
        // in-progress edit. Only committed items are written to the profile.
        sealed class AgendaDraft
        {
            public string Text;
            public AgendaItem Editing;
            public int Offset;
        }
        readonly Dictionary<DateTime,AgendaDraft> agendaDrafts = new Dictionary<DateTime,AgendaDraft>();
        DateTime currentAgendaDate = DateTime.Today;
        DateTime agendaDay
        {
            get { return currentAgendaDate; }
            set
            {
                DateTime date = AgendaBook.Step(value,0);
                if (date == currentAgendaDate) return;
                if (agendaInput != null && (agendaInput.TextLength > 0 || agendaEditing != null))
                    agendaDrafts[currentAgendaDate] = new AgendaDraft {
                        Text = agendaInput.Text, Editing = agendaEditing, Offset = agendaOffset
                    };
                currentAgendaDate = date;
                agendaProblem = null;
                AgendaDraft draft;
                agendaDrafts.TryGetValue(date,out draft);
                agendaDrafts.Remove(date);
                agendaEditing = draft == null ? null : draft.Editing;
                agendaOffset = draft == null ? 0 : draft.Offset;
                if (agendaInput != null)
                {
                    agendaInput.Text = draft == null ? "" : draft.Text;
                    agendaInput.SelectionStart = agendaInput.TextLength;
                }
            }
        }

        void InitAgenda()
        {
            agendaInput = Editor(false);
            // Show over-limit input for correction instead of truncating a
            // pasted task at the first 180 code units and saving a fragment.
            agendaInput.MaxLength = 4096;
            if (Windows) agendaInput.HandleCreated += delegate {
                SendMessage(agendaInput.Handle,0x1501,(IntPtr)1,"Новое дело");
            };
            agendaInput.TextChanged += delegate { agendaProblem = null; pop.Invalidate(); };
            pop.Controls.Add(agendaInput);
        }

        void LayoutAgenda()
        {
            PlaceEditor(agendaInput,34,129,285,23,15);
        }

        void SelectAgendaDate(DateTime next)
        {
            if (cfg.Stream || page != Page.Agenda) return;
            agendaDay = next;
            pop.ClearHits();
            agendaInput.Focus();
            pop.Invalidate();
        }

        void AgendaError(string message)
        {
            agendaProblem = message;
            pop.Invalidate();
        }

        void AddAgenda()
        {
            if (cfg.Stream || page != Page.Agenda) return;
            string text = agendaInput.Text;
            if (string.IsNullOrWhiteSpace(text)) { AgendaError("Введи текст дела"); return; }
            if (text.Length > AgendaBook.TextLimit) { AgendaError("Максимум " + AgendaBook.TextLimit + " символов"); return; }
            if (agendaEditing == null && cfg.Agenda.Count >= AgendaBook.Limit)
            {
                AgendaError("В списке уже " + AgendaBook.Limit + " дел. Удали ненужные"); return;
            }
            bool editing = agendaEditing != null;
            bool changed = editing ? cfg.Agenda.Edit(agendaEditing,text) : cfg.Agenda.Add(agendaDay,text);
            if (!changed) { AgendaError("Проверь текст дела"); return; }
            var entries = cfg.Agenda.ForDay(agendaDay);
            int index = editing ? entries.IndexOf(agendaEditing) : entries.Count-1;
            agendaOffset = Math.Max(0,index / AgendaRows * AgendaRows);
            Mark();
            Invalidate();
            CancelAgendaEdit();
        }

        void CancelAgendaEdit()
        {
            agendaProblem = null;
            agendaEditing = null;
            agendaInput.Clear();
            agendaInput.Focus();
            pop.ClearHits();
            pop.Invalidate();
        }

        void EditAgendaItem(AgendaItem item)
        {
            if (cfg.Stream || page != Page.Agenda || item.Day != agendaDay) return;
            if (item != agendaEditing)
            {
                if ((agendaEditing != null && agendaInput.Text != agendaEditing.Text) ||
                    (agendaEditing == null && agendaInput.TextLength != 0))
                {
                    if (!Ask("Заменить текущий черновик текстом выбранного дела?")) return;
                }
                agendaEditing = item;
                agendaInput.Text = item.Text;
            }
            agendaInput.Focus();
            agendaInput.SelectionStart = agendaInput.TextLength;
            pop.ClearHits();
            pop.Invalidate();
        }

        void ToggleAgendaItem(AgendaItem item)
        {
            if (cfg.Stream || page != Page.Agenda || item.Day != agendaDay) return;
            if (cfg.Agenda.Toggle(item)) { Mark(); Redraw(); }
        }

        void DeleteAgendaItem(AgendaItem item)
        {
            if (cfg.Stream || page != Page.Agenda || item.Day != agendaDay) return;
            if (!Ask("Удалить выбранное дело?")) return;
            if (!cfg.Agenda.Remove(item)) return;
            if (agendaEditing == item) CancelAgendaEdit();
            Mark();
            agendaProblem = null;
            pop.ClearHits();
            Redraw();
        }

        void ScrollAgenda(int dir)
        {
            int last = Math.Max(0,cfg.Agenda.ForDay(agendaDay).Count-1) / AgendaRows * AgendaRows;
            agendaOffset = Math.Max(0,Math.Min(last,agendaOffset + Math.Sign(dir)*AgendaRows));
            pop.ClearHits();
            pop.Invalidate();
        }

        void DrawAgenda(Graphics g)
        {
            if (cfg.Stream) return;
            pop.Button(g,"Календарь",276,16,136,34,()=>ShowPage(Page.Calendar),false,"calendar");

            pop.Btn(g,"left",38,86,35,20,agendaDay>AgendaBook.First?Fg:Dim,"Предыдущий день",
                ()=>SelectAgendaDate(AgendaBook.Step(agendaDay,-1)));
            string date = Ru.TextInfo.ToTitleCase(agendaDay.ToString("ddd",Ru)) + ", " + agendaDay.ToString("d MMMM yyyy",Ru);
            Txt(g,date,65,66,242,40,17,Fg,true);
            pop.Button(g,"Сегодня",309,69,101,34,()=>SelectAgendaDate(Today),agendaDay==Today);
            pop.Btn(g,"right",441,86,35,20,agendaDay<AgendaBook.Last?Fg:Dim,"Следующий день",
                ()=>SelectAgendaDate(AgendaBook.Step(agendaDay,1)));

            bool edit = agendaEditing != null;
            int length = agendaInput.TextLength;
            Rect(g,Tile,20,117,378,46,13);
            pop.Hit(20,117,378,46,null,()=>agendaInput.Focus());
            if (length > AgendaBook.TextLimit || edit)
                Outline(g,length>AgendaBook.TextLimit?Pink:A,20.5f,117.5f,377,45,13);
            if (edit && length <= AgendaBook.TextLimit)
                pop.Btn(g,"x",374,140,31,16,Sub,"Отменить правку",CancelAgendaEdit);
            else Txt(g,length+" / "+AgendaBook.TextLimit,320,120,67,40,12,length>AgendaBook.TextLimit?Pink:Dim,false,2);
            Rect(g,pop.Hot(408,117,52,46)?ControlPaint.Light(A,.35f):A,408,117,52,46,13);
            Glyph(g,edit?"ok":"plus",434,140,23,Dark);
            pop.Hit(408,117,52,46,edit?"Сохранить · Enter":"Добавить · Enter",AddAgenda);

            var items = cfg.Agenda.ForDay(agendaDay);
            int count = items.Count, done = count - cfg.Agenda.Pending(agendaDay);
            int last = Math.Max(0,count-1) / AgendaRows * AgendaRows;
            agendaOffset = Math.Max(0,Math.Min(last,agendaOffset));
            if (count == 0)
            {
                Glyph(g,"calendar",240,257,38,A);
                Txt(g,"На этот день дел нет",20,287,440,36,19,Fg,true,1);
                Txt(g,"Введи задачу и нажми Enter",20,324,440,29,14,Sub,false,1);
            }
            else
            {
                Rect(g,Edge,22,173,436,4,2);
                if (done>0) Rect(g,A,22,173,436f*done/count,4,2);
                for (int i=0;i<AgendaRows && i+agendaOffset<count;++i)
                {
                    AgendaItem item = items[i+agendaOffset];
                    int y = 187+49*i;
                    Rect(g,pop.Hot(20,y,440,44)?Hover:Tile,20,y,440,44,12);
                    if (item == agendaEditing) Outline(g,A,20.5f,y+.5f,439,43,12);
                    if (item.Done)
                    {
                        Rect(g,A,34,y+12,20,20,6);
                        Glyph(g,"ok",44,y+22,16,Dark);
                    }
                    else Outline(g,Dim,34.5f,y+12.5f,19,19,6,1.5f);
                    Txt(g,item.Text,68,y,304,44,15,item.Done?Sub:Fg);
                    pop.Hit(20,y,353,44,item.Text,()=>ToggleAgendaItem(item),()=>EditAgendaItem(item));
                    pop.Btn(g,"note",394,y+22,32,18,Sub,"Изменить дело",()=>EditAgendaItem(item));
                    pop.Btn(g,"x",434,y+22,32,18,Dim,"Удалить дело",()=>DeleteAgendaItem(item));
                }
            }
            string status = writeFailed ? "Не удалось сохранить" : agendaProblem != null ? agendaProblem :
                count == 0 ? "Всего дел  " + cfg.Agenda.Count + " / " + AgendaBook.Limit :
                done == count ? "Всё выполнено" : "Выполнено  " + done + " из " + count;
            bool drafts = agendaDrafts.Count > 0;
            Txt(g,status,23,drafts?428:435,265,drafts?27:40,13,
                writeFailed||agendaProblem!=null?Pink:count>0&&done==count?A:Sub,true);
            if (drafts) Txt(g,"Черновики на другие даты  ·  "+agendaDrafts.Count,23,452,265,23,12,Sub);
            if (pop.H>=518)
                Txt(g,edit?"Enter — сохранить    ·    Крестик в поле — отменить":
                    "Enter — добавить    ·    ПКМ по делу — изменить",22,478,436,31,12,Dim,false,1);
            if (last>0)
            {
                Txt(g,(1+agendaOffset/AgendaRows)+" / "+(1+last/AgendaRows),288,435,85,40,13,Sub,false,2);
                pop.Btn(g,"left",402,455,33,18,agendaOffset>0?Fg:Dim,"Назад",()=>ScrollAgenda(-1));
                pop.Btn(g,"right",443,455,33,18,agendaOffset<last?Fg:Dim,"Далее",()=>ScrollAgenda(1));
            }
        }
    }
}
