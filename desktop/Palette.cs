using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PanelDesktop {
internal sealed partial class Desktop {
    static readonly string[] Swatches={
        "#FFFFFF","#C7BDDA","#817B8F","#40354E","#221B2E","#151218","#0B0A0E","#000000",
        "#FF7898","#FF9868","#FBD175","#6AECB5","#48D5DE","#559AFF","#7764FE","#C298FA",
        "#B43472","#ED5151","#D49339","#288B72","#166B96","#313984","#8154EF","#9741FF"
    };
    static TextBox ColorInput(FormBox f,string caption,string value){
        f.Label(caption);
        var input=Ui.EntryBox(value);
        var sample=new Border{CornerRadius=new CornerRadius(5),Height=22,Width=28,Margin=new Thickness(0,0,9,0)};
        Action show=delegate{
            string hex=input.Text.Trim();
            sample.Background=Store.ColorOk(hex)?Ui.Paint(hex):Brushes.Transparent;
        };
        input.TextChanged+=delegate{show();};show();
        var choose=Ui.Button("",delegate{ChooseColor(f.Window,input);});
        var content=new StackPanel{Orientation=Orientation.Horizontal};
        content.Children.Add(sample);content.Children.Add(Ui.Text("Палитра",13));
        choose.Content=content;choose.Margin=new Thickness(8,0,0,5);choose.Padding=new Thickness(10,4,10,4);
        f.Fields.Children.Add(Ui.Pair(input,choose));return input;
    }
    static void ChooseColor(Window owner,TextBox input){
        var f=new FormBox(owner,"Палитра",430);
        f.Window.Height=Math.Min(570,SystemParameters.WorkArea.Height*.88);
        var preview=new Border{Height=34,CornerRadius=new CornerRadius(6),Margin=new Thickness(0,0,0,6)};
        var hex=Ui.EntryBox(Store.ColorOk(input.Text.Trim())?input.Text.Trim():"#8154EF");
        var swatches=new WrapPanel();
        foreach(string value in Swatches){
            var pick=Ui.Button("",delegate{hex.Text=value;});
            pick.ToolTip=value;pick.Padding=new Thickness(1);pick.Width=34;pick.Height=30;
            pick.Content=new Border{Width=26,Height=22,Background=Ui.Paint(value),CornerRadius=new CornerRadius(4)};
            System.Windows.Automation.AutomationProperties.SetName(pick,value);
            swatches.Children.Add(pick);
        }
        f.Fields.Children.Add(preview);
        f.Fields.Children.Add(swatches);
        f.Label("Точная настройка RGB");
        var channels=new Slider[3];
        bool syncing=false;
        for(int i=0;i<3;i++){
            int index=i;
            var slider=new Slider{Minimum=0,Maximum=255,TickFrequency=1,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,
                VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,5,8,5)};
            slider.SetResourceReference(FrameworkElement.StyleProperty,"ColorSlider");channels[i]=slider;
            var name=Ui.Title("RGB"[i].ToString(),14);name.Width=18;
            var num=Ui.Text("0",13);num.Width=32;
            var line=new DockPanel();line.Children.Add(name);DockPanel.SetDock(num,Dock.Right);
            line.Children.Add(num);line.Children.Add(slider);f.Fields.Children.Add(line);
            System.Windows.Automation.AutomationProperties.SetName(slider,new[]{"Красный","Зелёный","Синий"}[index]);
            slider.ValueChanged+=delegate{
                num.Text=((int)slider.Value).ToString();
                if(!syncing)hex.Text=String.Format("#{0:X2}{1:X2}{2:X2}",(int)channels[0].Value,(int)channels[1].Value,(int)channels[2].Value);
            };
        }
        Action sync=delegate{
            var raw=hex.Text.Trim();if(!Store.ColorOk(raw))return;
            var color=(Color)ColorConverter.ConvertFromString(raw);
            preview.Background=new SolidColorBrush(color);
            syncing=true;
            channels[0].Value=color.R;channels[1].Value=color.G;channels[2].Value=color.B;
            syncing=false;
        };
        hex.TextChanged+=delegate{sync();};sync();
        f.Label("HEX");f.Fields.Children.Add(hex);
        f.Run(delegate{
            if(!Store.ColorOk(hex.Text.Trim()))throw new System.IO.IOException("Укажи цвет в формате #8154EF.");
            input.Text=hex.Text.Trim().ToUpperInvariant();
        },"Выбрать");
    }
}
}
