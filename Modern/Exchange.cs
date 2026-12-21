using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Collections.Generic;

namespace Modern {
public partial class Exchange:Window {
    CancellationTokenSource transfer;
    BrowserPane active;
    string host;
    internal Exchange(Station station){
        InitializeComponent();
        WindowButtons.Frame(this);
        host=station.Target;
        Title="Файлообменник • "+host;
        Subtitle.Text=Environment.MachineName+"   ⇄   "+host+"      "+station.Owner;
        active=LeftPane;
        LeftPane.GotKeyboardFocus+=(o,e)=>active=LeftPane;
        RightPane.GotKeyboardFocus+=(o,e)=>active=RightPane;
        LeftPane.Changed=RightPane.Changed=Buttons;
        LeftPane.Setup(null);RightPane.Setup(station);
        Send.Click+=async(o,e)=>await Copy(true);
        Receive.Click+=async(o,e)=>await Copy(false);
        Cancel.Click+=(o,e)=>Stop();
        Closing+=(o,e)=>{if(transfer!=null){e.Cancel=true;Stop();}};
        Settings.Click+=(o,e)=>Desktop.Preferences();
        PreviewKeyDown+=async(o,e)=>{
            if(e.Key==Key.F5){e.Handled=true;await Copy(active==LeftPane);}
            if(e.Key==Key.Escape&&transfer!=null){e.Handled=true;Stop();}
        };
        Buttons();
    }
    void Stop(){if(transfer!=null){transfer.Cancel();Message.Text="Остановка после текущего обращения к диску…";}}
    void Buttons(){
        bool available=transfer==null&&LeftPane.Confirmed&&RightPane.Confirmed;
        Send.IsEnabled=available&&LeftPane.Selection.Length>0;
        Receive.IsEnabled=available&&RightPane.Selection.Length>0;
    }
    async Task Copy(bool send){
        if(!(send?Send:Receive).IsEnabled)return;
        var from=send?LeftPane:RightPane;
        var to=send?RightPane:LeftPane;
        var selected=from.Selection;
        string destination=to.Current;
        if(Dialog.Show(this,"Выбрано объектов • "+selected.Length+"\n\nОткуда\n"+from.Current+"\n\nКуда\n"+destination+"\n\nСуществующие файлы будут пропущены. Начать копирование?",
            "Копирование",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        transfer=new CancellationTokenSource();
        var current=transfer;
        var job=new Transfer(current.Token);
        Panels.IsEnabled=Settings.IsEnabled=false;Cancel.IsEnabled=true;Buttons();
        Bar.Value=0;Bar.IsIndeterminate=true;Message.Text="Проверка выбранных папок…";
        string status="";
        try{
            var progress=new Progress<Transfer.Tick>(value=>{
                if(transfer!=current||current.IsCancellationRequested)return;
                Bar.IsIndeterminate=false;Bar.Value=value.Percent;Message.Text=value.Label;
            });
            await Task.Run(()=>job.Run(selected,destination,progress));
            status="Готово";Bar.Value=100;
        }catch(OperationCanceledException){status="Остановлено";}
        catch(Exception ex){status="Ошибка • "+ex.Message;}
        finally{
            Cancel.IsEnabled=false;Bar.IsIndeterminate=false;
            transfer=null;current.Dispose();
            Panels.IsEnabled=Settings.IsEnabled=true;
            Message.Text=status+"   •   "+job.Totals;
            Desktop.Log("Файлообменник • "+(send?"на ":"с ")+host+" • "+status.Split('•')[0]+" • "+job.Totals);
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
    internal string Totals {get{return "Файлов скопировано "+copied+"   •   Пропущено "+skipped;}}
    internal Transfer(CancellationToken cancellation){token=cancellation;}
    static void Ordinary(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("Ссылки и точки подключения не копируются • "+path);
    }
    static void CheckParents(string path){
        for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent)Ordinary(dir.FullName);
    }
    void Plan(FileSystemInfo item,string parent){
        token.ThrowIfCancellationRequested();
        Ordinary(item.FullName);
        if(item.Name.TrimEnd(' ','.')!=item.Name)throw new IOException("Недопустимое имя • "+item.Name);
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
                    if(target.Length!=file.Bytes)throw new IOException("Размер файла изменился • "+file.Source);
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
