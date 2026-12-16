using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Markup;
using Microsoft.Win32;

namespace UtilitySetup {
public sealed class Wizard {
    Window w; StackPanel body,page; TextBlock title,counter,space,status; Button next,back,cancel;
    ProgressBar bar; Package package; Product product; Engine engine; State old;
    string self,directory="",export="",warning="";bool remove,en,desktop,menu=true,startup,launch,purge,busy,completed;
    int step; CancellationTokenSource cancellation;
    string T(string ru,string eng){return en?eng:ru;}
    public static void Run(string path,bool removal,string xaml,byte[] logo){
        var a=new Wizard();a.Init(path,removal,xaml,logo);
    }
    void Init(string path,bool removal,string xaml,byte[] logo){
        self=path;remove=removal;
        en=System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName!="ru";
        if(!Engine.Compatible())throw new PlatformNotSupportedException("Требуется Windows 11 x64. Windows 11 x64 is required.");
        w=(Window)XamlReader.Parse(xaml);
        PanelUI.Feedback.Install(w.Resources);
        body=(StackPanel)w.FindName("Body");page=(StackPanel)w.FindName("Page");
        title=(TextBlock)w.FindName("Heading");counter=(TextBlock)w.FindName("Counter");
        cancel=(Button)w.FindName("Cancel");next=(Button)w.FindName("Next");back=(Button)w.FindName("Back");
        var img=new BitmapImage();using(var stream=new MemoryStream(logo)){img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.StreamSource=stream;img.EndInit();img.Freeze();}
        ((ContentControl)w.FindName("Brand")).Content=PanelUI.Brand.Lockup(img,46,34,"Panel",26);
        // Match Explorer and the application's tray icon at each Windows DPI.
        using(var stream=new MemoryStream(Host.Resource("logo.ico")))
            w.Icon=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        w.SourceInitialized+=delegate{PanelUI.Caption.Apply(w,Color.FromRgb(11,10,14),Colors.White);};
        if(remove){
            var record=Path.Combine(Path.GetDirectoryName(self),"state.json");Paths.Check(record);
            var s=Paths.Json.Deserialize<State>(File.ReadAllText(record));s.product.Validate();
            if(!Paths.Equal(self,Path.Combine(s.product.Base,"Maintenance.exe")))throw new IOException("Invalid maintenance location.");
            SetProduct(s.product,null);
        }else{var p=Package.Embedded();SetProduct(p.Product,p);}
        back.Click+=delegate{if(step>0)step--;Draw();};
        next.Click+=delegate{Guard(Next);};cancel.Click+=delegate{if(busy)Stop();else w.Close();};
        w.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(busy){e.Cancel=true;Stop();}};
        Draw();w.ShowDialog();
    }
    void Guard(Action f){try{f();}catch(Exception ex){Error(ex);}}
    void Error(Exception ex){PanelUI.Notice.Show(w,T("Установщик","Setup"),ex.Message,"OK",null);}
    void SetProduct(Product p,Package pkg){
        var eng=new Engine(p,pkg,self);var state=eng.Read();
        product=p;package=pkg;engine=eng;old=state;
        directory=old!=null?old.directory:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs",p.name);
        desktop=old!=null&&old.desktop;menu=old==null||old.menu;startup=old!=null&&old.startup;
    }
    TextBlock Text(string text){
        var b=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,8),Foreground=new SolidColorBrush(Color.FromRgb(218,210,227))};body.Children.Add(b);return b;
    }
    void ButtonLine(string label,Action click){
        var b=new Button{Content=label,HorizontalAlignment=HorizontalAlignment.Left};b.Click+=delegate{Guard(click);};body.Children.Add(b);
    }
    void Check(string label,bool value,Action<bool> apply){
        var b=new CheckBox{Content=label,IsChecked=value};b.Checked+=delegate{apply(true);};b.Unchecked+=delegate{apply(false);};body.Children.Add(b);
    }
    void Radio(string label,bool value,Action apply){
        var b=new RadioButton{Content=label,IsChecked=value};b.Checked+=delegate{apply();};body.Children.Add(b);
    }
    void Draw(){
        body.Children.Clear();status=null;space=null;bar=null;
        w.Title=(remove?T("Удаление ","Uninstall "):T("Установка ","Install "))+product.name;
        counter.Text=(step+1)+" / "+(remove?6:7);
        cancel.Content=T("Отмена","Cancel");back.Content=T("Назад","Back");next.Content=T("Далее","Next");
        back.Visibility=step>0&&!busy&&!completed?Visibility.Visible:Visibility.Collapsed;
        cancel.Visibility=completed?Visibility.Collapsed:Visibility.Visible;next.IsEnabled=!busy;cancel.IsEnabled=true;
        if(step==0){
            title.Text=remove?T("Удаление утилиты","Uninstall utility"):T("Добро пожаловать","Welcome");
            if(remove)Text(T("Мастер поможет сохранить или экспортировать данные перед удалением.","Keep or export your data before removing the application."));
            else Text(product.name+"  ·  "+product.version+"\n"+(old==null?T("Мастер установит приложение для текущей учётной записи Windows.","Install the application for your Windows account."):T("Обнаружена установленная версия ","Installed version ")+old.product.version));
        }else if(step==1){
            title.Text=T("Язык установки","Setup language");Radio("Русский",!en,delegate{SwitchLanguage(false);});Radio("English",en,delegate{SwitchLanguage(true);});
        }else if(remove){DrawRemove();}else{DrawInstall();}
        if(!busy && SystemParameters.ClientAreaAnimation)page.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(150)));
    }
    void SwitchLanguage(bool english){if(en==english)return;en=english;w.Dispatcher.BeginInvoke(new Action(Draw));}
    void DrawInstall(){
        if(step==2){
            title.Text=T("Место установки","Installation folder");
            Text(product.name+"  ·  "+product.version);
            var box=new TextBox{Text=directory,IsReadOnly=old!=null};body.Children.Add(box);
            if(old==null)ButtonLine(T("Обзор…","Browse…"),delegate{
                using(var d=new System.Windows.Forms.FolderBrowserDialog()){
                    d.Description=T("Выберите отдельную папку для утилиты","Choose a dedicated folder for the utility");
                    if(Directory.Exists(directory))d.SelectedPath=directory;
                    if(d.ShowDialog()==System.Windows.Forms.DialogResult.OK)box.Text=d.SelectedPath;
                }
            });
            space=Text("");box.TextChanged+=delegate{directory=box.Text;Space();};Space();
            if(old!=null)Text(T("При обновлении сохраняется текущий путь. Перед заменой файлов будет создана резервная копия.","Updates use the existing location. Configuration is backed up before files are replaced."));
        }else if(step==3){
            title.Text=T("Дополнительные параметры","Installation options");
            Check(T("Ярлык на рабочем столе","Desktop shortcut"),desktop,v=>desktop=v);
            Check(T("Ярлык в меню «Пуск»","Start menu shortcut"),menu,v=>menu=v);
            Check(T("Запускать утилиту при входе в Windows","Start the utility when signing in to Windows"),startup,v=>startup=v);
        }else if(step==4){
            title.Text=T("Всё готово к установке","Ready to install");
            Text(product.name+"  ·  "+product.version+"\n"+directory);Text(
            T("Рабочий стол — ","Desktop shortcut — ")+Yes(desktop)+"\n"+T("Меню «Пуск» — ","Start menu shortcut — ")+Yes(menu)+"\n"+T("Автозагрузка — ","Startup — ")+Yes(startup));
            if(old!=null)Text(T("Копия конфигурации будет сохранена в ","Configuration will be backed up to ")+Path.Combine(product.Base,"Backups"));
            next.Content=T("Установить","Install");
        }else if(step==5)ProgressPage();else if(step==6){
            title.Text=T("Установка завершена","Installation complete");Text(product.name+"  ·  "+product.version+"\n"+directory);
            Check(T("Запустить утилиту после закрытия мастера","Launch the utility when the wizard closes"),launch,v=>launch=v);
            FinishPage();
        }
    }
    void Space(){
        try{
            engine.ValidateDirectory(directory);bool enough=true;
            var rows=engine.DiskNeeds(directory,old!=null).Select(volume=>{
                long free=new DriveInfo(volume.Key).AvailableFreeSpace;if(free<volume.Value)enough=false;
                return volume.Key+"   "+T("Требуется ≈ ","Required ≈ ")+Size(volume.Value)+"   ·   "+T("Свободно ","Free ")+Size(free);
            }).ToArray();
            space.Text=String.Join("\n",rows);next.IsEnabled=enough;
        }catch(Exception e){space.Text=e.Message;next.IsEnabled=false;}
    }
    string Size(long n){return (n/1048576.0).ToString("N1")+T(" МБ"," MiB");}
    string Yes(bool v){return v?T("да","yes"):T("нет","no");}
    void DrawRemove(){
        if(step==2){
            title.Text=T("Пользовательские данные","User data");
            Radio(T("Сохранить настройки и резервные копии","Keep settings and backups"),!purge,delegate{purge=false;});
            Radio(T("Полностью удалить данные утилиты","Remove all utility data"),purge,delegate{purge=true;});
            ButtonLine(T("Экспортировать перед удалением…","Export before uninstalling…"),delegate{
                var d=new SaveFileDialog{FileName=product.name+"-backup.zip",Filter="ZIP (*.zip)|*.zip",AddExtension=true};
                if(d.ShowDialog(w)==true){export=d.FileName;Draw();}
            });
            if(export.Length>0){Text(export);ButtonLine(T("Отменить экспорт","Clear export"),delegate{export="";Draw();});}
        }else if(step==3){
            title.Text=T("Подтвердите удаление","Confirm uninstallation");
            Text(product.name+"  ·  "+product.version+"\n"+directory);
            Text(purge?T("Будут удалены настройки и резервные копии из следующих папок.","Settings and backups will be removed from these folders."):T("Настройки и резервные копии сохранятся.","Settings and backups will be kept."));
            if(purge)Text(product.Data(true)+"\n"+product.Data(false)+"\n"+Path.Combine(product.Base,"Backups"));
            if(export.Length>0)Text(T("Экспорт: ","Export: ")+export);next.Content=T("Удалить","Uninstall");
        }else if(step==4)ProgressPage();else{title.Text=T("Утилита удалена","Uninstallation complete");if(export.Length>0)Text(export);FinishPage();}
    }
    State installed;
    void FinishPage(){next.Content=T("Готово","Finish");
        if(installed!=null && installed.menu && installed.menuSlot>0)
            Text(T("Ярлык в меню «Пуск»: ","Start menu shortcut: ")+State.ShortcutName(product.name,installed.menuSlot));
        if(installed!=null && installed.desktop && installed.desktopSlot>0)
            Text(T("Ярлык на рабочем столе: ","Desktop shortcut: ")+State.ShortcutName(product.name,installed.desktopSlot));
        if(warning.Length>0)Text(T("Не удалось очистить некоторые остаточные файлы. ","Some residual files could not be cleaned up. ")+warning);}
    void ProgressPage(){
        title.Text=remove?T("Удаление утилиты","Uninstalling utility"):T("Установка компонентов","Installing components");
        status=Text("");bar=new ProgressBar{Minimum=0,Maximum=100,Margin=new Thickness(0,12,0,0)};body.Children.Add(bar);
    }
    void Next(){
        if(busy)return;
        if(completed){
            if(!remove&&launch){var file=Path.Combine(directory,product.entry);Process.Start(new ProcessStartInfo(file){WorkingDirectory=Path.GetDirectoryName(file),UseShellExecute=false});}
            w.Close();return;
        }
        if(!remove && step==2){
            engine.ValidateDirectory(directory);directory=Paths.Full(directory);
            if(old==null&&Directory.Exists(directory)&&Directory.EnumerateFileSystemEntries(directory).Any())throw new IOException(T("Выберите пустую папку или введите путь к новой.","Choose an empty folder or enter a new path."));
        }
        if(step==(remove?3:4)){Begin();return;}
        step++;Draw();
    }
    void Stop(){
        if(cancellation==null||cancellation.IsCancellationRequested)return;
        if(PanelUI.Notice.Show(w,w.Title,T("Отменить операцию и откатить изменения?","Cancel this operation and roll back changes?"),T("Да","Yes"),T("Нет","No"))){cancellation.Cancel();cancel.IsEnabled=false;}
    }
    string Label(string key){
        switch(key){
            case "prepare":return T("Проверка файлов","Checking files");
            case "backup":return T("Сохранение резервной копии","Backing up configuration");
            case "files":return T("Установка файлов приложения","Installing application files");
            case "components":return T("Обработка компонентов","Processing components");
            case "integration":return T("Ярлыки и регистрация в Windows","Shortcuts and Windows registration");
            case "remove":return T("Удаление файлов приложения","Removing application files");
            default:return T("Откат изменений","Rolling back changes");
        }
    }
    void Begin(){
        busy=true;step++;Draw();cancellation=new CancellationTokenSource();
        engine.Token=cancellation.Token;engine.Progress=delegate(int n,string label){w.Dispatcher.BeginInvoke(new Action(delegate{if(busy){bar.Value=n;status.Text=Label(label)+" · "+n+" %";}}));};
        var s=remove?null:new State{product=product,directory=directory,desktop=desktop,menu=menu,startup=startup};
        var task=Task.Factory.StartNew(delegate{return engine.Execute(s,purge,export);},CancellationToken.None,TaskCreationOptions.None,TaskScheduler.Default);
        task.ContinueWith(delegate(Task<string> t){w.Dispatcher.BeginInvoke(new Action(delegate{
            busy=false;cancellation.Dispose();cancellation=null;
            if(t.IsFaulted){var e=t.Exception.GetBaseException();step--;Draw();if(e is OperationCanceledException)PanelUI.Notice.Show(w,w.Title,T("Операция отменена.","Operation cancelled."),"OK",null);else Error(e);}
            else{installed=s;warning=t.Result;completed=true;step++;Draw();}
        }));});
    }
}
}
