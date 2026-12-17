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
    static string Store=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ADManager.Modern");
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
    [STAThread] static void Main(string[] args) {
        var app=new Application();
        app.DispatcherUnhandledException+=(o,e)=>{ MessageBox.Show(e.Exception.Message,"AD Manager"); e.Handled=true; };
        try {
            var file=Path.Combine(Store,"settings.xml");
            if(File.Exists(file)) settings=XElement.Load(file);
            if(!File.Exists(Path.Combine(Home,"path.xml"))) {
                var original=Path.GetFullPath(Path.Combine(Home,@"..\..\..\bh_backup\bin\Release"));
                if(File.Exists(Path.Combine(original,"path.xml"))) Home=original;
            }
            Environment.CurrentDirectory=Home;
            Config=Path.Combine(Home,@"data\config"); Utils=Path.Combine(Home,@"data\utils");
            if(File.Exists("path.xml")) {
                var cfg=new bh_backup.xf_config(); cfg.LoadConfigs();
                if(cfg.config_folder.Length>0) Config=Path.GetFullPath(cfg.config_folder);
                if(cfg.utils_folder.Length>0) Utils=Path.GetFullPath(cfg.utils_folder);
            }
            Palette(Get("Theme")!="light");
            string mode=args.Length==0?"":args[0].TrimStart('-').ToLowerInvariant();
            if(mode=="ip"||mode=="telbook"||mode=="init") { Legacy(mode); return; }
            UseVnc=mode=="vnc"||Get("Remote")=="VNC";
            app.Run(mode=="fix"?(Window)new BuilderWindow():new Shell());
        } catch(Exception e) { MessageBox.Show(e.Message,"Ошибка запуска AD Manager"); }
    }
    static Color Tone(string hex) {return (Color)ColorConverter.ConvertFromString("#"+hex);}
    static SolidColorBrush Brush(string hex) {var b=new SolidColorBrush(Tone(hex));b.Freeze();return b;}
    static LinearGradientBrush Flow(params string[] hex) {
        var brush=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0.2)};
        for(int i=0;i<hex.Length;i++) brush.GradientStops.Add(new GradientStop(Tone(hex[i]),hex.Length==1?0:i/(double)(hex.Length-1)));
        brush.Freeze();
        return brush;
    }
    internal static void Palette(bool dark) {
        var r=Application.Current.Resources;
        r["Canvas"]=Brush(dark?"080E1C":"F3F6FA");
        r["Card"]=Brush(dark?"10182C":"FFFFFF");
        r["Stripe"]=Brush(dark?"18243C":"F1F4F9");
        r["Line"]=Brush(dark?"2A3C60":"DFE5EE");
        r["Ink"]=Brush(dark?"F4F7FC":"14233B");
        r["Muted"]=Brush(dark?"A9B6CE":"566780");
        r["Accent"]=Brush(dark?"9EBEFF":"2258C6");
        r["Selected"]=Brush(dark?"1A3260":"EAF2FF");
        r["Good"]=Brush(dark?"6FCBB4":"007B5A");
        r["GoodBg"]=Brush(dark?"12352E":"E1F7F0");
        r["Danger"]=Brush(dark?"E7A39A":"B53229");
        r["DangerBg"]=Brush(dark?"3A2428":"FFF0EC");
        r["AccentFill"]=dark?Flow("1F4EAE","2C66D0","3B78DC"):Flow("245ACB","245ACB");
        r["PanelFill"]=dark?Flow("162038","10182C"):Flow("FFFFFF","FFFFFF");
        r["HeaderFill"]=dark?Flow("121C36","0C1428"):Flow("FFFFFF","FFFFFF");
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
    internal static void Legacy(string mode) { Start(Path.Combine(Home,"AD_manager.exe"),mode,"Классический AD Manager "+mode); }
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
