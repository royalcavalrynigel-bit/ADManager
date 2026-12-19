using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Modern {
    public partial class StationCard:Window {
        readonly Station pc;
        readonly Dictionary<Button,Task<string>> pages=new Dictionary<Button,Task<string>>();
        Button currentPage;
        int request;
        string checkedAt;
        internal StationCard(Station station) {
            pc=station.Copy();
            InitializeComponent();
            Width=Math.Min(Width,SystemParameters.WorkArea.Width);
            Height=Math.Min(Height,SystemParameters.WorkArea.Height);
            Title="Карточка • "+pc.Name;
            Hostname.Text=pc.Name;
            Person.Text="Описание в AD   ·   "+Value(pc.Owner);
            Contact.Text=Value(pc.Location)+"     "+Value(pc.Phone);
            SystemName.Text=Value(pc.Os);
            RestartWindow.Configure(Restart,pc);
            Restart.Click+=(o,e)=>RestartWindow.Open(pc);
            PCNotes.Click+=(o,e)=>{
                var shell=Application.Current.Windows.OfType<Shell>().FirstOrDefault();
                if(shell==null){shell=new Shell();Application.Current.MainWindow=shell;shell.Show();}
                if(shell.WindowState==WindowState.Minimized)shell.WindowState=WindowState.Normal;
                shell.Activate();
                shell.OpenNotes(pc);
            };
            Files.Click+=(o,e)=>new Exchange(pc).Show();
            Connect.Click+=(o,e)=>Desktop.Connect(pc,false);
            Inspect.Click+=async(o,e)=>await InspectPC();
            CopyDiagnostics.Click+=(o,e)=>Clipboard.SetText(diagnosticSummary);
            Vnc.Click+=(o,e)=>Desktop.Connect(pc,true);
            Copy.Click+=(o,e)=>{
                Clipboard.SetText(String.Join(Environment.NewLine,
                    "ПК   "+pc.Name,"Проверка   "+checkedAt,"ОС   "+SystemName.Text,
                    "Сеть   "+Network.Text,"Без перезагрузки   "+Uptime.Text,
                    "Занято ОЗУ   "+Memory.Text,"Свободно на системном диске   "+Free.Text,
                    "АИС   "+VersionLabel.Text,"Отчёт FixBuilder   "+FixLabel.Text));
                Status.Text="Техническая сводка скопирована в буфер обмена.";
            };
            foreach(var tab in new[]{Overview,Account,Hardware,Software,Additional})tab.Click+=async(o,e)=>await ShowPage((Button)o,false);
            Refresh.Click+=async(o,e)=>await ShowPage(currentPage,true);
            Loaded+=async(o,e)=>await ShowPage(Overview,true);
            Closed+=(o,e)=>request++;
        }
        static string Value(string s){return String.IsNullOrWhiteSpace(s)?"—":s;}
        async Task ShowPage(Button tab,bool refresh) {
            int index=++request;
            currentPage=tab;
            foreach(var button in new[]{Overview,Account,Hardware,Software,Additional})button.Tag=button==tab?"active":"";
            OverviewPage.Visibility=tab==Overview?Visibility.Visible:Visibility.Collapsed;
            Info.Visibility=tab==Overview||tab==Additional?Visibility.Collapsed:Visibility.Visible;
            Vitals.Visibility=tab==Additional?Visibility.Collapsed:Visibility.Visible;
            ExtraPage.Visibility=tab==Additional?Visibility.Visible:Visibility.Collapsed;
            if(tab==Additional){
                if(refresh||diagnosticSummary==null)await InspectPC();
                return;
            }
            if(tab==Overview){
                if(refresh)await LoadOverview();
                return;
            }
            Task<string> page;
            if(!pages.TryGetValue(tab,out page)||refresh&&page.IsCompleted) {
                page=Task.Run(()=>{
                    try{
                        if(tab==Account)return DirectoryReader.Account(pc,true);
                        if(tab==Hardware)return DirectoryReader.Inventory(pc);
                        return DirectoryReader.Software(pc);
                    }catch(Exception ex){return "Не удалось прочитать данные. "+ex.Message;}
                });
                pages[tab]=page;
            }
            Info.Text="Получение данных…";
            string value=await page;
            if(request==index){Info.Text=value;Info.ScrollToHome();}
        }
        string diagnosticSummary;
        async Task InspectPC(){
            if(!Inspect.IsEnabled)return;
            Inspect.IsEnabled=CopyDiagnostics.IsEnabled=false;
            Checked.Text="Проверяем программы и очереди печати…";
            ProductGrid.ItemsSource=null;QueueGrid.ItemsSource=null;
            ProductError.Text=QueueHint.Text="";
            try{
                var paths=Desktop.Get("AbbyyPaths",Diagnostics.DefaultPaths);
                var software=Task.Run(()=>Diagnostics.Check(pc,paths));
                var printers=Task.Run(()=>PrintReport.Fetch(pc));
                var session=busy?systemTask:LoadSystem();
                await Task.WhenAll(software,printers,session);
                var report=printers.Result;
                var programs=software.Result;
                ProductGrid.ItemsSource=programs.Rows;
                ProductError.Text=String.Join("\n",programs.Errors);
                QueueGrid.ItemsSource=report.Items;
                QueueHint.Text=report.Error??(report.Items.Count==0?"Windows не вернула очередей печати.":"Показаны очереди, доступные через WMI на этом ПК.");
                Checked.Text="Проверено "+DateTime.Now.ToString("HH:mm:ss")+"   ·   Реестр компьютера и заданные пути ABBYY";
                diagnosticSummary=String.Join(Environment.NewLine,new[]{pc.Name+"   "+Checked.Text,"В системе   "+SessionUser.Text}
                    .Concat(programs.Rows.Select(r=>r.Product+" — "+r.Status+"  "+r.Version))
                    .Concat(new[]{ProductError.Text,"Принтеры"})
                    .Concat(report.Items.Select(q=>q.Name+"   "+q.Endpoint)).Concat(new[]{QueueHint.Text}));
                CopyDiagnostics.IsEnabled=true;
            }catch(Exception ex){Checked.Text="Ошибка проверки. "+ex.Message;}
            finally{Inspect.IsEnabled=true;}
        }
        Task systemTask;
        bool busy;
        async Task LoadOverview(){
            if(busy)return;
            busy=true;
            Copy.IsEnabled=false;Refresh.IsEnabled=false;
            Warning.Text="";
            SessionUser.Text=VersionLabel.Text=Network.Text=FixLabel.Text="Проверка…";
            Uptime.Text=Memory.Text=Free.Text="—";
            LastBoot.Text=MemoryHint.Text=Volume.Text="";
            RamBar.Value=UsedBar.Value=0;
            Status.Text="Чтение сведений о системе, сети и клиенте АИС…";
            try {
                systemTask=LoadSystem();
                await Task.WhenAll(systemTask,LoadNetwork(),LoadAis());
                checkedAt=DateTime.Now.ToString("g");
                Status.Text="Обзор обновлён в "+checkedAt+". Пользователь консоли и владелец из AD могут различаться.";
            }finally{busy=false;Refresh.IsEnabled=Copy.IsEnabled=true;}
        }
        async Task LoadSystem(){
            SessionUser.Text="Проверка…";
            try{
                var sys=await Task.Run(()=>WorkstationInfo.Read(String.IsNullOrWhiteSpace(pc.DnsName)?pc.Name:pc.DnsName,true));
                if(!String.Equals(pc.Name,sys.Hostname,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Имя в ответе WMI отличается от имени в AD.");
                Uptime.Text=sys.Duration;LastBoot.Text="Запуск   "+sys.Boot.ToString("g");
                SessionUser.Text=String.IsNullOrWhiteSpace(sys.ConsoleUser)?"Нет пользователя консоли":sys.ConsoleUser;
                if(sys.TotalRam>0){
                    double used=Math.Max(0,sys.TotalRam-sys.FreeRam);
                    Memory.Text=WorkstationInfo.Gb(used);
                    RamBar.Value=100*used/sys.TotalRam;
                    MemoryHint.Text="Занято "+RamBar.Value.ToString("0")+"% из "+WorkstationInfo.Gb(sys.TotalRam);
                }
                if(sys.DiskSize>0) {
                    Free.Text=WorkstationInfo.Gb(sys.DiskFree);
                    Volume.Text=sys.Drive+"    всего "+WorkstationInfo.Gb(sys.DiskSize);
                    UsedBar.Value=100*sys.DiskFree/sys.DiskSize;
                    UsedBar.SetResourceReference(ProgressBar.ForegroundProperty,UsedBar.Value<10?"Danger":"Good");
                    if(UsedBar.Value<10)Warning.Text="На системном диске осталось меньше 10% свободного места.";
                }else{Volume.Text="Нет данных";Warning.Text=sys.DiskError??"Размер системного диска недоступен.";}
            }catch(Exception ex){
                Warning.Text="Проверка WMI недоступна. "+ex.Message;
                SessionUser.Text="Нет данных";
            }
        }
        async Task LoadNetwork(){
            try{
                var copy=pc.Copy();
                await Task.Run(()=>DirectoryReader.Network(copy));
                Network.Text=Value(copy.Ip)+"    "+copy.Online+(copy.Latency.HasValue?"  ·  "+copy.Latency+" мс":"");
            }catch(Exception){Network.Text="Сведения о сети недоступны";}
        }
        async Task LoadAis(){
            try{
                var copy=pc.Copy();
                await Task.Run(()=>DirectoryReader.ReadAis(copy));
                VersionLabel.Text=Value(copy.Version)+(String.IsNullOrEmpty(copy.Error)?"":"    "+copy.Error);
                FixLabel.Text=String.IsNullOrEmpty(copy.FixVersion)?Value(copy.Patches):"Версия "+copy.FixVersion+"    Фиксы "+Value(copy.Patches);
            }catch(Exception){VersionLabel.Text="Нет данных";FixLabel.Text="Нет данных";}
        }
    }
}
