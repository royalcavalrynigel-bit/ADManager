using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Collections.Generic;

namespace Modern {
public partial class PreferencesWindow:Window {
    DirectoryScope profile;
    string[] domains;
    TextBox UnitPath {get{return Browser.UnitPath;}}
    CheckBox DirectOnly {get{return Browser.DirectOnly;}}
    readonly Dictionary<string,DirectoryScope> drafts=new Dictionary<string,DirectoryScope>(StringComparer.OrdinalIgnoreCase);
    DirectoryScope Draft(string domain){
        return new DirectoryScope{Domain=domain,Unit=UnitPath.Text.Trim(),Direct=DirectOnly.IsChecked==true,
            Objects=DirectoryScope.Selection(PickComputers,PickUsers,PickGroups)};
    }
    void SwitchDomain(DirectoryScope current){
        string domain=Domain.Text.Trim();
        if(profile!=null&&String.Equals(profile.Domain,domain,StringComparison.OrdinalIgnoreCase))return;
        if(profile!=null)drafts[profile.Domain]=Draft(profile.Domain);
        if(!drafts.TryGetValue(domain,out profile))
            profile=String.Equals(current.Domain,domain,StringComparison.OrdinalIgnoreCase)?current:DirectoryScope.Profile(domain);
        Browser.ClearTree();
        UnitPath.Text=profile.Unit;
        DirectOnly.IsChecked=profile.Direct;
        PickComputers.IsChecked=profile.Objects.HasFlag(AdObjects.Computers);
        PickUsers.IsChecked=profile.Objects.HasFlag(AdObjects.Users);
        PickGroups.IsChecked=profile.Objects.HasFlag(AdObjects.Groups);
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
            LanguageHint.SetResourceReference(TextBlock.ForegroundProperty,
                LanguageChoice.SelectedIndex!=savedLanguage?"Accent":"Muted");
        };
        Browser.UnitPath.TextChanged+=(o,e)=>Error.Text="";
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
        BrowseDomain.Click+=async(o,e)=>{SwitchDomain(scope);await Browser.Browse(profile.Domain);};
        ResetProfile.Click+=(o,e)=>{
            try{
                if(!Desktop.ConfirmReset(this))return;
                Desktop.ResetSettings();
                DialogResult=true;
            }catch(Exception ex){Error.Text=ex.Message;}
        };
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
                var next=Draft(Domain.Text.Trim());
                if(next.Domain!="")DirectoryScope.DomainDn(next.Domain);
                if(next.Unit!=""&&next.Domain=="")throw new InvalidDataException(Ui.T("Проверьте DNS-имя домена в настройках."));
                DirectoryScope.Nodes(next.Unit);
                if(next.Objects==0)throw new InvalidDataException(Ui.T("Выберите хотя бы один тип объектов."));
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
                var changes=new Dictionary<string,string>{
                    {"PrinterPool",PrinterPool.Text.Trim()},{"CmViewer",viewer},
                    {"Domains",String.Join("|",domains.Concat(new[]{next.Domain}).Distinct(StringComparer.OrdinalIgnoreCase))},
                    {"Domain",next.Domain},{"PhoneUrl",url},
                    {"Left",local},{"Right",Ui.PathKey(RightPath.Text)},{"Quick",Quick.Text},
                    {"Language",language},{"AbbyyPaths",Abbyy.Text}
                };
                Action<string,string> remember=(key,value)=>changes[key]=value;
                next.Remember(remember);
                Desktop.SaveSettings(changes);
                NetworkPrinter.Community=Community.Password;
                if(changed){
                    Dialog.Show(this,Ui.T("Выбранный язык интерфейса будет применён после перезапуска AD Manager."),
                        Ui.T("Требуется перезапуск"),MessageBoxButton.OK,MessageBoxImage.Information);
                }
                DialogResult=true;
            }catch(Exception ex){Error.Text=ex.Message;}
        };
    }
}
}
