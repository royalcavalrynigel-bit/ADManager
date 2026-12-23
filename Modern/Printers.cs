using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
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
    internal string Published;
    public string RoomNumber {get{return (PC.Location??"").Split(',').Last().Trim();}}
    public string Building {get{return (PC.Location??"").Contains(",")?PC.Location.Split(',')[0].Trim():"";}}
    public string CheckDay {get{return (Seen??"—").Split(' ')[0];}}
    public string Origin {get{return Cached?Ui.T("Архив"):Ui.T("Текущий");}}
    public string LastCheck {get{return (Cached?Ui.T("Архив • "):"")+(Seen??"—");}}
    public Station PC {get;set;}
    internal static string Literal(string value){
        IPAddress ip;
        value=(value??"").Trim();
        if(!IPAddress.TryParse(value,out ip))return "";
        if(!value.Contains(":")&&value!=ip.ToString())return "";
        return ip.IsIPv4MappedToIPv6?ip.MapToIPv4().ToString():ip.ToString();
    }
    public string Endpoint {
        get {
            if(!String.IsNullOrWhiteSpace(Address))return Literal(Address);
            var value=(Port??"").Trim();
            if(value.StartsWith("IP_",StringComparison.OrdinalIgnoreCase))value=value.Substring(3);
            var match=System.Text.RegularExpressions.Regex.Match(value,@"^(\d{1,3}(?:\.\d{1,3}){3})_\d+$");
            return Literal(match.Success?match.Groups[1].Value:value);
        }
    }
    internal string Share {get{
        return (Name??"").StartsWith(@"\\")?Name:(Port??"").StartsWith(@"\\")?Port:"";
    }}
    internal string Key {
        get {
            if(Endpoint!="")return "tcp:"+Endpoint;
            if(!String.IsNullOrEmpty(Address))return "tcp:"+Address;
            if(Share!="")return "share:"+Share;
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
    static string ResolveHost(string address){
        try{
            var lookup=Dns.GetHostAddressesAsync(address);
            if(!lookup.Wait(1500))return address;
            var ips=lookup.Result.Where(ip=>ip.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork).Select(ip=>ip.ToString()).Distinct().ToList();
            if(ips.Count==1)return ips[0];
        }catch(AggregateException){ /* Preserve the host as an internal key. */ }
        return address;
    }
    internal PrintReport Snapshot(Station current,bool cached){
        var target=current.Copy();
        if(String.IsNullOrWhiteSpace(target.Location)&&target.Owner==PC.Owner)target.Location=PC.Location;
        var copy=new PrintReport{PC=target,Error=Error};
        foreach(var q in Items)copy.Items.Add(new PrintQueueInfo{PC=target,Name=q.Name,Address=q.Address,
            Published=q.Published,Port=q.Port,Driver=q.Driver,Seen=q.Seen,Cached=cached});
        return copy;
    }
    internal static Reading<PrintReport> Queues(Station pc,bool force,ConcurrentDictionary<string,Lazy<string>> resolved=null){
        var result=SessionCache.Shared.Read(pc,"printers",60,force,()=>Fetch(pc.Copy(),resolved),r=>r.Error==null);
        result.Value=result.Value.Snapshot(pc,result.Reused);
        return result;
    }
    static PrintReport Fetch(Station pc,ConcurrentDictionary<string,Lazy<string>> resolved){
        var report=new PrintReport{PC=pc};
        try{
            var scope=new ManagementScope(@"\\"+pc.Target+@"\root\cimv2",new ConnectionOptions{Timeout=TimeSpan.FromSeconds(10)});
            string seen=LocalDb.Now;
            Read(scope,"SELECT Name, PortName, DriverName, ShareName FROM Win32_Printer",row=>{
                report.Items.Add(new PrintQueueInfo{PC=pc,Seen=seen,Published=Convert.ToString(row["ShareName"]),Name=Convert.ToString(row["Name"]),Port=Convert.ToString(row["PortName"]),Driver=Convert.ToString(row["DriverName"])});
            });
            if(report.Items.Count>0){
                if(String.IsNullOrWhiteSpace(pc.Location)&&pc.Phone==null&&!String.IsNullOrEmpty(pc.Users)){
                    try{DirectoryReader.CachedContact(pc,false,CancellationToken.None);}catch(System.Runtime.InteropServices.COMException){ /* Keep this PC without a vote. */ }
                }
                var ports=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                try{
                    Read(scope,"SELECT Name, HostAddress FROM Win32_TCPIPPrinterPort",row=>{
                        string address=Convert.ToString(row["HostAddress"]).Trim();
                        IPAddress ip;
                        ports[Convert.ToString(row["Name"])]=IPAddress.TryParse(address,out ip)?ip.ToString():address;
                    });
                }catch(Exception ex){report.Error=Ui.T("Нет данных о TCP/IP-портах. ")+ex.Message;}
                if(resolved==null)resolved=new ConcurrentDictionary<string,Lazy<string>>(StringComparer.OrdinalIgnoreCase);
                foreach(var item in report.Items){
                    string address;
                    if(!ports.TryGetValue(item.Port,out address)){
                        address=NetworkPrinter.Address(item);
                        if(address=="")continue;
                    }
                    item.Address=address;
                    if(address==""||item.Endpoint!=""||Uri.CheckHostName(address)!=UriHostNameType.Dns)continue;
                    item.Address=resolved.GetOrAdd(address,host=>new Lazy<string>(()=>ResolveHost(host))).Value;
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
        InitDiscovery();
        UpdateTargets(pcs);
        NetworkOnly.Click+=(o,e)=>Filter();
        Search.TextChanged+=(o,e)=>Filter();
        List.SelectionChanged+=(o,e)=>SelectPrinter();
        Scan.Click+=async(o,e)=>{if(stop==null)await Collect(targets);else{stop.Cancel();Scan.IsEnabled=false;Status.Text=Ui.T("Завершаем текущие запросы…");}};
        RefreshKnown.Click+=async(o,e)=>{
            var g=Current;
            if(g==null||stop!=null)return;
            var names=new HashSet<string>(g.Items.Select(q=>q.PC.Name),StringComparer.OrdinalIgnoreCase);
            await Collect(targets.Where(pc=>names.Contains(pc.Name)).ToList());
        };
        DetailsGrid.MouseDoubleClick+=(o,e)=>{
            var q=DetailsGrid.SelectedItem as PrintQueueInfo;
            if(q!=null&&targets.Count>0&&ItemsControl.ContainerFromElement(DetailsGrid,e.OriginalSource as DependencyObject) is DataGridRow)new StationCard(q.PC).Show();
        };
        Errors.Click+=(o,e)=>{
            var win=Desktop.WindowFor(Ui.T("Принтеры • неполные данные"),690,420);
            win.Owner=this;
            win.Content=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                Text=String.Join("\n",diagnostic.Concat(reports.Where(r=>r.Error!=null).Select(r=>r.PC.Name+"    "+r.Error)))};
            win.Show();
        };
        Copy.Click+=(o,e)=>{
            var g=Current;
            if(g!=null)Clipboard.SetText(g.Name+"    "+g.Endpoint+Ui.T("   Каб. ")+g.Room+"   "+g.Toner+Environment.NewLine+
                String.Join(Environment.NewLine,g.ByComputer().Select(q=>q.PC.Name+"\t"+q.PC.Location+"\t"+q.Name+"\t"+q.LastCheck)));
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
            Status.Text=Ui.T("Сохраняем результаты перед закрытием…");
        };
    }
    internal void UpdateTargets(List<Station> pcs){
        if(stop!=null)return;
        targets=pcs=pcs.GroupBy(PrinterBook.MachineKey).Select(g=>g.First()).ToList();
        Scope.Text=label+"    ·    "+(pcs.Count==0?Ui.T("Локальная база"):pcs.Count+Ui.T(" ПК"));
        Scope.ToolTip=ScopeId;
        Progress.Maximum=Math.Max(1,pcs.Count);Progress.Value=0;
        Scan.IsEnabled=pcs.Count>0;
        Scan.Content=Ui.T("Опросить ПК");
        Status.Text=pcs.Count==0?Ui.T("Для опроса загрузите ветку в AD и снова нажмите «Принтеры»."):Ui.T("Последние данные • «Опросить ПК» обновит все подключения");
        devices=NetworkPrinter.Load(ScopeId);
        book.Read();snapshots=book.Load(pcs);
        foreach(var pc in pcs){
            PrintReport recent;
            if(!snapshots.ContainsKey(PrinterBook.MachineKey(pc))&&SessionCache.Shared.TryGet(pc,"printers",out recent))
                snapshots[PrinterBook.MachineKey(pc)]=recent.Snapshot(pc,true);
        }
        reports.Clear();RefreshList();
    }
    void EditDevice(PrinterGroup group){
        var info=group==null?new DeviceInfo():group.Info;
        var dialog=new LedgerForm(this,group==null?Ui.T("Добавить принтер"):Ui.T("Сведения о принтере"),Ui.T("Сохранить"));
        var address=dialog.Field(Ui.T("IP-адрес принтера"),group==null?"":group.Endpoint);
        address.IsReadOnly=group!=null;
        var alias=dialog.Field(Ui.T("Название • пустое поле возвращает имя очереди"),info.Alias);
        var model=dialog.Field(Ui.T("Модель • по умолчанию с устройства"),info.Model);
        var room=dialog.Field(Ui.T("Кабинет • оставьте пустым для расчёта по ПК"),info.Room);
        var toner=dialog.Field(Ui.T("Модель картриджа"),info.Toner);
        var memo=dialog.Field(Ui.T("Комментарий"),info.Memo,74);
        string key=info.Key;
        if(dialog.Submit(()=>{
            string endpoint=info.Endpoint;
            if(group==null){
                IPAddress ip;
                if(!IPAddress.TryParse(address.Text.Trim(),out ip)||ip.ToString()!=address.Text.Trim())
                    throw new InvalidOperationException(Ui.T("Укажите IP-адрес, например 192.0.2.15."));
                endpoint=ip.ToString();key="tcp:"+endpoint;
                if(devices.ContainsKey(endpoint)||book.Devices.Any(g=>String.Equals(g.Key,key,StringComparison.OrdinalIgnoreCase)))throw new InvalidOperationException(Ui.T("Этот адрес уже есть в таблице или в ручном учёте."));
            }
            book.Save(new DeviceInfo{Key=key,Endpoint=endpoint,Alias=alias.Text.Trim(),Model=model.Text.Trim(),Room=room.Text.Trim(),
                Toner=toner.Text.Trim().ToUpperInvariant(),Memo=memo.Text.Trim()});
        })){
            if(group==null){Ledger.IsChecked=true;NetworkOnly.IsChecked=false;}
            Search.Clear();RefreshList();
            List.SelectedItem=groups.FirstOrDefault(g=>String.Equals(g.Key,key,StringComparison.OrdinalIgnoreCase));
            if(Current!=null)List.ScrollIntoView(Current);
        }
    }
    void Record(bool receipt){
        var g=Current;
        if(g==null)return;
        var dialog=new LedgerForm(this,receipt?Ui.T("Приход картриджей"):Ui.T("Замена картриджа"),receipt?Ui.T("Оприходовать"):Ui.T("Записать замену"));
        dialog.Hint(g.Name+"   ·   "+g.Endpoint+"\n"+g.Toner+Ui.T("   ·   На складе ветки   ")+g.DisplayStock);
        var quantity=receipt?dialog.Field(Ui.T("Количество"),"1"):null;
        var charge=receipt?null:dialog.Option(Ui.T("Списать один картридж со склада"),book.Balance(g.Toner)>0);
        var memo=dialog.Field(Ui.T("Комментарий"),null,108);
        dialog.Hint(Ui.T("Остаток общий для всех принтеров с этой моделью картриджа в выбранной ветке."));
        if(dialog.Submit(()=>{
            int amount=1;
            if(receipt&&!Int32.TryParse(quantity.Text,out amount))throw new InvalidOperationException(Ui.T("Введите целое количество."));
            if(!receipt&&charge.IsChecked!=true)amount=0;
            book.Record(g.Info,receipt,amount,memo.Text.Trim());
        }))RefreshList();
    }
    void SelectPrinter(){
        var g=Current;
        PrinterDetails.Visibility=g==null?Visibility.Collapsed:Visibility.Visible;
        Grid.SetColumnSpan(PrinterListPanel,g==null?3:1);
        DetailsGrid.ItemsSource=g==null?null:g.ByComputer();
        RefreshKnown.IsEnabled=g!=null&&g.Count>0&&stop==null&&targets.Count>0;
        SelectedName.Text=g==null?Ui.T("Выберите принтер"):g.Name;
        SelectedAddress.Text=g==null?Ui.T("Выберите строку слева"):g.Endpoint+Ui.T("    ·    ПК  ")+g.Count+(g.Cached==0?"":Ui.T("    ·    Из базы  ")+g.Cached);
        RoomInfo.Text=g==null?"":g.RoomHint;
        if(g!=null&&g.Device!=null){
            var p=g.Device;
            RoomInfo.Text=g.Model+Ui.T(" • Производитель: ")+(p.Manufacturer==""?"—":p.Manufacturer)+
                "\nS/N: "+(p.Serial==""?"—":p.Serial)+Ui.T(" • Имя: ")+(p.Host==""?"—":p.Host)+"\n"+g.RoomHint;
        }
        Memo.Text=g==null?"":g.Info.Memo;
        Memo.Visibility=String.IsNullOrEmpty(Memo.Text)?Visibility.Collapsed:Visibility.Visible;
        Copy.IsEnabled=Edit.IsEnabled=g!=null;
        Computers.Tag=stockView?"":"active";Supplies.Tag=stockView?"active":"";
        DetailsGrid.Visibility=stockView?Visibility.Collapsed:Visibility.Visible;
        StockPage.Visibility=stockView?Visibility.Visible:Visibility.Collapsed;
        bool toner=g!=null&&!String.IsNullOrEmpty(g.Toner);
        Receive.IsEnabled=Replace.IsEnabled=toner;
        Stock.Text=toner?g.Toner+Ui.T("    ·    На складе  ")+g.DisplayStock+Ui.T(" шт."):Ui.T("Укажите модель картриджа через «Изменить».");
        History.ItemsSource=g==null?null:book.Entries.Where(r=>String.Equals(r.Key,g.Key,StringComparison.OrdinalIgnoreCase)||
            r.Action=="Приход"&&r.Model==g.Toner).ToList();
        Help.Text=stockView?Ui.T("Приход по модели в ветке и замены на выбранном принтере."):targets.Count==0?Ui.T("Сохранённые подключения. Загрузите ветку для проверки."):Ui.T("Двойной щелчок открывает карточку ПК. «Архив» — прошлый опрос.");
    }
    void Filter(){
        var current=Current;
        var visible=groups.Where(g=>(NetworkOnly.IsChecked!=true||g.Device!=null&&g.Device.Online)&&g.Matches(Search.Text.Trim())).ToList();
        List.ItemsSource=visible;
        List.SelectedItem=visible.FirstOrDefault(g=>current!=null&&String.Equals(g.Key,current.Key,StringComparison.OrdinalIgnoreCase))??visible.FirstOrDefault();
        Empty.Visibility=visible.Count==0?Visibility.Visible:Visibility.Collapsed;
        Empty.Text=groups.Count>0?Ui.T("Нет совпадений"):Ledger.IsChecked==true?Ui.T("Нет ручных карточек"):stop!=null?Ui.T("Идёт проверка…"):Ui.T("Нет подтверждённых принтеров. Настройте пул IP и нажмите «Сканировать сеть».");
        Total.Text=(Ledger.IsChecked==true?Ui.T("Карточки   "):Ui.T("Принтеры   "))+visible.Count;
        Total.ToolTip=Ui.T("Всего: ")+groups.Count;
        SelectPrinter();
    }
    void RefreshList(){
        groups=PrinterGroup.Confirmed(snapshots.Values,book,devices);
        if(Ledger.IsChecked==true){
            var manual=PrinterGroup.Group(new PrintReport[0],book).Where(g=>g.Endpoint!="").ToList();
            foreach(var row in manual.Where(g=>!devices.ContainsKey(g.Endpoint)))groups.Add(row);
            groups=groups.Where(g=>manual.Any(m=>m.Endpoint==g.Endpoint)).ToList();
        }
        Filter();
        int count=diagnostic.Count+reports.Count(r=>r.Error!=null);
        Errors.Content=Ui.T("Диагностика   ")+count;
        Errors.IsEnabled=count>0;
    }
    async Task Collect(List<Station> selected){
        if(selected.Count==0||Dialog.Show(this,Ui.T("Проверить очереди печати на ")+selected.Count+Ui.T(" ПК? Одновременно до двух ПК. WMI, DNS и запросы к каталогу могут увеличить нагрузку на сеть."),
            Ui.T("Опрос принтеров"),MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        stop=new CancellationTokenSource();
        Discover.IsEnabled=false;
        Scan.Content=Ui.T("Остановить");
        reports.Clear();
        foreach(var pc in selected){
            PrintReport previous;
            if(snapshots.TryGetValue(PrinterBook.MachineKey(pc),out previous))
                foreach(var item in previous.Items)item.Cached=true;
        }
        Progress.Maximum=selected.Count;
        RefreshList();Progress.Value=0;
        Status.Text=Ui.T("Запрос установленных принтеров…");
        var queue=new Queue<Station>(selected);
        string failure=null;
        try{
            var resolved=new ConcurrentDictionary<string,Lazy<string>>(StringComparer.OrdinalIgnoreCase);
            await Task.WhenAll(Enumerable.Range(0,2).Select(i=>Worker(queue,resolved)));
            var complete=reports.Where(r=>r.Error==null).ToList();
            ResolveShares(complete);
            diagnostic.RemoveAll(line=>line.StartsWith(Ui.T("Нет адреса • ")));
            foreach(var q in complete.SelectMany(r=>r.Items))
                if(NetworkPrinter.Address(q)==""&&!NetworkPrinter.Virtual(q.Name)&&!NetworkPrinter.Virtual(q.Driver))
                    diagnostic.Add(Ui.T("Нет адреса • ")+q.PC.Name+" • "+q.Name+" • "+q.Port);
            await Task.Run(()=>book.Store(complete));
        }catch(Exception ex){failure=Ui.T("Не удалось сохранить опрос. ")+ex.Message;}
        finally{
            bool cancelled=stop.IsCancellationRequested;
            stop.Dispose();stop=null;
            if(closeRequested&&failure==null){Close();}else{
                closeRequested=false;
                Scan.Content=Ui.T("Опросить ПК");Scan.IsEnabled=Discover.IsEnabled=true;
                RefreshList();
                Status.Text=failure??((cancelled?Ui.T("Остановлено"):Ui.T("Обновлено в ")+DateTime.Now.ToString("HH:mm"))+Ui.T("   ·   Опрошено ")+reports.Count+Ui.T(" из ")+selected.Count);
                Status.ToolTip=Status.Text;
            }
        }
    }
    void Accept(PrintReport report){
        reports.Add(report);
        var key=PrinterBook.MachineKey(report.PC);
        if(report.Error==null||!snapshots.ContainsKey(key))snapshots[key]=report;
    }
    async Task Worker(Queue<Station> queue,ConcurrentDictionary<string,Lazy<string>> resolved){
        while(queue.Count>0&&!stop.IsCancellationRequested){
            var pc=queue.Dequeue().Copy();
            var result=await Task.Run(()=>PrintReport.Queues(pc,true,resolved).Value);
            Accept(result);Progress.Value=reports.Count;
            if(!stop.IsCancellationRequested)Status.Text=Ui.T("Опрошено ")+reports.Count+Ui.T(" из ")+Progress.Maximum;
            if(reports.Count<=5||reports.Count%10==0)RefreshList();
        }
    }
}
}
