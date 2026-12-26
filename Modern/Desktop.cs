using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Text.RegularExpressions;

namespace Modern {
internal static class Desktop {
    internal static string Home=AppDomain.CurrentDomain.BaseDirectory;
    internal static string Config, Utils;
    internal static string Store=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ADManager.Modern");
    static XElement defaults=new XElement("settings");
    static XElement settings=new XElement("settings");
    internal static string Get(string key,string fallback="") { return (string)settings.Element(key)??(string)defaults.Element(key)??fallback; }
    internal static void Save(string key,string value) {
        try { SaveSettings(new Dictionary<string,string>{{key,value}}); }
        catch(Exception ex) { Dialog.Show(ex.Message,Ui.T("Не удалось сохранить настройки")); }
    }
    // Publish the in-memory settings only after the entire file has been committed.
    internal static void SaveSettings(IDictionary<string,string> changes){
        var next=new XElement(settings);
        foreach(var pair in changes)next.SetElementValue(pair.Key,pair.Value);
        WriteSettings(next,Path.Combine(Store,"settings.xml"));
        settings=next;
    }
    internal static bool ProfileReset {get;private set;}
    internal static bool ConfirmReset(Window owner){
        string account=System.Security.Principal.WindowsIdentity.GetCurrent().Name;
        return Dialog.Show(owner,String.Format(Ui.T("Сбросить настройки AD Manager для {0}? Избранное, журналы и базы сохранятся. Для применения всех изменений перезапустите программу."),account),
            Ui.T("Сбросить настройки"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    }
    internal static void ResetSettings(){
        string file=Path.Combine(Store,"settings.xml");
        if(File.Exists(file))File.Copy(file,file+"."+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff")+".bak");
        var clean=new XElement("settings");
        WriteSettings(clean,file);
        settings=clean;
        NetworkPrinter.Community="";
        ProfileReset=true;
    }
    static void WriteSettings(XElement data,string file){
        file=Path.GetFullPath(file);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                data.Save(output);
                output.Flush(true);
            }
            if(File.Exists(file))File.Replace(temp,file,null);
            else File.Move(temp,file);
        }finally{
            try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    internal static void LoadSettings(string file,string local){
        ProfileReset=false;
        settings=File.Exists(file)?XElement.Load(file):new XElement("settings");
        defaults=File.Exists(local)?XElement.Load(local):new XElement("settings");
        var retired=settings.Elements().Where(x=>x.Name=="Remote"||x.Name=="VncPath").ToArray();
        if(retired.Length>0){
            foreach(var element in retired)element.Remove();
            WriteSettings(settings,file);
        }
    }
    static readonly object fileLock=new object();
    internal static void WriteLog(string action) {
        lock(fileLock) {
            Directory.CreateDirectory(Store);
            File.AppendAllText(Path.Combine(Store,"actions.log"),DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"    "+action.Replace("\r"," ").Replace("\n"," ")+"\r\n");
        }
    }
    internal static void Log(string action) {
        try { WriteLog(action); } catch(Exception ex) { Dialog.Show(ex.Message,Ui.T("Журнал недоступен")); }
    }
    internal static void Journal(bool builds=false,bool archive=false,bool ping=false) {
        var history=WindowFor(ping?Ui.T("Журнал пинга"):archive?Ui.T("Архив действий"):Ui.T("Журнал действий"),790,510);
        string path=Path.Combine(Store,ping?"ping.log":"actions.log");
        lock(fileLock) history.Content=new TextBox{IsReadOnly=true,Text=File.Exists(path)?String.Join("\n",File.ReadLines(path).Where(line=>!builds||line.Contains("FixBuilder •")).Reverse().Skip(archive?500:0).Take(archive?Int32.MaxValue:500)):Ui.T("Пока нет записей"),TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        history.Show();
    }
    internal static void PingLog(Station pc){
        try{
            lock(fileLock){
                Directory.CreateDirectory(Store);
                File.AppendAllText(Path.Combine(Store,"ping.log"),DateTime.Now.ToString("s")+"   "+pc.Target+"   "+pc.Ip+"   "+pc.Online+(pc.Latency.HasValue?"   "+pc.Latency+Ui.T(" мс"):"")+Environment.NewLine);
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal static void ConfigurePaths(string directory) {
        Home=Path.GetFullPath(directory);
        Config=Path.Combine(Home,@"data\config");
        Utils=Path.Combine(Home,@"data\utils");
        string file=Path.Combine(Home,"path.xml");
        if(!File.Exists(file))return;
        foreach(var item in XDocument.Load(file).Descendants("ADM_config")){
            string key=(string)item.Attribute("id"), value=(string)item.Attribute("value");
            if(String.IsNullOrWhiteSpace(value))continue;
            if(key=="config")Config=Path.GetFullPath(Path.Combine(Home,value));
            if(key=="utils")Utils=Path.GetFullPath(Path.Combine(Home,value));
        }
    }
    internal static bool HasClassic {get{return File.Exists(Path.Combine(Home,"AD_manager.exe"));}}
    [STAThread] static void Main(string[] args) {
        var app=new Application();
        app.DispatcherUnhandledException+=(o,e)=>{ Dialog.Show(e.Exception.Message,"AD Manager"); e.Handled=true; };
        try {
            var file=Path.Combine(Store,"settings.xml");
            if(args.Length>0&&String.Equals(args[0].TrimStart('-','/'),"reset",StringComparison.OrdinalIgnoreCase)){
                if(!ConfirmReset(null))return;
                ResetSettings();
            }
            LoadSettings(file,Path.Combine(Home,"directory.local.xml"));
            Ui.Initialize(Get("Language","ru"));
            ConfigurePaths(Home);
            Palette(Get("Theme","dark"));
            string mode=args.Length==0?"":args[0].TrimStart('-').ToLowerInvariant();
            if(mode=="ip"||mode=="init") { Legacy(mode); return; }
            if(mode=="fix")app.Run(new BuilderWindow());
            else {
                app.ShutdownMode=ShutdownMode.OnMainWindowClose;
                app.Run(new LaunchScreen());
            }
        } catch(Exception e) { Dialog.Show(e.Message,Ui.T("Ошибка запуска AD Manager")); }
    }
    static SolidColorBrush Brush(string hex) {return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+hex));}
    internal static bool Dark {get;private set;}
    internal static string CurrentTheme {get;private set;}
    internal static void Palette(bool dark) { Palette(dark?"dark":"light"); }
    internal static void Palette(string theme) {
        bool blue=theme=="blue";
        bool dark=theme!="light";
        CurrentTheme=blue?"blue":dark?"dark":"light";
        Dark=dark;
        var r=Application.Current.Resources;
        r["Canvas"]=Brush(blue?"0C111C":dark?"0D0D0E":"F3F6FA");
        r["Card"]=Brush(blue?"141D2C":dark?"19191B":"FFFFFF");
        r["Stripe"]=Brush(blue?"1B273B":dark?"232326":"F1F4F9");
        r["Line"]=Brush(blue?"2A384D":dark?"313134":"DFE5EE");
        r["Ink"]=Brush(blue?"EEF3FF":dark?"F2F2F3":"14233B");
        r["Muted"]=Brush(blue?"A5B6CE":dark?"B6B6BC":"566780");
        r["Accent"]=Brush(blue?"86B9FF":dark?"91C6FF":"2258C6");
        r["Selected"]=Brush(blue?"1D395F":dark?"223346":"EAF2FF");
        r["Good"]=Brush(blue?"66E1BC":dark?"70DFB2":"007B5A");
        r["GoodBg"]=Brush(blue?"133F3B":dark?"16362C":"E1F7F0");
        r["Danger"]=Brush(blue?"FFA198":dark?"FF969B":"B53229");
        r["DangerBg"]=Brush(blue?"492931":dark?"3A2025":"FFF0EC");
        r["PrimaryAction"]=Brush(dark?"245FC7":"2464DD");
        r["CheckMarkFill"]=Brush(dark?"285DAF":"245ACB");
        r["JournalBase"]=Brush(blue?"101B2C":dark?"101011":"FFFFFF");
        r["JournalEdge"]=Brush(blue?"2A3A51":dark?"303033":"D9E1EC");
        r["JournalDivider"]=Brush(blue?"2C3B50":dark?"303033":"DFE5EE");
        r["JournalThumb"]=Brush(blue?"546D8B":dark?"525257":"899DBD");
        r["JournalHover"]=Brush(blue?"1B2C44":dark?"232326":"F1F4F9");
        r["JournalSelection"]=Brush(blue?"244364":dark?"223346":"E0EDFF");
        r["InputEdge"]=Brush(blue?"3C506C":dark?"414145":"899DBD");
        r["DeskRule"]=Brush(blue?"202D41":dark?"27272A":"E7EDF5");
        r["DeskBase"]=Brush(blue?"0A101B":dark?"09090A":"F2F5FA");
        r["DeskPanel"]=Brush(blue?"121B2B":dark?"161618":"FFFFFF");
        r["DeskField"]=Brush(blue?"0D1523":dark?"101012":"F8FAFE");
        r["WindowOutline"]=Brush(blue?"465B76":dark?"52565F":"B4C1D1");
        r["DeskEdge"]=Brush(blue?"263449":dark?"303033":"D9E1EC");
        r["DeskHeader"]=Brush(blue?"1B283B":dark?"222225":"EDF2F9");
        r["DeskSignal"]=Brush(blue?"55DFD0":dark?"61D8C0":"006C77");
        r["DeskActive"]=Brush(blue?"1B3456":dark?"1D3147":"E5EFFF");
        r["DeskFocus"]=Brush(blue?"529DFD":dark?"69AEFF":"3069D6");
        r["DeskKey"]=Brush(blue?"253C59":dark?"344A63":"DBE8FB");
        if(r.MergedDictionaries.Count==0)
            r.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/ADManager.Modern;component/Styles.xaml",UriKind.Relative)});
        r["ThemeGlyph"]=r[blue?"Glyph.Moon":dark?"Glyph.FullMoon":"Glyph.Sun"];
    }
    internal static Window WindowFor(string title,int width,int height) {
        var w=new Window{Title=title,Width=Math.Min(width,SystemParameters.WorkArea.Width),Height=Math.Min(height,SystemParameters.WorkArea.Height),FontSize=14,WindowStartupLocation=WindowStartupLocation.CenterScreen};
        w.SetResourceReference(Control.ForegroundProperty,"Ink");
        w.SetResourceReference(Control.BackgroundProperty,"Canvas");
        w.SourceInitialized+=(o,e)=>WindowButtons.Frame(w);
        return w;
    }
    internal static Button ActionButton(string caption,Action click) {
        var button=new Button{Content=caption,MinHeight=34};
        button.Click+=(o,e)=>{try { click(); }catch(Exception ex){Dialog.Show(ex.Message,caption);} };
        return button;
    }
    static void Start(string file,string args,string action) {
        if(!File.Exists(file)) throw new FileNotFoundException(Ui.T("Не найден файл ")+file);
        using(Process.Start(new ProcessStartInfo(file,args){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(file)})) {}
        Log(action);
    }
    internal static void Legacy(string mode) {
        if(!HasClassic){Dialog.Show(Ui.T("Этот режим требует отдельной установки AD_manager.exe рядом с программой."),"AD Manager");return;}
        Start(Path.Combine(Home,"AD_manager.exe"),mode,Ui.T("Классический AD Manager ")+mode); }
    internal static event Action SettingsChanged;
    internal static string ViewerPath(){
        var paths=new List<string>{Get("CmViewer"),Path.Combine(Utils??Home,@"rct\CmRcViewer.exe"),
            Path.Combine(Home,@"data\utils\rct\CmRcViewer.exe")};
        var console=Environment.GetEnvironmentVariable("SMS_ADMIN_UI_PATH");
        if(!String.IsNullOrWhiteSpace(console)){
            paths.Add(Path.Combine(console,"CmRcViewer.exe"));
            paths.Add(Path.Combine(console,@"..\i386\CmRcViewer.exe"));
        }
        foreach(var root in new[]{Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.ProgramFiles})
            foreach(var folder in new[]{"Microsoft Configuration Manager","Microsoft Endpoint Manager"})
                foreach(var sub in new[]{@"i386\",@"x64\",""})
                    paths.Add(Path.Combine(Environment.GetFolderPath(root),folder,@"AdminConsole\bin",sub+"CmRcViewer.exe"));
        return paths.FirstOrDefault(x=>File.Exists(x)&&String.Equals(Path.GetFileName(x),"CmRcViewer.exe",StringComparison.OrdinalIgnoreCase))??"";
    }
    internal static void Connect(Station s){
        if(s==null)return;
        try{
            string name=DirectoryReader.Host(s.Target);
            var viewer=ViewerPath();
            if(viewer==""){
                if(Dialog.Show(Application.Current.MainWindow,Ui.T("Клиент Configuration Manager не найден. Указать расположение CmRcViewer.exe?"),Ui.T("Подключение"),MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                var picker=new Microsoft.Win32.OpenFileDialog{Filter="Configuration Manager|CmRcViewer.exe"};
                if(picker.ShowDialog()!=true)return;
                if(!String.Equals(Path.GetFileName(picker.FileName),"CmRcViewer.exe",StringComparison.OrdinalIgnoreCase))return;
                viewer=picker.FileName;Save("CmViewer",viewer);
            }
            Start(viewer,name,"Configuration Manager • "+name);
        }catch(Exception ex){Dialog.Show(ex.Message,Ui.T("Подключение • ")+s.Name);}
    }
    internal static string[] Paths() {
        return new[]{@"C:\",@"D:\",@"C:\Install",@"C:\Users",Ui.T("Профиль владельца"),Ui.T("Рабочий стол"),Ui.T("Документы"),Ui.T("Загрузки"),@"C:\Program Files (x86)\Ais3Prom",@"C:\Program Files (x86)\Ais3Prom\Client",@"C:\Windows\Temp"}
            .Concat(Get("Quick").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)).Distinct().ToArray();
    }
    internal static bool ValidUrl(string value){
        Uri url;
        return Uri.TryCreate(value,UriKind.Absolute,out url)&&(url.Scheme=="http"||url.Scheme=="https")&&url.Host!=""&&url.UserInfo=="";
    }
    internal static void PhoneBook(Window owner){
        string url=Get("PhoneUrl");
        if(!ValidUrl(url)){
            if(Dialog.Show(owner,Ui.T("Указать ссылку на телефонный справочник в настройках?"),Ui.T("Телефонный справочник"),
                MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)Preferences("book");
            return;
        }
        try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
        catch(Exception ex){Dialog.Show(owner,ex.Message,Ui.T("Телефонный справочник"));}
    }
    internal static void DirectoryConsole(Window owner){
        string file=Path.Combine(Environment.SystemDirectory,"dsa.msc");
        if(!File.Exists(file)){
            Dialog.Show(owner,Ui.T("Оснастка dsa.msc не найдена на этом компьютере."),"Active Directory");
            return;
        }
        try{Start(Path.Combine(Environment.SystemDirectory,"mmc.exe"),"\""+file+"\"","Active Directory");}
        catch(Exception ex){Dialog.Show(owner,ex.Message,"Active Directory");}
    }
    internal static void Preferences(string section=""){
        var window=new PreferencesWindow();
        if(section!="")window.SelectSection(section);
        if(window.ShowDialog()==true){
            if(SettingsChanged!=null)SettingsChanged();
        }
    }
}
}
