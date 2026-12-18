using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Modern {
public partial class Printers {
    internal void Demo(List<PrintReport> samples){
        foreach(var s in samples)Accept(s);RefreshList();
        Progress.Value=reports.Count;
        Status.Text="Опрошено 4 из 4";
        Search.Text="PC-03";
        Smoke.Check(List.Items.Count==1&&DetailsGrid.Items.Count==3,"Поиск по ПК");
        Search.Clear();
    }
}
public partial class Shell {
    internal void EdgeCases(){
        Identity.Text=@"DEMO\operator";
        DomainName.Text="north.administration.department.long.example";
        Office.Text="Центральное подразделение Управления автоматизации";
        Kind.ItemsSource=Branch.Parse("Организация/Центральный офис/Рабочие станции|pc");
        Kind.SelectedIndex=0;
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
        Office.Text="6194";
        rows=Enumerable.Range(1,200).Select(i=>new Station{
            Domain="office.example", Name=(i%9==0?"NB-":"WS-")+i.ToString("0000"),
            Owner=new[]{"Архив","Отдел кадров","Бухгалтерия","Регистрация документов","Канцелярия","Техническая поддержка","Переговорная","Рабочее место специалиста"}[i%8],
            Online=i%7==0?"Ошибка DNS":i%5==0?"Нет ICMP":"В сети",
            Ip=i%7==0?"":"192.0.2."+i,Location=(200+i%40).ToString(),
            Os=i%6==0?"Windows 10 Pro":"Windows 11 Pro",Phone="21-"+(10+i%89),
            Latency=i%7==0||i%5==0?(long?)null:3+i%12
        }).ToList();
        loaded=true;Filter();
        var entry=PCNote.From(rows[1]);
        entry.Save(true);
        Mode(false,true);
        Search.Text=entry.Computer;
        Smoke.Check(Records.Items.Count==1&&CsvSnapshot().Count==2,"Favorite CSV snapshot");
        rows[1].Domain="different.example";Filter();
        Smoke.Check(((DirectoryRow)Records.Items[0]).PC!=rows[1],"Favorite domain isolation");
        rows[1].Domain=entry.Domain;
        Search.Text="no-match";
        Smoke.Check(EmptyTitle.Text=="Нет совпадений","Favorite search miss");
        PCNote.All().Single(n=>n.Key==entry.Key).Delete();
        Search.Clear();Mode(false,false);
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
        if(filtered)Search.Text="Бухгалтерия";
        Table.SelectedIndex=filtered?0:1;
        Status.Text="Демонстрационные данные";
    }
    internal void ToggleUser(){
        var menu=QuickMenu(Active);
        Smoke.Check(((MenuItem)menu.Items[0]).IsEnabled,"User network action");
        ((MenuItem)((MenuItem)menu.Items[2]).Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }
    internal void DemoUsers(List<DirectoryRow> people){
        records=people;loaded=true;Filter();Records.SelectedIndex=0;
    }
    internal void TestSwitch(){
        var network=new List<Station>();var aisReads=new List<Station>();
        scan=new System.Threading.CancellationTokenSource();
        aisRequested=false;
        var active=scan;
        Poll(scan.Token,(station,ais,token,onlyAis)=>{
            if(!onlyAis)network.Add(station);
            if(ais)aisReads.Add(station);
            if(network.Count==1&&!onlyAis){
                Monitor.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Machines.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Monitor.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            return System.Threading.Tasks.Task.FromResult(true);
        }).GetAwaiter().GetResult();
        Smoke.Check(active==scan&&monitor&&network.SequenceEqual(rows)&&aisReads.Count==rows.Count&&aisReads.Distinct().Count()==rows.Count,"Single scan on repeated AIS switch");
        scan.Dispose();scan=null;Mode(false,false);
    }
    internal void Demo(List<Station> samples){
        Identity.Text=@"DEMO\admin";DomainName.Text="office.example";
        Office.Text="6194";
        rows=samples;loaded=true;
        PrintersButton.IsEnabled=true;
        Search.Text="НеАдЕкВаТнАя";
        Smoke.Check(Table.Items.Count==1,"Поиск по заметке в главной таблице");
        Search.Clear();Filter();Table.SelectedIndex=0;
        TestSwitch();
        var menu=QuickMenu(PCNote.From(samples[1]));
        var rating=(MenuItem)menu.Items[3];
        ((MenuItem)rating.Items[4]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Smoke.Check(samples[1].Rating==5&&Selected==samples[0]&&Ratings.Load()[samples[1].NoteKey]==5,"Rating menu targets clicked row");
        ((MenuItem)rating.Items[6]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Smoke.Check(samples[1].Rating==null&&Ratings.Load().Count==0,"Reset rating");
        Rate(samples[0],4);
        Rate(samples[1],5);
        Rate(samples[2],1);
        Smoke.Check(Table.Columns.Last().SortMemberPath=="Rating","Numeric rating column");
        Status.Text="Демонстрационные данные";
    }
}
internal class Smoke {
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
        panel.SetValue(TextBlock.FontFamilyProperty,new FontFamily("Segoe UI"));
        panel.Measure(new Size(width,height));panel.Arrange(new Rect(0,0,width,height));panel.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
        panel.UpdateLayout();
        var shell=win as Shell;
        if(shell!=null){
            double center=shell.SearchFrame.TranslatePoint(new Point(shell.SearchFrame.ActualWidth/2,0),panel).X;
            Check(Math.Abs(center-width/2.0)<=2,"Centered search "+width);
            if(shell.Table.Visibility==Visibility.Visible){
                Check(shell.Table.Columns[1].ActualWidth>=125&&shell.Table.Columns[4].ActualWidth>=137,"Readable status and IP");
                Check(shell.Table.Columns[0].ActualWidth<=310,"Frozen column leaves space");
            }
            Check(shell.Office.ActualWidth<=144&&shell.Kind.ActualWidth<=212&&shell.Refresh.ActualWidth>=120,"Scope controls");
        }
        var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(panel);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=File.Create("obj/Smoke/"+name+".png"))png.Save(stream);
        Console.WriteLine("OK "+name);
    }
    static void ZipTest(){
        var folder=Directory.CreateDirectory("obj/Smoke/"+Guid.NewGuid().ToString("N"));
        var archive=Path.Combine(folder.FullName,"invalid.zip");
        using(var zip=ZipFile.Open(archive,ZipArchiveMode.Create))zip.CreateEntry("../bad.cab");
        bool rejected=false;
        try{Rsat.Extract(archive,Path.Combine(folder.FullName,"test"));}catch(InvalidDataException){rejected=true;}
        Check(rejected&&!File.Exists(Path.Combine(folder.FullName,"bad.cab")),"ZIP path");
        string valid=Path.Combine(folder.FullName,"test.zip");
        using(var zip=ZipFile.Open(valid,ZipArchiveMode.Create))zip.CreateEntry("FoD/Microsoft-Windows-ActiveDirectory-DS-LDS-Tools-FoD-Package~demo.cab");
        Check(Rsat.Extract(valid,folder.FullName)==Path.Combine(folder.FullName,"FoD"),"FoD source");
        folder.Delete(true);
    }
    static void TestInventory(){
        var list=Enumerable.Range(1,7).Select(i=>new Station{Name="61001-W0010040"+i,Owner="Сотрудник "+i,
            Domain="office.example",Location=i==7?"61001, 204":i%2==0?"61001,203":"61001, 203"}).ToList();
        var reports=list.Select(pc=>new PrintReport{PC=pc}).ToList();
        foreach(var report in reports){
            report.Items.Add(new PrintQueueInfo{PC=report.PC,Name="HP LaserJet M404",Driver="HP PCL 6",Address="192.0.2.45",Seen="2026-12-17 09:40:01"});
        }
        reports[6].Items.Add(new PrintQueueInfo{PC=list[6],Name="Запасная очередь",Address="192.0.2.45",Seen="2026-12-17 09:40:01"});
        var group=PrinterGroup.Group(reports).Single();
        Check(group.Count==7&&group.Room=="203"&&group.Estimate=="6 из 7","Cabinet majority, duplicate");
        Check(PrinterGroup.Group(new[]{reports[0],reports[6]}).Single().Room=="—","Tie");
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
        book.Store(new[]{new PrintReport{PC=list[0]}});
        Check(book.Load(list).Count==6,"Empty successful response removes old links");
        var empty=new PrinterBook("EMPTY");
        bool refused=false;
        try{empty.Record(info,false,1,"");}catch(InvalidOperationException){refused=true;}
        Check(refused&&empty.Balance(info.Toner)==0,"Stock cannot go below zero");
        using(var db=new LocalDb()){
            db.Query("INSERT INTO notes VALUES('a','office.example','Old','Первая','2020')");
            db.Query("INSERT INTO notes VALUES('b','OFFICE.EXAMPLE','OLD','Вторая','2021')");
        }
        PCNote.Migrate("",@"old,Test,TEST,office.example\TEST,other.example\Test,Later");
        Smoke.Check(!PCNote.All().Any(n=>n.Computer=="Later"),"Defer stars without domain");
        PCNote.Migrate("office.example",@"Later,old,Test,TEST,office.example\TEST,other.example\Test");
        var migrated=PCNote.All();
        Check(migrated.Count==4&&migrated.Any(n=>n.Domain=="office.example"&&n.Computer=="Later")&&migrated.Any(n=>n.Domain=="other.example"&&n.Computer=="Test")&&migrated.Any(n=>n.Text.Contains("Первая")&&n.Text.Contains("Вторая")),"Preserve multiple notes and deduplicate stars");
        foreach(var n in migrated)n.Delete();
        PCNote.Migrate("office.example","old,Test");
        Check(PCNote.All().Count==0,"No resurrection");
        var note=new PCNote{Computer="PC-01",Domain="office.example",Text="Неадекватная реакция очереди • O'Brien"};
        note.Save();
        var found=PCNote.All().Single();
        Check(found.Matches("неадекватная")&&found.Text==note.Text,"Note Unicode search");
        found.Text+=". Проверить драйвер.";found.Save();
        Check(PCNote.All().Count==1,"Update note");
        new PCNote{Computer="PC-03",Domain="office.example",Text="Заменили картридж в кабинете 203."}.Save();
        var other=new PCNote{User=true,Domain="office.example",Login="pc-03",Person="Иван",Computer="PC-03"};
        other.Save(true);other.Save(true);
        Check(PCNote.All().Count==3,"User separate from machine");
        var favorites=new Shell();
        favorites.Favorites.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        favorites.Search.Text="НЕАДЕКВАТНАЯ";
        Check(favorites.Records.Items.Count==1,"Offline search");
        favorites.Search.Clear();
        favorites.Records.SelectedItem=favorites.Records.Items.Cast<DirectoryRow>().First(r=>r.Name=="PC-03");
        favorites.DomainName.Text="office.example";favorites.Identity.Text=@"DEMO\admin";
        Render(favorites,"Notes",1220,670);
        other.Delete();
        PCNote.All().First(n=>n.Computer=="PC-03").Delete();
        Check(PCNote.All().Count==1,"Delete note");
    }
    [STAThread] static int Main(string[] args){
        try{
            LocalDb.FilePath=Path.GetFullPath("obj/Smoke/"+Guid.NewGuid().ToString("N")+".sqlite3");
            var app=new Application();
            Desktop.Store=Path.ChangeExtension(LocalDb.FilePath,"profile");
            Desktop.ConfigurePaths(Desktop.Store);
            Check(DirectoryScope.Ini("domain","default")=="default","No configuration required");
            Desktop.ConfigurePaths(args.Length==0?@"bin\Release":args[0]);
            Check(File.Exists(Path.Combine(Desktop.Home,"path.xml"))&&File.Exists(Path.Combine(Desktop.Config,"optiones.ini")),"Standalone output");
            Desktop.ConfigurePaths(@"Tests\fixtures");
            Desktop.Palette(false);
            var scope=DirectoryScope.Current();
            Check(scope.Suffix("6194").StartsWith("OU=IFNS6194,OU=UFNS61,"),"6194");
            Check(scope.Suffix("6100").StartsWith("OU=CU,OU=UFNS61,"),"6100 exception");
            Check(scope.Suffix("2222").StartsWith("OU=IFNS2222,OU=UFNS61,"),"2222");
            scope.Domain="office.example";scope.Root="";scope.Pattern="{код}";
            Check(scope.Suffix("6194")=="OU=6194,DC=office,DC=example","other domain");
            Check(DirectoryScope.Nodes("IT/CN=Users")=="CN=Users,OU=IT,","nested");
            bool bad=false;try{scope.Suffix("a,b");}catch(InvalidDataException){bad=true;}
            Check(bad,"invalid OU");
            string[] names={"ABBYY FineReader 15","Kaspersky Endpoint Security для Windows","КриптоПро CSP","Справки БК","Lotus Notes","IBM Lotus Notes 8.5.3"};
            string[] versions={"15.0","12.6.0.438","5.0","2.5.5","6.5.4","8.5.3"};
            for(int i=0;i<names.Length;i++)Check(Diagnostics.Match(names[i],versions[i])==i,names[i]);
            Check(Diagnostics.Match("IBM Notes","9.0")<0,"Notes 9");
            ZipTest();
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
            scope.Pattern="";
            Check(scope.Suffix("")=="DC=office,DC=example","no subdivision");
            Check(Branch.Parse("Workstations|pc\nOther|all\nCN=Users|user")[2].Kind=="user","branch types");
            Check(Diagnostics.Match("Kaspersky Security Center Network Agent","15.1")<0,"network agent is not KES");
            TestInventory();
            var users=new Shell();
            users.Identity.Text=@"DEMO\admin";
            users.DomainName.Text="office.example";
            users.Office.Text="6194";
            users.Kind.SelectedIndex=2;
            var user=new DirectoryRow{Name="Анна Соколова",Type="user",Domain="office.example",Login="asokolova",Description="Сектор поддержки",State="Активна"};
            var people=new List<DirectoryRow>{user};
            var linkedPC=new Station{Domain=user.Domain,Name="PC-05",Owner="Анна Соколова",Online="В сети",Ip="192.0.2.5",Latency=4};
            DirectoryRow.Link(people,new[]{linkedPC});
            Check(user.PC==linkedPC,"Linked PC");
            users.DemoUsers(people);
            users.ToggleUser();
            Check(PCNote.All().Single(n=>n.User).Text=="","Star without note");
            users.ToggleUser();
            Check(users.Records.SelectedItem==user&&users.Records.Items.Count==1,"User selection after star toggle");
            users.Counts.Text="Показано 1 из 1";users.Empty.Visibility=Visibility.Collapsed;users.Status.Text="Демонстрационные данные";
            Render(users,"Users",1030,630);
            DirectoryRow.Link(people,new[]{linkedPC,new Station{Domain=user.Domain,Name="PC-06",Owner=linkedPC.Owner}});
            Check(user.PC==null,"Ambiguous PC");
            var shell=new Shell();
            shell.Kind.SelectedIndex=2;
            Check(shell.Records.Visibility==Visibility.Visible&&shell.SidePanel.Visibility==Visibility.Collapsed&&shell.NotesButton.IsEnabled,"Users");
            shell.Kind.SelectedIndex=0;shell.Demo(samples);
            Render(shell,"Directory",1260,720);
            foreach(bool dark in new[]{false,true}){
                Desktop.Palette(dark);
                foreach(int width in new[]{1380,990}){
                    var screen=new Shell();
                    screen.LargeList(width==990);
                    Render(screen,(dark?"Dark":"Light")+width,width,width==990?630:820);
                }
            }
            var edge=new Shell();edge.EdgeCases();
            Render(edge,"LongValues",990,630);
            Desktop.Palette(false);
            var win=new Printers(samples,"6194   /   Workstations");win.Demo(reports);Render(win,"Printers",1080,610);
            var card=new StationCard(samples[0]);
            card.SessionUser.Text=@"DEMO\ivanov";card.Uptime.Text="2 дн. 04 ч.";card.Memory.Text="7,2 ГБ";card.Free.Text="96 ГБ";
            card.MemoryHint.Text="Занято 45% из 16 ГБ";card.Volume.Text="C:   всего 256 ГБ";card.RamBar.Value=45;card.UsedBar.Value=38;
            card.Vitals.Visibility=Visibility.Collapsed;card.Checked.Text="Проверено 14:32:05   ·   Реестр компьютера и заданные пути ABBYY";card.CopyDiagnostics.IsEnabled=true;
            card.OverviewPage.Visibility=Visibility.Collapsed;card.ExtraPage.Visibility=Visibility.Visible;card.Additional.Tag="active";
            card.ProductGrid.ItemsSource=names.Select((n,i)=>new ProductStatus{Product=i==1?"KES":i==4?"Lotus Notes 6.5":n,Status=i==4?"Не найдено":"Да",Version=i==4?"—":versions[i],Source="Реестр ПК"}).ToArray();
            card.QueueGrid.ItemsSource=reports[0].Items;
            Render(card,"Diagnostics",1000,720);
            Desktop.Palette(true);
            var prefs=new PreferencesWindow();
            Check(prefs.BranchRows.Children.Count==3,"settings rows");prefs.Domain.Text="office.example";
            Render(prefs,"Settings",830,650);
            File.Delete(LocalDb.FilePath);
            return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
}
