using System;
using System.Drawing;
using System.Windows.Forms;
using static LumaDock.Ink;
namespace LumaDock
{
    internal partial class Dock
    {
        readonly Mic mic=new Mic();
        long micTick=-2000;
        bool micPending;
        bool MicReady{get{return demo||mic.Available;}}
        bool Quiet{get{return demo||mic.Muted;}}
        string MicState{get{return mic.Busy?"Проверяю…":!MicReady?"Нет данных":Quiet?"Микрофон выключен":"Микрофон включён";}}
        void InitMic()
        {
            mic.Changed+=delegate{OnUI(delegate{
                if(micPending&&!mic.Busy){
                    micPending=false;
                    MicNotice(!mic.Available?"Вход недоступен":MicState);
                }
                Invalidate();if(page==Page.Music)pop.Invalidate();
            });};
        }
        void MicNotice(string value)
        {
            if(!Visible||thin){
                Balloon(Page.Music,1700,value,ToolTipIcon.Info);
            }else Notify(value,1750);
        }
        void ToggleMic()
        {
            if(mic.Busy||shutting||demo)return;
            if(!mic.Available){
                mic.Poll();
                MicNotice("Проверяю вход. Звук не менялся");
                return;
            }
            micPending=true;
            mic.Toggle();
            Redraw();
        }
        void MicButton(Graphics g)
        {
            bool enabled=MicReady&&!mic.Busy;
            Color tone=enabled?(Quiet?Pink:A):Dim;
            if(enabled&&Quiet)Rect(g,Color.FromArgb(25,Pink),670,15,41,42,12);
            Btn(g,enabled&&Quiet?"micOff":"mic",690,36,41,23,tone,
                (!enabled?"Проверить микрофон":"Микрофон Windows по умолчанию")+(keys[6]?" • Ctrl + Alt + F8":"")+" • "+MicState,ToggleMic);
        }
        void DrawMicCard(Graphics g)
        {
            bool enabled=MicReady&&!mic.Busy;
            Color tone=enabled?(Quiet?Pink:A):Dim;
            Rect(g,pop.Hot(22,418,436,86)?Hover:Tile,22,418,436,86,17);
            Rect(g,Color.FromArgb(24,tone),37,440,42,42,12);
            Glyph(g,enabled&&Quiet?"micOff":"mic",58,461,23,tone);
            Txt(g,MicState,93,430,252,31,16,Fg,true);
            Txt(g,"Вход Windows по умолчанию",93,460,293,26,13,Sub);
            if(keys[6])Txt(g,"Ctrl + Alt + F8",318,429,122,31,13,tone,true,2);
            pop.Hit(22,418,436,86,enabled?"Переключить микрофон Windows":"Проверить микрофон",ToggleMic);
        }
    }
}
