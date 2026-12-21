using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows.Forms;

namespace PanelDesktop {
internal static class Win {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] internal struct Startup {
        internal uint cb; internal string reserved,desktop,title; internal uint x,y,sx,sy,cx,cy,fill,flags;
        internal ushort show,cb2; internal IntPtr reserved2,input,output,error;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct Child {internal IntPtr process,thread;internal uint pid,tid;}
    [StructLayout(LayoutKind.Sequential)] internal struct Accounting {internal long user,kernel,periodUser,periodKernel;internal uint faults,total,active,ended;}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] internal static extern IntPtr CreateJobObject(IntPtr sa,string name);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] internal static extern IntPtr OpenJobObject(uint access,bool inherit,string name);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool QueryInformationJobObject(IntPtr job,int type,out Accounting info,int size,IntPtr returned);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool AssignProcessToJobObject(IntPtr job,IntPtr proc);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool TerminateJobObject(IntPtr job,uint status);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool TerminateProcess(IntPtr process,uint code);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] internal static extern bool CreateProcess(string app,StringBuilder cmd,IntPtr pa,IntPtr ta,bool inherit,uint flags,IntPtr env,string cwd,ref Startup si,out Child child);
    [DllImport("kernel32.dll")] internal static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] internal static extern bool GetExitCodeProcess(IntPtr h,out uint code);
    [DllImport("kernel32.dll")] internal static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll")] internal static extern bool IsProcessInJob(IntPtr proc,IntPtr job,out bool belongs);
    internal delegate bool EnumProc(IntPtr w,IntPtr data);
    [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc fn,IntPtr data);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(IntPtr hwnd,int cmd);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    internal static Exception Error(){return new Win32Exception(Marshal.GetLastWin32Error());}
}
internal sealed class Running : IDisposable {
    internal Entry Entry;internal IntPtr Job,Process;internal bool Background;internal long Deadline;internal bool RestartRequested;
    internal bool Alive(){
        Win.Accounting info;if(!Win.QueryInformationJobObject(Job,1,out info,Marshal.SizeOf(typeof(Win.Accounting)),IntPtr.Zero))throw Win.Error();
        return info.active!=0;
    }
    public void Dispose(){if(Process!=IntPtr.Zero){Win.CloseHandle(Process);Process=IntPtr.Zero;}if(Job!=IntPtr.Zero){Win.CloseHandle(Job);Job=IntPtr.Zero;}}
}
internal sealed class Runner : IDisposable {
    internal Action<Entry,string> Log;internal Action<Entry> Started,Ended;internal Func<Entry,bool> Allowed;
    readonly Dictionary<string,Running> running=new Dictionary<string,Running>();
    sealed class Pending{internal Entry App;internal long Due;internal int Attempts;}
    readonly Dictionary<string,Pending> waiting=new Dictionary<string,Pending>();
    readonly Dictionary<string,DateTime> externalRestarts=new Dictionary<string,DateTime>();
    readonly HashSet<string> external=new HashSet<string>();
    static string JobName(Entry e){return @"Local\5qdPanel-"+WindowsIdentity.GetCurrent().User.Value+"-"+e.Id;}
    internal bool Owns(Entry e){return running.ContainsKey(e.Id);}
    internal bool PendingStart(Entry e){return waiting.ContainsKey(e.Id)||externalRestarts.ContainsKey(e.Id);}
    internal bool Other(Entry e){return external.Contains(e.Id);}
    internal bool Active(Entry e){return Owns(e)||Other(e);}
    internal void Adopt(IEnumerable<Entry> entries){
        foreach(var e in entries){
            if(running.ContainsKey(e.Id))continue;
            var h=Win.OpenJobObject(0x0004|0x0008,false,JobName(e));if(h==IntPtr.Zero)continue;
            var r=new Running{Entry=e,Job=h,Background=false};
            if(r.Alive())running.Add(e.Id,r);else r.Dispose();
        }
    }
    internal void Detect(IEnumerable<Entry> apps,bool notify=false){
        var entries=apps as IList<Entry>??apps.ToList();
        var paths=new Dictionary<string,List<Entry>>(StringComparer.OrdinalIgnoreCase);
        foreach(var entry in entries){
            if(Owns(entry)||String.IsNullOrEmpty(entry.Path)||!String.Equals(Path.GetExtension(entry.Path),".exe",StringComparison.OrdinalIgnoreCase))continue;
            string name=Path.GetFileNameWithoutExtension(entry.Path);
            List<Entry> group;
            if(!paths.TryGetValue(name,out group))paths[name]=group=new List<Entry>();
            group.Add(entry);
        }
        if(paths.Count==0&&external.Count==0)return;
        var previous=notify?new HashSet<string>(external):null;
        // A single snapshot for the profile. Resolve full paths only for matching names.
        var processes=paths.Count==0?null:Process.GetProcesses();
        external.Clear();
        if(processes!=null)foreach(var proc in processes)using(proc){
            try{
                List<Entry> group;
                if(!paths.TryGetValue(proc.ProcessName,out group)||proc.SessionId!=SessionId)continue;
                string actual=proc.MainModule.FileName;
                foreach(var e in group)if(String.Equals(Path.GetFullPath(e.Path),actual,StringComparison.OrdinalIgnoreCase))external.Add(e.Id);
            }catch(Win32Exception){} catch(InvalidOperationException){} catch(NotSupportedException){}
        }
        if(notify)foreach(var e in entries){
            if(Other(e)&&!previous.Contains(e.Id)&&Started!=null)Started(e);
            if(!Active(e)&&previous.Contains(e.Id)&&Ended!=null)Ended(e);
        }
    }
    static readonly int SessionId=Process.GetCurrentProcess().SessionId;
    bool CloseExternal(Entry e){
        bool closed=false;
        foreach(var proc in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(e.Path)))using(proc){
            try{
                if(proc.SessionId==SessionId&&String.Equals(proc.MainModule.FileName,Path.GetFullPath(e.Path),StringComparison.OrdinalIgnoreCase))
                    closed|=proc.CloseMainWindow();
            }catch(InvalidOperationException){}catch(Win32Exception){}
        }
        if(!closed)throw new IOException("У внешнего приложения нет доступного окна для штатного закрытия.");
        Log(e,"отправлен запрос закрытия");return closed;
    }
    internal void Queue(Entry e,int sec){
        if(!Owns(e)&&!PendingStart(e)&&!Other(e)&&Allowed(e)){waiting[e.Id]=new Pending{App=e,Due=DateTime.UtcNow.AddSeconds(sec).Ticks};}
    }
    internal void Cancel(Entry e){waiting.Remove(e.Id);externalRestarts.Remove(e.Id);}
    internal void Start(Entry e){Start(e,0);}
    void Start(Entry e,int attempts){
        waiting.Remove(e.Id);
        if(Owns(e)||!Allowed(e))return;
        Detect(new[]{e}.Concat(currentEntries()).GroupBy(x=>x.Id).Select(g=>g.First()));
        if(Other(e)){Log(e,"уже открыта другим процессом");return;}
        try{
            if(!Store.ValidPath(e.Path)||!File.Exists(e.Path))throw new FileNotFoundException("Укажи существующий EXE, BAT или CMD.",e.Path);
            string exe=Path.GetFullPath(e.Path),dir=String.IsNullOrWhiteSpace(e.WorkDir)?Path.GetDirectoryName(exe):e.WorkDir;
            if(!Directory.Exists(dir))throw new DirectoryNotFoundException(dir);
            bool script=!String.Equals(Path.GetExtension(exe),".exe",StringComparison.OrdinalIgnoreCase);
            string cmd;
            if(script){
                if(exe.Contains("%")||!String.IsNullOrWhiteSpace(e.Arguments))throw new IOException("Для BAT/CMD аргументы задай в самом файле. Символ % в пути к сценарию не поддерживается.");
                string scriptPath=exe;exe=Path.Combine(Environment.SystemDirectory,"cmd.exe");cmd="\""+exe+"\" /d /v:off /s /c \"\""+scriptPath+"\"\"";
            }else cmd="\""+exe+"\""+(String.IsNullOrWhiteSpace(e.Arguments)?"":" "+e.Arguments);
            var r=new Running{Entry=e,Background=e.Hidden,Deadline=DateTime.UtcNow.AddSeconds(4).Ticks};
            r.Job=Win.CreateJobObject(IntPtr.Zero,JobName(e));if(r.Job==IntPtr.Zero)throw Win.Error();
            Win.Child child=new Win.Child();
            try{
                if(r.Alive()){running.Add(e.Id,r);return;}
                var si=new Win.Startup{cb=(uint)Marshal.SizeOf(typeof(Win.Startup)),flags=e.Hidden?1u:0u,show=0};
                if(!Win.CreateProcess(exe,new StringBuilder(cmd,32767),IntPtr.Zero,IntPtr.Zero,false,4u|(e.HideConsole?0x08000000u:0u),IntPtr.Zero,dir,ref si,out child))throw Win.Error();
                r.Process=child.process;
                if(!Win.AssignProcessToJobObject(r.Job,child.process)||Win.ResumeThread(child.thread)==UInt32.MaxValue){var err=Win.Error();Win.TerminateProcess(child.process,1);throw err;}

                running.Add(e.Id,r);
            }catch{r.Dispose();throw;}finally{if(child.thread!=IntPtr.Zero)Win.CloseHandle(child.thread);}

        }catch(Exception ex){Log(e,"ошибка запуска: "+ex.Message);Retry(e,attempts);if(attempts==0)throw;return;}
        Log(e,"запущена");if(Started!=null)Started(e);
    }
    internal Func<IEnumerable<Entry>> currentEntries;
    void Retry(Entry e,int attempts){
        if(e.Retry&&attempts<e.Attempts&&Allowed(e)){waiting[e.Id]=new Pending{App=e,Attempts=attempts+1,Due=DateTime.UtcNow.AddSeconds(e.RetryDelay).Ticks};Log(e,"повтор через "+e.RetryDelay+" с");}
    }
    internal void Restart(Entry e){
        Running r;
        if(!running.TryGetValue(e.Id,out r)){if(Other(e)){CloseExternal(e);externalRestarts[e.Id]=DateTime.UtcNow.AddSeconds(15);}else Start(e);return;}
        if(!Win.TerminateJobObject(r.Job,0))throw Win.Error();
        r.RestartRequested=true;
    }
    internal void Stop(Entry e){
        Cancel(e);Running r;if(!running.TryGetValue(e.Id,out r)){if(Other(e))CloseExternal(e);return;}
        if(!Win.TerminateJobObject(r.Job,0))throw Win.Error();
        r.Dispose();running.Remove(e.Id);Log(e,"остановлена");if(Ended!=null)Ended(e);
    }
    internal void Show(Entry e){
        Running r;if(!running.TryGetValue(e.Id,out r))return;r.Background=false;Windows(r,true);
    }
    static void Windows(Running r,bool show){
        Win.EnumWindows(delegate(IntPtr h,IntPtr unused){
            if(show||Win.IsWindowVisible(h)){
                uint pid;Win.GetWindowThreadProcessId(h,out pid);IntPtr proc=Win.OpenProcess(0x1000,false,pid);
                if(proc!=IntPtr.Zero){try{bool ours;if(Win.IsProcessInJob(proc,r.Job,out ours)&&ours)Win.ShowWindowAsync(h,show?5:0);}finally{Win.CloseHandle(proc);}}
            }
            return true;
        },IntPtr.Zero);
    }
    internal void Tick(){
        long now=DateTime.UtcNow.Ticks;
        if(running.Count>0)foreach(var r in running.Values.ToList()){
            if(!r.Alive()){
                uint code=0;if(r.Process!=IntPtr.Zero)Win.GetExitCodeProcess(r.Process,out code);
                running.Remove(r.Entry.Id);r.Dispose();Log(r.Entry,"завершена · код "+code);
                if(r.RestartRequested){waiting[r.Entry.Id]=new Pending{App=r.Entry,Due=DateTime.UtcNow.AddMilliseconds(250).Ticks};}
                if(Ended!=null)Ended(r.Entry);continue;
            }

            if(r.Background){Windows(r,false);if(DateTime.UtcNow.Ticks>=r.Deadline)r.Background=false;}
        }
        if(externalRestarts.Count>0)foreach(var id in externalRestarts.Keys.ToList()){
            var e=currentEntries().FirstOrDefault(x=>x.Id==id);
            if(e==null||DateTime.UtcNow>=externalRestarts[id]){externalRestarts.Remove(id);if(e!=null)Log(e,"перезапуск отменён: приложение ещё не закрылось");continue;}
            if(!Other(e)){externalRestarts.Remove(id);Queue(e,0);}
        }
        if(waiting.Count>0)foreach(var p in waiting.Values.Where(x=>x.Due<=now).ToList())if(waiting.ContainsKey(p.App.Id)){try{Start(p.App,p.Attempts);}catch(Exception){}}
    }
    public void Dispose(){foreach(var r in running.Values)r.Dispose();running.Clear();waiting.Clear();}
}
}
