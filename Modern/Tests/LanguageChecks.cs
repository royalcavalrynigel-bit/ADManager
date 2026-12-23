using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Modern {
public partial class Shell {
    internal void EnglishDemo(){
        DomainName.Text="office.example";Identity.Text=@"DEMO\operator";
        Office.Text="6194";
        rows=Enumerable.Range(1,24).Select(i=>new Station{
            Domain="office.example",Name="WS-"+i.ToString("0000"),Location=(200+i).ToString(),
            Owner=new[]{"Finance","Support","Operations","Sales"}[i%4],Phone="23-"+(30+i),
            Online=i%4==0?"No ICMP":"Online",Ip="192.0.2."+i,Os="Windows 11 Pro",
            Latency=i%4==0?(long?)null:3+i
        }).ToList();
        loaded=true;Filter();
        Smoke.Check(CsvSnapshot()[0].StartsWith("Computer;Status;"),"English CSV header");
        Table.SelectedIndex=0;
        Status.Text="Sample data";
    }
}
internal partial class Smoke {
    static void CheckTree(bool english){
        var prefs=new PreferencesWindow();
        Check(prefs.LanguageChoice.SelectedIndex==(english?1:0)&&prefs.Title==(english?"AD Manager settings":"Настройки AD Manager"),"Language selector and window title");
        prefs.Domain.Text="office.example";
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
        prefs.Legacy.IsChecked=false;
        var root=new TreeViewItem{Header="Office",Tag="Office"};
        prefs.Catalog.Items.Add(root);
        var target=new TreeViewItem{Header="Workstations",Tag="Office/Workstations"};
        target.Items.Add("…");root.Items.Add(target);
        root.Items.Add(new TreeViewItem{Header="Servers",Tag="Office/Servers"});
        root.Items.Add(new TreeViewItem{Header="Users",Tag="Office/Users"});
        prefs.Catalog.Items.Add(new TreeViewItem{Header="Service Accounts",Tag="Service Accounts"});
        root.IsExpanded=true;
        target.IsSelected=true;
        Check(prefs.UseNode.IsEnabled&&prefs.SelectedBranch.Text=="Office/Workstations","Tree selection keeps original AD path");
        prefs.TreeInfo.Text=Ui.T("Доступно веток на уровне: ")+"3";
        Render(prefs,english?"EnglishSettings":"RussianSettings",870,740);
        Check(target.ActualHeight>=30&&target.Template.FindName("Arrow",target)!=null,"Tree row rendered");
        var before=prefs.BranchRows.Children.Count;
        Click(prefs.UseNode);
        Check(prefs.BranchRows.Children.Count==before+1,"Tree adds selected AD branch");
    }
    static void SaveLanguage(int index,bool expectPrompt,bool fail=false,bool canceled=false){
        var picker=new PreferencesWindow{ShowInTaskbar=false,ShowActivated=false,
            WindowStartupLocation=WindowStartupLocation.Manual,Left=-5000,Top=-5000};
        string title=null,body=null,hint=null;
        var store=Desktop.Store;
        string previous=Desktop.Get("Language","ru");
        picker.ContentRendered+=(s,e)=>{
            picker.LanguageChoice.SelectedIndex=index;
            hint=picker.LanguageHint.Text;
            var watch=picker.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
                var prompt=picker.OwnedWindows.OfType<Window>().FirstOrDefault(w=>w.IsVisible);
                if(prompt==null)return;
                try{
                    title=prompt.Title;
                    body=String.Join(" ",PromptText(prompt));
                }finally{prompt.Close();}
            }));
            try{
                if(fail)Desktop.Store=Path.Combine(store,"settings.xml");
                Click(picker.Save);
            }finally{
                Desktop.Store=store;
                watch.Abort();
                if(picker.IsVisible)picker.Close();
            }
        };
        bool saved=picker.ShowDialog()==true;
        Check(saved!=fail&&Desktop.Get("Language","ru")==(fail?previous:index==1?"en":"ru"),
            "Language save outcome "+index+" failure="+fail+" "+picker.Error.Text);
        if(canceled){
            string phrase=Ui.English?"No restart is needed":"Перезапуск не нужен";
            Check(title==(Ui.English?"Interface language":"Язык интерфейса")&&body!=null&&body.Contains(phrase)&&hint.Contains(phrase),
                "Pending language change canceled with visible confirmation "+title+" "+body);
            return;
        }
        Check(expectPrompt?title==(Ui.English?"Restart required":"Требуется перезапуск")&&body!=null&&
            hint.Contains(Ui.English?"restart AD Manager":"перезапустите AD Manager")&&
            body.Contains(Ui.English?"reopen AD Manager":"снова запустите AD Manager"):title==null,
            "Restart prompt "+(Ui.English?"EN":"RU")+" expected="+expectPrompt+" "+title+" "+body);
    }
    static IEnumerable<string> PromptText(DependencyObject root){
        var text=root as TextBlock;
        if(text!=null)yield return text.Text;
        foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach(var value in PromptText(child))yield return value;
    }
    static void TestLanguages(){
        Desktop.Palette(true);
        CheckTree(false);
        var sample=new NetworkDevice{Ip="192.0.2.1",Kind="Ноутбук",Name="Бухгалтерия"};
        var path=NetworkHistory.Save(new[]{sample});
        SaveLanguage(0,false);
        SaveLanguage(1,false,true);
        SaveLanguage(1,true);
        SaveLanguage(1,false);
        SaveLanguage(0,true,canceled:true);
        SaveLanguage(1,true);
        Check(!Ui.English,"Language only applies on next launch");
        Desktop.LoadSettings(Path.Combine(Desktop.Store,"settings.xml"),Path.Combine(Desktop.Store,"directory.local.xml"));
        Ui.Initialize(Desktop.Get("Language"));
        Check(Ui.English&&Ui.T("  Сеть  ")=="  Network  ","English persistence and spacing");
        Check(Ui.DeviceLabel("Сеть")=="Сеть","Custom type labels preserved");
        Check(Ui.T("Рабочий стол")=="Desktop"&&Ui.PathKey("Desktop")=="Рабочий стол"&&Ui.PathKey(@"C:\Документы")==@"C:\Документы","Bilingual quick access path");
        Check(new SupplyEntry{Action="Приход"}.DisplayAction=="Stock in","Existing printer ledger in English");
        var device=NetworkHistory.Load(path).Single();
        Check(device.Kind=="Laptop"&&device.Name=="Бухгалтерия","English snapshot preserves user data");
        var saved=NetworkHistory.Save(new[]{device});
        Check(NetworkHistory.Compare(new[]{device},NetworkHistory.Load(saved)).Single().Change=="","Bilingual snapshots compare");
        var records=NetworkImport.Read(@"Tests\network-example.csv");
        Check(records[0].Kind=="Laptop"&&records[3].Kind=="Printer","English inventory types");
        Check(Diagnostics.Match("КриптоПро CSP","5.0")==2,"Russian software matching in English");
        Desktop.Palette(false);CheckTree(true);
        var shell=new Shell();shell.EnglishDemo();
        Check(shell.MachinesLabel.Text=="Computers"&&System.Windows.Automation.AutomationProperties.GetName(shell.Export)=="Export CSV","English navigation");
        Click(shell.ShowOffline);Check(shell.Table.Items.Count==6,"English offline filter");
        Click(shell.ShowOnline);Check(shell.Table.Items.Count==18,"English online filter");
        Click(shell.ShowAll);shell.Table.SelectedIndex=0;
        Check(shell.OnlineCount.Text.StartsWith("Online"),"English status");
        Render(shell,"EnglishDirectory",990,630);
        Desktop.Palette(true);
        var network=new Shell();Click(network.NetworkTab);
        var view=(NetworkView)network.NetworkHost.Content;
        view.Replace(records,"network-example.csv");
        Check(view.Save.Content.ToString()=="Save snapshot"&&view.Types.Items.Contains("Printer"),"English network tools");
        Render(network,"EnglishNetwork",1380,780);
        var builder=new Shell();Click(builder.Builder);
        Render(builder,"EnglishBuilder",990,690);
        Render(new Printers(new List<Station>(),"Office","LANGUAGE"),"EnglishPrinters",1180,720);
        Render(new StationCard(new Station{Name="PC-001",Domain="office.example",Owner="Support",Ip="192.0.2.3",Online="Online"}),"EnglishCard",1110,730);
        SaveLanguage(0,true);
        SaveLanguage(0,false);
        SaveLanguage(1,true,canceled:true);
        SaveLanguage(0,true);
        Ui.Initialize("ru");
        Check(NetworkHistory.Load(saved).Single().Kind=="Ноутбук","Russian snapshot after language change");
    }
}
}
