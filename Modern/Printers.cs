using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Modern {
public sealed class PrintQueueInfo {
    public string Name {get;set;}
    public string Address {get;set;}
    public string Port {get;set;}
    public string Driver {get;set;}
    public string Seen {get;set;}
    internal bool Cached;
    public string RoomNumber {get{return (PC.Location??"").Split(',').Last().Trim();}}
    public string Building {get{return (PC.Location??"").Contains(",")?PC.Location.Split(',')[0].Trim():"";}}
    public string CheckDay {get{return (Seen??"—").Split(' ')[0];}}
    public string Origin {get{return Cached?"Архив":"Текущий";}}
    public string LastCheck {get{return (Cached?"Архив • ":"")+(Seen??"—");}}
    public Station PC {get;set;}
    public string Endpoint {get{return String.IsNullOrEmpty(Address)?Port:Address;}}
    internal string Key {
        get {
            if(!String.IsNullOrEmpty(Address))return "tcp:"+Address;
            if(Name.StartsWith(@"\\")||Port.StartsWith(@"\\"))return "share:"+(Name.StartsWith(@"\\")?Name:Port);
            return "local:"+PC.Target+"|"+Name;
        }
    }
}
internal sealed class PrintReport {
    internal readonly List<PrintQueueInfo> Items=new List<PrintQueueInfo>();
    internal string Error;
    internal Station PC;
    static void Read(ManagementScope scope,string query,Action<ManagementBaseObject> add){
        using(var search=new ManagementObjectSearcher(scope,new ObjectQuery(query),new EnumerationOptions{
            ReturnImmediately=true,Rewindable=false,Timeout=TimeSpan.FromSeconds(10)}))
        using(var rows=search.Get())foreach(ManagementBaseObject row in rows)using(row)add(row);
    }
    internal static PrintReport Fetch(Station pc){
        var report=new PrintReport{PC=pc};
        try{
            var scope=new ManagementScope(@"\\"+pc.Target+@"\root\cimv2",new ConnectionOptions{Timeout=TimeSpan.FromSeconds(10)});
            string seen=LocalDb.Now;
            Read(scope,"SELECT Name, PortName, DriverName FROM Win32_Printer",row=>{
                report.Items.Add(new PrintQueueInfo{PC=pc,Seen=seen,Name=Convert.ToString(row["Name"]),Port=Convert.ToString(row["PortName"]),Driver=Convert.ToString(row["DriverName"])});
            });
            if(report.Items.Count>0){
                if(String.IsNullOrWhiteSpace(pc.Location)&&pc.Phone==null&&!String.IsNullOrEmpty(pc.Users)){
                    try{pc.Phone=DirectoryReader.Account(pc,false);}catch(System.Runtime.InteropServices.COMException){ /* Keep this PC without a vote. */ }
                }
                var ports=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                try{
                    Read(scope,"SELECT Name, HostAddress FROM Win32_TCPIPPrinterPort",row=>{
                        string address=Convert.ToString(row["HostAddress"]).Trim();
                        IPAddress ip;
                        ports[Convert.ToString(row["Name"])]=IPAddress.TryParse(address,out ip)?ip.ToString():address;
                    });
                }catch(Exception ex){report.Error="Нет данных о TCP/IP-портах. "+ex.Message;}
                foreach(var item in report.Items){
                    string address;
                    if(ports.TryGetValue(item.Port,out address))item.Address=address;
                }
            }
        }catch(Exception ex){report.Error=ex.Message;}
        return report;
    }
}

public partial class Printers:Window {
    List<Station> targets;
    readonly List<PrintReport> reports=new List<PrintReport>();
    Dictionary<string,PrintReport> snapshots;
    readonly PrinterBook book;
    internal readonly string ScopeId;
    readonly string label;
    List<PrinterGroup> groups=new List<PrinterGroup>();
    CancellationTokenSource stop;
    bool closeRequested,stockView;
    PrinterGroup Current {get{return List.SelectedItem as PrinterGroup;}}
    internal Printers(List<Station> pcs,string scope,string id="DEMO"){
        InitializeComponent();
        CaptionButtons.Attach(this,Workspace);
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        ScopeId=id;label=scope;
        book=new PrinterBook(id);
        UpdateTargets(pcs);
        NetworkOnly.Click+=(o,e)=>Filter();
        Search.TextChanged+=(o,e)=>Filter();
        List.SelectionChanged+=(o,e)=>SelectPrinter();
        Scan.Click+=async(o,e)=>{if(stop==null)await Collect();else{stop.Cancel();Scan.IsEnabled=false;Status.Text="Завершаем текущие запросы…";}};
        DetailsGrid.MouseDoubleClick+=(o,e)=>{
            var q=DetailsGrid.SelectedItem as PrintQueueInfo;
            if(q!=null&&targets.Count>0&&ItemsControl.ContainerFromElement(DetailsGrid,e.OriginalSource as DependencyObject) is DataGridRow)new StationCard(q.PC).Show();
        };
        Errors.Click+=(o,e)=>{
            var win=Desktop.WindowFor("Принтеры • неполные данные",690,420);
            win.Owner=this;
            win.Content=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                Text=String.Join("\n\n",reports.Where(r=>r.Error!=null).Select(r=>r.PC.Name+"    "+r.Error))};
            win.Show();
        };
        Copy.Click+=(o,e)=>{
            var g=Current;
            if(g!=null)Clipboard.SetText(g.Name+"    "+g.Endpoint+"   Каб. "+g.Room+"   "+g.Toner+Environment.NewLine+
                String.Join(Environment.NewLine,g.Items.Select(q=>q.PC.Name+"\t"+q.PC.Location+"\t"+q.Name+"\t"+q.LastCheck)));
        };
        Computers.Click+=(o,e)=>{stockView=false;SelectPrinter();};
        Supplies.Click+=(o,e)=>{stockView=true;SelectPrinter();};
        Edit.Click+=(o,e)=>EditDevice(Current);
        Add.Click+=(o,e)=>EditDevice(null);
        Receive.Click+=(o,e)=>Record(true);
        Replace.Click+=(o,e)=>Record(false);
        Closing+=(o,e)=>{
            if(stop==null)return;
            stop.Cancel();Scan.IsEnabled=false;closeRequested=true;e.Cancel=true;
            Status.Text="Сохраняем результаты перед закрытием…";
        };
        Loaded+=async(o,e)=>{if(stop==null&&targets.Count>0&&snapshots.Count==0)await Collect();};
    }
    internal void UpdateTargets(List<Station> pcs){
        if(stop!=null)return;
        targets=pcs;
        Scope.Text=label+"    ·    "+(pcs.Count==0?"Локальная база":pcs.Count+" ПК");
        Scope.ToolTip=ScopeId;
        Progress.Maximum=Math.Max(1,pcs.Count);Progress.Value=0;
        Scan.IsEnabled=pcs.Count>0;
        Scan.Content="Опросить ПК";
        Status.Text=pcs.Count==0?"Для опроса загрузите ветку в AD и снова нажмите «Принтеры».":"Последние данные • «Опросить ПК» обновит все подключения";
        book.Read();snapshots=book.Load(pcs);
        reports.Clear();RefreshList();
    }
    void EditDevice(PrinterGroup group){
        var info=group==null?new DeviceInfo():group.Info;
        var dialog=new LedgerForm(this,group==null?"Добавить принтер":"Сведения о принтере","Сохранить");
        var address=dialog.Field(group==null?"IP-адрес принтера":"Адрес или порт",info.Endpoint);
        address.IsReadOnly=group!=null;
        var alias=dialog.Field("Название • пустое поле возвращает имя очереди",info.Alias);
        var model=dialog.Field("Модель • по умолчанию из драйвера",info.Model);
        var room=dialog.Field("Кабинет • оставьте пустым для расчёта по ПК",info.Room);
        var toner=dialog.Field("Модель картриджа",info.Toner);
        var memo=dialog.Field("Комментарий",info.Memo,74);
        string key=info.Key;
        if(dialog.Submit(()=>{
            string endpoint=info.Endpoint;
            if(group==null){
                IPAddress ip;
                if(!IPAddress.TryParse(address.Text.Trim(),out ip)||ip.ToString()!=address.Text.Trim())
                    throw new InvalidOperationException("Укажите IP-адрес, например 192.0.2.15.");
                endpoint=ip.ToString();key="tcp:"+endpoint;
                if(groups.Any(g=>String.Equals(g.Key,key,StringComparison.OrdinalIgnoreCase)))throw new InvalidOperationException("Этот адрес уже есть в таблице.");
            }
            book.Save(new DeviceInfo{Key=key,Endpoint=endpoint,Alias=alias.Text.Trim(),Model=model.Text.Trim(),Room=room.Text.Trim(),
                Toner=toner.Text.Trim().ToUpperInvariant(),Memo=memo.Text.Trim()});
        })){
            Search.Clear();RefreshList();
            List.SelectedItem=groups.FirstOrDefault(g=>String.Equals(g.Key,key,StringComparison.OrdinalIgnoreCase));
            if(Current!=null)List.ScrollIntoView(Current);
        }
    }
    void Record(bool receipt){
        var g=Current;
        if(g==null)return;
        var dialog=new LedgerForm(this,receipt?"Приход картриджей":"Замена картриджа",receipt?"Оприходовать":"Записать замену");
        dialog.Hint(g.Name+"   ·   "+g.Endpoint+"\n"+g.Toner+"   ·   На складе ветки   "+g.DisplayStock);
        var quantity=receipt?dialog.Field("Количество","1"):null;
        var charge=receipt?null:dialog.Option("Списать один картридж со склада",book.Balance(g.Toner)>0);
        var memo=dialog.Field("Комментарий",null,108);
        dialog.Hint("Остаток общий для всех принтеров с этой моделью картриджа в выбранной ветке.");
        if(dialog.Submit(()=>{
            int amount=1;
            if(receipt&&!Int32.TryParse(quantity.Text,out amount))throw new InvalidOperationException("Введите целое количество.");
            if(!receipt&&charge.IsChecked!=true)amount=0;
            book.Record(g.Info,receipt,amount,memo.Text.Trim());
        }))RefreshList();
    }
    void SelectPrinter(){
        var g=Current;
        PrinterDetails.Visibility=g==null?Visibility.Collapsed:Visibility.Visible;
        Grid.SetColumnSpan(PrinterListPanel,g==null?3:1);
        DetailsGrid.ItemsSource=g==null?null:g.Items;
        SelectedName.Text=g==null?"Выберите принтер":g.Name;
        SelectedAddress.Text=g==null?"Выберите строку слева":g.Endpoint+"    ·    ПК  "+g.Count+(g.Cached==0?"":"    ·    Из базы  "+g.Cached);
        RoomInfo.Text=g==null?"":g.RoomHint;
        Memo.Text=g==null?"":g.Info.Memo;
        Memo.Visibility=String.IsNullOrEmpty(Memo.Text)?Visibility.Collapsed:Visibility.Visible;
        Copy.IsEnabled=Edit.IsEnabled=g!=null;
        Computers.Tag=stockView?"":"active";Supplies.Tag=stockView?"active":"";
        DetailsGrid.Visibility=stockView?Visibility.Collapsed:Visibility.Visible;
        StockPage.Visibility=stockView?Visibility.Visible:Visibility.Collapsed;
        bool toner=g!=null&&!String.IsNullOrEmpty(g.Toner);
        Receive.IsEnabled=Replace.IsEnabled=toner;
        Stock.Text=toner?g.Toner+"    ·    На складе  "+g.DisplayStock+" шт.":"Укажите модель картриджа через «Изменить».";
        History.ItemsSource=g==null?null:book.Entries.Where(r=>String.Equals(r.Key,g.Key,StringComparison.OrdinalIgnoreCase)||
            r.Action=="Приход"&&r.Model==g.Toner).ToList();
        Help.Text=stockView?"Приход по модели в ветке и замены на выбранном принтере.":targets.Count==0?"Сохранённые подключения. Загрузите ветку для проверки.":"Двойной щелчок открывает карточку ПК. «Архив» — прошлый опрос.";
    }
    void Filter(){
        var current=Current;
        var visible=groups.Where(g=>(NetworkOnly.IsChecked!=true||!g.Key.StartsWith("local:",StringComparison.OrdinalIgnoreCase))&&g.Matches(Search.Text.Trim())).ToList();
        List.ItemsSource=visible;
        List.SelectedItem=visible.FirstOrDefault(g=>current!=null&&String.Equals(g.Key,current.Key,StringComparison.OrdinalIgnoreCase))??visible.FirstOrDefault();
        Empty.Visibility=visible.Count==0?Visibility.Visible:Visibility.Collapsed;
        Empty.Text=groups.Count>0?(NetworkOnly.IsChecked==true?"Нет совпадений. Снимите фильтр «Только сетевые».":"Нет совпадений"):stop!=null?"Читаем очереди печати…":"Нет принтеров. Добавьте IP или опросите ПК.";
        Total.Text="Принтеры   "+visible.Count+" / "+groups.Count;
        SelectPrinter();
    }
    void RefreshList(){
        groups=PrinterGroup.Group(snapshots.Values,book);
        Filter();
        int count=reports.Count(r=>r.Error!=null);
        Errors.Content="Неполные данные   "+count;
        Errors.IsEnabled=count>0;
    }
    async Task Collect(){
        stop=new CancellationTokenSource();
        Scan.Content="Остановить";
        reports.Clear();
        foreach(var item in snapshots.Values.SelectMany(r=>r.Items))item.Cached=true;
        RefreshList();Progress.Value=0;
        Status.Text="Запрос установленных принтеров…";
        var queue=new Queue<Station>(targets);
        string failure=null;
        try{
            await Task.WhenAll(Enumerable.Range(0,5).Select(i=>Worker(queue)));
            var complete=reports.Where(r=>r.Error==null).ToList();
            await Task.Run(()=>book.Store(complete));
        }catch(Exception ex){failure="Не удалось сохранить опрос. "+ex.Message;}
        finally{
            bool cancelled=stop.IsCancellationRequested;
            stop.Dispose();stop=null;
            if(closeRequested&&failure==null){Close();}else{
                closeRequested=false;
                Scan.Content="Опросить ПК";Scan.IsEnabled=true;
                RefreshList();
                Status.Text=failure??((cancelled?"Остановлено":"Обновлено в "+DateTime.Now.ToString("HH:mm"))+"   ·   Опрошено "+reports.Count+" из "+targets.Count);
                Status.ToolTip=Status.Text;
            }
        }
    }
    void Accept(PrintReport report){
        reports.Add(report);
        var key=PrinterBook.MachineKey(report.PC);
        if(report.Error==null||!snapshots.ContainsKey(key))snapshots[key]=report;
    }
    async Task Worker(Queue<Station> queue){
        while(queue.Count>0&&!stop.IsCancellationRequested){
            var pc=queue.Dequeue().Copy();
            var result=await Task.Run(()=>PrintReport.Fetch(pc));
            Accept(result);Progress.Value=reports.Count;
            if(!stop.IsCancellationRequested)Status.Text="Опрошено "+reports.Count+" из "+targets.Count;
            if(reports.Count<=5||reports.Count%10==0)RefreshList();
        }
    }
}
}
