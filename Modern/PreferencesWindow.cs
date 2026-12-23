using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Modern {
public partial class PreferencesWindow:Window {
    DirectoryScope profile;
    string[] domains;
    int revision;
    bool reading;
    readonly Dictionary<string,string> drafts=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    void SwitchDomain(DirectoryScope current){
        string domain=Domain.Text.Trim();
        if(profile!=null&&String.Equals(profile.Domain,domain,StringComparison.OrdinalIgnoreCase))return;
        if(profile!=null)drafts[profile.Domain]=BranchText();
        profile=String.Equals(current.Domain,domain,StringComparison.OrdinalIgnoreCase)?current:DirectoryScope.Profile(domain);
        revision++;
        Catalog.Items.Clear();
        TreeInfo.Text=Ui.T("Откройте дерево для выбора ветки.");
        BranchRows.Children.Clear();
        string draft;
        if(drafts.TryGetValue(domain,out draft)){
            foreach(var line in draft.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries)){
                int i=line.LastIndexOf('|');AddRow(line.Substring(0,i),line.Substring(i+1));
            }
        }else foreach(var b in Branch.Parse(profile.Branches))AddRow(b.Path,b.Kind);
        Legacy.Visibility=profile.Root!=""||profile.Pattern!=""?Visibility.Visible:Visibility.Collapsed;
        Legacy.IsChecked=Legacy.Visibility==Visibility.Visible;
    }
    async Task Expand(ItemsControl parent,string path){
        if(reading)return;
        reading=true;
        int id=revision;
        string host=profile.Domain;
        BrowseDomain.IsEnabled=Catalog.IsEnabled=false;
        TreeInfo.Text=Ui.T("Загрузка одного уровня…");
        try{
            var paths=await Task.Run(()=>DirectoryScope.Children(host,path));
            if(id!=revision)return;
            parent.Items.Clear();
            foreach(string item in paths){
                var node=new TreeViewItem{Header=item.Substring(item.LastIndexOf('/')+1),Tag=item,ToolTip=item};
                node.Items.Add("…");
                node.Expanded+=async(o,e)=>{
                    if(e.OriginalSource==node&&node.Items.Count==1&&node.Items[0] is string)await Expand(node,(string)node.Tag);
                };
                parent.Items.Add(node);
            }
            TreeInfo.Text=Ui.T("Доступно веток на уровне: ")+paths.Count;
        }catch(Exception ex){
            if(id==revision){
                TreeInfo.Text=ex.Message;
                var node=parent as TreeViewItem;
                if(node!=null)node.IsExpanded=false;
            }
        }finally{reading=false;BrowseDomain.IsEnabled=Catalog.IsEnabled=true;}
    }
    static readonly string[] types={"pc","server","user"};
    void AddRow(string path,string kind){
        var row=new DockPanel();
        var name=new TextBox{Text=path,ToolTip=Ui.T("Путь ветки AD")};
        var type=new ComboBox{ItemsSource=new[]{Ui.T("Компьютеры"),Ui.T("Серверы"),Ui.T("Пользователи")},SelectedIndex=Array.IndexOf(types,kind),Width=162};
        var remove=new Button{Content="×",ToolTip=Ui.T("Удалить ветку"),Style=(Style)FindResource("Quiet"),FontSize=17};
        var up=new Button{Content="↑",ToolTip=Ui.T("Переместить выше"),Style=(Style)FindResource("Quiet")};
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
    internal void SelectSection(string section){
        var button=section=="printers"?NetworkTab:DirectoryTab;
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(section=="book"){PhoneUrl.Focus();PhoneUrl.BringIntoView();}
    }
    public PreferencesWindow(){
        InitializeComponent();WindowButtons.Frame(this);
        int savedLanguage=Desktop.Get("Language","ru")=="en"?1:0;
        LanguageChoice.SelectedIndex=savedLanguage;
        LanguageChoice.SelectionChanged+=(o,e)=>{
            bool pending=(LanguageChoice.SelectedIndex==1)!=Ui.English;
            LanguageHint.Text=pending?Ui.T("После сохранения перезапустите AD Manager."):
                Ui.T("Сейчас используется этот язык. Перезапуск не нужен.");
            LanguageHint.SetResourceReference(TextBlock.ForegroundProperty,
                LanguageChoice.SelectedIndex!=savedLanguage?"Accent":"Muted");
        };
        if((savedLanguage==1)==Ui.English)LanguageHint.Text=Ui.T("Сейчас используется этот язык. Перезапуск не нужен.");
        Catalog.SelectedItemChanged+=(o,e)=>{
            var item=Catalog.SelectedItem as TreeViewItem;
            SelectedBranch.Text=item==null?"":Convert.ToString(item.Tag);
            UseNode.IsEnabled=item!=null;
        };
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        var tabs=new[]{DirectoryTab,SoftwareTab,FilesTab,NetworkTab};
        var pages=new[]{DirectoryPage,SoftwarePage,FilesPage,NetworkPage};
        PrinterPool.Text=Desktop.Get("PrinterPool");
        Community.Password=NetworkPrinter.Community;
        CmPath.Text=Desktop.Get("CmViewer");
        CmPath.ToolTip=Desktop.ViewerPath();
        BrowseCm.Click+=(o,e)=>{
            var file=new Microsoft.Win32.OpenFileDialog{Filter="Configuration Manager|CmRcViewer.exe"};
            if(file.ShowDialog(this)==true)CmPath.Text=file.FileName;
        };
        DirectoryTab.Tag="active";
        foreach(var tab in tabs)tab.Click+=(o,e)=>{
            for(int i=0;i<tabs.Length;i++){
                tabs[i].Tag=tabs[i]==tab?"active":"";
                pages[i].Visibility=tabs[i]==tab?Visibility.Visible:Visibility.Collapsed;
            }
            Scroll.ScrollToHome();
        };
        var scope=DirectoryScope.Current();
        domains=Desktop.Get("Domains").Split('|').Concat(new[]{scope.Domain,DirectoryScope.Ini("domain"),Environment.GetEnvironmentVariable("USERDNSDOMAIN")})
            .Where(d=>!String.IsNullOrWhiteSpace(d)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        Domain.ItemsSource=domains;
        Domain.Text=scope.Domain;
        SwitchDomain(scope);
        Domain.AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler((o,e)=>Dispatcher.BeginInvoke(new Action(()=>SwitchDomain(scope)))));
        Domain.SelectionChanged+=(o,e)=>Dispatcher.BeginInvoke(new Action(()=>SwitchDomain(scope)));
        BrowseDomain.Click+=async(o,e)=>{SwitchDomain(scope);Catalog.Items.Clear();await Expand(Catalog,"");};
        UseNode.Click+=(o,e)=>{
            var node=Catalog.SelectedItem as TreeViewItem;
            if(node==null){Error.Text=Ui.T("Выберите ветку в дереве.");return;}
            if(Legacy.IsChecked==true){Error.Text=Ui.T("Снимите отметку прежних путей и задайте ветки от домена.");return;}
            string path=(string)node.Tag;
            AddRow(path,path.EndsWith("Users",StringComparison.OrdinalIgnoreCase)?"user":"pc");
            Error.Text="";
        };
        AddBranch.Click+=(o,e)=>AddRow("","pc");
        PhoneUrl.Text=Desktop.Get("PhoneUrl");
        Abbyy.Text=Desktop.Get("AbbyyPaths",Diagnostics.DefaultPaths);
        LocalPath.Text=Desktop.Get("Left",@"C:\");Quick.Text=Desktop.Get("Quick");
        RightPath.ItemsSource=Desktop.Paths();RightPath.Text=Ui.T(Ui.PathKey(Desktop.Get("Right",@"C:\")));
        PickLeft.Click+=(o,e)=>{
            using(var dlg=new System.Windows.Forms.FolderBrowserDialog()){
                dlg.SelectedPath=LocalPath.Text;dlg.ShowNewFolderButton=false;
                if(dlg.ShowDialog()==System.Windows.Forms.DialogResult.OK)LocalPath.Text=dlg.SelectedPath;
            }
        };
        Save.Click+=(o,e)=>{
            try{
                SwitchDomain(scope);
                bool old=Legacy.IsChecked==true;
                var next=new DirectoryScope{Domain=Domain.Text.Trim(),Root=old?profile.Root:"",Pattern=old?profile.Pattern:"",Legacy=old&&profile.Legacy};
                if(next.Domain.Length>0)next.Suffix("0000");
                string branches=BranchText();Branch.Parse(branches);
                Diagnostics.Paths(Abbyy.Text).ToArray();
                var local=BrowserPane.Resolve(LocalPath.Text,null);
                foreach(var p in Quick.Text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))BrowserPane.Resolve(p,null);
                if(!Desktop.Paths().Contains(RightPath.Text))BrowserPane.Resolve(RightPath.Text,null);
                string url=PhoneUrl.Text.Trim();
                if(url!=""&&!Desktop.ValidUrl(url))throw new InvalidDataException(Ui.T("Укажите корректную ссылку HTTP или HTTPS."));
                NetworkPrinter.Pool(PrinterPool.Text);
                var viewer=CmPath.Text.Trim().Trim('"');
                if(viewer!=""&&(!Path.IsPathRooted(viewer)||!String.Equals(Path.GetFileName(viewer),"CmRcViewer.exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(viewer)))
                    throw new InvalidDataException(Ui.T("Укажите существующий CmRcViewer.exe или очистите путь."));
                if(System.Text.Encoding.UTF8.GetByteCount(Community.Password)>64)throw new InvalidDataException(Ui.T("Community: до 64 байт."));
                string language=LanguageChoice.SelectedIndex==1?"en":"ru";
                bool changed=LanguageChoice.SelectedIndex!=savedLanguage;
                bool restart=(language=="en")!=Ui.English;
                var changes=new Dictionary<string,string>{
                    {"PrinterPool",PrinterPool.Text.Trim()},{"CmViewer",viewer},
                    {"Domains",String.Join("|",domains.Concat(new[]{next.Domain}).Distinct(StringComparer.OrdinalIgnoreCase))},
                    {"Domain",next.Domain},{"Branches",branches},{"PhoneUrl",url},
                    {"Left",local},{"Right",Ui.PathKey(RightPath.Text)},{"Quick",Quick.Text},
                    {"Language",language},{"AbbyyPaths",Abbyy.Text}
                };
                Action<string,string> remember=(key,value)=>changes[key]=value;
                if(!String.Equals(scope.Domain,next.Domain,StringComparison.OrdinalIgnoreCase))scope.Remember(remember);
                next.Branches=branches;
                next.Remember(remember);
                Desktop.SaveSettings(changes);
                NetworkPrinter.Community=Community.Password;
                if(changed){
                    string message=restart
                        ?Ui.T("Язык интерфейса сохранён. Чтобы изменения вступили в силу, закройте и снова запустите AD Manager.")
                        :Ui.T("Смена языка отменена. Сохранён текущий язык интерфейса. Перезапуск не нужен.");
                    Dialog.Show(this,message,restart?Ui.T("Требуется перезапуск"):Ui.T("Язык интерфейса"),
                        MessageBoxButton.OK,MessageBoxImage.Information);
                }
                DialogResult=true;
            }catch(Exception ex){Error.Text=ex.Message;}
        };
    }
}
}
