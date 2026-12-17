using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Modern {
public partial class PreferencesWindow:Window {
    bool installing;
    static readonly string[] types={"pc","server","user","all"};
    void AddRow(string path,string kind){
        var row=new DockPanel();
        var name=new TextBox{Text=path,ToolTip="Путь ветки AD"};
        var type=new ComboBox{ItemsSource=new[]{"Компьютеры","Серверы","Пользователи","Все объекты"},SelectedIndex=Array.IndexOf(types,kind),Width=162};
        var remove=new Button{Content="×",ToolTip="Удалить ветку",Style=(Style)FindResource("Quiet"),FontSize=17};
        var up=new Button{Content="↑",ToolTip="Переместить выше",Style=(Style)FindResource("Quiet")};
        remove.Click+=(o,e)=>BranchRows.Children.Remove(row);
        up.Click+=(o,e)=>{
            int i=BranchRows.Children.IndexOf(row);
            if(i>0){BranchRows.Children.RemoveAt(i);BranchRows.Children.Insert(i-1,row);}
        };
        foreach(var item in new Control[]{remove,up,type}){
            DockPanel.SetDock(item,Dock.Right);row.Children.Add(item);
        }
        row.Children.Add(name);
        row.Tag=new Func<string>(()=>name.Text.Trim()+"|"+types[type.SelectedIndex]);
        BranchRows.Children.Add(row);
        if(path==""){name.Focus();name.BringIntoView();}
    }
    string BranchText(){
        return String.Join("\n",BranchRows.Children.Cast<DockPanel>().Select(row=>((Func<string>)row.Tag)()));
    }
    public PreferencesWindow(){
        InitializeComponent();
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        var tabs=new[]{DirectoryTab,ConnectionTab,SoftwareTab,FilesTab,ToolsTab};
        var pages=new[]{DirectoryPage,ConnectionPage,SoftwarePage,FilesPage,ToolsPage};
        DirectoryTab.Tag="active";
        foreach(var tab in tabs)tab.Click+=(o,e)=>{
            for(int i=0;i<tabs.Length;i++){
                tabs[i].Tag=tabs[i]==tab?"active":"";
                pages[i].Visibility=tabs[i]==tab?Visibility.Visible:Visibility.Collapsed;
            }
            Scroll.ScrollToHome();
        };
        var scope=DirectoryScope.Current();
        Domain.Text=scope.Domain;Root.Text=scope.Root;Pattern.Text=scope.Pattern;
        foreach(var branch in Branch.Parse(scope.Branches))AddRow(branch.Path,branch.Kind);
        AddBranch.Click+=(o,e)=>AddRow("","all");
        Legacy.IsChecked=scope.Legacy;
        Remote.ItemsSource=new[]{"Configuration Manager","VNC"};
        Remote.SelectedIndex=Desktop.UseVnc?1:0;
        Viewer.Text=Desktop.Viewer();
        PickViewer.Click+=(o,e)=>{
            var dlg=new OpenFileDialog{Filter="VNC Viewer|*.exe"};
            if(dlg.ShowDialog(this)==true)Viewer.Text=dlg.FileName;
        };
        Abbyy.Text=Desktop.Get("AbbyyPaths",Diagnostics.DefaultPaths);
        LocalPath.Text=Desktop.Get("Left",@"C:\");Quick.Text=Desktop.Get("Quick");
        RightPath.ItemsSource=Desktop.Paths();RightPath.Text=Desktop.Get("Right",@"C:\");
        PickLeft.Click+=(o,e)=>{
            using(var dlg=new System.Windows.Forms.FolderBrowserDialog()){
                dlg.SelectedPath=LocalPath.Text;dlg.ShowNewFolderButton=false;
                if(dlg.ShowDialog()==System.Windows.Forms.DialogResult.OK)LocalPath.Text=dlg.SelectedPath;
            }
        };
        Save.Click+=(o,e)=>{
            try{
                var next=new DirectoryScope{Domain=Domain.Text.Trim(),Root=Root.Text.Trim(),Pattern=Pattern.Text.Trim()};
                next.Suffix("0000");
                string branches=BranchText();Branch.Parse(branches);
                Diagnostics.Paths(Abbyy.Text).ToArray();
                var local=BrowserPane.Resolve(LocalPath.Text,null);
                foreach(var p in Quick.Text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))BrowserPane.Resolve(p,null);
                if(!Desktop.Paths().Contains(RightPath.Text))BrowserPane.Resolve(RightPath.Text,null);
                string file=Viewer.Text.Trim();
                if(file!=""&&(!Path.IsPathRooted(file)||!file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(file)))
                    throw new InvalidDataException("Проверьте путь к VNC Viewer.");
                Desktop.Save("Domain",next.Domain);Desktop.Save("RootOU",next.Root);Desktop.Save("OfficeOU",next.Pattern);
                Desktop.Save("Branches",branches);Desktop.Save("UseCodes",Legacy.IsChecked==true?"1":"0");
                Desktop.Save("VncPath",file);Desktop.Save("Remote",Remote.Text);
                Desktop.Save("Left",local);Desktop.Save("Right",RightPath.Text);Desktop.Save("Quick",Quick.Text);
                Desktop.Save("AbbyyPaths",Abbyy.Text);
                DialogResult=true;
            }catch(Exception ex){Error.Text=ex.Message;}
        };
        Machine.Text=Environment.MachineName+"    ·    Windows x64    ·    Сборка "+Rsat.Build;
        string folder=Path.Combine(Desktop.Home,@"data\RSAT");
        string zip=Path.Combine(folder,Rsat.Build+"-x64.zip");
        if(File.Exists(zip))Archive.Text=zip;
        PickZip.Click+=(o,e)=>{
            var dlg=new OpenFileDialog{Filter="Репозиторий FoD|*.zip"};
            if(Directory.Exists(folder))dlg.InitialDirectory=folder;
            if(dlg.ShowDialog(this)==true){Archive.Text=dlg.FileName;CheckInstall();}
        };
        CheckInstall();
        Closing+=(o,e)=>{if(installing)e.Cancel=true;};
        Install.Click+=async(o,e)=>{
            if(MessageBox.Show(this,"Установить средства Active Directory на "+Environment.MachineName+" из архива "+Archive.Text+"?","Локальная установка RSAT",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            installing=true;Save.IsEnabled=Install.IsEnabled=PickZip.IsEnabled=false;
            try{
                string source=Archive.Text;
                InstallStatus.Text="Подготовка локального источника и установка DISM…";
                InstallStatus.Text=await Task.Run(()=>Rsat.Install(source));
            }catch(Exception ex){InstallStatus.Text=ex.Message;}
            finally{installing=false;Save.IsEnabled=PickZip.IsEnabled=true;CheckInstall();}
        };
    }
    void CheckInstall(){
        bool installed=File.Exists(Path.Combine(Environment.SystemDirectory,"dsa.msc"));
        RsatState.Text=installed?"Консоль «Пользователи и компьютеры AD» установлена":"Консоль dsa.msc не найдена";
        Install.IsEnabled=!installed&&File.Exists(Archive.Text);
    }
}
}
