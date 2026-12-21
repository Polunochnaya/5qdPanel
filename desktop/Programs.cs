using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace PanelDesktop {
internal sealed partial class Desktop {
    void Programs(){
        pages.Children.Add(Ui.Row(Ui.Button("＋  Добавить",delegate{Edit(null);}),Ui.Button("Найти установленные",Discover)));
        var find=Ui.EntryBox(search);find.ToolTip="Поиск по названию или пути";var searchLabel=Ui.Text("Поиск по программам",12,"#BCAFC9");pages.Children.Add(searchLabel);pages.Children.Add(find);
        var list=new StackPanel{Margin=new Thickness(0,7,0,0)};pages.Children.Add(list);
        Action filter=delegate{
            list.Children.Clear();status.Clear();
            foreach(var e in P.Programs.Where(x=>(x.Name+" "+x.Path).IndexOf(search,StringComparison.CurrentCultureIgnoreCase)>=0)){
                list.Children.Add(ProgramCard(e,false));
            }
            if(list.Children.Count==0)list.Children.Add(Ui.Text("Программ с таким названием нет."));
        };
        find.TextChanged+=delegate{search=find.Text;filter();};filter();
    }
    Border ProgramCard(Entry e,bool compactRow){
        var controls=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        if(!compactRow){
            var edit=Ui.Button("⚙",delegate{Edit(e);});
            edit.ToolTip="Настройки приложения";edit.FontSize=18;controls.Children.Add(edit);
        }
        var toggle=new System.Windows.Controls.Primitives.ToggleButton{Style=(Style)Application.Current.FindResource("AppSwitch"),Margin=new Thickness(8,0,3,0)};
        System.Windows.Automation.AutomationProperties.SetName(toggle,"Переключить "+e.Name);
        controls.Children.Add(toggle);
        var left=new StackPanel();var name=Ui.Title(e.Name,compactRow?14:17);
        name.TextWrapping=TextWrapping.NoWrap;name.TextTrimming=TextTrimming.CharacterEllipsis;
        left.Children.Add(name);var state=Ui.Text("",compactRow?11:12,"#BAA8CA");left.Children.Add(state);
        var body=new DockPanel();
        FrameworkElement mark;
        if(compactRow){
            var assigned=data.Logos.FirstOrDefault(x=>x.Id==e.LogoId);
            var initial=Ui.Title(System.Globalization.StringInfo.GetNextTextElement(e.Name),16);
            initial.HorizontalAlignment=HorizontalAlignment.Center;
            mark=new Border{Child=assigned==null?(UIElement)initial:LogoGallery.Icon(assigned,28),Width=32,Height=32,
                VerticalAlignment=VerticalAlignment.Center,Background=SurfaceTheme.Get("IconSurface"),CornerRadius=new CornerRadius(7),Margin=new Thickness(0,0,10,0)};
            toggle.IsEnabled=!String.IsNullOrEmpty(e.Path);
        }else mark=LogoButton(e);
        DockPanel.SetDock(mark,Dock.Left);body.Children.Add(mark);body.Children.Add(Ui.Pair(left,controls));
        var card=Ui.Card(body);
        if(compactRow){
            card.Padding=new Thickness(8,5,5,5);card.Margin=new Thickness(0,0,0,4);
        }
        int previousState=-1;
        Action update=delegate{
            bool live=runner.Active(e),pending=Waiting(e);
            int nextState=(live?1:0)|(pending?2:0)|(String.IsNullOrEmpty(e.Path)?4:0);
            if(toggle.IsChecked!=(live||pending))toggle.IsChecked=live||pending;
            if(previousState==nextState)return;
            previousState=nextState;
            state.Text=String.IsNullOrEmpty(e.Path)?"Путь ещё не выбран":pending?"Ожидает запуска":live?"Работает":"Выключено";
            toggle.ToolTip=pending?"Отменить запуск":live?"Закрыть приложение":"Запустить приложение";
            Motion.Active(card,live);
        };
        toggle.Click+=delegate{try{Ui.Guard(delegate{Toggle(e);});}finally{update();}};
        update();status[e.Id]=update;
        if(!compactRow){
            QuickRemove(card,"Убрать «"+e.Name+"» из профиля",delegate{RemoveApp(e);});
            Reorder(card,P.Programs,e);
        }
        return card;
    }
    void Edit(Entry original){
        var e=original==null?new Entry():Store.Clone(original);var f=new FormBox(Window,original==null?"Добавить программу":e.Name);
        var name=f.Input("Название переключателя",e.Name);var path=f.Input("Исполняемый файл или сценарий",e.Path);
        f.Fields.Children.Add(Ui.Row(Ui.Button("Выбрать файл…",delegate{var d=new OpenFileDialog{Filter="Программы и сценарии|*.exe;*.bat;*.cmd",CheckFileExists=true};if(d.ShowDialog(f.Window)==true){path.Text=d.FileName;if(name.Text.Trim().Length==0)name.Text=Path.GetFileNameWithoutExtension(d.FileName);}})));
        var arg=f.Input("Аргументы запуска EXE",e.Arguments);var dir=f.Input("Рабочая папка (по умолчанию — папка программы)",e.WorkDir);
        var console=f.Check("Скрывать консоль при старте",e.HideConsole);var hidden=f.Check("Скрывать окно при старте (если поддерживается)",e.Hidden);
        if(original!=null&&runner.Owns(original))f.Fields.Children.Add(Ui.Button("Показать окна текущего запуска",delegate{runner.Show(original);}));
        var open=Automation.Basic(P,e,"open");var os=Automation.Basic(P,e,"logon");var lifetime=Automation.Basic(P,e,"lifetime");
        f.Label("Автоматизация");
        var login=f.Check("Запускать при открытии 5qdPanel",open!=null&&open.Enabled);
        var logon=f.Check("Запускать после входа в Windows",os!=null&&os.Enabled);
        var wake=f.Check("Вызывать закрытый 5qdPanel при входе в Windows",os==null||os.Wake);
        var delay=f.Input("Задержка при открытии 5qdPanel, секунд",(open==null?e.Delay:open.DelaySeconds).ToString());
        var osDelay=f.Input("Задержка после входа в Windows, секунд",(os==null?0:os.DelaySeconds).ToString());
        var retry=f.Check("Повторять запуск при ошибке",e.Retry);var pause=f.Input("Пауза перед повтором, секунд",e.RetryDelay.ToString());var tries=f.Input("Число повторных попыток",e.Attempts.ToString());
        var limit=f.Input("Остановить через столько минут (0 — отключено)",(lifetime==null||!lifetime.Enabled?0:lifetime.Minutes).ToString());var quiet=f.Check("Приостанавливать в режиме «Не беспокоить»",e.QuietPause);
        if(original!=null)f.Fields.Children.Add(Ui.Button("Дополнительные правила…",delegate{EditRule(null,original);}));
        if(original!=null)f.Fields.Children.Add(Ui.Button("Удалить из профиля",delegate{
            if(!Ui.Ask("Убрать «"+original.Name+"» и её правила из профиля?"))return;
            if(runner.Owns(original)){if(!Ui.Ask("Остановить запущенную из 5qdPanel программу перед удалением?"))return;runner.Stop(original);}
            runner.Cancel(original);Store.Drop(P,original);Save();KeysApply();f.Window.DialogResult=false;Draw();SetWidget();
        }));
        if(f.Run(delegate{
            e.Name=FormBox.Name(name);e.Path=Environment.ExpandEnvironmentVariables(path.Text.Trim().Trim('"'));
            if(!Store.ValidPath(e.Path)||!File.Exists(e.Path))throw new IOException("Выбери существующий файл EXE, BAT или CMD.");
            if(!String.Equals(Path.GetExtension(e.Path),".exe",StringComparison.OrdinalIgnoreCase)&&(arg.Text.Trim().Length>0||e.Path.Contains("%")))throw new IOException("Для BAT/CMD аргументы указываются внутри сценария. Путь должен быть без символа %.");
            e.WorkDir=Environment.ExpandEnvironmentVariables(dir.Text.Trim().Trim('"'));if(e.WorkDir.Length>0&&!Directory.Exists(e.WorkDir))throw new IOException("Рабочая папка не найдена.");
            e.Arguments=arg.Text;e.Hidden=hidden.IsChecked==true;e.HideConsole=console.IsChecked==true;e.Delay=FormBox.Number(delay,0,86400);
            e.Retry=retry.IsChecked==true;e.RetryDelay=FormBox.Number(pause,1,86400);e.Attempts=FormBox.Number(tries,0,50);int stop=FormBox.Number(limit,0,10080);int osSeconds=FormBox.Number(osDelay,0,86400);e.QuietPause=quiet.IsChecked==true;
            if(original!=null&&(runner.Owns(original)||runner.PendingStart(original)))throw new IOException("Сначала выключи программу или отмени отложенный запуск.");
            if(original==null)P.Programs.Add(e);else P.Programs[P.Programs.IndexOf(original)]=e;
            Automation.SetBasic(P,e,"open",login.IsChecked==true,e.Delay,1,false);
            Automation.SetBasic(P,e,"logon",logon.IsChecked==true,osSeconds,1,wake.IsChecked==true);
            Automation.SetBasic(P,e,"lifetime",stop>0,0,stop,lifetime!=null&&lifetime.Wake);Save();
        })){KeysApply();runner.Detect(P.Programs);Draw();SetWidget();}
    }
    static void FindLinks(string root,List<string> links){
        if(!Directory.Exists(root))return;
        try{
            foreach(string l in Directory.EnumerateFiles(root,"*.lnk"))links.Add(l);
            foreach(string child in Directory.EnumerateDirectories(root))if((File.GetAttributes(child)&FileAttributes.ReparsePoint)==0)FindLinks(child,links);
        }catch(UnauthorizedAccessException){}catch(IOException){}
    }
    static IEnumerable<KeyValuePair<string,string>> InstalledPaths(){
        var result=new List<KeyValuePair<string,string>>();
        foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32}){
            try{
                using(var root=RegistryKey.OpenBaseKey(hive,view))
                using(var apps=root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths")){
                    if(apps==null)continue;
                    foreach(string name in apps.GetSubKeyNames())using(var k=apps.OpenSubKey(name)){
                        string path=k==null?null:k.GetValue("") as string;
                        if(String.IsNullOrWhiteSpace(path))continue;
                        result.Add(new KeyValuePair<string,string>(Path.GetFileNameWithoutExtension(name),Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'))));
                    }
                }
            }catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
        }
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string discord=Path.Combine(local,"Discord");
        if(Directory.Exists(discord))foreach(string app in Directory.GetDirectories(discord,"app-*").OrderByDescending(Directory.GetLastWriteTimeUtc)){
            string path=Path.Combine(app,"Discord.exe");if(File.Exists(path)){result.Add(new KeyValuePair<string,string>("Discord",path));break;}
        }
        result.Add(new KeyValuePair<string,string>("Spotify",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Spotify","Spotify.exe")));
        return result;
    }
    void Discover(){
        var candidates=new SortedDictionary<string,string>(StringComparer.CurrentCultureIgnoreCase);var used=new HashSet<string>(P.Programs.Select(e=>e.Path),StringComparer.OrdinalIgnoreCase);
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var dialog=new FormBox(Window,"Найденные программы",570);dialog.Label("Отметь программы, которые хочешь добавить в этот профиль.");
        var checks=new List<Tuple<CheckBox,string,string>>();var pick=new StackPanel();dialog.Fields.Children.Add(pick);
        var message=Ui.Text("Чтение ярлыков меню «Пуск»…");pick.Children.Add(message);
        dialog.Window.ContentRendered+=delegate{dialog.Window.Dispatcher.BeginInvoke(new Action(delegate{Ui.Guard(delegate{
            var links=new List<string>();foreach(var dir in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms})FindLinks(Environment.GetFolderPath(dir),links);
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try{foreach(var link in links){dynamic lnk=null;try{
                lnk=shell.CreateShortcut(link);string target=Environment.ExpandEnvironmentVariables((string)lnk.TargetPath??"");string args=(string)lnk.Arguments??"";
                if(args.Length>0||!File.Exists(target)||!String.Equals(Path.GetExtension(target),".exe",StringComparison.OrdinalIgnoreCase)||used.Contains(target)||!seen.Add(target))continue;
                string label=Path.GetFileNameWithoutExtension(link);while(candidates.ContainsKey(label))label+=" ·";candidates[label]=target;
            }catch(COMException){}finally{if(lnk!=null)Marshal.FinalReleaseComObject(lnk);}}}finally{Marshal.FinalReleaseComObject(shell);}
            foreach(var info in InstalledPaths()){
                string path=info.Value;if(!File.Exists(path)||!String.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase)||used.Contains(path)||!seen.Add(path))continue;
                string label=info.Key;while(candidates.ContainsKey(label))label+=" ·";candidates[label]=path;
            }
            pick.Children.Clear();if(candidates.Count==0)pick.Children.Add(Ui.Text("Подходящих ярлыков не найдено. EXE или BAT можно добавить вручную."));
            foreach(var kv in candidates){var cb=new CheckBox{Content=kv.Key,ToolTip=kv.Value};pick.Children.Add(cb);checks.Add(Tuple.Create(cb,kv.Key,kv.Value));}
        });}));};
        if(dialog.Run(delegate{
            foreach(var x in checks.Where(a=>a.Item1.IsChecked==true)){
                var blank=P.Programs.FirstOrDefault(e=>e.Path.Length==0&&String.Equals(e.Name,x.Item2,StringComparison.CurrentCultureIgnoreCase));
                if(blank!=null)blank.Path=x.Item3;else P.Programs.Add(new Entry{Name=x.Item2,Path=x.Item3});
            }Save();
        },"Добавить выбранные")){Draw();SetWidget();}
    }
    void Profiles(){
        var f=new FormBox(Window,"Профили");
        var name=f.Input("Название текущего профиля",P.Name);
        f.Fields.Children.Add(Ui.Button("Создать пустой профиль",delegate{
            var sub=new FormBox(f.Window,"Новый профиль");var n=sub.Input("Название","Новый профиль");Profile created=null;
            if(sub.Run(delegate{created=new Profile{Name=FormBox.Name(n),Theme=P.Theme};data.Profiles.Add(created);})){Switch(created);f.Window.Close();}
        }));
        if(data.Profiles.Count>1)f.Fields.Children.Add(Ui.Button("Удалить текущий профиль",delegate{
            if(P.Programs.Any(runner.Owns))throw new IOException("Сначала выключи программы этого профиля.");
            if(!Ui.Ask("Удалить профиль «"+P.Name+"» вместе с его настройками?"))return;
            var old=P;var next=data.Profiles.First(p=>p!=old);Switch(next);data.Profiles.Remove(old);Save();f.Window.Close();Draw();
        }));
        if(f.Run(delegate{P.Name=FormBox.Name(name);Save();}))Draw();
    }
    void Groups(){
        pages.Children.Add(Ui.Row(Ui.Button("＋  Создать пространство",delegate{EditGroup(null);})));
        if(P.Groups.Count==0)pages.Children.Add(Ui.Text("Собери программы для работы, игр или общения и запускай их одной кнопкой."));
        foreach(var g in P.Groups){var panel=new StackPanel();panel.Children.Add(Ui.Title(g.Name,18));panel.Children.Add(Ui.Text(String.Join(" · ",P.Programs.Where(e=>g.Programs.Contains(e.Id)).Select(e=>e.Name)),13));
            panel.Children.Add(Ui.Row(Ui.Button("Запустить",delegate{foreach(var e in P.Programs.Where(e=>g.Programs.Contains(e.Id)))runner.Queue(e,e.Delay);Refresh();}),Ui.Button("Остановить",delegate{foreach(var e in P.Programs.Where(e=>g.Programs.Contains(e.Id)))runner.Stop(e);Refresh();}),Ui.Button("Изменить",delegate{EditGroup(g);})));var card=Ui.Card(panel);
            QuickRemove(card,"Удалить пространство",delegate{if(Ui.Ask("Удалить пространство «"+g.Name+"»? Приложения останутся в профиле.")){P.Groups.Remove(g);Save();Draw();}});
            Reorder(card,P.Groups,g);pages.Children.Add(card);}
    }
    void EditGroup(Group existing){
        var f=new FormBox(Window,"Рабочее пространство");var n=f.Input("Название",existing==null?"":existing.Name);var boxes=new Dictionary<string,CheckBox>();f.Label("Программы в пространстве");
        foreach(var e in P.Programs)boxes[e.Id]=f.Check(e.Name,existing!=null&&existing.Programs.Contains(e.Id));
        if(existing!=null)f.Fields.Children.Add(Ui.Button("Удалить пространство",delegate{if(Ui.Ask("Удалить пространство?")){P.Groups.Remove(existing);Save();f.Window.Close();Draw();}}));
        if(f.Run(delegate{var title=FormBox.Name(n);var ids=boxes.Where(k=>k.Value.IsChecked==true).Select(k=>k.Key).ToList();if(ids.Count==0)throw new IOException("Выбери хотя бы одну программу.");
            var g=existing??new Group();g.Name=title;g.Programs=ids;if(existing==null)P.Groups.Add(g);Save();}))Draw();
    }
    void Sessions(){
        pages.Children.Add(Ui.Row(Ui.Button("Сохранить текущий сеанс",delegate{
            runner.Detect(P.Programs);var ids=P.Programs.Where(runner.Active).Select(e=>e.Id).ToList();if(ids.Count==0)throw new IOException("В этом профиле пока нет запущенных программ.");
            var f=new FormBox(Window,"Сохранить сеанс");var name=f.Input("Название",DateTime.Now.ToString("dd.MM · HH:mm"));if(f.Run(delegate{P.Sessions.Insert(0,new Session{Name=FormBox.Name(name),Programs=ids,SavedUtc=DateTime.UtcNow.Ticks});Save();}))Draw();
        })));
        if(P.Previous.Count>0)pages.Children.Add(Ui.Button("Восстановить сеанс перед выходом",delegate{RestoreIds(P.Previous);}));
        if(P.Sessions.Count==0)pages.Children.Add(Ui.Text("Сеанс запоминает открытые программы профиля. При восстановлении 5qdPanel запустит их снова."));
        foreach(var s in P.Sessions){var left=new StackPanel();left.Children.Add(Ui.Title(s.Name,16));left.Children.Add(Ui.Text(String.Join(" · ",P.Programs.Where(e=>s.Programs.Contains(e.Id)).Select(e=>e.Name)),12));
            pages.Children.Add(Ui.Card(Ui.Pair(left,Ui.Row(Ui.Button("Восстановить",delegate{RestoreIds(s.Programs);}),RemoveButton("Удалить сохранённый сеанс",delegate{if(Ui.Ask("Удалить сохранённый сеанс?")){P.Sessions.Remove(s);Save();Draw();}})))));}
    }
    void RestoreIds(List<string> ids){foreach(var e in P.Programs.Where(e=>ids.Contains(e.Id)))runner.Queue(e,e.Delay);Record(null,"Сеанс поставлен на запуск");}
}
}
