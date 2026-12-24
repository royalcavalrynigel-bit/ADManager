using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace Modern {
public partial class NetworkView : UserControl {
    readonly Func<List<NetworkDevice>> known;
    List<NetworkDevice> current=new List<NetworkDevice>(), comparison;
    string title=Ui.T("Инвентаризация"), message="";
    bool updating,dirty,fromDirectory;
    NetworkDevice Selected {get{return Devices.SelectedItem as NetworkDevice;}}
    sealed class Snapshot {
        public string FilePath {get;set;}
        public string Title {get;set;}
    }
    Snapshot Baseline {get{return Snapshots.SelectedItem as Snapshot;}}
    readonly Func<Station,HardwareInventory> readAdapters;
    readonly Func<string,string> readNeighbor;
    readonly Queue<NetworkDevice> pending=new Queue<NetworkDevice>();
    int workers, generation, remaining, total;
    internal NetworkView(Func<List<NetworkDevice>> source,Func<Station,HardwareInventory> reader=null,Func<string,string> neighbor=null){
        readNeighbor=neighbor??(ip=>LocalInventory.KnownNeighbor(ip,LocalSubnet.Available(),LocalInventory.Resolve));
        readAdapters=reader??DirectoryReader.ReadAdapters;
        known=source;
        InitializeComponent();
        InitDiscovery();
        Known.Click+=(o,e)=>RunLocal(UseKnown);
        Import.Click+=(o,e)=>Run(ImportCsv);
        Export.Click+=(o,e)=>Run(ExportCsv);
        Save.Click+=(o,e)=>Run(SaveList);
        Open.Click+=(o,e)=>Run(()=>LoadHistory(false));
        Compare.Click+=(o,e)=>Run(()=>LoadHistory(true));
        EndComparison.Click+=(o,e)=>Present(null,title);
        OnlyChanges.Click+=(o,e)=>Filter();
        ApplyMac.Click+=(o,e)=>RunLocal(()=>{
            var row=Selected;
            row.SetMac(WakePacket.Normalize(MacBox.Text.Trim()));
            dirty=true;
            message=Ui.T("MAC изменён в текущем списке. Сохраните снимок, чтобы оставить изменение.");
            Filter();
        });
        Wake.Click+=(o,e)=>Run(WakeSelected);
        Devices.SelectionChanged+=(o,e)=>Describe();
        Query.TextChanged+=(o,e)=>Filter();
        Types.SelectionChanged+=(o,e)=>Filter();
        RangeBox.TextChanged+=(o,e)=>Filter();
        Reset.Click+=(o,e)=>ClearFilters();
        PreviewKeyDown+=(o,e)=>{
            if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){Query.Focus();Query.SelectAll();e.Handled=true;}
        };
        Present(null,title);
        try{RefreshHistory(null);UseKnown();}catch(Exception ex){Status.Text=ex.Message;}
    }
    internal bool CanDiscard(){
        return !dirty||Dialog.Show(Window.GetWindow(this),Ui.T("В списке есть несохранённые изменения MAC. Продолжить без сохранения?"),
            Ui.T("Сеть"),MessageBoxButton.YesNo)==MessageBoxResult.Yes;
    }
    async void Run(Func<Task> work){
        if(!IsEnabled)return;
        IsEnabled=false;
        try{await work();}
        catch(Exception ex){Status.Text=message=Ui.T("Ошибка. ")+ex.Message;}
        finally{IsEnabled=true;}
    }
    void RunLocal(Action work){Run(()=>{work();return Task.FromResult(true);});}
    void UseKnown(){
        var rows=known();
        if(rows.Count==0){
            if(fromDirectory&&original==null&&comparison==null&&!dirty)
                Replace(rows,Ui.T("Инвентаризация"));
            Status.Text=message=Ui.T("Выберите «Поиск в подсети», загрузите ПК и принтеры из ADManager или импортируйте CSV.");
            return;
        }
        if(!CanDiscard())return;
        Replace(rows,"ADManager · "+DateTime.Now.ToString("HH:mm"));
        fromDirectory=true;
        foreach(var row in rows)
            if(row.Computer!=null&&String.IsNullOrEmpty(row.Mac))pending.Enqueue(row);
        remaining=total=pending.Count;
        if(total==0)return;
        ShowMacProgress();
        while(workers<6&&pending.Count>0)ReadNextMac();
    }
    internal void StopMacReads(){
        generation++;
        pending.Clear();
        MacProgress.Text="";
    }
    void ShowMacProgress(){
        MacProgress.Text=String.Format(Ui.T("MAC по WMI / ARP · проверено {0} из {1}"),total-remaining,total);
    }
    async void ReadNextMac(){
        workers++;
        try{
            while(pending.Count>0){
                int batch=generation;
                var row=pending.Dequeue();
                string mac="";
                bool wmiFailed=false;
                try{
                    var adapters=await Task.Run(()=>readAdapters(row.Computer));
                    mac=adapters.MacFor(row.Ip);
                }catch(Exception){wmiFailed=true;}
                // An ambiguous adapter match stays blank.
                if(wmiFailed&&batch==generation&&String.IsNullOrEmpty(row.Mac)){
                    try{mac=await Task.Run(()=>readNeighbor(row.Ip));}
                    catch(Exception){ /* Interface unavailable or no ARP response. */ }
                }
                if(batch!=generation)continue;
                if(!String.IsNullOrEmpty(mac)&&String.IsNullOrEmpty(row.Mac)){
                    row.SetMac(mac);
                    if(Selected==row&&MacBox.Text.Length==0)MacBox.Text=mac;
                }
                remaining--;
                ShowMacProgress();
                if(remaining==0&&Query.Text.Length>0)Filter();
            }
        }finally{workers--;}
    }
    async Task ImportCsv(){
        var file=new OpenFileDialog{Filter="CSV (*.csv)|*.csv",Title=Ui.T("Устройства сети")};
        if(file.ShowDialog(Window.GetWindow(this))!=true||!CanDiscard())return;
        Status.Text=Ui.T("Чтение CSV…");
        var rows=await Task.Run(()=>NetworkImport.Read(file.FileName));
        Replace(rows,Path.GetFileName(file.FileName));
    }
    async Task ExportCsv(){
        var file=new SaveFileDialog{Filter="CSV (*.csv)|*.csv",FileName="Network-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv"};
        if(file.ShowDialog(Window.GetWindow(this))!=true)return;
        var rows=Devices.Items.Cast<NetworkDevice>().Select(d=>d.Copy()).ToList();
        await Task.Run(()=>NetworkImport.Write(file.FileName,rows));
        Status.Text=message=Ui.T("Экспортировано строк: ")+rows.Count;
    }
    void RefreshHistory(string select){
        var items=NetworkHistory.Files().Select(path=>new Snapshot{FilePath=path,
            Title=File.GetLastWriteTime(path).ToString("dd.MM.yyyy   HH:mm:ss.fff")}).ToList();
        Snapshots.ItemsSource=items;
        Snapshots.SelectedItem=items.FirstOrDefault(x=>x.FilePath==select)??items.FirstOrDefault();
        Open.IsEnabled=items.Count>0;
        Compare.IsEnabled=items.Count>0&&current.Count>0;
    }
    async Task SaveList(){
        Status.Text=Ui.T("Сохранение полного списка…");
        var snapshot=current.Select(d=>d.Copy()).ToList();
        var path=await Task.Run(()=>NetworkHistory.Save(snapshot));
        if(original==null)dirty=false;
        RefreshHistory(path);
        Status.Text=message=Ui.T("Снимок сохранён. Устройств: ")+current.Count+Ui.T(" (включая скрытые фильтрами).");
    }
    async Task LoadHistory(bool compare){
        var baseline=Baseline;
        if(baseline==null||(!compare&&!CanDiscard()))return;
        Status.Text=Ui.T("Чтение истории…");
        var rows=await Task.Run(()=>NetworkHistory.Load(baseline.FilePath));
        if(compare){
            StopMacReads();
            var diff=await Task.Run(()=>NetworkHistory.Compare(rows,current));
            Present(diff,baseline.Title+" → "+title);
            Status.Text=message=Ui.T("Новые: ")+diff.Count(r=>r.Change==Ui.T("Новое"))+Ui.T("    Отсутствуют: ")+diff.Count(r=>r.Change==Ui.T("Отсутствует"))+
                Ui.T("    Изменены: ")+diff.Count(r=>r.Change!=""&&r.Change!=Ui.T("Новое")&&r.Change!=Ui.T("Отсутствует"))+"    •    "+Origin.Text;
        }else Replace(rows,Ui.T("Снимок ")+baseline.Title);
    }
    internal void Replace(List<NetworkDevice> rows,string label){
        StopMacReads();
        original=null;
        current=rows;title=label;dirty=false;fromDirectory=false;
        Present(null,title);
    }
    void Present(List<NetworkDevice> diff,string label){
        comparison=diff;
        Origin.Text=label;
        bool comparing=diff!=null;
        bool discovered=original!=null&&!comparing;
        OnlyUnknown.Visibility=BackToInventory.Visibility=Devices.Columns[2].Visibility=
            discovered?Visibility.Visible:Visibility.Collapsed;
        ApplyMac.IsEnabled=!discovered;
        MacBox.IsReadOnly=discovered;
        EndComparison.Visibility=OnlyChanges.Visibility=Devices.Columns[1].Visibility=comparing?Visibility.Visible:Visibility.Collapsed;
        OnlyChanges.IsChecked=comparing;
        Save.IsEnabled=!comparing&&current.Count>0;
        Compare.IsEnabled=Baseline!=null&&current.Count>0;
        message=Ui.T("Диапазон фильтрует загруженные адреса. Пример: 192.0.2.1-192.0.2.50, 198.51.100.0/24");
        updating=true;
        Types.ItemsSource=new[]{Ui.T("Все типы")}.Concat((diff??current).Select(r=>TypeName(r)).Distinct().OrderBy(s=>s)).ToList();
        ClearFilters();
    }
    static string TypeName(NetworkDevice r){return String.IsNullOrEmpty(r.Kind)?Ui.T("Не определён"):r.Kind;}
    void ClearFilters(){
        updating=true;
        RangeBox.Clear();Query.Clear();Types.SelectedIndex=0;OnlyUnknown.IsChecked=false;
        updating=false;Filter();
    }
    void Filter(){
        if(updating)return;
        var list=comparison??current;
        var selected=Selected;
        var search=Query.Text.Trim();
        var rows=new List<NetworkDevice>();
        Status.Text=message;
        try{
            var match=NetworkDevice.Range(RangeBox.Text);
            rows=list.Where(d=>(OnlyChanges.IsChecked!=true||d.Change!="")&&
                (OnlyUnknown.IsChecked!=true||d.Unrecognized)&&
                (Types.SelectedIndex<=0||TypeName(d)==(string)Types.SelectedItem)&&match(d)&&
                (search==""||String.Join(" ",d.Ip,d.Name,d.Kind,d.Vendor,d.Mac,d.Source,d.Change,d.Match)
                    .IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
        }catch(FormatException ex){Status.Text=ex.Message;}
        Devices.ItemsSource=rows;
        Devices.SelectedItem=rows.Contains(selected)?selected:rows.FirstOrDefault();
        Count.Text=rows.Count+Ui.T(" из ")+list.Count;
        Export.IsEnabled=rows.Count!=0;
        Empty.Visibility=rows.Count==0?Visibility.Visible:Visibility.Collapsed;
        Empty.Text=list.Count==0?Ui.T("Для поиска устройств выберите «Поиск в подсети»"):
            comparison!=null&&OnlyChanges.IsChecked==true&&list.All(d=>d.Change=="")?Ui.T("Нет изменений"):Ui.T("Нет подходящих устройств");
        Describe();
    }
    void Describe(){
        var d=Selected;
        DeviceTitle.Text=d==null?Ui.T("Устройство"):String.IsNullOrEmpty(d.Name)?d.Ip:d.Name;
        AddressText.Text=d==null?Ui.T("Выберите строку"):String.IsNullOrEmpty(d.Name)?"":d.Ip;
        Description.Text=d==null?"":TypeName(d)+" · "+(d.Vendor==""?Ui.T("Производитель неизвестен"):d.Vendor)+" · "+d.Source+
            (comparison!=null?"\nMAC: "+d.Mac:"");
        Differences.Text=d==null?"":comparison==null?d.Match:d.Change;
        WakePanel.Visibility=d==null||comparison!=null?Visibility.Collapsed:Visibility.Visible;
        Wake.IsEnabled=d!=null&&d.Match!=Ui.T("Общий MAC");
        MacBox.Text=d==null?"":d.Mac;
    }
    async Task WakeSelected(){
        var d=Selected;
        var mac=WakePacket.Normalize(MacBox.Text.Trim());
        if(mac!=d.Mac)throw new InvalidOperationException(Ui.T("Сначала запишите MAC в список."));
        if(Dialog.Show(Window.GetWindow(this),Ui.T("Отправить Wake-on-LAN в локальной подсети?\n")+d.Ip+"\n"+mac,
            "Wake-on-LAN",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        await Task.Run(()=>WakePacket.Send(d.Ip,mac));
        Status.Text=message=Ui.T("Пакет отправлен для ")+mac+Ui.T(". Включение устройства не проверялось.");
    }
}
}
