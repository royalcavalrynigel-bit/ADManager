using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Collections.Generic;

namespace Modern {
public partial class Exchange:Window {
    CancellationTokenSource transfer;
    BrowserPane active;
    bool busy;
    string host;
    internal Exchange(Station station){
        InitializeComponent();
        WindowButtons.Frame(this);
        host=station.Target;
        Title=Ui.T("Файлообменник • ")+host;
        Subtitle.Text=Environment.MachineName+"   ⇄   "+host+"      "+station.Owner;
        active=LeftPane;
        LeftPane.GotKeyboardFocus+=(o,e)=>{active=LeftPane;Buttons();};
        RightPane.GotKeyboardFocus+=(o,e)=>{active=RightPane;Buttons();};
        LeftPane.Changed=RightPane.Changed=Buttons;
        LeftPane.Setup(null);RightPane.Setup(station);
        var commands=new[]{ViewButton,EditButton,CopyButton,MoveButton,CreateButton,DeleteButton};
        foreach(var button in commands)button.Click+=async(o,e)=>await Execute((Button)o);
        Cancel.Click+=(o,e)=>Stop();
        Closing+=(o,e)=>{if(transfer!=null||busy){e.Cancel=true;Stop();}};
        Settings.Click+=(o,e)=>Desktop.Preferences();
        PreviewKeyDown+=async(o,e)=>{
            int i=(int)e.Key-(int)Key.F3;
            if(Keyboard.Modifiers==ModifierKeys.None&&i>=0&&i<commands.Length){
                e.Handled=true;await Execute(commands[i]);
            }
            if(e.Key==Key.Escape&&transfer!=null){e.Handled=true;Stop();}
        };
        Buttons();
    }
    void Stop(){if(transfer!=null){transfer.Cancel();Message.Text=Ui.T("Остановка после текущего обращения к диску…");}}
    void Buttons(){
        SourceLabel.Text=active==LeftPane?Ui.T("Источник • мой ПК"):Ui.T("Источник • ")+host;
        bool available=!busy&&transfer==null&&active.Confirmed;
        var rows=active.Selection;
        CreateButton.IsEnabled=available;
        DeleteButton.IsEnabled=available&&rows.Length==1;
        ViewButton.IsEnabled=EditButton.IsEnabled=DeleteButton.IsEnabled&&!rows[0].Folder;
        CopyButton.IsEnabled=available&&LeftPane.Confirmed&&RightPane.Confirmed&&rows.Length>0;
        MoveButton.IsEnabled=CopyButton.IsEnabled&&ViewButton.IsEnabled;
    }
    string FolderName(string path){
        var dialog=Desktop.WindowFor(Ui.T("Создать папку"),490,220);
        dialog.Owner=this;
        var panel=new StackPanel{Margin=new Thickness(18)};
        var input=new TextBox{Margin=new Thickness(0,10,0,10)};
        var ok=new Button{Content=Ui.T("Создать"),IsDefault=true,Style=(Style)FindResource("Primary")};
        ok.Click+=(o,e)=>dialog.DialogResult=true;
        panel.Children.Add(new TextBlock{Text=path,TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=path});
        panel.Children.Add(input);panel.Children.Add(ok);
        dialog.Content=panel;dialog.Loaded+=(o,e)=>input.Focus();
        if(dialog.ShowDialog()!=true)return null;
        string name=input.Text.Trim();
        if(name.Length==0||name.EndsWith(".")||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
            throw new IOException(Ui.T("Введите имя одной папки без пути."));
        return Path.Combine(path,name);
    }
    async Task Execute(Button button){
        if(!button.IsEnabled||busy||transfer!=null)return;
        var from=active;
        var to=from==LeftPane?RightPane:LeftPane;
        if(button==CopyButton){await Copy(from==LeftPane);return;}
        var row=from.Selection.FirstOrDefault();
        string path=from.Current, destination=to.Current;
        busy=true;Panels.IsEnabled=Settings.IsEnabled=false;Buttons();
        try{
            if(button==CreateButton){
                var folder=FolderName(path);
                if(folder==null)return;
                await Task.Run(()=>{Transfer.CheckParents(path);Directory.CreateDirectory(folder);});
            }else{
                if(button==MoveButton||button==DeleteButton){
                    string question=button==MoveButton?Ui.T("Переместить без замены?\n")+row.Path+"\n→ "+destination:
                        Ui.T("Удалить без корзины?\n")+row.Path+Ui.T("\nМожно удалить только файл или пустую папку.");
                    if(Dialog.Show(this,question,button.Content.ToString(),MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                }
                await Task.Run(()=>{Transfer.CheckParents(path);Transfer.Ordinary(row.Path);});
                if(button==ViewButton){
                    var content=await Task.Run(()=>{
                        using(var reader=new StreamReader(row.Path)){
                            var buffer=new char[65536];
                            int count=reader.ReadBlock(buffer,0,buffer.Length);
                            return new string(buffer,0,count)+(reader.EndOfStream?"":Ui.T("\n… Показано начало файла"));
                        }
                    });
                    var view=Desktop.WindowFor(row.Name,820,570);
                    view.Owner=this;
                    view.Content=new TextBox{IsReadOnly=true,Text=content,Margin=new Thickness(12),
                        VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
                    view.ShowDialog();return;
                }
                if(button==EditButton){
                    using(System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                        Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+row.Path+"\""){UseShellExecute=false})){}
                    return;
                }
                if(button==MoveButton){
                    await Task.Run(()=>{Transfer.CheckParents(destination);File.Move(row.Path,Path.Combine(destination,row.Name));});
                    await to.RefreshFolder();
                }else if(button==DeleteButton){
                    await Task.Run(()=>{if(row.Folder)Directory.Delete(row.Path,false);else File.Delete(row.Path);});
                }
            }
            Message.Text=button.Content+Ui.T(" • Готово");
            Desktop.Log(Ui.T("Файлообменник • ")+button.Content+" • "+path);
            await from.RefreshFolder();
        }catch(Exception ex){Dialog.Show(this,ex.Message,button.Content.ToString());}
        finally{busy=false;Panels.IsEnabled=Settings.IsEnabled=true;Buttons();}
    }
    async Task Copy(bool send){
        if(!CopyButton.IsEnabled)return;
        var from=send?LeftPane:RightPane;
        var to=send?RightPane:LeftPane;
        var selected=from.Selection;
        string destination=to.Current;
        if(Dialog.Show(this,Ui.T("Выбрано объектов • ")+selected.Length+Ui.T("\n\nОткуда\n")+from.Current+Ui.T("\n\nКуда\n")+destination+Ui.T("\n\nСуществующие файлы будут пропущены. Начать копирование?"),
            Ui.T("Копирование"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        transfer=new CancellationTokenSource();
        var current=transfer;
        var job=new Transfer(current.Token);
        Panels.IsEnabled=Settings.IsEnabled=false;Cancel.IsEnabled=true;Buttons();
        Bar.Value=0;Bar.IsIndeterminate=true;Message.Text=Ui.T("Проверка выбранных папок…");
        string status="";
        try{
            var progress=new Progress<Transfer.Tick>(value=>{
                if(transfer!=current||current.IsCancellationRequested)return;
                Bar.IsIndeterminate=false;Bar.Value=value.Percent;Message.Text=value.Label;
            });
            await Task.Run(()=>job.Run(selected,destination,progress));
            status=Ui.T("Готово");Bar.Value=100;
        }catch(OperationCanceledException){status=Ui.T("Остановлено");}
        catch(Exception ex){status=Ui.T("Ошибка • ")+ex.Message;}
        finally{
            Cancel.IsEnabled=false;Bar.IsIndeterminate=false;
            transfer=null;current.Dispose();
            Panels.IsEnabled=Settings.IsEnabled=true;
            Message.Text=status+"   •   "+job.Totals;
            Desktop.Log(Ui.T("Файлообменник • ")+(send?Ui.T("на "):Ui.T("с "))+host+" • "+status.Split('•')[0]+" • "+job.Totals);
        }
        await to.RefreshFolder();Buttons();
    }
}
internal sealed class Transfer {
    internal struct Tick {internal string Label;internal double Percent;}
    sealed class Entry {internal string Source,Target;internal long Bytes;internal DateTime Time;}
    readonly List<Entry> files=new List<Entry>();
    readonly List<string> folders=new List<string>();
    readonly CancellationToken token;
    int copied,skipped;
    long total,done;
    internal string Totals {get{return Ui.T("Файлов скопировано ")+copied+Ui.T("   •   Пропущено ")+skipped;}}
    internal Transfer(CancellationToken cancellation){token=cancellation;}
    internal static void Ordinary(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException(Ui.T("Ссылки и точки подключения не копируются • ")+path);
    }
    internal static void CheckParents(string path){
        for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent)Ordinary(dir.FullName);
    }
    void Plan(FileSystemInfo item,string parent){
        token.ThrowIfCancellationRequested();
        Ordinary(item.FullName);
        if(item.Name.TrimEnd(' ','.')!=item.Name)throw new IOException(Ui.T("Недопустимое имя • ")+item.Name);
        string target=Path.Combine(parent,item.Name);
        var folder=item as DirectoryInfo;
        if(folder!=null){
            folders.Add(target);
            foreach(var child in folder.EnumerateFileSystemInfos())Plan(child,target);
        }else{
            var file=(FileInfo)item;
            files.Add(new Entry{Source=file.FullName,Target=target,Bytes=file.Length,Time=file.LastWriteTimeUtc});
            total+=file.Length;
        }
    }
    internal void Run(FileRow[] rows,string destination,IProgress<Tick> progress){
        CheckParents(destination);
        CheckParents(Path.GetDirectoryName(rows[0].Path));
        foreach(var row in rows){
            var item=row.Folder?(FileSystemInfo)new DirectoryInfo(row.Path):new FileInfo(row.Path);
            Plan(item,destination);
        }
        foreach(string dir in folders){
            token.ThrowIfCancellationRequested();
            Directory.CreateDirectory(dir);Ordinary(dir);
        }
        var buffer=new byte[1024*1024];
        var timer=System.Diagnostics.Stopwatch.StartNew();
        foreach(var file in files){
            token.ThrowIfCancellationRequested();
            if(File.Exists(file.Target)){skipped++;done+=file.Bytes;continue;}
            string temp=Path.Combine(Path.GetDirectoryName(file.Target),".ad-"+Guid.NewGuid().ToString("N")+".partial");
            bool owned=false;
            try{
                Ordinary(file.Source);
                using(var source=new FileStream(file.Source,FileMode.Open,FileAccess.Read,FileShare.Read))
                using(var target=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    owned=true;
                    int n;
                    while((n=source.Read(buffer,0,buffer.Length))>0){
                        token.ThrowIfCancellationRequested();
                        target.Write(buffer,0,n);done+=n;
                        if(timer.ElapsedMilliseconds>=120){
                            progress.Report(new Tick{Label=Path.GetFileName(file.Source)+"   •   "+FileRow.Format(done)+" / "+FileRow.Format(total),Percent=100.0*done/Math.Max(1,total)});
                            timer.Restart();
                        }
                    }
                    if(target.Length!=file.Bytes)throw new IOException(Ui.T("Размер файла изменился • ")+file.Source);
                }
                token.ThrowIfCancellationRequested();
                File.SetLastWriteTimeUtc(temp,file.Time);
                File.Move(temp,file.Target);
                owned=false;copied++;
            }finally{if(owned)File.Delete(temp);}
        }
    }
}
}
