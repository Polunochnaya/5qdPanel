using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace PanelDesktop {
internal sealed partial class Desktop {
    readonly MediaPlayer[] players=new MediaPlayer[2];
    readonly Button[] previews=new Button[2];
    void RemoveCopy(string file){
        if(String.IsNullOrEmpty(file))return;
        try{File.Delete(MediaPath(file));}
        catch(Exception ex){Record(null,"Не удалось удалить локальную копию · "+ex.Message);}
    }
    void StopSounds(){StopSound(0);StopSound(1);}
    void StopSound(int i){
        var player=players[i];players[i]=null;
        if(previews[i]!=null)previews[i].Content="Прослушать";
        if(player!=null)player.Close();
    }
    void StartSounds(){
        if(data.Music.Enabled&&data.Music.File!="")PlaySound(0,data.Music,false);
        if(data.Voice.Enabled&&data.Voice.File!="")PlaySound(1,data.Voice,false);
    }
    void PlaySound(int i,SoundSlot slot,bool preview){
        StopSound(i);
        Action fail=delegate{
            StopSound(i);
            string message="Не удалось проиграть «"+slot.Name+"». Проверь файл и поддержку формата в Windows.";
            Record(null,message);if(preview)Ui.Warn(message);
        };
        try{
            string path=MediaPath(slot.File);
            if(!File.Exists(path)){fail();return;}
            var player=new MediaPlayer();players[i]=player;
            player.Volume=i==0 ? .55 : 1;
            player.MediaEnded+=delegate{if(players[i]==player)StopSound(i);};
            player.MediaFailed+=delegate{if(players[i]==player)fail();};
            player.Open(new Uri(path,UriKind.Absolute));
            player.Play();
            if(previews[i]!=null)previews[i].Content="Стоп";
        }catch{fail();}
    }
    void ChangeSound(int i,SoundSlot slot,bool remove){
        string id="",name="";
        if(remove){
            if(!Ui.Ask("Удалить звук «"+slot.Name+"» из панели?"))return;
        }else{
            var picker=new OpenFileDialog{Title=i==0?"Музыка при запуске":"Дополнительный звук",Filter="Звук MP3 или M4A|*.mp3;*.m4a"};
            if(picker.ShowDialog(Window)!=true)return;
            string file=picker.FileName,ext=Path.GetExtension(file).ToLowerInvariant();
            if(ext!=".mp3"&&ext!=".m4a")throw new IOException("Выбери MP3 или M4A.");
            using(var src=File.OpenRead(file)){
                if(src.Length>128*1024*1024)throw new IOException("Выбери звук до 128 МБ.");
                var header=new byte[12];
                if(src.Read(header,0,12)<12 || (ext==".mp3"?
                    !((header[0]==255&&(header[1]&224)==224)||System.Text.Encoding.ASCII.GetString(header,0,3)=="ID3"):
                    System.Text.Encoding.ASCII.GetString(header,4,4)!="ftyp"))
                    throw new IOException("Не удалось распознать формат звука.");
                id=Store.Id()+ext;name=Path.GetFileName(file);
                Directory.CreateDirectory(MediaPath(""));
                src.Position=0;
                try{using(var dest=new FileStream(MediaPath(id),FileMode.CreateNew,FileAccess.Write))src.CopyTo(dest);}
                catch{RemoveCopy(id);throw;}
            }
        }
        var previous=slot.File;var oldName=slot.Name;bool enabled=slot.Enabled;
        slot.File=id;slot.Name=name;slot.Enabled=true;
        try{Save();}catch{slot.File=previous;slot.Name=oldName;slot.Enabled=enabled;RemoveCopy(id);throw;}
        StopSound(i);
        if(previous!=data.Music.File&&previous!=data.Voice.File)RemoveCopy(previous);
        Draw();
    }
    void SoundRow(StackPanel panel,int index,string title,SoundSlot slot){
        var row=new StackPanel{Margin=new Thickness(0,10,0,0)};
        row.Children.Add(Ui.Title(title,14));
        bool has=slot.File!="";
        if(has)row.Children.Add(Ui.Text(slot.Name,13,"#CCBFD7"));
        var controls=Ui.Row(Ui.Button(has?"Заменить…":"＋  Добавить…",delegate{ChangeSound(index,slot,false);}));
        if(has){
            var enabled=new CheckBox{Content="При запуске",IsChecked=slot.Enabled,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4,0,10,0)};
            enabled.Click+=delegate{Ui.Guard(delegate{
                bool old=slot.Enabled;slot.Enabled=enabled.IsChecked==true;
                try{Save();}catch{slot.Enabled=old;enabled.IsChecked=old;throw;}
                if(!slot.Enabled)StopSound(index);
            });};
            controls.Children.Insert(0,enabled);
            previews[index]=Ui.Button(players[index]==null?"Прослушать":"Стоп",delegate{
                if(players[index]!=null)StopSound(index);else PlaySound(index,slot,true);
            });
            controls.Children.Add(previews[index]);
            controls.Children.Add(Ui.Button("Удалить",delegate{ChangeSound(index,slot,true);}));
        }else previews[index]=null;
        row.Children.Add(controls);panel.Children.Add(row);
    }
    void MediaCards(){
        StickerCard();
        var panel=new StackPanel();
        panel.Children.Add(Ui.Title("Звуки при запуске",17));
        panel.Children.Add(Ui.Text("MP3 или M4A · оба звука могут играть одновременно, по одному разу.",13));
        SoundRow(panel,0,"Музыка",data.Music);
        SoundRow(panel,1,"Фраза или второй звук",data.Voice);
        pages.Children.Add(Ui.Card(panel));
    }
}
}
