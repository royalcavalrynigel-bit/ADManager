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
    static XElement settings=new XElement("settings");
    internal static string Get(string key,string fallback="") { return (string)settings.Element(key)??fallback; }
    internal static void Save(string key,string value) {
        settings.SetElementValue(key,value);
        try { Directory.CreateDirectory(Store); settings.Save(Path.Combine(Store,"settings.xml")); }
        catch(Exception ex) { MessageBox.Show(ex.Message,"Не удалось сохранить настройки"); }
    }
    static readonly object fileLock=new object();
    internal static void WriteLog(string action) {
        lock(fileLock) {
            Directory.CreateDirectory(Store);
            File.AppendAllText(Path.Combine(Store,"actions.log"),DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"    "+action.Replace("\r"," ").Replace("\n"," ")+"\r\n");
        }
    }
    internal static void Log(string action) {
        try { WriteLog(action); } catch(Exception ex) { MessageBox.Show(ex.Message,"Журнал недоступен"); }
    }
    internal static void Journal(bool builds=false) {
        var history=WindowFor("Журнал действий",790,510);
        string path=Path.Combine(Store,"actions.log");
        lock(fileLock) history.Content=new TextBox{IsReadOnly=true,Text=File.Exists(path)?String.Join("\n",File.ReadLines(path).Where(line=>!builds||line.Contains("FixBuilder •")).Reverse().Take(500)):"Пока нет записей",TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        history.Show();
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
        app.DispatcherUnhandledException+=(o,e)=>{ MessageBox.Show(e.Exception.Message,"AD Manager"); e.Handled=true; };
        try {
            var file=Path.Combine(Store,"settings.xml");
            if(File.Exists(file)) settings=XElement.Load(file);
            ConfigurePaths(Home);
            Palette(Get("Theme")=="dark");
            string mode=args.Length==0?"":args[0].TrimStart('-').ToLowerInvariant();
            if(mode=="ip"||mode=="telbook"||mode=="init") { Legacy(mode); return; }
            UseVnc=mode=="vnc"||Get("Remote")=="VNC";
            app.Run(mode=="fix"?(Window)new BuilderWindow():new Shell());
        } catch(Exception e) { MessageBox.Show(e.Message,"Ошибка запуска AD Manager"); }
    }
    static SolidColorBrush Brush(string hex) {return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+hex));}
    internal static void Palette(bool dark) {
        var r=Application.Current.Resources;
        r["Canvas"]=Brush(dark?"0C111C":"F3F6FA");
        r["Card"]=Brush(dark?"141D2C":"FFFFFF");
        r["Stripe"]=Brush(dark?"1B273B":"F1F4F9");
        r["Line"]=Brush(dark?"2A384D":"DFE5EE");
        r["Ink"]=Brush(dark?"EEF3FF":"14233B");
        r["Muted"]=Brush(dark?"A5B6CE":"566780");
        r["Accent"]=Brush(dark?"86B9FF":"2258C6");
        r["Selected"]=Brush(dark?"1D395F":"EAF2FF");
        r["Good"]=Brush(dark?"66E1BC":"007B5A");
        r["GoodBg"]=Brush(dark?"133F3B":"E1F7F0");
        r["Danger"]=Brush(dark?"FFA198":"B53229");
        r["DangerBg"]=Brush(dark?"492931":"FFF0EC");
        // Main workspace only. Keep other windows on the shared application palette.
        r["ThemeIcon"]=dark?"\uE706":"\uE708";
        r["InputEdge"]=Brush(dark?"3C506C":"899DBD");
        r["DeskRule"]=Brush(dark?"202D41":"E7EDF5");
        r["DeskBase"]=Brush(dark?"0A101B":"F2F5FA");
        r["DeskPanel"]=Brush(dark?"121B2B":"FFFFFF");
        r["DeskField"]=Brush(dark?"0D1523":"F8FAFE");
        r["DeskEdge"]=Brush(dark?"263449":"D9E1EC");
        r["DeskHeader"]=Brush(dark?"1B283B":"EDF2F9");
        r["DeskSignal"]=Brush(dark?"55DFD0":"006C77");
        r["DeskActive"]=Brush(dark?"1B3456":"E5EFFF");
        r["DeskFocus"]=Brush(dark?"529DFD":"3069D6");
        r["DeskKey"]=Brush(dark?"253C59":"DBE8FB");
        if(r.MergedDictionaries.Count==0)
            r.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/ADManager.Modern;component/Styles.xaml",UriKind.Relative)});
    }
    internal static Window WindowFor(string title,int width,int height) {
        var w=new Window{Title=title,Width=Math.Min(width,SystemParameters.WorkArea.Width),Height=Math.Min(height,SystemParameters.WorkArea.Height),FontSize=14,WindowStartupLocation=WindowStartupLocation.CenterScreen};
        w.SetResourceReference(Control.ForegroundProperty,"Ink");
        w.SetResourceReference(Control.BackgroundProperty,"Canvas");
        return w;
    }
    internal static Button ActionButton(string caption,Action click) {
        var button=new Button{Content=caption,MinHeight=34};
        button.Click+=(o,e)=>{try { click(); }catch(Exception ex){MessageBox.Show(ex.Message,caption);} };
        return button;
    }
    static void Start(string file,string args,string action) {
        if(!File.Exists(file)) throw new FileNotFoundException("Не найден файл "+file);
        using(Process.Start(new ProcessStartInfo(file,args){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(file)})) {}
        Log(action);
    }
    internal static void Legacy(string mode) {
        if(!HasClassic){MessageBox.Show("Этот режим требует отдельной установки AD_manager.exe рядом с программой.","AD Manager");return;}
        Start(Path.Combine(Home,"AD_manager.exe"),mode,"Классический AD Manager "+mode); }
    internal static bool UseVnc;
    internal static event Action SettingsChanged;
    internal static string Viewer(){
        string selected=Get("VncPath");
        if(selected.Length>0)return selected;
        return new[]{Path.Combine(Utils,@"vnc\Bin\TightVNC\vncviewer.exe"),Path.Combine(Utils,@"vnc\X-vncviewer.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"TightVNC\tvnviewer.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),@"TightVNC\tvnviewer.exe")}.FirstOrDefault(File.Exists)??"";
    }
    internal static void Connect(Station s,bool? vnc=null) {
        if(s==null)return;
        try{
            string name=s.Target;
            if(vnc??UseVnc){
                string file=Viewer();
                if(String.IsNullOrWhiteSpace(file)||!File.Exists(file))throw new FileNotFoundException("Укажите VNC Viewer в настройках подключения. На выбранном компьютере должен работать VNC-сервер.");
                Start(file,name,"VNC • "+name);
            }else Start(Path.Combine(Utils,@"rct\CmRcViewer.exe"),name,"Configuration Manager • "+name);
        }catch(Exception ex){MessageBox.Show(ex.Message,"Подключение • "+s.Name);}
    }
    internal static string[] Paths() {
        return new[]{@"C:\",@"D:\",@"C:\Install",@"C:\Users","Профиль владельца","Рабочий стол","Документы","Загрузки",@"C:\Program Files (x86)\Ais3Prom",@"C:\Program Files (x86)\Ais3Prom\Client",@"C:\Windows\Temp"}
            .Concat(Get("Quick").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)).Distinct().ToArray();
    }
    internal static void Preferences(){
        if(new PreferencesWindow().ShowDialog()==true){
            UseVnc=Get("Remote")=="VNC";
            if(SettingsChanged!=null)SettingsChanged();
        }
    }
}
}
