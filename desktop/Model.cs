using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using System.Text;
using System.Globalization;
using System.Windows.Media;

namespace PanelDesktop {
public class Entry {
    public string Id=Store.Id(), Name="", Path="", Arguments="", WorkDir="";
    public string ToggleKey="", LogoId=""; public bool HideConsole=false;
    public bool Hidden=false, AtLogin=false, Retry=false, QuietPause=false;
    public int Delay=0, RetryDelay=15, Attempts=3, StopAfter=0;
}
public class AppLogo { public string Id=Store.Id(), Name="", Path="", Png=""; }
public class Group {
    public string Id=Store.Id(), Name=""; public List<string> Programs=new List<string>();
}
public class Rule {
    public string Id=Store.Id(), Name="", Target="", Action="start", Kind="daily", Clock="09:00", Source="";
    public string Simple="", Condition="always", LastSession=""; public int DelaySeconds;
    public int Minutes=60; public bool Enabled=true, Wake=false; public long DueUtc=0, PendingUtc=0;
}
public class Session {
    public string Name=""; public List<string> Programs=new List<string>(); public long SavedUtc;
}
public class Profile {
    public string Id=Store.Id(), Name="Основной", Theme="5qdPanel";
    public bool Quiet=false;
    public List<Entry> Programs=new List<Entry>();
    public List<Group> Groups=new List<Group>();
    public List<Rule> Rules=new List<Rule>();
    public List<Session> Sessions=new List<Session>();
    public List<string> Previous=new List<string>(), Paused=new List<string>();
    public override string ToString(){return Name;}
}
public class Theme {
    public string Id="5qdPanel", Name="5qdPanel", Accent="#8154EF", End="#C298FA", Button="#7C41D8", QuietIcon="";
    public bool UseAccentTints=false;
    public string Sidebar="#100E14", Glow="#9741FF";
    public string Background="#0B0A0E", MenuBackground="", TitleBackground="";
    public bool ValidSurfaces(){return Store.ColorOk(Sidebar)&&Store.ColorOk(Glow)&&Store.ColorOk(Background) && (String.IsNullOrEmpty(MenuBackground)||Store.ColorOk(MenuBackground)) && (String.IsNullOrEmpty(TitleBackground)||Store.ColorOk(TitleBackground));}
    public override string ToString(){return Name;}
}
public class Settings {
    public List<AppLogo> Logos=new List<AppLogo>();
    public int Format=2; public string Current="";
    public List<Profile> Profiles=new List<Profile>(); public List<Theme> Themes=new List<Theme>();
    public bool Widget=false, WidgetTop=false, TrayClose=true, Restore=false, Hotkeys=false;
    public double WidgetX=-99999,WidgetY=-99999;
    public bool PanelTop=false;
    public int CompactPercent=100;
    public string Wallpaper="builtin", CompactKey="";
    public string WindowKey="Ctrl+Alt+E", QuietKey="Ctrl+Alt+D";
    public List<string> Menu=new List<string>{"open","quiet","widget","programs","exit"};
    [ScriptIgnore] public Profile Active {get{return Profiles.First(x=>x.Id==Current);}}
    [ScriptIgnore] public Theme Colors {get{return Themes.First(x=>x.Id==Active.Theme);}}
}
public static class Store {
    public const string ProductId="6cc4811d-307a-4f82-b76e-cb23b1e36fc1";
    public static readonly string Root=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"UtilityData",ProductId);
    public static readonly string Local=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"UtilityData",ProductId);
    public static readonly string FileName=Path.Combine(Root,"settings.json");
    public static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=12*1024*1024,RecursionLimit=40};
    public static string Id(){return Guid.NewGuid().ToString("N");}
    internal static bool Preset(string id){
        return id=="5qdPanel"||id=="preset-red"||id=="preset-blue"||id=="preset-white";
    }
    // Older releases changed the display name but kept the old built-in ID.
    // User-created themes have GUID keys and can share a display name.
    static void NormalizeOriginal(Settings s){
        var old=s.Themes.FirstOrDefault(t=>!Key(t.Id)&&!Preset(t.Id)&&t.Name=="5qdPanel");
        if(old==null)return;
        var current=s.Themes.FirstOrDefault(t=>t.Id=="5qdPanel");
        if(current!=null && current.Name!="5qdPanel")return;
        var keep=(current!=null && s.Active.Theme==current.Id)?current:old;
        if(current!=null)s.Themes.Remove(keep==old?current:old);
        foreach(var profile in s.Profiles)
            if(profile.Theme==old.Id)profile.Theme="5qdPanel";
        if(keep==old){old.Id="5qdPanel";old.UseAccentTints=true;}
    }
    internal static void AddPresets(Settings s){
        NormalizeOriginal(s);
        var presets=new[]{
            new Theme(),
            new Theme{Id="preset-red",Name="Красная",Accent="#F45465",End="#FF9D95",Button="#AC203F",Glow="#FF354F",Sidebar="#1B1015",Background="#10090C",TitleBackground="#160C10",MenuBackground="#231318"},
            new Theme{Id="preset-blue",Name="Синяя",Accent="#448EFF",End="#78D7FF",Button="#1854BA",Glow="#269EFF",Sidebar="#0D1729",Background="#070E1C",TitleBackground="#091426",MenuBackground="#0F203A"},
            new Theme{Id="preset-white",Name="Белая",Accent="#6556AD",End="#9588CF",Button="#DFD9F9",Glow="#8974DB",Sidebar="#F4F4FA",Background="#FFFFFF",TitleBackground="#FFFFFF",MenuBackground="#FFFFFF"}
        };
        foreach(var theme in presets)
            if(!s.Themes.Any(t=>t.Id==theme.Id))s.Themes.Add(theme);
    }
    public static Settings Defaults(){
        var s=new Settings();var p=new Profile();s.Current=p.Id;s.Profiles.Add(p);AddPresets(s);

        foreach(var n in new[]{"Zapret","Discord","Steam","Spotify","AmneziaVPN"})p.Programs.Add(new Entry{Name=n});
        return s;
    }
    static void Check(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    static bool Key(string k){Guid g;return Guid.TryParseExact(k,"N",out g);}
    static bool Text(string s){return !String.IsNullOrWhiteSpace(s)&&s.Length<=150;}
    public static bool ColorOk(string s){return s!=null&&System.Text.RegularExpressions.Regex.IsMatch(s,"^#[0-9a-fA-F]{6}$");}
    public static void Validate(Settings s){
        Check(s!=null && s.Format==2 && s.Profiles!=null && s.Profiles.Count>0 && s.Profiles.Count<=128 && s.Themes!=null && s.Themes.Count>0 && s.Themes.Count<=104 && s.Themes.Count(t=>t!=null&&!Preset(t.Id))<=100,"Неизвестный формат конфигурации.");
        Check(Desktop.ZoomLevels.Contains(s.CompactPercent),"Недопустимый масштаб панели.");
        Check(s.Wallpaper=="builtin" || s.Wallpaper=="solid" || Key(s.Wallpaper),"Неверный идентификатор фона.");
        Check(s.Logos!=null && s.Logos.Count<=200,"Некорректная галерея.");
        var logos=new HashSet<string>();
        foreach(var l in s.Logos)Check(l!=null&&Key(l.Id)&&logos.Add(l.Id)&&Text(l.Name)&&l.Png!=null&&l.Png.Length<=400000&&LogoGallery.Valid(l.Png),"Некорректный PNG.");
        var ids=new HashSet<string>();var themes=new HashSet<string>();
        foreach(var t in s.Themes)Check(t!=null && !String.IsNullOrWhiteSpace(t.Id)&&themes.Add(t.Id)&&Text(t.Name)&&ColorOk(t.Accent)&&ColorOk(t.End)&&ColorOk(t.Button)&&t.ValidSurfaces()&&t.QuietIcon!=null&&t.QuietIcon.Length<=400000,"Ошибка в теме оформления.");
        foreach(var p in s.Profiles){
            Check(p!=null&&Key(p.Id)&&ids.Add(p.Id)&&Text(p.Name)&&themes.Contains(p.Theme)&&p.Programs!=null&&p.Programs.Count<=1000&&p.Groups!=null&&p.Rules!=null&&p.Sessions!=null&&p.Previous!=null&&p.Paused!=null,"Ошибка в профиле.");
            var apps=new HashSet<string>();
            foreach(var e in p.Programs){
                Check(e!=null&&Key(e.Id)&&ids.Add(e.Id)&&apps.Add(e.Id)&&Text(e.Name)&&(String.IsNullOrEmpty(e.LogoId)||logos.Contains(e.LogoId))&&e.Path!=null&&e.Arguments!=null&&e.WorkDir!=null&&
                    (e.Path.Length==0||ValidPath(e.Path))&&e.Path.Length<32760&&e.Arguments.Length<8192&&e.Delay>=0&&e.Delay<=86400&&e.RetryDelay>=1&&e.RetryDelay<=86400&&e.Attempts>=0&&e.Attempts<=50&&e.StopAfter>=0&&e.StopAfter<=10080,"Ошибка в параметрах программы.");
            }
            foreach(var g in p.Groups)Check(g!=null&&Key(g.Id)&&ids.Add(g.Id)&&Text(g.Name)&&g.Programs!=null&&g.Programs.All(apps.Contains),"Ошибка в рабочем пространстве.");
            foreach(var r in p.Rules){
                TimeSpan ts;Check(r!=null&&Key(r.Id)&&ids.Add(r.Id)&&Text(r.Name)&&apps.Contains(r.Target)&&new[]{"start","stop","restart"}.Contains(r.Action)&&Automation.Kinds.Contains(r.Kind)&&Automation.Conditions.Contains(r.Condition)&&r.DelaySeconds>=0&&r.DelaySeconds<=86400&&r.Minutes>=1&&r.Minutes<=525600&&r.PendingUtc>=0&&r.PendingUtc<=DateTime.MaxValue.Ticks&&r.DueUtc>=0&&r.DueUtc<=DateTime.MaxValue.Ticks&&TimeSpan.TryParseExact(r.Clock,@"hh\:mm",CultureInfo.InvariantCulture,out ts)&&(r.Kind!="after"||(apps.Contains(r.Source)&&r.Source!=r.Target)),"Ошибка в правиле планировщика.");
            }
            foreach(var z in p.Sessions)Check(z!=null&&Text(z.Name)&&z.Programs!=null&&z.Programs.All(apps.Contains),"Ошибка в сеансе.");
            Check(p.Previous.All(apps.Contains)&&p.Paused.All(apps.Contains),"Сеанс содержит неизвестную программу.");
        }
        Check(s.Profiles.Any(p=>p.Id==s.Current)&&s.Menu!=null&&s.Menu.All(v=>new[]{"open","quiet","widget","programs","exit"}.Contains(v))&&s.Menu.Distinct().Count()==s.Menu.Count&&s.Menu.Contains("open")&&s.Menu.Contains("exit"),"Ошибка в настройках меню или профиля.");
    }
    public static bool ValidPath(string p){
        if(String.IsNullOrWhiteSpace(p)||!Path.IsPathRooted(p))return false;
        return new[]{".exe",".bat",".cmd"}.Contains(Path.GetExtension(p),StringComparer.OrdinalIgnoreCase);
    }
    public static T Clone<T>(T value){return Json.Deserialize<T>(Json.Serialize(value));}
    internal static void RetireIris(Settings s){
        var old=s.Themes.FirstOrDefault(t=>t.Id=="iris");
        if(old==null)return;
        var stock=new Theme{Id="iris",Name="Ирис",Accent="#5451DB",End="#A897FF",Button="#5749C2"};
        if(Json.Serialize(old)!=Json.Serialize(stock)){
            if(old.Name=="Ирис")old.Name="Моя тема";
            old.Id=Id();
            foreach(var p in s.Profiles.Where(p=>p.Theme=="iris"))p.Theme=old.Id;
            return;
        }
        s.Themes.Remove(old);
        var original=s.Themes.FirstOrDefault(t=>t.Id=="5qdPanel")??s.Themes.FirstOrDefault(t=>t.Name=="5qdPanel");
        if(original==null){original=new Theme();s.Themes.Insert(0,original);}
        foreach(var p in s.Profiles.Where(p=>p.Theme=="iris"))p.Theme=original.Id;
    }
    public static Settings FromFile(string path){if(new FileInfo(path).Length>12*1024*1024)throw new IOException("Слишком большой файл.");var s=Json.Deserialize<Settings>(File.ReadAllText(path));Automation.Migrate(s);Validate(s);foreach(var t in s.Themes)if(!Key(t.Id)&&!Preset(t.Id)&&t.Id!="iris"&&(t.Name=="5quad Panel"||String.Equals(t.Name,t.Id,StringComparison.OrdinalIgnoreCase)||t.Name=="VibePanel"))t.Name="5qdPanel";RetireIris(s);AddPresets(s);Validate(s);return s;}
    public static Settings Load(){return File.Exists(FileName)?FromFile(FileName):Defaults();}
    public static void Write(string file,Settings s,bool backup){
        Validate(s);Directory.CreateDirectory(Path.GetDirectoryName(file));
        string tmp=file+"."+Id()+".tmp";
        try{var json=Json.Serialize(s);if(Encoding.UTF8.GetByteCount(json)>Json.MaxJsonLength)throw new IOException("Конфигурация больше 12 МБ.");File.WriteAllText(tmp,json,new UTF8Encoding(false));if(File.Exists(file))File.Replace(tmp,file,backup?file+".bak":null);else File.Move(tmp,file);}
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public static long NextDaily(string clock,DateTime now){
        var time=TimeSpan.ParseExact(clock,@"hh\:mm",CultureInfo.InvariantCulture);
        var when=now.Date+time;if(when<=now)when=when.AddDays(1);return when.ToUniversalTime().Ticks;
    }
    public static void Drop(Profile p,Entry e){
        p.Programs.Remove(e);p.Rules.RemoveAll(r=>r.Target==e.Id||r.Source==e.Id);
        p.Groups.ForEach(g=>g.Programs.RemoveAll(x=>x==e.Id));p.Sessions.ForEach(z=>z.Programs.RemoveAll(x=>x==e.Id));
        p.Previous.RemoveAll(x=>x==e.Id);p.Paused.RemoveAll(x=>x==e.Id);
    }
}
}
