using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LumaDock
{
    internal sealed class Config
    {
        public bool History, AutoHide, AtTop, CloseAfterCopy=true, HideGames=true, Topmost=true, Hotkeys=true;
        public int Accent, Scale=100;
        public double X=.5;
        public string ScreenName="";
        // Keep "note=" as slot zero to import all 1.0 profiles without conversion.
        public readonly string[] Notes={"","","",""};
        public string Note {get{return Notes[0];}set{Notes[0]=value??"";}}
        public int NoteIndex, Expiry;
        public bool Stream;
        public readonly AgendaBook Agenda=new AgendaBook();
        public int Motion=2;
        public bool CycleWheel=true;
        internal bool Unreadable;
        internal static readonly int[] RetentionMinutes={0,5,15,60};
        internal bool Collect {get{return History&&!Stream;}}
        public bool Reorder(int at,int step)
        {
            if(at<0||at>=Paths.Count||(step!=-1&&step!=1)||at+step<0||at+step>=Paths.Count)return false;
            string p=Paths[at]; Paths[at]=Paths[at+step]; Paths[at+step]=p;return true;
        }
        public readonly List<string> Paths=new List<string>();
        public static string DirectoryPath { get {return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LumaDock");} }
        private static string Encode(string s){return Convert.ToBase64String(Encoding.UTF8.GetBytes(s));}
        private static string Decode(string s){return new UTF8Encoding(false,true).GetString(Convert.FromBase64String(s));}
        public static bool ValidTarget(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length>1024 || s.Length<3 || !char.IsLetter(s[0]) || s[1]!=':' || s[2]!='\\' || s.IndexOfAny(Path.GetInvalidPathChars())>=0 || s.IndexOf(':',2)>=0) return false;
            return true;
        }
        public string[] Lines()
        {
            var r=new List<string>{"LUMA-1", "history="+History, "auto="+AutoHide, "top="+AtTop, "close="+CloseAfterCopy, "games="+HideGames, "front="+Topmost, "hotkeys="+Hotkeys,"theme="+Accent, "size="+Scale, "x="+X.ToString(CultureInfo.InvariantCulture), "screen="+Encode(ScreenName), "note="+Encode(Note)};
            r.Add("motion="+Motion);r.Add("wheel="+CycleWheel);r.AddRange(Agenda.Lines());
            r.Add("stream="+Stream);r.Add("ttl="+Expiry);r.Add("tab="+NoteIndex);
            for(int i=1;i<Notes.Length;i++)r.Add("note"+i+"="+Encode(Notes[i]));
            foreach(string path in Paths)r.Add("link="+Encode(path));
            return r.ToArray();
        }
        public static Config Parse(string[] lines)
        {
            var s=new Config();
            if(lines==null || lines.Length==0 || lines[0]!="LUMA-1")return s;
            foreach(string line in lines.Skip(1))
            {
                int i=line.IndexOf('='); if(i<1)continue;
                string val=line.Substring(i+1); bool enabled=val=="True"; int j; double v;
                try{
                    switch(line.Substring(0,i)){
                        case "history":s.History=enabled;break;
                        case "auto":s.AutoHide=enabled;break;
                        case "top":s.AtTop=enabled;break;
                        case "close":s.CloseAfterCopy=enabled;break;
                        case "games":s.HideGames=enabled;break;
                        case "front":s.Topmost=enabled;break;
                        case "hotkeys":s.Hotkeys=enabled;break;
                        case "theme":if(int.TryParse(val,out j)&&j>=0&&j<4)s.Accent=j;break;
                        case "size":if(int.TryParse(val,out j)&&(j==85||j==100||j==115||j==130))s.Scale=j;break;
                        case "x":if(double.TryParse(val,NumberStyles.Float,CultureInfo.InvariantCulture,out v)&&v>=0&&v<=1)s.X=v;break;
                        case "screen":s.ScreenName=Decode(val);break;
                        case "motion":if(int.TryParse(val,out j)&&j>=0&&j<=3)s.Motion=j;break;
                        case "wheel":s.CycleWheel=enabled;break;
                        case "agenda":if(!s.Agenda.Import(val))s.Unreadable=true;break;
                        case "stream":s.Stream=enabled;break;
                        case "ttl":if(int.TryParse(val,out j)&&RetentionMinutes.Contains(j))s.Expiry=j;break;
                        case "tab":if(int.TryParse(val,out j)&&j>=0&&j<s.Notes.Length)s.NoteIndex=j;break;
                        case "note":case "note1":case "note2":case "note3":
                            int index=i==4?0:line[4]-'0';
                            string t=Decode(val);
                            if(t.Length>12000||t.IndexOf('\0')>=0)s.Unreadable=true;
                            int count=Math.Min(12000,t.Length);
                            if(count>0&&char.IsHighSurrogate(t[count-1]))count--;
                            s.Notes[index]=t.Substring(0,count);break;
                        case "link":string path=Decode(val);
                            if(ValidTarget(path)&&s.Paths.Count<24&&!s.Paths.Contains(path,StringComparer.OrdinalIgnoreCase))s.Paths.Add(path);break;
                    }
                }catch(FormatException){s.Unreadable=true;}
                 catch(DecoderFallbackException){s.Unreadable=true;}
            }
            return s;
        }
        public static Config Load(){return LoadFrom(DirectoryPath);}
        internal static Config LoadFrom(string dir)
        {
            string p=Path.Combine(dir,"dock.cfg");
            try{
                using(var fs=new FileStream(p,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    if(fs.Length<=0||fs.Length>524288)return new Config{Unreadable=true};
                    using(var reader=new StreamReader(fs,new UTF8Encoding(false,true))){
                        var lines=new List<string>();
                        string line;
                        while((line=reader.ReadLine())!=null)lines.Add(line);
                        if(lines.Count==0||lines[0]!="LUMA-1")return new Config{Unreadable=true};
                        Config config=Parse(lines.ToArray());
                        if(!lines.Any(x=>x.StartsWith("note=",StringComparison.Ordinal)))config.Unreadable=true;
                        if(config.Unreadable)config.History=false;
                        return config;
                    }
                }
            }catch(FileNotFoundException){return new Config();}
             catch(DirectoryNotFoundException){return new Config();}
             catch{return new Config{Unreadable=true};}
        }
        public bool Save(){return SaveTo(DirectoryPath);}
        internal bool SaveTo(string dir)
        {
            // A newer/unknown profile or a temporary read failure must never
            // turn into a silent reset when the user toggles one setting.
            if(Unreadable)return false;
            string temp=null;
            try{
                Directory.CreateDirectory(dir);
                string p=Path.Combine(dir,"dock.cfg");
                temp=Path.Combine(dir,"dock-"+Guid.NewGuid().ToString("N")+".tmp");
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(stream,new UTF8Encoding(false))){
                    foreach(string line in Lines())writer.WriteLine(line);
                    writer.Flush();stream.Flush(true);
                }
                if(File.Exists(p))File.Replace(temp,p,null); else File.Move(temp,p);
                temp=null;return true;
            }catch{return false;}
            finally{if(temp!=null)try{File.Delete(temp);}catch{}}
        }
    }

    internal sealed class Countdown
    {
        public int Duration=25*60;
        public bool Running, Finished;
        long ends; long saved=25*60000L;
        public long Remaining(long now){return Math.Max(0,Running?ends-now:saved);}
        public void Set(int seconds){Duration=Math.Max(60,Math.Min(180*60,seconds));Reset();}
        public void Reset(){saved=Duration*1000L;Running=Finished=false;}
        public bool Update(long now)
        {
            if(!Running||now<ends)return false;
            Running=false;Finished=true;saved=0;return true;
        }
        public void Toggle(long now)
        {
            if(Running){saved=Remaining(now); Running=false;}
            else{if(Finished||saved==0)Reset();ends=now+saved;Running=true;}
        }
        public string Display(long now){long s=(Remaining(now)+999)/1000;return (s/60).ToString("00")+":"+(s%60).ToString("00");}
    }
}
