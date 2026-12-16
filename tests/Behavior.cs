using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Markup;

namespace PanelDesktop {
internal static class Behavior {
    static void Check(bool success,string msg){if(!success)throw new Exception(msg);}
    static void Await(Runner r,Func<bool> until){
        var watch=Stopwatch.StartNew();
        while(!until()&&watch.ElapsedMilliseconds<8000){Thread.Sleep(30);r.Tick();}
        Check(until(),"Timed out waiting for expected process state");
    }
    static void CheckFeedback(){
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        using(var stream=new MemoryStream(Ui.Resource("Style.xaml")))
            app.Resources=(ResourceDictionary)XamlReader.Load(stream);
        PanelUI.Feedback.Install(app.Resources,true,false);
        var controls=new Control[] {
            new Button(),new CheckBox(),
            new ToggleButton { Style=(Style)app.FindResource("AppSwitch") },
            new Thumb { Style=(Style)app.FindResource("PanelThumb") }
        };
        var panel=new StackPanel();
        foreach(var control in controls)panel.Children.Add(control);
        var window=new Window { Content=panel, Width=260, Height=220, ShowInTaskbar=false, ShowActivated=false };
        window.Show();
        window.UpdateLayout();
        foreach(var control in controls){
            var ring=(Border)control.Template.FindName("Halo",control);
            var face=(Grid)control.Template.FindName("Face",control);
            var shadow=(DropShadowEffect)ring.Effect;
            Check(!ring.IsHitTestVisible && shadow.ShadowDepth==0 && shadow.Color.B>shadow.Color.R,"Violet perimeter");
            var hover=(MultiDataTrigger)ring.Style.Triggers[0];
            Check(hover.Conditions.Count==2,"Pointer and enabled states");
            var enter=((BeginStoryboard)hover.EnterActions[0]).Storyboard;
            var leave=((BeginStoryboard)hover.ExitActions[0]).Storyboard;
            enter.Begin(ring,true);
            enter.SeekAlignedToLastTick(ring,TimeSpan.FromMilliseconds(90),TimeSeekOrigin.BeginTime);
            Check(ring.Opacity>0 && ring.Opacity<1,"Fade in");
            enter.SeekAlignedToLastTick(ring,TimeSpan.FromSeconds(2),TimeSeekOrigin.BeginTime);
            Check(ring.Opacity==1,"Steady glow");
            leave.Begin(ring,true);
            leave.SeekAlignedToLastTick(ring,TimeSpan.FromMilliseconds(100),TimeSeekOrigin.BeginTime);
            Check(ring.Opacity>0 && ring.Opacity<1,"Fade out");
            leave.SeekAlignedToLastTick(ring,TimeSpan.FromSeconds(1),TimeSeekOrigin.BeginTime);
            Check(ring.Opacity==0,"Glow cleared");
            var press=(DataTrigger)face.Style.Triggers[0];
            var down=((BeginStoryboard)press.EnterActions[0]).Storyboard;
            var up=((BeginStoryboard)press.ExitActions[0]).Storyboard;
            down.Begin(face,true);
            down.SeekAlignedToLastTick(face,TimeSpan.FromMilliseconds(100),TimeSeekOrigin.BeginTime);
            Check(((ScaleTransform)face.RenderTransform).ScaleX<1,"Press");
            up.Begin(face,true);
            up.SeekAlignedToLastTick(face,TimeSpan.FromMilliseconds(200),TimeSeekOrigin.BeginTime);
            Check(((ScaleTransform)face.RenderTransform).ScaleX==1,"Release");
        }
        window.Close();
        Console.WriteLine("Passed hover, hold, fade-out, press and release for buttons, boxes, switches and thumbs.");
    }
    [STAThread] public static int Main(string[] args){
        if(args.Length>0){if(args[0]=="--hold")Thread.Sleep(30000);return 7;}
        string folder=Path.Combine(Path.GetTempPath(),"Panel-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try{
            CheckFeedback();
            var data=Store.Defaults();data.Format=1;var e=data.Active.Programs[0];e.AtLogin=true;e.StopAfter=8;e.Delay=30;e.Hidden=true;
            Automation.Migrate(data);Automation.Migrate(data);Store.Validate(data);
            Check(data.Active.Rules.Count==2&&Automation.Basic(data.Active,e,"open").DelaySeconds==30&&Automation.Basic(data.Active,e,"lifetime").Minutes==8&&e.HideConsole,"Legacy settings migration");
            var png=Path.Combine(folder,"test.png");File.WriteAllBytes(png,Ui.Resource("logo.png"));
            var logo=LogoGallery.Import(png);File.Delete(png);data.Logos.Add(logo);e.LogoId=logo.Id;
            string settings=Path.Combine(folder,"settings.json");Store.Write(settings,data,false);
            var loaded=Store.FromFile(settings);Check(loaded.Logos.Single().Id==loaded.Active.Programs[0].LogoId&&LogoGallery.Icon(loaded.Logos[0],32).Source!=null,"Logo persistence");
            e.Path=Path.Combine(folder,"PanelFixture.exe");e.Retry=true;e.RetryDelay=1;e.Attempts=1;
            int launches=0,errors=0;
            using(var runner=new Runner()){
                runner.Allowed=x=>true;runner.currentEntries=()=>new[]{e};runner.Log=(x,msg)=>{if(msg.StartsWith("ошибка"))errors++;};runner.Started=x=>launches++;
                try{
                    try{runner.Start(e);}catch(FileNotFoundException){}
                    Check(errors==1&&runner.PendingStart(e),"Failed launch did not queue a retry");
                    Await(runner,()=>!runner.PendingStart(e));Check(errors==2,"Retry limit");
                    File.Copy(typeof(Behavior).Assembly.Location,e.Path);
                    e.Arguments="--exit";runner.Start(e);Await(runner,()=>!runner.Owns(e));
                    Check(launches==1&&!runner.PendingStart(e),"Exit code 7 restarted an already launched app");
                    e.Arguments="--hold";runner.Start(e);runner.Start(e);
                    Check(launches==2&&runner.Active(e),"Duplicate launch");
                    runner.Stop(e);Check(!runner.Owns(e)&&!runner.PendingStart(e),"Explicit stop scheduled a retry");
                }finally{if(runner.Owns(e))runner.Stop(e);}
            }
            Console.WriteLine("Passed migration, PNG persistence, failed-start retry limit, nonzero exit, duplicate suppression and explicit stop.");
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        finally{for(int i=0;i<20;i++){try{Directory.Delete(folder,true);break;}catch(IOException){Thread.Sleep(100);}}}
    }
}
}
