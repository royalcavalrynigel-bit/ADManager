using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Modern {
public partial class Printers {
    internal void Demo(List<PrintReport> samples){
        foreach(var ip in new[]{"192.0.2.45","192.0.2.21"})
            devices[ip]=new NetworkPrinter{Ip=ip,Online=ip.EndsWith(".45"),Seen=LocalDb.Now,
                Model=ip.EndsWith(".45")?"HP LaserJet M404":"Kyocera ECOSYS M2040",Manufacturer=ip.EndsWith(".45")?"HP":"Kyocera"};
        foreach(var s in samples)Accept(s);RefreshList();
        Progress.Value=reports.Count;
        Status.Text="Опрошено 4 из 4";
        Search.Text="PC-03";
        Smoke.Check(List.Items.Count==1&&DetailsGrid.Items.Count==3,"Поиск по ПК");
        Search.Clear();
    }
}
public partial class Shell {
    internal async Task TestAvailability(){
        var pc=new Station{Name="PC-01",Domain="office.example",Version="1"};
        computers.Rows.Add(pc);
        aisScan.Rows.Add(pc.Copy());
        int calls=0;
        await RefreshAvailability(s=>{Interlocked.Increment(ref calls);s.Online="Нет ICMP";s.Version="";});
        Smoke.Check(calls==1&&pc.Online=="Нет ICMP"&&aisScan.Rows[0].Online==pc.Online&&pc.Version=="1","Automatic ICMP deduplication and AIS preservation");
    }
    internal void DemoUser(){
        Identity.Text=@"DEMO\admin";
        DomainName.Text="office.example";
        scope.Unit=UnitName.Text="UFNS61/IFNS6152";
        SelectTypes(AdObjects.Users);
        records.Add(new DirectoryRow{Name="Анна Соколова",Login="asokolova",Role="Инженер",Department="Поддержка",Description="Сектор поддержки",State="Активна"});
        loaded=true;Filter();
        Status.Text="Демонстрационные данные";
        AddSearchField();AddSearchField();
        var first=((StackPanel)Fields.Children[0]).Children;
        var second=((StackPanel)Fields.Children[1]).Children;
        ((ComboBox)first[0]).SelectedIndex=12;((TextBox)first[1]).Text="инженер";
        ((ComboBox)second[0]).SelectedIndex=13;((TextBox)second[1]).Text="другой";
        Smoke.Check(Records.Items.Count==0,"Conditions intersect");
        ((TextBox)second[1]).Text="поддержка";
        Smoke.Check(ResultTables.Visibility==Visibility.Visible&&Records.Items.Count==1&&Export.IsEnabled,"Directory rows and actions");
    }
    internal void FirstRun(bool withDomain){
        Identity.Text=@"DEMO\operator";
        scope.Domain=withDomain?"office.example":"";
        DomainName.Text=withDomain?scope.Domain:"Не настроен";
        scope.Unit="";
        InvalidateScope();
        Smoke.Check(nextStep==(withDomain?NextStep.Unit:NextStep.Settings)&&
            EmptyAction.Visibility==Visibility.Visible&&SidePanel.Visibility==Visibility.Collapsed&&
            Grid.GetColumnSpan(ResultPanel)==3&&!Export.IsEnabled&&!Refresh.IsEnabled,"First step matches directory configuration");
    }
    internal void DirectoryStates(){
        FirstRun(true);
        scope.Unit=UnitName.Text="UFNS61/IFNS6152";
        InvalidateScope();Smoke.Check(nextStep==NextStep.Refresh&&Refresh.IsEnabled,"Scope ready");
        loadError="Ветка не найдена";Filter();
        Smoke.Check(nextStep==NextStep.Settings&&scope.Unit=="UFNS61/IFNS6152","Error preserves scope");
        loadError=null;loaded=true;
        rows=Enumerable.Range(1,18).Select(i=>new Station{
            Domain="office.example",Name="WS-"+i.ToString("0000"),Location=(200+i).ToString(),
            Owner=i%2==0?"Регистрация документов":"Отдел кадров",Ip="192.0.2."+i,
            Os="Windows 11 Pro",Phone="21-"+(20+i),Online=i%5==0?"Нет ICMP":"В сети",
            Version=i%4==0?"3.1.19":"3.1.20"
        }).ToList();
        Filter();
        ShowOffline.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Smoke.Check(Table.Items.Count==3,"Filter unreachable devices");
        ShowAll.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        foreach(int i in new[]{0,2})favorites[rows[i].DeviceKey]=FavoriteEntry.From(rows[i]);
        Status.Text="Демонстрационные данные";
    }
    internal void EdgeCases(){
        Identity.Text=@"DEMO\operator";
        DomainName.Text="north.administration.department.long.example";
        scope.Unit=UnitName.Text="Организация/Центральный офис/Рабочие станции";
        SelectTypes(AdObjects.Computers);
        loaded=true;Filter();
        Smoke.Check(EmptyTitle.Text=="Нет устройств в AD","Empty device query");
        rows.Add(new Station{Name="TERMINAL-SPECIALIST-001",Owner="Специалист",Online="Остановлено",Ip="192.0.2.201",Domain="office.example"});
        Filter();
        Table.Columns[0].Width=900;
        // An invalid domain keeps this test offline even if the guard is accidentally removed.
        scope.Domain="";
        Status.Text="before";
        checking=true;
        Smoke.Check(Load().IsCompleted&&scan==null&&Status.Text=="before","Single device update blocks bulk refresh");
        checking=false;
        Status.Text="Демонстрационные данные";
    }
    internal void LargeList(bool filtered){
        Identity.Text=@"DEMO\operator";
        DomainName.Text="office.example";
        scope.Unit=UnitName.Text="UFNS61/IFNS6152";
        rows=Enumerable.Range(1,200).Select(i=>new Station{
            Domain="office.example", Name=(i%9==0?"NB-":"WS-")+i.ToString("0000"),
            Owner=new[]{"Архив","Отдел кадров","Бухгалтерия","Регистрация документов","Канцелярия","Техническая поддержка","Переговорная","Рабочее место специалиста"}[i%8],
            Online=i%7==0?"Ошибка DNS":i%5==0?"Нет ICMP":"В сети",
            Ip=i%7==0?"":"192.0.2."+i,Location=(200+i%40).ToString(),
            Os=i%6==0?"Windows 10 Pro":"Windows 11 Pro",Phone="21-"+(10+i%89),
            Latency=i%7==0||i%5==0?(long?)null:3+i%12
        }).ToList();
        loaded=true;Filter();
        var chosenDomain=rows[1].Domain;
        var entry=FavoriteEntry.From(rows[1]);
        entry.Starred(true);
        Mode(false,true);
        Search.Text=entry.Computer;
        Smoke.Check(Records.Items.Count==1&&CsvSnapshot().Count==2,"Favorite CSV snapshot");
        rows[1].Domain="different.example";Filter();
        Smoke.Check(((DirectoryRow)Records.Items[0]).PC!=rows[1],"Favorite domain isolation");
        rows[1].Domain=chosenDomain;
        Search.Text="no-match";
        Smoke.Check(EmptyTitle.Text=="Нет совпадений"&&nextStep==NextStep.ClearSearch&&SidePanel.Visibility==Visibility.Collapsed,"Favorite search miss");
        EmptyAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Smoke.Check(Search.Text==""&&Records.Items.Count==favorites.Count,"Recover from empty search");
        entry.Starred(false); Search.Clear();Mode(false,false);
        Smoke.Check(Table.Items.Count==200&&Table.EnableRowVirtualization,"200 devices");
        Table.SelectedIndex=1;
        var chosen=Selected;
        Search.Text="Бухгалтерия";
        Smoke.Check(Selected==chosen&&Table.Items.Count==25,"Search preserves matching selection");
        var snapshot=CsvSnapshot();
        Search.Text="WS-0197";
        Smoke.Check(Table.Items.Count==1&&Selected==null&&Details.Visibility==Visibility.Collapsed,"No implicit selection");
        Smoke.Check(snapshot.Count==26&&snapshot[1].Contains("WS-0002"),"CSV snapshot");
        ClearSearch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Smoke.Check(Table.Items.Count==200&&Search.Text=="","Clear search");
        Table.SelectedIndex=190;
        if(filtered)Search.Text="Бухгалтерия";
        Table.SelectedIndex=filtered?0:1;
        Status.Text="Демонстрационные данные";
    }
    internal void PreviewMonitor(){aisScan.Rows=rows.Select(pc=>pc.Copy()).ToList();aisScan.Loaded=true;Mode(true,false);}
    internal void ToggleUser(){
        var menu=QuickMenu(Active);
        Smoke.Check(((MenuItem)menu.Items[0]).IsEnabled,"User network action");
        ((MenuItem)menu.Items[4]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }
    internal void DemoUsers(List<DirectoryRow> people){
        records=people;loaded=true;Filter();Records.SelectedIndex=0;
    }
    internal void TestSwitch(){
        var initial=Selected;
        var original=rows;
        computers.Source=new System.Threading.CancellationTokenSource();
        computers.Finished=1;
        Monitor.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Smoke.Check(Table.Columns.Count==8&&Table.Columns[7].Visibility==Visibility.Visible&&CsvSnapshot()[0].EndsWith("Версия АИС"),"AIS version only");
        Smoke.Check(monitor&&scan==null&&rows.Count==0&&RefreshLabel.Text=="Проверка","AIS opens idle");
        aisScan.Source=new System.Threading.CancellationTokenSource();
        aisScan.Rows=original.Select(pc=>pc.Copy()).ToList();aisScan.Loaded=true;
        var active=scan;
        Smoke.Check(Load().IsCompleted&&active==scan,"Repeated refresh ignored");
        var reads=new List<Station>();
        Poll(aisScan,true,scan.Token,(pc,ais,token)=>{
            if(ais)reads.Add(pc);
            pc.Version="test";
            if(reads.Count==1)Machines.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return System.Threading.Tasks.Task.FromResult(true);
        }).GetAwaiter().GetResult();
        Smoke.Check(!monitor&&rows==original&&Selected==initial&&RefreshLabel.Text=="Обновить"&&
            computers.Finished==1&&ScanProgress.Value==1&&reads.Count==rows.Count&&rows[0].Version!="test","Independent background progress and selection");
        Stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Smoke.Check(computers.Source.IsCancellationRequested&&!active.IsCancellationRequested,"Separate cancellation");
        Monitor.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Smoke.Check(scan==active&&rows[0].Version=="test"&&ScanProgress.Value==rows.Count,"AIS result retained");
        computers.Source.Dispose();computers.Source=null;
        aisScan.Source.Dispose();aisScan.Source=null;
        Mode(false,false);
    }
    internal void Demo(List<Station> samples){
        Identity.Text=@"DEMO\admin";DomainName.Text="office.example";
        scope.Unit=UnitName.Text="UFNS61/IFNS6152";
        rows=samples;loaded=true;
        PrintersButton.IsEnabled=true;
        Search.Text="pC-02";
        Smoke.Check(Table.Items.Count==1,"Поиск ПК без учёта регистра");
        Search.Clear();Filter();Table.SelectedIndex=0;
        TestSwitch();
        var menu=QuickMenu(FavoriteEntry.From(samples[1]));
        Smoke.Check(menu.Items.Count==5&&((MenuItem)menu.Items[2]).IsEnabled&&((MenuItem)menu.Items[3]).IsEnabled,"IP and host copy actions");
        Status.Text="Демонстрационные данные";
    }
}
internal partial class Smoke {
    internal static void Check(bool condition,string name){
        if(!condition)throw new InvalidOperationException(name);
        Console.WriteLine("OK "+name);
    }
    static void Render(Window win,string name,int width,int height){
        var root=(FrameworkElement)win.Content;
        win.Content=null;
        var panel=new Border{Child=root,Background=win.Background};
        panel.SetValue(TextBlock.ForegroundProperty,win.Foreground);
        panel.SetValue(TextBlock.FontSizeProperty,14.0);
        panel.SetValue(TextBlock.FontFamilyProperty,win.FontFamily);
        TextOptions.SetTextFormattingMode(panel,TextOptions.GetTextFormattingMode(win));
        panel.UseLayoutRounding=win.UseLayoutRounding;
        panel.Measure(new Size(width,height));panel.Arrange(new Rect(0,0,width,height));panel.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
        panel.UpdateLayout();
        if(System.Windows.Shell.WindowChrome.GetWindowChrome(win)!=null||win is LaunchScreen){
            var layer=root as Grid;
            var edge=layer!=null&&layer.Children.Count==2?layer.Children[1] as Border:null;
            Check(edge!=null&&!edge.IsHitTestVisible&&edge.BorderThickness==new Thickness(1)&&
                edge.BorderBrush==Application.Current.Resources["WindowOutline"]&&edge.RenderSize==panel.RenderSize,
                "Full window outline "+name);
        }
        var shell=win as Shell;
        if(shell!=null){
            var chrome=System.Windows.Shell.WindowChrome.GetWindowChrome(shell);
            Check(!shell.Table.CanUserReorderColumns&&!shell.Records.CanUserReorderColumns&&shell.Table.CanUserSortColumns&&shell.Table.CanUserResizeColumns,"Fixed column order, sorting and sizing enabled");
            Check(chrome!=null&&chrome.CaptionHeight>0&&shell.WindowHeader.TranslatePoint(new Point(),panel).Y==0,"Integrated caption");
            Check(shell.Builder.TranslatePoint(new Point(shell.Builder.ActualWidth,0),panel).X<=shell.Theme.TranslatePoint(new Point(),panel).X,
                "Navigation fits the title bar "+width);
            foreach(var button in new[]{shell.Machines,shell.Builder,shell.Theme,shell.Prefs,shell.Extra,shell.CaptionButtons.MinimizeWindow,shell.CaptionButtons.MaximizeWindow,shell.CaptionButtons.CloseWindow})
                Check(System.Windows.Shell.WindowChrome.GetIsHitTestVisibleInChrome(button)&&button.ActualWidth>0&&
                    button.TranslatePoint(new Point(button.ActualWidth,0),panel).X<=width,"Interactive caption "+button.Name);
            if(shell.NetworkHost.Visibility==Visibility.Visible){
                var view=(NetworkView)shell.NetworkHost.Content;
                Check(view.Devices.ActualHeight>=200&&view.Devices.ActualWidth>=550&&shell.NetworkTab.ActualWidth>50,"Network fits "+width);
            }else if(shell.BuilderHost.Visibility==Visibility.Visible){
                var builder=(BuilderView)shell.BuilderHost.Content;
                Check(shell.DirectoryPanel.Visibility==Visibility.Collapsed&&builder.List.ActualHeight>=90&&
                    builder.Report.ActualHeight>=100&&builder.Create.ActualWidth>=110,"FixBuilder fits "+width);
            }else{
                var searchPanel=(FrameworkElement)shell.SearchFrame.Parent;
                double center=searchPanel.TranslatePoint(new Point(searchPanel.ActualWidth/2,0),panel).X;
                Check(Math.Abs(center-width/2.0)<=2,"Centered search "+width);
                Check(shell.Search.CaretBrush==Application.Current.Resources["Accent"],"Adaptive search caret");
                Check(SystemParameters.HighContrast||shell.Search.ForceCursor&&shell.Search.Cursor!=null,"Search pointer");
                if(shell.DirectoryView.Visibility==Visibility.Visible&&shell.Table.Visibility==Visibility.Visible&&shell.ResultTables.Visibility==Visibility.Visible){
                    Check(shell.Table.Columns[1].ActualWidth>=125&&shell.Table.Columns[4].ActualWidth>=137,"Readable status and IP");
                    Check(shell.Table.Columns[0].ActualWidth<=310,"Frozen column leaves space");
                }
                if(shell.DirectoryView.Visibility==Visibility.Visible)
                    Check(shell.PickGroups.ActualWidth>50&&shell.PickGroups.TranslatePoint(new Point(shell.PickGroups.ActualWidth,0),panel).X<shell.ChooseUnit.TranslatePoint(new Point(),panel).X&&shell.ChooseUnit.ActualWidth>80&&shell.Refresh.ActualWidth>=120,"Scope controls");
            }
        }
        var printers=win as Printers;
        if(printers!=null){
            Check(System.Windows.Shell.WindowChrome.GetWindowChrome(printers)!=null&&
                System.Windows.Shell.WindowChrome.GetIsHitTestVisibleInChrome(printers.Scan)&&
                System.Windows.Shell.WindowChrome.GetIsHitTestVisibleInChrome(printers.CaptionButtons.CloseWindow),
                "Printers integrated caption and interactive actions");
            var scrollStyle=printers.List.TryFindResource(typeof(System.Windows.Controls.Primitives.ScrollBar)) as Style;
            Check(scrollStyle!=null&&scrollStyle.BasedOn==Application.Current.FindResource("DeskScrollBar"),"Printer scrollbars use workspace theme");
            Check(!printers.List.CanUserReorderColumns&&!printers.DetailsGrid.CanUserReorderColumns&&
                !printers.History.CanUserReorderColumns,"Fixed printer column order");
            Check(printers.List.SelectedItem==null
                ?printers.PrinterDetails.Visibility==Visibility.Collapsed&&Grid.GetColumnSpan(printers.PrinterListPanel)==3
                :printers.PrinterDetails.Visibility==Visibility.Visible&&Grid.GetColumnSpan(printers.PrinterListPanel)==1,
                "Printer details follow selection");
        }
        var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(panel);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=File.Create("obj/Smoke/"+name+".png"))png.Save(stream);
        Console.WriteLine("OK "+name);
    }
    static void Click(Button button){
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static void Complete(Task task){
        var timeout=System.Diagnostics.Stopwatch.StartNew();
        while(!task.IsCompleted){
            if(timeout.Elapsed.TotalSeconds>15)throw new TimeoutException("FixBuilder");
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            Thread.Sleep(2);
        }
        task.GetAwaiter().GetResult();
    }
    static void TestBuilder(string builderUtils){
        var previous=SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        try{
            var folder=Directory.CreateDirectory("obj/Smoke/"+Guid.NewGuid().ToString("N")).FullName;
            foreach(string n in new[]{"10","2","3"}){
                string client=Directory.CreateDirectory(Path.Combine(folder,n,"Client")).FullName;
                File.WriteAllText(Path.Combine(client,"common.txt"),n);
                File.WriteAllText(Path.Combine(client,"item"+n+".txt"),n);
            }
            var shell=new Shell();
            shell.Identity.Text=@"DEMO\operator";
            shell.Search.Text="WS-0123";
            int windows=Application.Current.Windows.Count;
            Click(shell.Builder);
            var view=(BuilderView)shell.BuilderHost.Content;
            Check(Application.Current.Windows.Count==windows&&(string)shell.Builder.Tag=="active","FixBuilder is a tab");
            view.Folder.Text=folder;
            view.Many.IsChecked=true;
            view.VersionBox.Text="3.1.20";
            view.Delay.Text="45";
            view.Duration.Text="20";
            Complete(view.DiscoverFolders());
            Check(view.List.Items.Cast<int>().SequenceEqual(new[]{2,3,10}),"Numeric fix order");
            view.List.SelectedItems.Add(10);view.List.SelectedItems.Add(2);
            Click(view.Include);
            Check(view.SelectedFixes.Items.Cast<int>().SequenceEqual(new[]{2,10})&&view.List.Items.Count==1,"Selective transfer");
            view.SelectedFixes.SelectedItem=2;
            Click(view.Exclude);
            Check(view.List.Items.Cast<int>().SequenceEqual(new[]{2,3}),"Return fix");
            Click(view.All);
            Check(view.SelectedFixes.Items.Count==3&&view.List.Items.Count==0,"Select fixes");
            Click(view.None);
            Check(view.SelectedFixes.Items.Count==0&&view.List.Items.Count==3,"Deselect fixes");
            Click(view.All);
            Complete(view.DiscoverFolders());
            Check(view.SelectedFixes.Items.Cast<int>().SequenceEqual(new[]{2,3,10}),"Keep selection on rediscovery");
            var job=view.Run(false);
            Click(shell.Machines);
            Check(shell.DirectoryView.Visibility==Visibility.Visible&&shell.BuilderHost.Visibility==Visibility.Collapsed,"Directory during validation");
            Complete(job);
            Click(shell.Builder);
            Check(view==shell.BuilderHost.Content&&view.Delay.Text=="45"&&view.Duration.Text=="20"&&!view.Busy,"Reuse builder");
            Check(view.Report.Text.Contains("Файлов • 4")&&view.Report.Text.Contains("Пропуск между 3 и 10")&&
                view.Report.Text.Contains("Замена • common.txt"),"Validate and warn without 7-Zip");
            Click(shell.Machines);
            Check(shell.Search.Text=="WS-0123"&&shell.DirectoryView.Visibility==Visibility.Visible,"Directory restored from builder");
            Click(shell.Builder);
            var cancel=view.Run(false);
            Click(view.Cancel);
            Complete(cancel);
            Check(!view.Busy&&view.Report.Text.Contains("Отменено")&&view.Inputs.IsEnabled,"Cancellation restores controls");
            view.VersionBox.Text="bad";
            Complete(view.Run(false));
            Check(view.Report.Text.Contains("Проверьте версию"),"Invalid version");
            view.VersionBox.Text="3.1.20";
            view.Delay.Text="-1";
            Complete(view.Run(false));
            Check(view.Report.Text.Contains("интервалы"),"Invalid timing");
            view.Delay.Text="45";
            Directory.CreateDirectory(Path.Combine(folder,"02","Client"));
            Complete(view.DiscoverFolders());
            Check(view.List.Items.Count==0&&view.Report.Text.Contains("Повторяется номер 2"),"Duplicate fixes rejected");
            view.Many.IsChecked=false;
            view.Folder.Text=Path.Combine(folder,"2","Client");
            Complete(view.Run(false));
            Check(view.Report.Text.Contains("Файлов • 2"),"Single Client inspection");
            view.Duration.Text="5";
            Check(view.Activity.Text.Contains("изменены"),"Results marked stale on input changes");
            var savedUtils=Desktop.Utils;
            try{
                Desktop.Utils=Path.Combine(folder,"empty-utils");
                Complete(view.Run(true));
                Check(view.Report.Text.Contains("7zS.sfx")&&view.Report.Text.Contains(Desktop.Utils)&&view.ChooseZip.Visibility==Visibility.Visible&&!view.Busy,"Missing tools show path and recovery");
                var testFolder=Path.Combine(Desktop.Utils,"7z");
                Directory.CreateDirectory(testFolder);
                File.WriteAllText(Path.Combine(testFolder,"7z.exe"),"placeholder");
                try{Package.CheckTools(testFolder);throw new Exception("Incomplete kit accepted");}
                catch(FileNotFoundException ex){Check(!ex.Message.Contains("7z.exe")&&ex.Message.Contains("7z.dll")&&ex.Message.Contains("7zS.sfx"),"Exact missing components");}
                var home=Desktop.Home;
                try{
                    Desktop.Home=Directory.GetParent(builderUtils.TrimEnd('\\')).Parent.FullName;
                    var fallback=new Package();
                    fallback.RequireTools();
                    Check(fallback.ToolFolder==Path.Combine(Desktop.Home,@"data\utils\7z"),"Bundled 7-Zip fallback");
                }finally{Desktop.Home=home;}
                Desktop.Save("FixBuilderTools",Path.Combine(builderUtils,"7z"));
                try{
                    var manual=new Package();
                    manual.RequireTools();
                    Check(manual.ToolFolder==Desktop.Get("FixBuilderTools"),"Selected 7-Zip folder");
                }finally{Desktop.Save("FixBuilderTools","");}
            }finally{Desktop.Utils=savedUtils;}
            var oldConfig=Desktop.Config;
            var oldUtils=Desktop.Utils;
            try{
                Desktop.Config=Path.Combine(folder,"config");
                Desktop.Utils=builderUtils;
                var zip=Path.Combine(Desktop.Utils,@"7z\7z.exe");
                var package=new Package{Version="3.1.20",Delay="45",Duration="5"};
                view.SaveConfig(package);
                var restored=new BuilderView();
                Check(restored.Folder.Text==view.Folder.Text&&restored.VersionBox.Text=="3.1.20"&&
                    restored.Delay.Text=="45"&&restored.Duration.Text=="5","FixBuilder XML round trip");
                Directory.CreateDirectory(Path.Combine(folder,"2","Client","empty"));
                File.SetAttributes(Path.Combine(folder,"2","Client","item2.txt"),FileAttributes.ReadOnly);
                foreach(bool multi in new[]{false,true}){
                    var name=multi?"multi":"single";
                    var output=Path.Combine(folder,name+".exe");
                    package.Sources.Clear();
                    if(multi)package.Numbers.AddRange(new[]{2,10});
                    foreach(var n in multi?new[]{2,10}:new[]{2})
                        package.Sources.Add(Path.Combine(folder,n.ToString(),"Client"));
                    package.Inspect();
                    var hash=package.Build(output,new Progress<string>());
                    var dest=Path.Combine(folder,name);
                    using(var proc=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(zip,
                        "x -y \""+output+"\" -o\""+dest+"\""){UseShellExecute=false,CreateNoWindow=true})){
                        Check(proc.WaitForExit(15000)&&proc.ExitCode==0&&hash.Length==64,"Extract "+name);
                    }
                    var info=Path.Combine(dest,"FixBuilder.Info.conf");
                    Check(File.Exists(Path.Combine(dest,"install.bat"))&&
                        File.ReadAllText(Path.Combine(dest,"Client","common.txt"))==(multi?"10":"2")&&
                        !File.Exists(Path.Combine(dest,"Client","item3.txt"))&&
                        (multi?File.ReadAllBytes(info).SequenceEqual(System.Text.Encoding.ASCII.GetBytes(
                            "[FixInfo]\r\nversion=3.1.20\r\nInstalled_fix=2,10\r\n")):!File.Exists(info)),"Payload "+name);
                    Check(Directory.Exists(Path.Combine(dest,"Client","empty"))&&
                        new FileInfo(Path.Combine(dest,"Client","item2.txt")).IsReadOnly,"VS2022 folders and attributes "+name);
                    // VS2022 WriteLine sequence with version 3.1.20, delay 45, duration 5.
                    using(var sha=System.Security.Cryptography.SHA256.Create()){
                        var digest=sha.ComputeHash(File.ReadAllBytes(Path.Combine(dest,"install.bat")));
                        Check(BitConverter.ToString(digest).Replace("-","")==
                            (multi?"DDB3CC0958E23BC52EA5ADCF5890A3CDA3382C29C9A0489D1BD1020B55E243BF":"5F85FF79CEF4A8D85537C7DC896452FFB43B469620667845F95DDFFF67C255A6"),"VS2022 install.bat bytes "+name);
                    }
                    File.Delete(output);
                }
            }finally{Desktop.Config=oldConfig;Desktop.Utils=oldUtils;}
            var standalone=new BuilderWindow();
            Check(System.Windows.Shell.WindowChrome.GetWindowChrome(standalone)!=null,"Standalone -fix themed host");
            Render(standalone,"FixStandalone",730,580);
            foreach(bool dark in new[]{true,false}){
                Desktop.Palette(dark);
                var screen=new Shell();
                screen.Identity.Text=@"DEMO\operator";
                Click(screen.Builder);
                var pane=(BuilderView)screen.BuilderHost.Content;
                var cwd=Environment.CurrentDirectory;
                try{
                    Environment.CurrentDirectory=folder;
                    pane.Many.IsChecked=true;
                    pane.Folder.Text=@"Updates\Fixes";
                    foreach(var n in new[]{"12","13","14","15"}){
                        var demo=Directory.CreateDirectory(Path.Combine(pane.Folder.Text,n,"Client")).FullName;
                        File.WriteAllText(Path.Combine(demo,"demo"+n+".txt"),"test");
                    }
                    Complete(pane.DiscoverFolders());
                    pane.VersionBox.Text="3.1.20";
                    Click(pane.All);
                    Complete(pane.Run(false));
                }finally{Environment.CurrentDirectory=cwd;}
                Render(screen,dark?"FixBuilder":"FixBuilderLight",dark?1260:990,dark?720:630);
            }
        }finally{SynchronizationContext.SetSynchronizationContext(previous);}
    }
    static void DeclinePrompt(MenuItem item,string title){
        bool shown=false;
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
            var prompt=Application.Current.Windows.OfType<Window>().FirstOrDefault(w=>w.IsVisible&&w.Title==title);
            if(prompt==null)return;
            shown=System.Windows.Shell.WindowChrome.GetWindowChrome(prompt)!=null;
            prompt.Close();
        }));
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check(shown,"Prompt without external launch "+title);
    }
    static void RenderIcons(){
        Desktop.Palette(true);
        var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Rows=2,Margin=new Thickness(14)};
        var groups=new[]{
            "Компьютер|Ping:Пинг|Connect:Подключиться|Files:Файлообменник|Heart:Карточка и диагностика|Power:Перезагрузить ПК…",
            "Рабочие места и журнал|Refresh:Обновить|Csv:Экспорт CSV|Printer:Принтеры|NewLog:New Log|Delete:Clear",
            "Файлообменник|Drive:Диски|Star:Быстрый доступ|NewFolder:Создать папку|Move:Переместить|Folder:Обзор…",
            "Карточка ПК|Grid:Обзор|User:Пользователь AD|Chip:Оборудование|Box:Программы|Info:Дополнительная информация",
            "FixBuilder|Clock:История сборок|Find:Найти|All:Выбрать все|None:Снять выбор|Box:Создать EXE"};
        foreach(var group in groups){
            var parts=group.Split('|');
            var column=new StackPanel{Margin=new Thickness(12,4,12,4)};
            grid.Children.Add(column);
            column.Children.Add(new TextBlock{Text=parts[0],FontWeight=FontWeights.SemiBold,FontSize=21,Margin=new Thickness(3,6,0,12)});
            foreach(var spec in parts.Skip(1)){
                var pair=spec.Split(':');
                var icon=MenuGlyph(pair[0]);
                var row=new StackPanel{Orientation=Orientation.Horizontal};
                row.Children.Add(icon);
                row.Children.Add(new TextBlock{Text=pair[1],FontSize=18,Margin=new Thickness(10,0,0,0)});
                var b=new Button{Content=row,HorizontalContentAlignment=HorizontalAlignment.Left,Height=50,Margin=new Thickness(0,5,0,5),Padding=new Thickness(16,5,8,5)};
                if(new[]{"Connect","Save"}.Contains(pair[0])||pair[1]=="Создать EXE")b.Style=(Style)Application.Current.FindResource("Primary");
                if(pair[0]=="Power")b.Style=(Style)Application.Current.FindResource("RestartButton");
                if(pair[0]=="Heart"||pair[0]=="Grid"||pair[0]=="NewLog")b.Style=(Style)Application.Current.FindResource("Nav");
                b.Tag="active";
                column.Children.Add(b);
            }
        }
        Render(new Window{Content=grid,Background=(Brush)Application.Current.FindResource("DeskBase"),Foreground=(Brush)Application.Current.FindResource("Ink")},"IconGallery",1280,800);
    }
    static Image MenuGlyph(string key){
        return new Image{Source=(ImageSource)Application.Current.FindResource("Glyph."+key),Width=26,Height=26};
    }
    static void TestTools(bool dark){
        Desktop.Palette(dark);
        string theme=dark?"Dark":"Light";
        var shell=new Shell{ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-5000,Top=-5000};
        shell.Show();
        try{
            Check(shell.Ping.ContentTemplate!=null&&shell.CopyHost.Content is Image&&shell.BuilderIcon.Source!=null,"PC action icons "+theme);
            var menu=shell.Extra.ContextMenu;
            Click(shell.Extra);
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            menu.UpdateLayout();
            var entries=menu.Items.OfType<MenuItem>().ToArray();
            Check(menu.IsOpen&&entries.Length==6&&entries.All(i=>i.Icon is Canvas&&i.ActualHeight>=36)&&!menu.StaysOpen,"Six tools and vector icons "+theme);
            var bmp=new RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth),(int)Math.Ceiling(menu.ActualHeight),96,96,PixelFormats.Pbgra32);
            bmp.Render(menu);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
            using(var stream=File.Create("obj/Smoke/Tools"+theme+".png"))png.Save(stream);
            menu.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(menu),0,System.Windows.Input.Key.Escape){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
            Check(!menu.IsOpen,"Escape closes tools menu");
            if(Desktop.Get("PhoneUrl")=="")DeclinePrompt(shell.Book,"Телефонный справочник");
            if(!File.Exists(Path.Combine(Environment.SystemDirectory,"dsa.msc")))DeclinePrompt(shell.DirectoryTools,"Active Directory");
            Check(shell.Phones.IsEnabled,"IP telephone dependency");
            Check(entries.Select(x=>x.Header.ToString()).SequenceEqual(new[]{"Журнал действий","Архив действий","Журнал пинга","Телефонный справочник","IP-телефония","Active Directory"}),"Tools order");
            foreach(var item in entries.Take(3)){
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                var journal=Application.Current.Windows.OfType<Window>().Single(w=>w.IsVisible&&w.Title==item.Header.ToString());
                Check(System.Windows.Shell.WindowChrome.GetWindowChrome(journal)!=null,"Themed "+journal.Title);
                journal.Close();
            }
        }finally{shell.Close();}
        var files=new PreferencesWindow();
        Click(files.FilesTab);Render(files,"Files"+theme,850,682);
        Check(files.RightPath.Template.FindName("PART_EditableTextBox",files.RightPath)!=null,"Editable themed path "+theme);
        var prefs=new PreferencesWindow();
        prefs.SelectSection("book");
        Check(prefs.DirectoryPage.Visibility==Visibility.Visible,"Phone book settings");
        Render(new BuilderWindow(),"BuilderWindow"+theme,890,710);
    }
    static void TestSettings(){
        var path=Path.Combine(Desktop.Store,"settings.xml");
        var local=Path.Combine(Desktop.Store,"directory.local.xml");
        Directory.CreateDirectory(Desktop.Store);
        File.WriteAllText(local,"<settings><Domain>office.example</Domain><RootOU>Root</RootOU><OfficeOU>{код}</OfficeOU><Office>1234</Office><UseCodes>0</UseCodes></settings>");
        File.WriteAllText(path,"<settings><Office>2345</Office><Remote>old</Remote><VncPath>legacy</VncPath></settings>");
        Desktop.LoadSettings(path,local);
        var scope=DirectoryScope.Current();
        Check(!File.ReadAllText(path).Contains("legacy")&&scope.Domain=="office.example"&&!scope.Ready,"Legacy code never broadens the OU search");
        Check(!Desktop.ValidUrl("file:///C:/test")&&!Desktop.ValidUrl("")&&Desktop.ValidUrl("https://office.example/book"),"Phone link validation");
        Desktop.Save("PhoneUrl","https://office.example/book");
        Desktop.LoadSettings(path,local);
        var profile=DirectoryScope.Profile("second.example");
        profile.Unit="UFNS61/IFNS6152/Workstations";profile.Direct=true;
        profile.Objects=AdObjects.Computers|AdObjects.Users;
        profile.Remember();
        Desktop.LoadSettings(path,local);
        var saved=DirectoryScope.Profile("SECOND.example");
        Check(saved.Unit==profile.Unit&&saved.Objects==profile.Objects&&saved.Direct&&DirectoryScope.Current().Domain=="office.example","Independent OU profiles");
        Check(Desktop.Get("PhoneUrl")=="https://office.example/book","Persistent phone URL");
        var settingsWindow=new PreferencesWindow{ShowInTaskbar=false,ShowActivated=false,
            WindowStartupLocation=WindowStartupLocation.Manual,Left=-5000,Top=-5000};
        settingsWindow.ContentRendered+=(s,e)=>{
            settingsWindow.Browser.UnitPath.Text="UFNS61/IFNS6152";
            settingsWindow.Browser.DirectOnly.IsChecked=true;
            settingsWindow.PickUsers.IsChecked=true;
            settingsWindow.PickGroups.IsChecked=true;
            Click(settingsWindow.Save);
            if(settingsWindow.IsVisible)settingsWindow.Close();
        };
        Check(settingsWindow.ShowDialog()==true,"Save OU from settings");
        Desktop.LoadSettings(path,local);
        var selected=DirectoryScope.Current();
        Check(selected.Unit=="UFNS61/IFNS6152"&&selected.Direct&&(int)selected.Objects==7,"OU and all three types survive restart");
        var mixed=new Shell();
        Check(mixed.PickGroups.IsChecked==true&&mixed.PickUsers.IsChecked==true&&mixed.PickComputers.IsChecked==true&&mixed.Records.Visibility==Visibility.Visible,"Main window restores mixed selection");
        mixed.Identity.Text=@"DEMO\operator";
        mixed.DemoUsers(DirectoryScope.Combine(new List<DirectoryRow>{
            new DirectoryRow{Name="Анна Соколова",Login="asokolova",Description="Поддержка",Type="user",State="Активна"},
            new DirectoryRow{Name="ИТ",Login="IT",Type="group",State="—",LinkHint="—"}},
            new List<Station>{new Station{Name="PC-001",Owner="Анна Соколова",Online="В сети",Domain=selected.Domain},
            new Station{Name="SRV-01",Os="Windows Server",Domain=selected.Domain}},selected.Objects));
        Render(mixed,"MixedOU",1120,680);
        mixed.SelectTypes(AdObjects.Groups);
        Check(!mixed.AccountState.IsEnabled&&mixed.Records.Items.Count==0&&mixed.Refresh.IsEnabled,"Group mode clears previous results and excludes disabled filter");
        mixed.PickGroups.IsChecked=false;
        mixed.PickGroups.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        Check(mixed.PickGroups.IsChecked==true,"Keep one object type selected");
        var other=Path.Combine(Desktop.Store,"keep.log");
        File.WriteAllText(other,"keep");
        Desktop.ResetSettings();
        Check(!DirectoryScope.Current().Ready&&Desktop.Get("PhoneUrl")==""&&DirectoryScope.Current().Domain=="office.example"&&DirectoryScope.Profile("second.example").Unit=="","Profile defaults restored");
        Check(File.ReadAllText(other)=="keep"&&Directory.GetFiles(Desktop.Store,"settings.xml.*.bak").Length>0,"Settings backup and data isolation");
        File.WriteAllText(path,"<broken");
        Desktop.ResetSettings();Desktop.LoadSettings(path,local);
        Check(Desktop.Get("Domain")=="office.example","Reset works with corrupt settings");
    }
    static void TestMergedData(){
        var path=LocalDb.FilePath;
        LocalDb.FilePath=Path.ChangeExtension(path,"merge.sqlite3");
        try{
            FavoriteEntry.Migrate("",@"Later,other.example\PC");
            Check(!FavoriteEntry.Favorites().Any(n=>n.Computer=="Later"),"Defer stars without domain");
            FavoriteEntry.Migrate("office.example",@"Later,other.example\PC");
            Check(FavoriteEntry.Favorites().Count==2&&FavoriteEntry.Favorites().Any(n=>n.Domain=="other.example"&&n.Computer=="PC"),"Mixed star formats");
            FavoriteEntry.Favorites().Single(n=>n.Computer=="Later").Starred(false);
            FavoriteEntry.Migrate("office.example",@"Later,other.example\PC");
            Check(FavoriteEntry.Favorites().Count==1,"One-time migration");
        }finally{File.Delete(LocalDb.FilePath);LocalDb.FilePath=path;}
    }
    static void TestPrinterMib(){
        using(var udp=new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback,0))){
            udp.Client.ReceiveTimeout=3000;
            int port=((System.Net.IPEndPoint)udp.Client.LocalEndPoint).Port;
            var server=Task.Run(()=>{
                System.Net.IPEndPoint sender=null;
                foreach(string value in new[]{"","SN123","Office","HP LaserJet"}){
                    byte[] req=udp.Receive(ref sender);
                    int pdu=7+req[6],list=pdu+14,oid=list+4;
                    bool first=value=="";
                    if(req[pdu]!=(first?161:160)||req[oid]!=6||req.Last()!=0)throw new InvalidDataException();
                    var reply=req.Take(req.Length-2).ToList();
                    reply[pdu]=162;
                    if(first){reply[oid+1]++;reply.Add(7);reply.AddRange(new byte[]{2,1,3});}
                    else{
                        if(reply.Last()!=7)throw new InvalidDataException();
                        reply.Add(4);reply.Add((byte)value.Length);reply.AddRange(System.Text.Encoding.ASCII.GetBytes(value));
                    }
                    foreach(int i in new[]{1,pdu+1,list+1,list+3})reply[i]+=(byte)(reply.Count-req.Length);
                    udp.Send(reply.ToArray(),reply.Count,sender);
                }
            });
            var p=new NetworkPrinter{Ip="127.0.0.1"};
            bool identified=PrinterMib.Read(p,"fixture",CancellationToken.None,port);
            server.Wait();
            Check(identified&&p.Serial=="SN123"&&p.Model=="HP LaserJet","Loopback SNMP GETNEXT and indexed GET");
        }
    }
    static void TestInventory(){
        TestPrinterMib();
        Check(NetworkPrinter.Pool("192.0.2.0/30;192.0.2.2-192.0.2.4").Count==4,"CIDR and overlapping ranges");
        var printer=new NetworkPrinter{Ip="192.0.2.45",Model="LaserJet"};
        printer.Classify(true,true,true);
        Check(!printer.Online,"Workstation excluded");
        printer.Classify(false,false,false);
        Check(!printer.Online,"Ports alone insufficient");
        printer.Classify(false,true,false);
        Check(printer.Online,"Printer MIB and host resources");
        var packet=new List<byte>{1,1,0,0,0,0,0,1,4,68};
        foreach(var field in new[]{"printer-device-id","MFG:Example;MDL:Laser;SN:12345;"}){
            packet.Add(0);packet.Add((byte)field.Length);packet.AddRange(System.Text.Encoding.ASCII.GetBytes(field));
        }
        packet.Add(3);
        var ipp=new NetworkPrinter();
        using(var reader=new BinaryReader(new MemoryStream(packet.ToArray())))
            ipp.Classify(false,false,PrinterIpp.Parse(reader,ipp));
        Check(ipp.Online&&ipp.Model=="Laser"&&ipp.Serial=="12345","IPP without SNMP");
        foreach(var bad in new[]{"MFG:Example;MDL:Laser;SN:UNKNOWN;","MFG:Example;MDL:Virtual;SN:12345;","MFG:Example;MDL:Laser;"}){
            var bytes=packet.Take(10).ToList();
            foreach(var field in new[]{"printer-device-id",bad}){
                bytes.Add(0);bytes.Add((byte)field.Length);bytes.AddRange(System.Text.Encoding.ASCII.GetBytes(field));
            }
            bytes.Add(3);
            using(var reader=new BinaryReader(new MemoryStream(bytes.ToArray())))
                Check(!PrinterIpp.Parse(reader,new NetworkPrinter()),"Reject incomplete or virtual IPP identity");
        }
        foreach(var port in new[]{"USB001:","LPT1:","FILE:","COM3","NUL:"})
            Check(NetworkPrinter.Address(new PrintQueueInfo{Port=port,Address=printer.Ip})=="","Reject local port "+port);
        Check(NetworkPrinter.Address(new PrintQueueInfo{Port="https://printer.example/admin"})=="","Not an IPP endpoint");
        Check(NetworkPrinter.Address(new PrintQueueInfo{Port="IP_192.0.2.45"})=="","Untrusted port label");
        Check(NetworkPrinter.Address(new PrintQueueInfo{Port="WSD-123"})=="","Unresolved WSD");
        Check(NetworkPrinter.Address(new PrintQueueInfo{Port="ipp://printer.example/ipp/print"})=="printer.example","IPP address");
        Check(NetworkPrinter.Address(new PrintQueueInfo{Address=printer.Ip,Name="Microsoft Print to PDF"})=="","Virtual device");
        var server=new PrintReport{PC=new Station{Name="PRINT"}};
        server.Items.Add(new PrintQueueInfo{PC=server.PC,Published="Laser",Address=printer.Ip});
        var client=new PrintReport{PC=new Station{Name="CLIENT"}};
        client.Items.Add(new PrintQueueInfo{PC=client.PC,Name=@"\\PRINT\Laser"});
        Printers.ResolveShares(new[]{server,client});
        Check(client.Items.Single().Address==printer.Ip,"Published queue");
        const string inventoryScope="OFFICE.EXAMPLE/TEST";
        NetworkPrinter.Save(inventoryScope,new[]{printer});
        var devices=NetworkPrinter.Load(inventoryScope);
        new NetworkPrinter{Ip=printer.Ip}.Merge(devices);
        NetworkPrinter.Save(inventoryScope,devices.Values);
        var previous=NetworkPrinter.Load(inventoryScope)[printer.Ip];
        Check(!previous.Online&&previous.Seen==printer.Seen,"Offline history retained");
        var list=Enumerable.Range(1,7).Select(i=>new Station{Name="61001-W0010040"+i,Owner="Сотрудник "+i,
            Domain="office.example",Location=i==7?"61001, 204":i%2==0?"61001,203":"61001, 203"}).ToList();
        var reports=list.Select(pc=>new PrintReport{PC=pc}).ToList();
        foreach(var report in reports){
            report.Items.Add(new PrintQueueInfo{PC=report.PC,Name="HP LaserJet M404",Driver="HP PCL 6",Address="192.0.2.45",Seen="2026-12-17 09:40:01"});
        }
        reports[6].Items.Add(new PrintQueueInfo{PC=list[6],Name="Запасная очередь",Address="192.0.2.45",Seen="2026-12-17 09:40:01"});
        var group=PrinterGroup.Group(reports).Single();
        var physical=PrinterGroup.Confirmed(reports,new PrinterBook(inventoryScope),devices).Single();
        Check(physical.Count==7&&physical.ByComputer().Count()==7,"One physical device, seven distinct PCs");
        Check(group.Count==7&&group.Room=="203"&&group.Estimate=="6 из 7","Cabinet majority, duplicate");
        Check(PrinterGroup.Group(new[]{reports[0],reports[6]}).Single().Room=="203 / 204","Tie");
        Check(group.ByComputer().Count()==7,"Duplicate queues on same PC");
        Check(new PrintQueueInfo{Port="IP_192.0.2.45_1"}.Endpoint=="192.0.2.45","Printer port address");
        Check(new PrintQueueInfo{Port="USB001",Address="printer.local"}.Endpoint=="","No labels in IP");
        list[6].Location="";
        Check(PrinterGroup.Group(reports).Single().Estimate=="6 из 6","Unknown room");
        list[6].Location="61001, 204";
        var book=new PrinterBook("OFFICE.EXAMPLE/TEST");
        book.Store(reports);
        book.Store(new[]{new PrintReport{PC=list[0],Error="Нет доступа"}});
        var loaded=book.Load(new List<Station>());
        Check(loaded.Count==7&&loaded.Values.All(r=>r.Items[0].Cached),"Cache survives failure");
        Check(new PrinterBook("OTHER").Load(list).Count==0,"Branch isolation");
        var info=group.Info;
        info.Toner="CF259X";info.Model="LaserJet Pro M404dn";info.Room="209";
        book.Save(info);
        Check(PrinterGroup.Group(loaded.Values,book).Single().Room=="209","Override");
        info.Room="";book.Save(info);
        book.Record(info,true,5,"Поставка");
        book.Record(info,false,1,"Замена");
        book.Record(info,false,0,"Из старого запаса");
        var reopened=new PrinterBook("OFFICE.EXAMPLE/TEST");reopened.Read();
        Check(reopened.Balance("CF259X")==4&&reopened.Entries.Count==3,"Stock and replacements");
        book.Save(new DeviceInfo{Key="tcp:192.0.2.21",Endpoint="192.0.2.21",Alias="Kyocera ECOSYS",Model="M2040dn",Room="204",Toner="TK-1170"});
        var win=new Printers(list,"6194   /   Workstations","OFFICE.EXAMPLE/TEST");
        Render(win,"PrintManager",1380,730);
        var stock=new Printers(list,"6194   /   Workstations","OFFICE.EXAMPLE/TEST");
        stock.Supplies.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Render(stock,"Cartridges",1350,680);
        Desktop.Palette(true);
        var darkStock=new Printers(list,"6194   /   Workstations","OFFICE.EXAMPLE/TEST");
        Click(darkStock.Supplies);
        Render(darkStock,"CartridgesDark",1350,680);
        Desktop.Palette(false);
        book.Store(new[]{new PrintReport{PC=list[0]}});
        Check(book.Load(list).Count==6,"Empty successful response removes old links");
        var empty=new PrinterBook("EMPTY");
        bool refused=false;
        try{empty.Record(info,false,1,"");}catch(InvalidOperationException){refused=true;}
        Check(refused&&empty.Balance(info.Toner)==0,"Stock cannot go below zero");
    }
    static void TestSessionCache(){
        var now=DateTime.UtcNow;
        var cache=new SessionCache(()=>now);
        var pc=new Station{Name="PC-41",Domain="test.example",DnsName="PC-41.test.example"};
        int calls=0;
        Func<int> read=()=>++calls;
        var first=cache.Read(pc,"one",10,false,read);
        now=now.AddMinutes(9);
        var same=cache.Read(pc.Copy(),"one",10,false,read);
        Check(!first.Reused&&same.Reused&&first.Time==same.Time&&calls==1,"Cache hit keeps original timestamp");
        now=now.AddMinutes(1);
        Check(cache.Read(pc,"one",10,false,read).Value==2,"Cache expires at exact TTL");
        Check(cache.Read(pc,"one",10,true,read).Value==3&&cache.Read(pc,"one",10,false,read).Value==3,"Force refresh replaces cached data");
        var other=pc.Copy();other.Domain="other.example";
        Check(cache.Read(other,"one",10,false,read).Value==4,"Separate domains");
        other=pc.Copy();other.DnsName="new.test.example";
        Check(cache.Read(other,"one",10,false,read).Value==5&&cache.Read(pc,"two",10,false,read).Value==6,"Separate DNS and operations");
        cache.Read(pc,"one",10,true,read,v=>false);
        Check(!cache.Read(pc,"one",10,false,read).Reused,"Failed refresh evicts previous result");
        try{cache.Read<int>(pc,"throws",10,false,()=>{throw new IOException();});}catch(IOException){}
        Check(!cache.Read(pc,"throws",10,false,read).Reused,"Exception does not poison cache");
        using(var entered=new ManualResetEventSlim())
        using(var release=new ManualResetEventSlim()){
            int reads=0;
            Func<int> slow=()=>{Interlocked.Increment(ref reads);entered.Set();release.Wait(3000);return 123;};
            var a=Task.Run(()=>cache.Read(pc,"parallel",10,false,slow));
            Check(entered.Wait(3000),"Cache worker started");
            var b=Task.Run(()=>cache.Read(pc,"parallel",10,false,slow));
            release.Set();Task.WaitAll(a,b);
            Check(reads==1&&b.Result.Value==123&&b.Result.Reused,"Concurrent callers reuse one read");
        }
        var shared=SessionCache.Shared;
        shared.Read(pc,"network",10,false,()=>new Station{Online="В сети",Ip="192.0.2.41",Latency=4});
        shared.Read(pc,"ais",30,false,()=>new Station{Version="test-version"});
        DirectoryReader.CachedNetwork(pc,false,CancellationToken.None);
        DirectoryReader.CachedAis(pc,false,true,CancellationToken.None);
        Check(pc.NetworkReused&&pc.AisReused&&pc.Version=="test-version"&&pc.Ip=="192.0.2.41","PC card and scan share network and AIS");
        var report=new PrintReport{PC=pc};
        report.Items.Add(new PrintQueueInfo{PC=pc,Name="Printer"});
        shared.Read(pc,"printers",60,false,()=>report);
        var queues=PrintReport.Queues(pc,false);
        queues.Value.Items[0].Name="changed";
        Check(queues.Reused&&report.Items[0].Name=="Printer"&&!report.Items[0].Cached,"Printer cache uses independent copies");
    }
    [STAThread] static int Main(string[] args){
        try{
            LocalDb.FilePath=Path.GetFullPath("obj/Smoke/"+Guid.NewGuid().ToString("N")+".sqlite3");
            var app=new Application();
            Desktop.Store=Path.ChangeExtension(LocalDb.FilePath,"profile");
            Desktop.ConfigurePaths(Desktop.Store);
            Check(DirectoryScope.Ini("domain","default")=="default","No configuration required");
            Desktop.ConfigurePaths(args.Length==0?@"bin\Release":args[0]);
            var builderUtils=Desktop.Utils;
            var bundled=Path.Combine(builderUtils,@"rct\CmRcViewer.exe");
            if(File.Exists(bundled)){
                Check(Path.GetFullPath(Desktop.ViewerPath())==Path.GetFullPath(bundled),"Configuration Manager viewer path");
                foreach(var file in new[]{"RdpCoreSccm.dll","sviewdll.dll",@"00000419\CmRcViewerRes.dll"})
                    Check(File.Exists(Path.Combine(builderUtils,"rct",file)),"Configuration Manager dependency "+file);
            }
            Check(File.Exists(Path.Combine(Desktop.Home,"path.xml"))&&File.Exists(Path.Combine(Desktop.Config,"optiones.ini")),"Standalone output");
            Desktop.ConfigurePaths(@"Tests\fixtures");
            Desktop.Palette(false);
            var scope=DirectoryScope.Current();
            scope.Domain="office.example";scope.Unit="UFNS61";
            Check(scope.LdapPath=="office.example/OU=UFNS61,DC=office,DC=example"&&scope.Depth==System.DirectoryServices.SearchScope.Subtree,"Region subtree");
            using(var root=new System.DirectoryServices.DirectoryEntry("LDAP://"+scope.LdapPath))
            using(var query=scope.Search(root,DirectoryScope.RowFilter(AdObjects.Users,AccountFilter.All),new[]{"name"}))
                Check(query.SearchScope==System.DirectoryServices.SearchScope.Subtree&&query.SearchRoot.Path=="LDAP://office.example/OU=UFNS61,DC=office,DC=example"&&query.PageSize==500,"LDAP regional users subtree and paging");
            scope.Unit+="/IFNS6152";scope.Direct=true;
            Check(scope.LdapPath=="office.example/OU=IFNS6152,OU=UFNS61,DC=office,DC=example"&&scope.Depth==System.DirectoryServices.SearchScope.OneLevel,"Office direct children");
            scope.Unit+="/Workstations";
            using(var root=new System.DirectoryServices.DirectoryEntry("LDAP://"+scope.LdapPath))
            using(var query=scope.Search(root,"(objectCategory=computer)",new[]{"cn"}))
                Check(query.SearchScope==System.DirectoryServices.SearchScope.OneLevel&&query.SearchRoot.Path=="LDAP://office.example/OU=Workstations,OU=IFNS6152,OU=UFNS61,DC=office,DC=example"&&query.ReferralChasing==System.DirectoryServices.ReferralChasingOption.None,"LDAP direct workstation query stays in OU");
            Check(scope.LdapPath.StartsWith("office.example/OU=Workstations,OU=IFNS6152,OU=UFNS61,")&&scope.Depth==System.DirectoryServices.SearchScope.OneLevel,"Workstations without Disable");
            Check(DirectoryScope.Nodes("IT/CN=Users")=="CN=Users,OU=IT,","nested");
            bool bad=false;try{DirectoryScope.Nodes("a,b");}catch(InvalidDataException){bad=true;}
            Check(bad,"invalid OU");
            string[] names={"ABBYY FineReader 15","Kaspersky Endpoint Security для Windows","КриптоПро CSP","Справки БК","Lotus Notes","IBM Lotus Notes 8.5.3"};
            string[] versions={"15.0","12.6.0.438","5.0","2.5.5","6.5.4","8.5.3"};
            for(int i=0;i<names.Length;i++)Check(Diagnostics.Match(names[i],versions[i])==i,names[i]);
            Check(Diagnostics.Match("IBM Notes","9.0")<0,"Notes 9");
            var samples=Enumerable.Range(1,4).Select(i=>new Station{Domain="office.example",Name="PC-0"+i,Owner="Сотрудник "+i,Location="20"+i,Online="В сети",Os="Windows 11",Phone="1-0"+i,Ip="192.0.2."+i}).ToList();
            var reports=samples.Select(pc=>new PrintReport{PC=pc}).ToList();
            for(int i=0;i<3;i++)reports[i].Items.Add(new PrintQueueInfo{Name=i==2?"Кабинет 203":"HP LaserJet M404",PC=samples[i],Address="192.0.2.45",Driver="HP PCL 6",Port="IP_192.0.2.45"});
            reports[0].Items.Add(new PrintQueueInfo{Name="Kyocera ECOSYS M2040",PC=samples[0],Address="192.0.2.21",Driver="KX",Port="IP_192.0.2.21"});
            reports[3].Error="Нет доступа к WMI";
            var groups=PrinterGroup.Group(reports);
            Check(groups.Count==2&&groups[0].Count==3,"Printer IP");
            var more=new PrintReport();
            foreach(var pc in samples){
                more.Items.Add(new PrintQueueInfo{PC=pc,Name="Laser",Port="USB001"});
                more.Items.Add(new PrintQueueInfo{PC=pc,Name=@"\\server\Laser",Port="Ne01:"});
            }
            more.Items.Add(new PrintQueueInfo{PC=samples[0],Name=@"\\server\Laser",Port="Ne02:"});
            var extra=PrinterGroup.Group(new[]{more});
            Check(extra.Count==5&&extra[0].Count==4,"USB, UNC, duplicate");
            Check(DirectoryScope.RowFilter(AdObjects.Groups,AccountFilter.All)=="(objectCategory=group)","Group filter");
            var both=AdObjects.Users|AdObjects.Groups;
            Check(DirectoryScope.RowFilter(both,AccountFilter.All).StartsWith("(|")&&!DirectoryScope.RowFilter(both,AccountFilter.Disabled).Contains("group"),"Combined directory filter");
            var entries=DirectoryScope.Combine(new List<DirectoryRow>{new DirectoryRow{Name="A",Type="user"},new DirectoryRow{Name="B",Type="group"}},
                new List<Station>{new Station{Name="PC"},new Station{Name="SRV",Os="Windows Server"}},both|AdObjects.Computers);
            Check(entries.Last().TypeLabel=="Сервер"&&entries.Select(x=>x.Type).SequenceEqual(new[]{"user","group","computer","computer"}),"Mixed OU results include servers");
            Check(Diagnostics.Match("Kaspersky Security Center Network Agent","15.1")<0,"network agent is not KES");
            Check(!DirectoryReader.CanReadAis(new Station{Ip=""},ip=>{throw new Exception("DNS failure reached SMB");}),"DNS failure skips SMB");
            TestSessionCache();
            var blocked=new Station{Ip="192.0.2.3",Online="Нет ICMP"};
            Check(DirectoryReader.CanReadAis(blocked,ip=>true)&&!DirectoryReader.CanReadAis(blocked,ip=>false),"ICMP and SMB independent");
            System.Threading.Tasks.Task.Run(async()=>{
                await DirectoryReader.BoundedProbe(blocked,true,System.Threading.CancellationToken.None,
                    pc=>{System.Threading.Thread.Sleep(180);pc.Version="late";},25);
                Check(blocked.Online=="Тайм-аут","Stalled probe deadline");
                var next=new Station();
                await DirectoryReader.BoundedProbe(next,true,System.Threading.CancellationToken.None,pc=>pc.Version="ok");
                await System.Threading.Tasks.Task.Delay(210);
                Check(next.Version=="ok"&&blocked.Version!="late","Other hosts continue, late results discarded");
            }).GetAwaiter().GetResult();
            TestMergedData();
            TestInventory();
            TestBuilder(builderUtils);
            {
            var previousContext=SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            try{Complete(new Shell().TestAvailability());Complete(new Shell().TestDirectoryTree());Complete(new Shell().TestF4());}
            finally{SynchronizationContext.SetSynchronizationContext(previousContext);}
            var testUsers=new Shell();
            testUsers.Identity.Text=@"DEMO\admin";
            testUsers.DomainName.Text="office.example";
            testUsers.UnitName.Text="UFNS61/IFNS6152";
            testUsers.SelectTypes(AdObjects.Users);
            var user=new DirectoryRow{Name="Анна Соколова",Type="user",Domain="office.example",Login="asokolova",Description="Сектор поддержки",State="Активна"};
            var people=new List<DirectoryRow>{user};
            var linkedPC=new Station{Domain=user.Domain,Name="PC-05",Owner="Анна Соколова",Online="В сети",Ip="192.0.2.5",Latency=4};
            DirectoryRow.Link(people,new[]{linkedPC});
            Check(user.PC==linkedPC,"Linked PC");
            testUsers.DemoUsers(people);
            testUsers.ToggleUser();
            Check(FavoriteEntry.Favorites().Single(n=>n.User).Login=="asokolova","User favorite");
            testUsers.ToggleUser();
            Check(testUsers.Records.SelectedItem==user&&testUsers.Records.Items.Count==1,"User selection after star toggle");
            }
            var users=new Shell();
            users.DemoUser();
            Render(users,"Users",1030,630);
            var shell=new Shell();
            shell.SelectTypes(AdObjects.Users);
            Check(shell.Records.Visibility==Visibility.Visible&&shell.SidePanel.Visibility==Visibility.Collapsed,"Users");
            shell.SelectTypes(AdObjects.Computers);shell.Demo(samples);
            shell.Activity.Append(new PingEntry(new Station{Name="WS-0001",Latency=5}));
            shell.Activity.Append(new PingEntry(new Station{Name="WS-0002"}));
            var previousTheme=Desktop.CurrentTheme;
            Desktop.Palette("dark");
            foreach(var modeName in new[]{"light","blue","dark"}){
                Click(shell.Theme);
                Check(Desktop.CurrentTheme==modeName && Desktop.Get("Theme")==modeName,"Saved theme "+modeName);
                Check(shell.Activity.Rows.Items.Count==2,"Journal retained "+modeName);
                var preview=new Shell();
                preview.SelectTypes(AdObjects.Computers);
                preview.Demo(samples);
                foreach(PingEntry row in shell.Activity.Rows.Items)preview.Activity.Append(row);
                Render(preview,"Journal-"+modeName,1260,720);
                preview.Close();
            }
            Desktop.Palette(previousTheme);
            Render(shell,"Directory",1260,720);
            var snapshot=shell.Activity.CreateLog();
            Click(shell.Activity.ClearLog);
            Check(shell.Activity.Rows.Items.Count==0 && snapshot.Journal.Rows.Items.Count==2,"Journal snapshot survives Clear");
            snapshot.Close();
            foreach(bool dark in new[]{false,true}){
                Desktop.Palette(dark);
                var first=new Shell();
                Check(((SolidColorBrush)first.Background).Color.ToString()==(dark?"#FF09090A":"#FFF2F5FA"),"Workspace palette "+dark);
                Check(((SolidColorBrush)first.Refresh.Background).Color.ToString()==(dark?"#FF245FC7":"#FF2464DD"),"Primary palette "+dark);
                Desktop.Palette(!dark);
                Check(((SolidColorBrush)first.Background).Color.ToString()==(dark?"#FFF2F5FA":"#FF09090A"),"Live theme switch "+dark);
                Desktop.Palette(dark);
                first.FirstRun(false);
                Render(first,dark?"WelcomeDark":"WelcomeLight",1580,850);
                var office=new Shell();office.FirstRun(true);
                Render(office,dark?"OfficeDark":"OfficeLight",990,630);
                foreach(string mode in new[]{"Favorites","Monitoring","NoMatch"}){
                    var demo=new Shell();demo.DirectoryStates();
                    if(mode=="NoMatch")demo.Search.Text="WS-9999";
                    else{
                        if(mode=="Favorites")Click(demo.Favorites);else demo.PreviewMonitor();
                        demo.Table.SelectedIndex=0;
                    }
                    Render(demo,mode+(dark?"Dark":"Light"),1380,820);
                }
                foreach(int width in new[]{1580,1380,990}){
                    var screen=new Shell();
                    screen.LargeList(width==990);
                    Check(screen.SidePanel.Visibility==Visibility.Visible&&screen.Export.IsEnabled,"Details and export available");
                    Render(screen,(dark?"Dark":"Light")+width,width,width==990?630:820);
                }
            }
            var edge=new Shell();edge.EdgeCases();
            Render(edge,"LongValues",990,630);
            Desktop.Palette(false);
            var win=new Printers(samples,"6194   /   Workstations");win.Demo(reports);Render(win,"Printers",1080,610);
            Desktop.Palette(true);
            var darkPrinters=new Printers(samples,"6194   /   Workstations");
            darkPrinters.Demo(reports);Render(darkPrinters,"PrintersDark",1080,610);
            var emptyPrinters=new Printers(new List<Station>(),"6194   /   Workstations","EMPTY");
            Render(emptyPrinters,"PrintersEmpty",1400,735);
            foreach(bool dark in new[]{false,true}){
            Desktop.Palette(dark);
            if(!dark){
                var account=new StationCard(samples[0]);
                account.OverviewPage.Visibility=Visibility.Collapsed;
                account.Info.Visibility=Visibility.Visible;account.Account.Tag="active";
                account.ShowDetails(account.Account,"ФИО    Анна Соколова\nЛогин    asokolova\nОтдел    Поддержка\nКабинет    201");
                Render(account,"CardAD",1100,720);
            }
            var card=new StationCard(samples[0]);
            card.SessionUser.Text=@"DEMO\ivanov";card.Uptime.Text="2 дн. 04 ч.";card.Memory.Text="7,2 ГБ";card.Free.Text="96 ГБ";
            card.MemoryHint.Text="Занято 45% из 16 ГБ";card.Volume.Text="C:   всего 256 ГБ";card.RamBar.Value=45;card.UsedBar.Value=38;
            card.Vitals.Visibility=Visibility.Collapsed;card.Checked.Text="Проверено 14:32:05   ·   Реестр компьютера и заданные пути ABBYY";card.CopyDiagnostics.IsEnabled=true;
            card.OverviewPage.Visibility=Visibility.Collapsed;card.ExtraPage.Visibility=Visibility.Visible;card.Additional.Tag="active";
            card.ProductGrid.ItemsSource=names.Select((n,i)=>new ProductStatus{Product=i==1?"KES":i==4?"Lotus Notes 6.5":n,Status=i==4?"Не найдено":"Да",Version=i==4?"—":versions[i],Source="Реестр ПК"}).ToArray();
            card.QueueGrid.ItemsSource=reports[0].Items;
            Render(card,dark?"DiagnosticsDark":"Diagnostics",dark?1120:1000,dark?750:720);
            Check(card.Account.ContentTemplate!=null&&card.Copy.ContentTemplate!=null&&card.Connect.ContentTemplate!=null,"Card action icons");
            }
            Desktop.Palette(true);
            var prefs=new PreferencesWindow();
            Check(prefs.PickComputers.IsChecked==true&&prefs.Browser.DirectOnly.IsChecked==false,"settings rows");prefs.Domain.Text="office.example";
            Render(prefs,"Settings",830,650);
            app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
            var splash=new LaunchScreen();
            Check(splash.Artwork.Source!=null&&splash.Artwork.Source.Width>0,"Embedded startup image");
            ((TranslateTransform)splash.Light.RenderTransform).X=148;
            Render(splash,"LaunchScreen",836,471);
            RenderIcons();
            NetworkTests.CheckCore();
            TestDiscovery();
            Desktop.Palette(true);Render(NetworkTests.Screen(false),"NetworkDark",1380,780);
            Render(NetworkTests.Screen(true),"NetworkComparison",1120,680);
            Desktop.Palette(false);Render(NetworkTests.Screen(false),"NetworkLight",990,630);
            TestTools(true);TestTools(false);
            TestSettings();
            TestLanguages();
            File.Delete(LocalDb.FilePath);
            return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
}
