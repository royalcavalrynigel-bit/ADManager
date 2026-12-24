using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Diagnostics;

namespace Modern {
public partial class Shell {
    void OpenPhoneTools(){
        try{
            var paths=new[]{Desktop.Get("QvpTools"),Path.Combine(Desktop.Utils,"qvptools.exe"),
                Path.Combine(Desktop.Utils,@"qvptools\qvptools.exe"),Path.Combine(Desktop.Home,"qvptools.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"QVPTools\qvptools.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),@"QVPTools\qvptools.exe")};
            var file=paths.FirstOrDefault(p=>Path.IsPathRooted(p)&&File.Exists(p));
            if(file==null){
                var pick=new Microsoft.Win32.OpenFileDialog{Title=Ui.T("Укажите qvptools.exe"),Filter="QVPTools|qvptools.exe"};
                if(pick.ShowDialog(this)!=true)return;
                file=pick.FileName;
                if(!String.Equals(Path.GetFileName(file),"qvptools.exe",StringComparison.OrdinalIgnoreCase))return;
                Desktop.Save("QvpTools",file);
            }
            using(Process.Start(new ProcessStartInfo(file){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(file)})){}
        }catch(Exception ex){Dialog.Show(this,ex.Message,Ui.T("IP-телефония"));}
    }
    void AddSearchField(){
        var line=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,10,7)};
        var choices=new[]{Ui.T("Имя"),Ui.T("Логин"),Ui.T("Компьютер"),Ui.T("Кабинет"),Ui.T("IP-адрес"),Ui.T("Телефон"),Ui.T("Описание"),Ui.T("Домен"),Ui.T("ОС"),Ui.T("Версия АИС"),Ui.T("Статус"),Ui.T("Тип"),Ui.T("Должность (AD)"),Ui.T("Отдел (AD)")};
        var key=new ComboBox{Width=168,ItemsSource=choices.Take(Compact&&!favorite?14:12).ToArray(),SelectedIndex=0};
        var value=new TextBox{Width=160,Margin=new Thickness(4,0,4,0),VerticalContentAlignment=VerticalAlignment.Center};
        var remove=new Button{Content="×",ToolTip=Ui.T("Убрать условие"),Padding=new Thickness(9,3,9,3)};
        line.Children.Add(key);line.Children.Add(value);line.Children.Add(remove);
        Fields.Children.Add(line);
        key.SelectionChanged+=(o,e)=>Filter();
        value.TextChanged+=(o,e)=>Filter();
        remove.Click+=(o,e)=>{Fields.Children.Remove(line);Filter();};
        value.Focus();
    }
    bool MatchesFields(Station pc,DirectoryRow row){
        foreach(StackPanel line in Fields.Children){
            var term=((TextBox)line.Children[1]).Text.Trim();
            if(term.Length==0)continue;
            string field=null;
            switch(((ComboBox)line.Children[0]).SelectedIndex){
                case 0:field=row!=null?row.Name:pc.Person??pc.Owner;break;
                case 1:field=row!=null?row.Login:pc.Login;break;
                case 2:field=pc==null?null:pc.Name;break;
                case 3:field=row!=null&&!String.IsNullOrEmpty(row.Room)?row.Room:pc==null?null:pc.Location;break;
                case 4:field=pc==null?null:pc.Ip;break;
                case 5:field=row!=null&&!String.IsNullOrEmpty(row.Telephone)?row.Telephone:pc==null?null:pc.Phone;break;
                case 6:field=row!=null?row.Description:pc.Owner;break;
                case 7:field=row!=null?row.Domain:pc.Domain;break;
                case 8:field=pc==null?null:pc.Os;break;
                case 9:field=pc==null?null:pc.Version;break;
                case 10:field=row!=null?row.State:pc.Online;break;
                case 12:field=row==null?null:row.Role;break;
                case 13:field=row==null?null:row.Department;break;
                case 11:field=row!=null?row.TypeLabel:Ui.T("ПК");break;
            }
            if((field??"").IndexOf(term,StringComparison.CurrentCultureIgnoreCase)<0)return false;
        }
        return true;
    }
    bool autoRunning;
    readonly CancellationTokenSource lifetime=new CancellationTokenSource();
    void SetupFiltersAndTimer(){
        AddField.Click+=(o,e)=>AddSearchField();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMinutes(10)};
        timer.Tick+=async(o,e)=>await RefreshAvailability(null);
        Loaded+=(o,e)=>timer.Start();
        Closed+=(o,e)=>{timer.Stop();lifetime.Cancel();};
    }
    async Task RefreshAvailability(Action<Station> testProbe){
        if(autoRunning||AnyScan||computers.Checking||aisScan.Checking)return;
        autoRunning=true;
        try{
            var source=computers;
            var token=lifetime.Token;
            var queue=new Queue<IGrouping<string,Station>>(computers.Rows.Concat(aisScan.Rows)
                .Concat(records.Select(r=>r.PC)).Where(p=>p!=null&&!p.Disabled).GroupBy(p=>p.DeviceKey,StringComparer.OrdinalIgnoreCase));
            await Task.WhenAll(Enumerable.Range(0,2).Select(async worker=>{
                while(source==computers&&queue.Count>0&&!token.IsCancellationRequested&&!AnyScan&&!computers.Checking&&!aisScan.Checking){
                    var group=queue.Dequeue();
                    var copy=group.First().Copy();
                    copy.Ip="";copy.Latency=null;
                    await DirectoryReader.BoundedProbe(copy,false,token,testProbe,6500,true);
                    if(source!=computers||token.IsCancellationRequested||AnyScan||computers.Checking||aisScan.Checking)return;
                    foreach(var pc in group){
                        pc.NetworkStamp=copy.NetworkStamp;pc.NetworkReused=copy.NetworkReused;
                        pc.Ip=copy.Ip;pc.Latency=copy.Latency;pc.Online=copy.Online;pc.Notify();
                    }
                    await Task.Delay(150,token);
                }
            }));
            if(!token.IsCancellationRequested){Filter();Describe();}
        }catch(OperationCanceledException){}
        catch(Exception ex){Status.Text=Ui.T("Автопроверка • ")+ex.Message;}
        finally{autoRunning=false;}
    }
}
}
