using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace Modern {
    public partial class StationCard:Window {
        readonly Station pc;
        string systemStamp,netStamp,aisStamp;
        Button currentPage;
        int request;
        string checkedAt;
        internal StationCard(Station station) {
            pc=station.Copy();
            InitializeComponent();
        WindowButtons.Frame(this);
            Width=Math.Min(Width,SystemParameters.WorkArea.Width);
            Height=Math.Min(Height,SystemParameters.WorkArea.Height);
            Title=Ui.T("Карточка • ")+pc.Name;
            Hostname.Text=pc.Name;
            Person.Text=Ui.T("Описание в AD   ·   ")+Value(pc.Owner);
            Contact.Text=Value(pc.Location)+"     "+Value(pc.Phone);
            SystemName.Text=Value(pc.Os);
            RestartWindow.Configure(Restart,pc);
            Restart.Click+=(o,e)=>RestartWindow.Open(pc);
            Files.Click+=(o,e)=>new Exchange(pc).Show();
            Connect.Click+=(o,e)=>Desktop.Connect(pc);
            Inspect.Click+=async(o,e)=>await InspectPC(true);
            CopyDiagnostics.Click+=(o,e)=>Clipboard.SetText(diagnosticSummary);
            Copy.Click+=(o,e)=>{
                Clipboard.SetText(String.Join(Environment.NewLine,
                    Ui.T("ПК   ")+pc.Name,Ui.T("Проверка   ")+checkedAt,Ui.T("ОС   ")+SystemName.Text,
                    Ui.T("Сеть   ")+Network.Text,Ui.T("Без перезагрузки   ")+Uptime.Text,
                    Ui.T("Занято ОЗУ   ")+Memory.Text,Ui.T("Свободно на системном диске   ")+Free.Text,
                    Ui.T("АИС   ")+VersionLabel.Text));
                Status.Text=Ui.T("Техническая сводка скопирована в буфер обмена.");
            };
            foreach(var tab in new[]{Overview,Account,Hardware,Software,Additional})tab.Click+=async(o,e)=>await ShowPage((Button)o,false);
            Refresh.Click+=async(o,e)=>await ShowPage(currentPage,true);
            Loaded+=async(o,e)=>await ShowPage(Overview,false);
            Closed+=(o,e)=>request++;
        }
        static string Value(string s){return String.IsNullOrWhiteSpace(s)?"—":s;}
        async Task ShowPage(Button tab,bool refresh) {
            int index=++request;
            currentPage=tab;
            Status.Text="";
            foreach(var button in new[]{Overview,Account,Hardware,Software,Additional})button.Tag=button==tab?"active":"";
            OverviewPage.Visibility=tab==Overview?Visibility.Visible:Visibility.Collapsed;
            Info.Visibility=tab==Overview||tab==Additional?Visibility.Collapsed:Visibility.Visible;
            Vitals.Visibility=tab==Additional?Visibility.Collapsed:Visibility.Visible;
            ExtraPage.Visibility=tab==Additional?Visibility.Visible:Visibility.Collapsed;
            if(tab==Additional){
                await InspectPC(refresh);
                return;
            }
            if(tab==Overview){
                await LoadOverview(refresh);
                return;
            }
            ShowDetails(tab,Ui.T("Получение данных…"));
            try{
                var result=await Task.Run(()=>{
                    if(tab==Account)return SessionCache.Shared.Read(pc,"account\0"+pc.UserDepth+"|"+pc.Users+"\0"+pc.Owner,10,refresh,
                        ()=>DirectoryReader.Account(pc,true),value=>value.StartsWith(Ui.T("Активная учётная запись")));
                    if(tab==Hardware){
                        var hardware=SessionCache.Shared.Read(pc,"inventory",1440,refresh,()=>DirectoryReader.Inventory(pc));
                        return new Reading<string>{Value=hardware.Value.Details,Time=hardware.Time,Reused=hardware.Reused};
                    }
                    return DirectoryReader.Software(pc,refresh);
                });
                if(request!=index)return;
                ShowDetails(tab,result.Value);
                Status.Text=Ui.T("Данные • ")+result.Stamp+Ui.T("   ·   «Обновить» запрашивает сведения заново");
            }catch(Exception ex){
                if(request==index)ShowDetails(tab,Ui.T("Не удалось прочитать данные. ")+ex.Message);
            }
        }
        internal void ShowDetails(Button tab,string value){
            Info.Columns[0].Header=tab==Software?Ui.T("Программа"):tab==Hardware?Ui.T("Оборудование"):Ui.T("Пользователь AD");
            Info.Columns[1].Header=tab==Software?Ui.T("Версия"):Ui.T("Значение");
            Info.ItemsSource=value.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries).Select(line=>{
                int split=line.IndexOf("    ",StringComparison.Ordinal);
                return new {Key=split<0?line:line.Substring(0,split),Value=split<0?"":line.Substring(split+4).Trim()};
            }).ToList();
            if(Info.Items.Count>0)Info.ScrollIntoView(Info.Items[0]);
        }
        string diagnosticSummary;
        async Task InspectPC(bool force){
            if(!Inspect.IsEnabled)return;
            Inspect.IsEnabled=CopyDiagnostics.IsEnabled=false;
            Checked.Text=Ui.T("Проверяем программы и очереди печати…");
            ProductGrid.ItemsSource=null;QueueGrid.ItemsSource=null;
            ProductError.Text=QueueHint.Text="";
            try{
                var paths=Desktop.Get("AbbyyPaths",Diagnostics.DefaultPaths);
                var software=Task.Run(()=>Diagnostics.Check(pc,paths,force));
                var printers=Task.Run(()=>PrintReport.Queues(pc,force));
                var session=busy?systemTask:LoadSystem(force);
                await Task.WhenAll(software,printers,session);
                var report=printers.Result.Value;
                var programs=software.Result;
                ProductGrid.ItemsSource=programs.Rows;
                ProductError.Text=String.Join("\n",programs.Errors);
                QueueGrid.ItemsSource=report.Items;
                QueueHint.Text=report.Error??(report.Items.Count==0?Ui.T("Windows не вернула очередей печати."):Ui.T("Показаны очереди, доступные через WMI на этом ПК."));
                Checked.Text=String.Join(" • ",programs.Stamps)+Ui.T(" • Принтеры ")+printers.Result.Stamp+Ui.T(" • Система ")+systemStamp;
                diagnosticSummary=String.Join(Environment.NewLine,new[]{pc.Name+"   "+Checked.Text,Ui.T("В системе   ")+SessionUser.Text}
                    .Concat(programs.Rows.Select(r=>r.Product+" — "+r.Status+"  "+r.Version))
                    .Concat(new[]{ProductError.Text,Ui.T("Принтеры")})
                    .Concat(report.Items.Select(q=>q.Name+"   "+q.Endpoint)).Concat(new[]{QueueHint.Text}));
                CopyDiagnostics.IsEnabled=true;
            }catch(Exception ex){Checked.Text=Ui.T("Ошибка проверки. ")+ex.Message;}
            finally{Inspect.IsEnabled=true;}
        }
        Task systemTask;
        bool busy;
        async Task LoadOverview(bool force){
            if(busy)return;
            busy=true;
            Copy.IsEnabled=false;Refresh.IsEnabled=false;
            Warning.Text="";
            SessionUser.Text=VersionLabel.Text=Network.Text=Ui.T("Проверка…");
            Uptime.Text=Memory.Text=Free.Text="—";
            LastBoot.Text=MemoryHint.Text=Volume.Text="";
            RamBar.Value=UsedBar.Value=0;
            Status.Text=Ui.T("Чтение сведений о системе, сети и клиенте АИС…");
            try {
                systemTask=LoadSystem(force);
                await Task.WhenAll(systemTask,LoadNetwork(force),LoadAis(force));
                checkedAt=Ui.T("Система ")+systemStamp+Ui.T(" • Сеть ")+netStamp+Ui.T(" • АИС ")+aisStamp;
                if(currentPage==Overview)Status.Text=checkedAt;
            }finally{busy=false;Refresh.IsEnabled=Copy.IsEnabled=true;}
        }
        async Task LoadSystem(bool force){
            systemStamp="—";
            SessionUser.Text=Ui.T("Проверка…");
            try{
                var result=await Task.Run(()=>SessionCache.Shared.Read(pc,"system",10,force,
                    ()=>WorkstationInfo.Read(pc.Target,true),
                    data=>data.DiskError==null&&String.Equals(pc.Name,data.Hostname,StringComparison.OrdinalIgnoreCase)));
                var sys=result.Value;
                systemStamp=result.Stamp;
                if(!String.Equals(pc.Name,sys.Hostname,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(Ui.T("Имя в ответе WMI отличается от имени в AD."));
                Uptime.Text=sys.Duration;LastBoot.Text=Ui.T("Запуск   ")+sys.Boot.ToString("g");
                SessionUser.Text=String.IsNullOrWhiteSpace(sys.ConsoleUser)?Ui.T("Нет пользователя консоли"):sys.ConsoleUser;
                if(sys.TotalRam>0){
                    double used=Math.Max(0,sys.TotalRam-sys.FreeRam);
                    Memory.Text=WorkstationInfo.Gb(used);
                    RamBar.Value=100*used/sys.TotalRam;
                    MemoryHint.Text=Ui.T("Занято ")+RamBar.Value.ToString("0")+Ui.T("% из ")+WorkstationInfo.Gb(sys.TotalRam);
                }
                if(sys.DiskSize>0) {
                    Free.Text=WorkstationInfo.Gb(sys.DiskFree);
                    Volume.Text=sys.Drive+Ui.T("    всего ")+WorkstationInfo.Gb(sys.DiskSize);
                    UsedBar.Value=100*sys.DiskFree/sys.DiskSize;
                    UsedBar.SetResourceReference(ProgressBar.ForegroundProperty,UsedBar.Value<10?"Danger":"Good");
                    if(UsedBar.Value<10)Warning.Text=Ui.T("На системном диске осталось меньше 10% свободного места.");
                }else{Volume.Text=Ui.T("Нет данных");Warning.Text=sys.DiskError??Ui.T("Размер системного диска недоступен.");}
            }catch(Exception ex){
                Warning.Text=Ui.T("Проверка WMI недоступна. ")+ex.Message;
                SessionUser.Text=Ui.T("Нет данных");
            }
        }
        async Task LoadNetwork(bool force){
            netStamp="—";
            try{
                var copy=pc.Copy();
                await Task.Run(()=>DirectoryReader.CachedNetwork(copy,force,CancellationToken.None));
                netStamp=copy.NetworkStamp;
                Network.Text=Value(copy.Ip)+"    "+copy.Online+(copy.Latency.HasValue?"  ·  "+copy.Latency+Ui.T(" мс"):"");
            }catch(Exception){Network.Text=Ui.T("Сведения о сети недоступны");}
        }
        async Task LoadAis(bool force){
            aisStamp="—";
            try{
                var copy=pc.Copy();
                await Task.Run(()=>DirectoryReader.CachedAis(copy,force,false,CancellationToken.None));
                aisStamp=copy.AisStamp;
                VersionLabel.Text=Value(copy.Version)+(String.IsNullOrEmpty(copy.Error)?"":"    "+copy.Error);
            }catch(Exception){VersionLabel.Text=Ui.T("Нет данных");}
        }
    }
}
