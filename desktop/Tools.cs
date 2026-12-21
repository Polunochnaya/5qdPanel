using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Globalization;
using Microsoft.Win32;

namespace PanelDesktop {
internal sealed partial class Desktop {
    readonly string[] acts={"start","stop","restart"},actTitles={"Запустить","Остановить","Перезапустить"};
    void Scheduler(){
        pages.Children.Add(Ui.Row(Ui.Button("＋  Создать правило",delegate{EditRule(null,null);})));
        if(P.Rules.Count==0)pages.Children.Add(Ui.Text("Выбери приложение, событие и действие. Здесь же появятся правила из настроек приложений."));
        foreach(var r in P.Rules){
            var box=new StackPanel();box.Children.Add(Ui.Title(r.Name,17));
            string when=Automation.Labels[Array.IndexOf(Automation.Kinds,r.Kind)];
            if(r.Kind=="daily")when+=" · "+r.Clock;
            if(r.Kind=="at"&&r.DueUtc>0)when+=" · "+new DateTime(r.DueUtc,DateTimeKind.Utc).ToLocalTime().ToString("g");
            if(r.Kind=="interval"||r.Kind=="once"||r.Kind=="lifetime")when+=" · "+r.Minutes+" мин";
            if(r.Kind=="after")when+=" · "+P.Programs.First(e=>e.Id==r.Source).Name;
            if(r.DelaySeconds>0)when+=" · задержка "+r.DelaySeconds+" с";
            box.Children.Add(Ui.Text(when+" → "+actTitles[Array.IndexOf(acts,r.Action)]+" · "+P.Programs.First(e=>e.Id==r.Target).Name,13));
            box.Children.Add(Ui.Row(Ui.Button(r.Enabled?"Приостановить":"Включить",delegate{
                if(!r.Enabled&&r.Kind=="at"&&r.DueUtc<=DateTime.UtcNow.Ticks){EditRule(r,null);return;}
                r.Enabled=!r.Enabled;r.PendingUtc=0;if(r.Enabled)ResetDue(r);Save();Draw();}),Ui.Button("Изменить",delegate{EditRule(r,null);})));
            var ruleCard=Ui.Card(box);Reorder(ruleCard,P.Rules,r);pages.Children.Add(ruleCard);
        }
    }
    void ResetDue(Rule r){
        if(r.Kind=="at")return;
        r.DueUtc= !Automation.Timed(r.Kind)?0:r.Kind=="daily"?Store.NextDaily(r.Clock,DateTime.Now):DateTime.UtcNow.AddMinutes(r.Minutes).Ticks;
    }
    void EditRule(Rule original,Entry preferred){
        if(P.Programs.Count==0)throw new IOException("Сначала добавь приложение.");
        var r=original==null?new Rule{Target=preferred==null?P.Programs[0].Id:preferred.Id}:Store.Clone(original);
        var owner=Application.Current.Windows.OfType<Window>().FirstOrDefault(w=>w.IsActive)??Window;
        var f=new FormBox(owner,"Правило автоматизации");
        var name=f.Input("Название правила",r.Name);var apps=P.Programs.ToList();var labels=apps.Select(e=>e.Name).ToArray();
        var target=f.Choose("Приложение",labels,apps.FindIndex(e=>e.Id==r.Target));
        var type=f.Choose("Событие",Automation.Labels,Array.IndexOf(Automation.Kinds,r.Kind));
        var action=f.Choose("Действие",actTitles,Array.IndexOf(acts,r.Action));
        var date=f.Input("Дата (ГГГГ-ММ-ДД)",(r.Kind=="at"&&r.DueUtc>0?new DateTime(r.DueUtc,DateTimeKind.Utc).ToLocalTime():DateTime.Today).ToString("yyyy-MM-dd"));
        var clock=f.Input("Местное время (ЧЧ:ММ)",r.Clock);var mins=f.Input("Интервал, минут",r.Minutes.ToString());
        var source=f.Choose("После запуска приложения",labels,apps.FindIndex(e=>e.Id==r.Source));
        var delay=f.Input("Задержка действия, секунд",r.DelaySeconds.ToString());
        var condition=f.Choose("Условие",Automation.ConditionLabels,Array.IndexOf(Automation.Conditions,r.Condition));
        var active=f.Check("Правило включено",r.Enabled);var wake=f.Check("Вызывать 5qdPanel через Планировщик Windows",r.Wake);
        Action fields=delegate{string k=Automation.Kinds[type.SelectedIndex];clock.IsEnabled=k=="at"||k=="daily";date.IsEnabled=k=="at";
            mins.IsEnabled=k=="once"||k=="interval"||k=="lifetime";source.IsEnabled=k=="after";wake.IsEnabled=Automation.Wakeable(k);};
        type.SelectionChanged+=delegate{fields();};fields();
        if(original!=null)f.Fields.Children.Add(Ui.Button("Удалить правило",delegate{if(Ui.Ask("Удалить правило?")){r.PendingUtc=0;P.Rules.Remove(original);Save();f.Window.Close();Draw();}}));
        if(f.Run(delegate{
            r.Kind=Automation.Kinds[type.SelectedIndex];r.Action=acts[action.SelectedIndex];r.Target=apps[target.SelectedIndex].Id;r.Source=apps[source.SelectedIndex].Id;
            r.Name=String.IsNullOrWhiteSpace(name.Text)?apps[target.SelectedIndex].Name+" · "+Automation.Labels[type.SelectedIndex]:FormBox.Name(name);
            r.Clock=clock.Text.Trim();TimeSpan t;if(!TimeSpan.TryParseExact(r.Clock,@"hh\:mm",CultureInfo.InvariantCulture,out t))throw new IOException("Укажи время в формате 09:30.");
            r.Enabled=active.IsChecked==true;r.Wake=wake.IsEnabled&&wake.IsChecked==true;
            r.Minutes=FormBox.Number(mins,1,525600);r.DelaySeconds=FormBox.Number(delay,0,86400);r.Condition=Automation.Conditions[condition.SelectedIndex];
            if(r.Kind=="after"&&r.Target==r.Source)throw new IOException("Выбери другое исходное приложение.");
            if(r.Kind=="at"){DateTime when;if(!DateTime.TryParseExact(date.Text.Trim()+" "+r.Clock,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out when)||r.Enabled&&when<=DateTime.Now)throw new IOException("Укажи будущую дату и время.");r.DueUtc=when.ToUniversalTime().Ticks;}
            if(r.Simple!=r.Kind||r.Target!=(original==null?"":original.Target)||r.Action!=(r.Kind=="lifetime"?"stop":"start")||r.Condition!="always")r.Simple="";
            r.PendingUtc=0;ResetDue(r);if(original==null)P.Rules.Add(r);else P.Rules[P.Rules.IndexOf(original)]=r;Save();
        }))Draw();
    }
    static string AppPath{get{return typeof(Desktop).Assembly.Location;}}
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static string RunName{get{return "UtilitySetup-"+Store.ProductId;}}
    bool StartsWithWindows(){using(var key=Registry.CurrentUser.OpenSubKey(RunKey)){return key!=null&&new[]{"\""+AppPath+"\"","\""+AppPath+"\" --logon"}.Contains(key.GetValue(RunName) as string,StringComparer.OrdinalIgnoreCase);}}
    void Option(Panel host,Window owner,string caption,bool value,Action<bool> apply){
        var c=new CheckBox{Content=caption,IsChecked=value,Margin=new Thickness(0,6,0,6)};
        c.Click+=delegate{try{apply(c.IsChecked==true);Save();}catch(Exception e){c.IsChecked=!(c.IsChecked==true);Ui.Warn(e.Message);}};host.Children.Add(c);
    }
    void Preferences(){ Preferences(pages,Window); }
    void OpenCompactSettings(){
        var dialog=new FormBox(Window,"Настройки программы",555);
        Preferences(dialog.Fields,dialog.Window);
        dialog.View();
    }
    void Preferences(Panel host,Window owner){
        Option(host,owner,"Запускать 5qdPanel при входе в Windows",StartsWithWindows(),delegate(bool on){using(var k=Registry.CurrentUser.CreateSubKey(RunKey)){if(on)k.SetValue(RunName,"\""+AppPath+"\" --logon");else if(StartsWithWindows())k.DeleteValue(RunName,false);}});
        Option(host,owner,"При закрытии окна оставлять 5qdPanel в трее",data.TrayClose,v=>data.TrayClose=v);
        DisplayPreferences(host);
        Option(host,owner,"Восстанавливать предыдущий сеанс при запуске",data.Restore,v=>data.Restore=v);
        Option(host,owner,"Показывать виджет рабочего стола",data.Widget,delegate(bool v){data.Widget=v;SetWidget();TrayMenu();});
        Option(host,owner,"Виджет поверх остальных окон",data.WidgetTop,delegate(bool v){data.WidgetTop=v;if(widget!=null)widget.Topmost=v;});
        Option(host,owner,"Глобальные горячие клавиши",data.Hotkeys,delegate(bool v){data.Hotkeys=v;KeysApply();});
        host.Children.Add(Ui.Row(Ui.Button("Изменить горячие клавиши",delegate{
            EditKeys(owner);
        }),Ui.Button("Меню трея",delegate{EditMenu(owner); })));
        host.Children.Add(Ui.Row(Ui.Button("Экспорт настроек…",delegate{var d=new SaveFileDialog{Filter="Конфигурация 5qdPanel|*.json",FileName="5qdPanel-"+DateTime.Now.ToString("yyyy-MM-dd")+".json"};if(d.ShowDialog(owner)==true){Store.Write(d.FileName,data,false);Record(null,"Конфигурация экспортирована");}}),Ui.Button("Импорт настроек…",delegate{if(Import(owner)&&owner!=Window){ host.Children.Clear(); Preferences(host,owner); }})));
        host.Children.Add(Ui.Text("Экспорт включает программы и их пути, профили, пространства, правила, темы, виджет и сеансы. Файл фона хранится отдельно.",13,"#BAA8CA"));
    }
    bool Import(Window owner){
        var d=new OpenFileDialog{Filter="Конфигурация 5qdPanel|*.json",CheckFileExists=true};if(d.ShowDialog(owner)!=true)return false;
        var next=Store.FromFile(d.FileName);
        if(data.Profiles.Any(p=>p.Programs.Any(runner.Owns)))throw new IOException("Перед заменой конфигурации выключи программы, запущенные через 5qdPanel.");
        if(!Ui.Ask("Заменить конфигурацию? Профилей: "+next.Profiles.Count+", программ: "+next.Profiles.Sum(p=>p.Programs.Count)+". Пути и правила берутся из выбранного файла. Включённые правила смогут запускать эти программы. Текущие настройки сохранятся в settings.json.bak."))return false;
        Store.Write(Store.FileName,next,true);foreach(var e in data.Profiles.SelectMany(p=>p.Programs))runner.Cancel(e);data=next;SyncTasks();runner.Adopt(data.Profiles.SelectMany(p=>p.Programs));runner.Detect(P.Programs);ThemeApply();ResizeCompact();KeysApply();Draw();SetWidget();Record(null,"Настройки импортированы");return true;
    }
    void EditMenu(Window owner){
        var f=new FormBox(owner,"Контекстное меню трея");var labels=new Dictionary<string,string>{{"open","Открыть 5qdPanel"},{"quiet","Не беспокоить"},{"widget","Виджет"},{"programs","Список программ"},{"exit","Выйти"}};
        var order=data.Menu.Concat(labels.Keys.Where(k=>!data.Menu.Contains(k))).ToList();var enabled=new HashSet<string>(data.Menu);
        Action rebuild=null;rebuild=delegate{f.Fields.Children.Clear();foreach(var id in order){var key=id;var line=new DockPanel();var up=Ui.Button("↑",delegate{int i=order.IndexOf(key);if(i>0){order.RemoveAt(i);order.Insert(i-1,key);rebuild();}});var down=Ui.Button("↓",delegate{int i=order.IndexOf(key);if(i<order.Count-1){order.RemoveAt(i);order.Insert(i+1,key);rebuild();}});
            var move=Ui.Row(up,down);DockPanel.SetDock(move,Dock.Right);line.Children.Add(move);var cb=new CheckBox{Content=labels[key],IsChecked=enabled.Contains(key),IsEnabled=key!="open"&&key!="exit"};cb.Click+=delegate{if(cb.IsChecked==true)enabled.Add(key);else enabled.Remove(key);};line.Children.Add(cb);f.Fields.Children.Add(line);}};rebuild();
        if(f.Run(delegate{data.Menu=order.Where(enabled.Contains).ToList();Save();}))TrayMenu();
    }
    StackPanel widgetBody;
    Profile widgetProfile;
    Theme widgetTheme;
    bool widgetQuiet;
    string widgetTitle;
    readonly List<Entry> widgetEntries=new List<Entry>();
    readonly List<Action> widgetUpdates=new List<Action>();
    void FreeWidgetRows(){
        widgetBody=null;widgetProfile=null;widgetTheme=null;
        widgetEntries.Clear();widgetUpdates.Clear();
    }
    void SetWidget(){
        if(widget!=null){var old=widget;widget=null;FreeWidgetRows();old.Close();}if(!data.Widget)return;
        var w=new Window{Title="5qdPanel · Виджет",Width=280,SizeToContent=SizeToContent.Height,MaxHeight=410,WindowStyle=WindowStyle.ToolWindow,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Topmost=data.WidgetTop,Icon=logo};SurfaceTheme.Bind(w);widget=w;
        w.Left=Math.Max(SystemParameters.VirtualScreenLeft,Math.Min(data.WidgetX==-99999?SystemParameters.WorkArea.Right-300:data.WidgetX,SystemParameters.VirtualScreenLeft+SystemParameters.VirtualScreenWidth-280));
        w.Top=Math.Max(SystemParameters.VirtualScreenTop,Math.Min(data.WidgetY==-99999?SystemParameters.WorkArea.Top+75:data.WidgetY,SystemParameters.VirtualScreenTop+SystemParameters.VirtualScreenHeight-80));
        widgetBody=new StackPanel{Margin=new Thickness(10)};w.Content=new ScrollViewer{Content=widgetBody,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};WidgetRows();
        w.LocationChanged+=delegate{if(w==widget){data.WidgetX=w.Left;data.WidgetY=w.Top;}};
        w.Closed+=delegate{if(w==widget&&!quitting){widget=null;FreeWidgetRows();data.Widget=false;Ui.Guard(delegate{Save();Draw();});}};w.Show();
    }
    void WidgetRows(){
        if(widget==null||widgetBody==null)return;
        var profile=P;var theme=T;
        if(widgetProfile!=profile||widgetTheme!=theme||widgetQuiet!=profile.Quiet||
           widgetTitle!=profile.Name||!widgetEntries.SequenceEqual(profile.Programs)){
            widgetProfile=profile;widgetTheme=theme;widgetQuiet=profile.Quiet;widgetTitle=profile.Name;
            widgetEntries.Clear();widgetEntries.AddRange(profile.Programs);widgetUpdates.Clear();
            widgetBody.Children.Clear();
            widgetBody.Children.Add(Ui.Pair(Ui.Title(profile.Name,16),Ui.Button("Открыть",Reveal)));
            widgetBody.Children.Add(Ui.QuietButton(theme,profile.Quiet,ToggleQuiet));
            foreach(var e in profile.Programs){
                var b=Ui.Button("",delegate{if(e.Path.Length==0)Reveal();Toggle(e);});
                b.HorizontalContentAlignment=HorizontalAlignment.Left;
                widgetBody.Children.Add(b);
                string lastName=null,lastMark=null;
                widgetUpdates.Add(delegate{
                    var mark=runner.Active(e)?"●  ":Waiting(e)?"◷  ":"○  ";
                    if(mark==lastMark&&lastName==e.Name)return;
                    lastName=e.Name;lastMark=mark;b.Content=mark+e.Name;
                });
            }
        }
        foreach(var update in widgetUpdates)update();
    }
    void Journal(){pages.Children.Add(Ui.Row(Ui.Button("Обновить",Draw)));foreach(var line in log.Take(100)){var t=Ui.Text(line,13);t.Margin=new Thickness(0,4,0,4);pages.Children.Add(t);}}
}
}
