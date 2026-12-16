using System;
using System.Linq;
using System.Security.Principal;

namespace PanelDesktop {
internal static class Automation {
    internal static readonly string[] Kinds={"open","logon","at","daily","once","interval","after","lifetime"};
    internal static readonly string[] Labels={"При открытии 5qdPanel","После входа в Windows","В дату и время","Каждый день","Через заданное время","Через равные интервалы","После запуска другого приложения","Через N минут работы приложения"};
    internal static readonly string[] Conditions={"always","normal","quiet","running","stopped"};
    internal static readonly string[] ConditionLabels={"Всегда","Вне режима «Не беспокоить»","В режиме «Не беспокоить»","Если цель запущена","Если цель выключена"};
    internal static bool Timed(string kind){return kind=="daily"||kind=="interval"||kind=="at"||kind=="once";}
    internal static bool Wakeable(string kind){return Timed(kind)||kind=="logon"||kind=="lifetime";}
    internal static Rule Basic(Profile p,Entry e,string kind){
        return p.Rules.FirstOrDefault(r=>r.Target==e.Id&&r.Kind==kind&&r.Simple==kind);
    }
    internal static void SetBasic(Profile p,Entry e,string kind,bool enabled,int delay,int minutes,bool wake){
        var r=Basic(p,e,kind);
        if(!enabled && r==null)return;
        if(r==null){
            r=new Rule{Kind=kind,Simple=kind,Target=e.Id,Name=e.Name+" · "+Labels[Array.IndexOf(Kinds,kind)],Action=kind=="lifetime"?"stop":"start"};
            p.Rules.Add(r);
        }
        r.Enabled=enabled;r.DelaySeconds=delay;r.Minutes=Math.Max(1,minutes);r.Wake=wake;
        if(!enabled){r.DueUtc=0;r.PendingUtc=0;}
    }
    internal static void Migrate(Settings s){
        if(s==null||s.Format!=1||s.Profiles==null)return;
        foreach(var p in s.Profiles.Where(p=>p!=null&&p.Programs!=null&&p.Rules!=null)){
            foreach(var e in p.Programs.Where(x=>x!=null)){
                e.HideConsole=e.Hidden;
                SetBasic(p,e,"open",e.AtLogin,e.Delay,1,false);
                SetBasic(p,e,"lifetime",e.StopAfter>0,0,e.StopAfter,false);
                e.AtLogin=false;e.StopAfter=0;
            }
        }
        s.Format=2;
    }
    internal static string SessionKey(){
        using(var user=WindowsIdentity.GetCurrent())
            return user.Groups.Select(g=>g.Value).First(s=>s.StartsWith("S-1-5-5-",StringComparison.Ordinal));
    }
    internal static bool Allows(Rule r,bool quiet,bool active){
        switch(r.Condition){
            case "normal":return !quiet;
            case "quiet":return quiet;
            case "running":return active;
            case "stopped":return !active;
            default:return true;
        }
    }
}
}
