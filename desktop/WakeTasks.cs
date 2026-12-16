using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace PanelDesktop {
internal sealed class WakeTasks {
    const string Marker=PanelUI.Compatibility.LegacyName+"."+Store.ProductId;
    readonly string folderName="UtilitySetup-"+Store.ProductId;
    string last=null;
    internal void Sync(Settings data,string exe){
        var profile=data.Active;
        var desired=profile.Rules.Where(r=>r.Wake&&r.Enabled&&Automation.Wakeable(r.Kind)&&(r.Kind!="lifetime"||r.DueUtc>0||r.PendingUtc>0)).ToDictionary(r=>r.Id);
        var signature=exe+"|"+profile.Id+"|"+String.Join("|",desired.Values.OrderBy(r=>r.Id).Select(Key));
        if(signature==last)return;
        dynamic svc=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
        try{
            svc.Connect();dynamic root=svc.GetFolder("\\"),folder;
            try{folder=svc.GetFolder("\\"+folderName);}
            catch(Exception e){
                if(e.HResult!=unchecked((int)0x80070002)&&e.HResult!=unchecked((int)0x80070003))throw;
                if(desired.Count==0){last=signature;return;}folder=root.CreateFolder(folderName,null);
            }
            var existing=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(dynamic task in folder.GetTasks(1)){
                if((string)task.Definition.RegistrationInfo.Source==Marker)existing[(string)task.Name]=(string)task.Definition.RegistrationInfo.Description;
            }
            foreach(string id in existing.Keys.Where(x=>!desired.ContainsKey(x)).ToList())folder.DeleteTask(id,0);
            using(var user=WindowsIdentity.GetCurrent()){
                foreach(var kv in desired){
                    var r=kv.Value;string description=profile.Id+"|"+exe+"|"+Key(r);string old;
                    if(existing.TryGetValue(r.Id,out old)&&old==description)continue;
                    dynamic def=svc.NewTask(0);def.RegistrationInfo.Source=Marker;def.RegistrationInfo.Description=description;
                    def.Principal.UserId=user.User.Value;def.Principal.LogonType=3;def.Principal.RunLevel=0;
                    def.Settings.DisallowStartIfOnBatteries=false;def.Settings.StopIfGoingOnBatteries=false;def.Settings.StartWhenAvailable=true;
                    def.Settings.ExecutionTimeLimit="PT0S";def.Settings.MultipleInstances=2;
                    bool pending=r.PendingUtc>0;dynamic trigger=def.Triggers.Create(pending?1:r.Kind=="logon"?9:r.Kind=="daily"?2:1);
                    if(r.Kind=="logon"&&!pending)trigger.UserId=user.User.Value;
                    else {
                    long due=pending?r.PendingUtc:r.Kind=="daily"?Store.NextDaily(r.Clock,DateTime.Now):r.DueUtc;
                    if(due<=DateTime.UtcNow.Ticks)due=DateTime.UtcNow.AddSeconds(3).Ticks;
                    trigger.StartBoundary=new DateTime(due,DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd'T'HH:mm:ss",CultureInfo.InvariantCulture);
                    if(r.Kind=="daily"&&!pending)trigger.DaysInterval=(short)1;
                    if(r.Kind=="interval"&&!pending)trigger.Repetition.Interval="PT"+r.Minutes.ToString(CultureInfo.InvariantCulture)+"M";
                    }
                    dynamic action=def.Actions.Create(0);action.Path=exe;action.WorkingDirectory=Path.GetDirectoryName(exe);action.Arguments="--wake "+profile.Id+" "+r.Id;
                    folder.RegisterTaskDefinition(r.Id,def,existing.ContainsKey(r.Id)?6:2,user.User.Value,null,3,null);
                }
            }
            last=signature;
        }finally{Marshal.FinalReleaseComObject(svc);}
    }
    static string Key(Rule r){return r.Id+"|"+r.PendingUtc+"|"+r.Kind+"|"+r.Clock+"|"+r.Minutes+"|"+(r.Kind=="once"||r.Kind=="at"||r.Kind=="lifetime"?r.DueUtc:0);}
}
}
