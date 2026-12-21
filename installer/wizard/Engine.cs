using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Security.Principal;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace UtilitySetup {
internal sealed class Changes {
    readonly Stack<Action> undo=new Stack<Action>();
    readonly List<Action> discard=new List<Action>();
    public void Remember(Action a){undo.Push(a);}
    public void Dir(string p) {
        Paths.Check(p);if(Directory.Exists(p))return;
        Dir(Path.GetDirectoryName(p));Directory.CreateDirectory(p);Remember(delegate{Paths.EmptyDirs(p);});
    }
    public void MoveAside(string p,bool directory=false) {
        Paths.Check(p);
        if(directory ? !Directory.Exists(p) : !File.Exists(p))return;
        string bak=p+"."+Guid.NewGuid().ToString("N")+".previous";
        if(directory) {
            foreach(var f in Paths.Walk(p)){} // Refuse to traverse links during subsequent disposal.
            Directory.Move(p,bak);Remember(delegate{Directory.Move(bak,p);});
            discard.Add(delegate{foreach(var f in Paths.Walk(bak)){} Directory.Delete(bak,true);});
        } else {
            File.Move(p,bak);Remember(delegate{File.Move(bak,p);});
            discard.Add(delegate{File.Delete(bak);});
        }
    }
    public void Put(string p,Action<string> write) {
        Dir(Path.GetDirectoryName(p));Paths.Check(p);
        string tmp=Path.Combine(Path.GetDirectoryName(p),".setup-"+Guid.NewGuid().ToString("N")+Path.GetExtension(p));
        try {write(tmp);MoveAside(p);File.Move(tmp,p);Remember(delegate{File.Delete(p);});}
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public void Value(string sub,string name,object value,RegistryValueKind kind) {
        bool existed;object old=null;RegistryValueKind previous=kind;
        using(var k=Registry.CurrentUser.OpenSubKey(sub)){existed=k!=null;if(k!=null){old=k.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);if(old!=null)previous=k.GetValueKind(name);}}
        if(value==null&&old==null)return;
        Remember(delegate{
            using(var k=Registry.CurrentUser.CreateSubKey(sub)){if(old==null)k.DeleteValue(name,false);else k.SetValue(name,old,previous);}
            if(!existed)DeleteEmptyKey(sub);
        });
        using(var k=Registry.CurrentUser.CreateSubKey(sub)){if(value==null)k.DeleteValue(name,false);else k.SetValue(name,value,kind);}
    }
    public static void DeleteEmptyKey(string s){bool empty;using(var k=Registry.CurrentUser.OpenSubKey(s)){empty=k!=null&&k.ValueCount==0&&k.SubKeyCount==0;}if(empty)Registry.CurrentUser.DeleteSubKey(s,false);}
    public string Finish(bool commit){
        var errors=new List<string>();
        foreach(var a in commit?(IEnumerable<Action>)discard:undo)try{a();}catch(Exception e){errors.Add(e.Message);}
        return String.Join("\n",errors);
    }
}
public sealed class Engine {
    public readonly string Self; public readonly Product P; public readonly Package Package;
    public Action<int,string> Progress; public CancellationToken Token;
    public Engine(Product p,Package package,string self){P=p;Package=package;Self=self;}
    public string StatePath{get{return Path.Combine(P.Base,"state.json");}}
    string Maintenance{get{return Path.Combine(P.Base,"Maintenance.exe");}}
    string Arp{get{return @"Software\Microsoft\Windows\CurrentVersion\Uninstall\UtilitySetup-"+P.Key;}}
    const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static bool IsStartup(object value,State s){
        string path=Quoted(Target(s));return String.Equals(value as string,path,StringComparison.OrdinalIgnoreCase)||String.Equals(value as string,path+" --logon",StringComparison.OrdinalIgnoreCase);
    }
    public State Read(){
        Paths.Check(StatePath);if(!File.Exists(StatePath))return null;
        var s=Paths.Json.Deserialize<State>(File.ReadAllText(StatePath));s.product.Validate();
        if(s.product.Key!=P.Key)throw new IOException("Product identity mismatch.");
        s.directory=Paths.Full(s.directory);ValidateDirectory(s.directory);
        s.startup=IsStartup(Reg(Run,"UtilitySetup-"+P.Key),s);
        return s;
    }
    public void ValidateDirectory(string dir){
        string p=Paths.Full(dir);
        if(p.Length<4 || new DriveInfo(Path.GetPathRoot(p)).DriveType!=DriveType.Fixed)throw new IOException("Choose a folder on a local fixed drive.");
        Paths.Check(p);
        foreach(var root in new[]{P.Base,P.Data(true),P.Data(false),Path.GetTempPath(),Environment.GetFolderPath(Environment.SpecialFolder.Windows)}) {
            if(Paths.Under(p,root)||Paths.Under(root,p))throw new IOException("Choose a separate application folder.");
        }
    }
    long? configBudget;
    public Dictionary<string,long> DiskNeeds(string directory,bool updating,bool refresh=false){
        var needs=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
        string appDrive=Path.GetPathRoot(Paths.Full(directory)),stateDrive=Path.GetPathRoot(P.Base);
        needs[appDrive]=checked(P.files.Sum(f=>f.size)+2L*1024*1024);
        long system=checked(new FileInfo(Self).Length+Paths.Json.Serialize(P).Length*4L+2L*1024*1024);
        if(updating){
            if(refresh || !configBudget.HasValue){
                long n=65536;
                foreach(string root in new[]{P.Data(true),P.Data(false)}){
                    if(!Directory.Exists(root))continue;
                    foreach(string f in Paths.Walk(root)){long bytes=new FileInfo(f).Length;n=checked(n+bytes+bytes/100+4096);}
                }
                configBudget=n;
            }
            system=checked(system+configBudget.Value);
        }
        long existing;needs.TryGetValue(stateDrive,out existing);needs[stateDrive]=checked(existing+system);
        return needs;
    }
    void Report(int n,string label){Token.ThrowIfCancellationRequested();if(Progress!=null)Progress(n,label);}
    [StructLayout(LayoutKind.Sequential)] struct SystemInfo {
        public ushort architecture,reserved; public uint pageSize; public IntPtr min,max,mask;
        public uint processors,type,granularity; public ushort level,revision;
    }
    [DllImport("kernel32.dll")] static extern void GetNativeSystemInfo(out SystemInfo info);
    static bool NativeX64(){SystemInfo info;GetNativeSystemInfo(out info);return info.architecture==9;}
    public static bool Compatible(){
        using(var k=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")){
            int build;return k!=null&&Environment.Is64BitProcess&&NativeX64()&&
            String.Equals(k.GetValue("InstallationType") as string,"Client",StringComparison.OrdinalIgnoreCase)&&
            Int32.TryParse(k.GetValue("CurrentBuildNumber") as string,out build)&&build>=22000;
        }
    }
    void Copy(Stream src,Stream dst,Action<int> onBytes=null){
        byte[] b=new byte[131072];int n;while((n=src.Read(b,0,b.Length))>0){Token.ThrowIfCancellationRequested();dst.Write(b,0,n);if(onBytes!=null)onBytes(n);}
    }
    void Backup(string destination,bool includeOld,State s){
        Paths.Check(destination);
        foreach(var source in new[]{P.Base,P.Data(true),P.Data(false),s.directory})
            if(Paths.Under(destination,source) && !(Paths.Under(destination,Path.Combine(P.Base,"Backups"))&&!includeOld))throw new IOException("Choose an export destination outside the application and its data.");
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        string tmp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var zip=new ZipArchive(output,ZipArchiveMode.Create)){
                foreach(var pair in new[]{new[]{"roaming",P.Data(true)},new[]{"local",P.Data(false)},new[]{"backups",Path.Combine(P.Base,"Backups")}}){
                    if((pair[0]=="backups"&&!includeOld)||!Directory.Exists(pair[1]))continue;
                    foreach(var f in Paths.Walk(pair[1]))using(var src=File.OpenRead(f))using(var stream=zip.CreateEntry(pair[0]+"/"+f.Substring(pair[1].Length+1).Replace('\\','/')).Open())Copy(src,stream);
                }
                using(var w=new StreamWriter(zip.CreateEntry("installation.json").Open()))w.Write(Paths.Json.Serialize(s));
            }
            Token.ThrowIfCancellationRequested();
            if(File.Exists(destination))File.Replace(tmp,destination,null);else File.Move(tmp,destination);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    static string LinkPath(bool desktop,string name){return Path.Combine(Environment.GetFolderPath(desktop?Environment.SpecialFolder.DesktopDirectory:Environment.SpecialFolder.Programs),name+".lnk");}
    static string Target(State s){return Path.Combine(s.directory,s.product.entry.Replace('/','\\'));}
    static string Quoted(string s){return "\""+s+"\"";}
    static object Reg(string sub,string name){using(var k=Registry.CurrentUser.OpenSubKey(sub))return k==null?null:k.GetValue(name);}
    static bool IsManagedShortcut(dynamic shell,string path,State owner) {
        if(!File.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
        Paths.Check(Path.GetDirectoryName(path));
        try {
            dynamic link=shell.CreateShortcut(path);
            try {
                string target=(string)link.TargetPath;
                return !String.IsNullOrEmpty(target) && Path.IsPathRooted(target) &&
                    Paths.Equal(target,Target(owner)) && String.IsNullOrEmpty((string)link.Arguments) &&
                    (string)link.Description==owner.product.name;
            } finally { Marshal.FinalReleaseComObject(link); }
        } catch(COMException) { return false; }
          catch(ArgumentException) { return false; }
          catch(NotSupportedException) { return false; }
    }

    int CreateShortcut(Changes tx,dynamic shell,State next,bool desktop,int preferred) {
        string folder=Path.GetDirectoryName(LinkPath(desktop,next.product.name));
        tx.Dir(folder);
        string temporary=Path.Combine(folder,".setup-"+Guid.NewGuid().ToString("N")+".lnk");
        try {
            dynamic link=shell.CreateShortcut(temporary);
            try {
                link.TargetPath=Target(next);
                link.WorkingDirectory=Path.GetDirectoryName(Target(next));
                link.Description=next.product.name;
                link.Save();
            } finally { Marshal.FinalReleaseComObject(link); }
            int slot=preferred;
            for(int fallback=0; ; fallback=checked(fallback+1)) {
                Token.ThrowIfCancellationRequested();
                string path=LinkPath(desktop,State.ShortcutName(next.product.name,slot));
                // Move without replacement also protects a link created after the name check.
                if(!File.Exists(path) && !Directory.Exists(path)) {
                    try {
                        File.Move(temporary,path);
                        tx.Remember(delegate{File.Delete(path);});
                        return slot;
                    } catch(IOException ex) {
                        int code=ex.HResult & 0xffff;
                        if(code!=80 && code!=183 && !Directory.Exists(path))throw;
                    }
                }
                if(fallback==preferred)fallback=checked(fallback+1);
                slot=fallback;
            }
        } finally { if(File.Exists(temporary))File.Delete(temporary); }
    }

    void Shortcuts(Changes tx,State old,State next,bool desktop) {
        bool had=old!=null && (desktop?old.desktop:old.menu);
        bool wanted=next!=null && (desktop?next.desktop:next.menu);
        if(!had && !wanted)return;
        int previous=had ? Math.Max(0,desktop?old.desktopSlot:old.menuSlot) : 0;
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        try {
            if(had) {
                string path=LinkPath(desktop,State.ShortcutName(old.product.name,previous));
                if(IsManagedShortcut(shell,path,old))tx.MoveAside(path);
            }
            if(wanted) {
                int preferred=had && old.product.name==next.product.name ? previous : 0;
                int slot=CreateShortcut(tx,shell,next,desktop,preferred);
                if(desktop)next.desktopSlot=slot;else next.menuSlot=slot;
            }
        } finally { Marshal.FinalReleaseComObject(shell); }
    }
    void Integrate(Changes tx,State old,State next){
        Shortcuts(tx,old,next,true);Shortcuts(tx,old,next,false);
        string runKey="UtilitySetup-"+P.Key;object r=Reg(Run,runKey);
        bool owns=old!=null&&IsStartup(r,old);
        if(next!=null&&next.startup){
            if(r!=null&&!owns)throw new IOException("Startup entry collision.");
            tx.Value(Run,runKey,Quoted(Target(next))+" --logon",RegistryValueKind.String);
        }else if(owns)tx.Value(Run,runKey,null,RegistryValueKind.String);
        string uninstall=Quoted(Maintenance)+" --uninstall";
        using(var key=Registry.CurrentUser.OpenSubKey(Arp))
            if(key!=null&&(old==null||!String.Equals(key.GetValue("UninstallString") as string,uninstall,StringComparison.OrdinalIgnoreCase)))throw new IOException("Uninstall registration collision.");
        foreach(var kv in new Dictionary<string,object>{{"DisplayName",P.name},{"DisplayVersion",P.version},{"InstallLocation",next==null?null:next.directory},{"DisplayIcon",next==null?null:Quoted(Target(next))+",0"},{"UninstallString",uninstall},{"NoModify",1},{"NoRepair",1}}){
            tx.Value(Arp,kv.Key,next==null?null:kv.Value,kv.Value is int?RegistryValueKind.DWord:RegistryValueKind.String);
        }
    }
    void UpdateTasks(Changes tx,State old,State next) {
        dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
        try{
            service.Connect();dynamic folder;
            string folderName="UtilitySetup-"+P.Key;
            try{folder=service.GetFolder("\\"+folderName);}catch(Exception ex){if(ex.HResult==unchecked((int)0x80070002)||ex.HResult==unchecked((int)0x80070003))return;throw;}
            var names=new List<string>();foreach(dynamic task in folder.GetTasks(1))names.Add((string)task.Name);
            var owned=new HashSet<string>(old.product.files.Where(f=>f.path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)).Select(f=>Path.GetFullPath(Path.Combine(old.directory,f.path))),StringComparer.OrdinalIgnoreCase);
            foreach(string name in names){
                dynamic t=folder.GetTask(name), def=t.Definition;
                string account=(string)def.Principal.UserId;
                bool ours=(int)def.Actions.Count>0 && (int)def.Principal.LogonType==3 && !String.IsNullOrEmpty(account);
                if(ours){
                    try{
                        var owner=account.StartsWith("S-1-",StringComparison.OrdinalIgnoreCase)?new SecurityIdentifier(account):(SecurityIdentifier)new NTAccount(account).Translate(typeof(SecurityIdentifier));
                        using(var current=WindowsIdentity.GetCurrent())ours=owner.Equals(current.User);
                    }catch(IdentityNotMappedException){ours=false;}
                }
                foreach(dynamic action in def.Actions){if((int)action.Type!=0){ours=false;break;}string path=Environment.ExpandEnvironmentVariables((string)action.Path).Trim('"');if(!Path.IsPathRooted(path)||!owned.Contains(Path.GetFullPath(path)))ours=false;}
                if(!ours)continue;
                string xml=t.Xml,user=def.Principal.UserId;
                if(next!=null){
                    string source=def.RegistrationInfo.Source;
                    if(String.IsNullOrEmpty(source)||!source.EndsWith("."+P.Key,StringComparison.Ordinal)||(int)def.Actions.Count!=1)continue;
                    dynamic action=def.Actions.Item(1);
                    if(!Paths.Equal((string)action.Path,Target(old)))continue;
                    Guid rule;
                    if(!Guid.TryParseExact(name,"N",out rule)||!System.Text.RegularExpressions.Regex.IsMatch((string)action.Arguments??"","^--wake [a-fA-F0-9]{32} "+name+"$"))continue;
                    def.RegistrationInfo.Source="5qdPanel."+P.Key;
                    action.Path=Target(next);action.WorkingDirectory=Path.GetDirectoryName(Target(next));
                    string description=def.RegistrationInfo.Description;
                    if(description!=null)def.RegistrationInfo.Description=description.Replace("|"+Target(old)+"|","|"+Target(next)+"|");
                    folder.RegisterTaskDefinition(name,def,4,user,null,3,null);
                    tx.Remember(delegate{folder.RegisterTask(name,xml,4,user,null,3,null);});
                    continue;
                }
                folder.DeleteTask(name,0);
                tx.Remember(delegate{folder.RegisterTask(name,xml,2,user,null,3,null);});
            }
            if(next==null && folder.GetTasks(1).Count==0&&folder.GetFolders(0).Count==0){
                dynamic root=service.GetFolder("\\");root.DeleteFolder(folderName,0);
                tx.Remember(delegate{folder=root.CreateFolder(folderName,null);});
            }
        }finally{/* Task COM objects can be referenced by rollback actions. */}
    }
    void CheckStopped(State s){
        if(s==null)return;
        var owned=new HashSet<string>(s.product.files.Where(f=>f.path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)).Select(f=>Path.GetFullPath(Path.Combine(s.directory,f.path))),StringComparer.OrdinalIgnoreCase);
        foreach(var p in Process.GetProcesses())using(p){
            string exe;try{exe=p.MainModule.FileName;}catch(System.ComponentModel.Win32Exception){continue;}catch(InvalidOperationException){continue;}
            if(owned.Contains(exe)) throw new IOException("Close the application and its background process: "+p.ProcessName);
        }
    }
    void CleanFolders(State old) {
        if(old==null)return;
        var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var f in old.product.files)for(string d=Path.GetDirectoryName(Path.GetFullPath(Path.Combine(old.directory,f.path)));Paths.Under(d,old.directory);d=Path.GetDirectoryName(d)){paths.Add(d);if(Paths.Equal(d,old.directory))break;}
        foreach(var d in paths.OrderByDescending(x=>x.Length))Paths.EmptyDirs(d);
    }
    public string Execute(State next,bool purge,string export){
        if(!Compatible())throw new PlatformNotSupportedException("Windows 11 x64 required.");
        using(var mutex=new Mutex(false,@"Local\UtilitySetup-"+P.Key)){
            bool acquired;try{acquired=mutex.WaitOne(0);}catch(AbandonedMutexException){acquired=true;}
            if(!acquired)throw new IOException("Another installation is running.");
            try{return Change(next,purge,export);}finally{mutex.ReleaseMutex();}
        }
    }
    string Change(State next,bool purge,string export){
        State old=Read();CheckStopped(old);
        if(next==null && old==null)throw new IOException("Installation record not found.");
        var tx=new Changes();var warnings=new List<string>();
        try {
            Report(2,"prepare");
            if(next!=null){
                ValidateDirectory(next.directory);
                if(old!=null&&(!Paths.Equal(old.directory,next.directory)||!P.CanUpgradeFrom(old.product)))throw new IOException("Upgrade path or version mismatch.");
                if(old==null&&Directory.Exists(next.directory)&&Directory.EnumerateFileSystemEntries(next.directory).Any())throw new IOException("The destination must be empty.");
                foreach(var volume in DiskNeeds(next.directory,old!=null,true))if(new DriveInfo(volume.Key).AvailableFreeSpace<volume.Value)throw new IOException("Insufficient free disk space: "+volume.Key);
                if(old!=null){
                    Report(6,"backup");Backup(Path.Combine(P.Base,"Backups","before-"+old.product.version+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".zip"),false,old);
                }
                var existing=new HashSet<string>(old==null?new string[0]:old.product.files.Select(x=>x.path),StringComparer.OrdinalIgnoreCase);
                var incoming=new HashSet<string>(P.files.Select(f=>f.path),StringComparer.OrdinalIgnoreCase);
                long total=Math.Max(1L,P.files.Sum(f=>f.size)),done=0;int last=-1;
                using(var stream=Package.Stream())using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
                    foreach(var f in P.files){
                        Token.ThrowIfCancellationRequested();
                        string dest=Path.Combine(next.directory,f.path);
                        if(File.Exists(dest)&&!existing.Contains(f.path))throw new IOException("Unmanaged file collision: "+dest);
                        tx.Put(dest,delegate(string tmp){
                            using(var input=zip.GetEntry("app/"+f.path).Open())using(var output=new FileStream(tmp,FileMode.CreateNew)){
                                Copy(input,output,delegate(int n){done+=n;int pc=10+(int)(70.0*done/total);if(pc!=last){last=pc;Report(pc,"files");}});
                            }
                            if(new FileInfo(tmp).Length!=f.size||!String.Equals(Paths.Hash(tmp),f.sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("SHA-256 mismatch: "+f.path);
                        });
                    }
                }
                if(old!=null)foreach(var f in old.product.files.Where(f=>!incoming.Contains(f.path)))tx.MoveAside(Path.Combine(old.directory,f.path));
                Report(83,"components");
                if(old==null&&(File.Exists(Maintenance)||File.Exists(StatePath)))throw new IOException("Maintenance file collision.");
                tx.Put(Maintenance, delegate(string tmp) {
                    using (var src = File.OpenRead(Self))
                    using (var dst = File.Create(tmp)) Copy(src, dst);
                });
            }else{
                if(!String.IsNullOrEmpty(export)){Report(4,"backup");Backup(export,true,old);}
                Report(10,"components");UpdateTasks(tx,old,null);
                int i=0;foreach(var f in old.product.files){
                    Report(15+(int)(60.0*i++/old.product.files.Length),"remove");tx.MoveAside(Path.Combine(old.directory,f.path));
                }
                if(purge)foreach(string dir in new[]{P.Data(true),P.Data(false),Path.Combine(P.Base,"Backups")})tx.MoveAside(dir,true);
                tx.MoveAside(Maintenance);tx.MoveAside(StatePath);
            }
            if(old!=null && next!=null && !Paths.Equal(Target(old),Target(next)))UpdateTasks(tx,old,next);
            Report(92,"integration");Integrate(tx,old,next);
            if(next!=null)tx.Put(StatePath,delegate(string tmp){File.WriteAllText(tmp,Paths.Json.Serialize(next));});
            Token.ThrowIfCancellationRequested();
        }catch(Exception e){
            if(Progress!=null)Progress(95,"rollback");
            string failures=tx.Finish(false);if(failures.Length!=0)throw new IOException(e.Message+"\nRollback: "+failures,e);throw;
        }
        string warning=tx.Finish(true);if(warning.Length>0)warnings.Add(warning);
        try{CleanFolders(old);if(next==null){Changes.DeleteEmptyKey(Arp);Paths.EmptyDirs(P.Base);}}catch(Exception e){warnings.Add(e.Message);}
        return String.Join("\n",warnings);
    }
}
}
