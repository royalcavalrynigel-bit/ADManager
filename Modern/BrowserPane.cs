using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Modern {
public sealed class FileRow {
    public string Name {get;set;}
    public string Path {get;set;}
    public bool Folder {get;set;}
    public long Bytes {get;set;}
    public DateTime Modified {get;set;}
    public string Icon {get{return Folder?"\uE8B7":"\uE8A5";}}
    public string Tint {get{return Folder?"#D99A21":"#7391DD";}}
    public string Size {get{return Folder?"":Format(Bytes);}}
    internal static string Format(long bytes) {
        double n=bytes;int i=0;
        while(n>=1024 && i<4){n/=1024;i++;}
        return n.ToString("0.#")+" "+new[]{Ui.T("Б"),Ui.T("КБ"),Ui.T("МБ"),Ui.T("ГБ"),Ui.T("ТБ")}[i];
    }
}
public partial class BrowserPane:UserControl {
    Station station;
    string host;
    int generation;
    internal string Current {get;private set;}
    internal bool Ready {get;private set;}
    internal bool Confirmed { get {return Ready&&Current==Address.Text;} }
    internal Action Changed=delegate{};
    internal FileRow[] Selection {get{return Items.SelectedItems.Cast<FileRow>().ToArray();}}
    internal static string Resolve(string path,string remote) {
        path=path.Trim().Replace('/','\\');
        if(remote!=null&&path.StartsWith(@"\\")){
            string prefix=@"\\"+remote+@"\";
            if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new IOException(Ui.T("Открывайте папки выбранного компьютера."));
            path=path.Substring(prefix.Length);
            if(!Regex.IsMatch(path,@"^[a-zA-Z]\$(\\|$)"))throw new IOException(Ui.T(@"Укажите диск, например D:\"));
            path=path[0]+":"+path.Substring(2);
        }
        if(!Regex.IsMatch(path,@"^[a-zA-Z]:(\\|$)")||path.Substring(2).Contains(':'))
            throw new IOException(Ui.T(@"Введите путь от корня диска, например D:\Работа"));
        if(path.Length==2)path+=@"\";
        path=System.IO.Path.GetFullPath(path);
        return remote==null?path:@"\\"+remote+@"\"+path[0]+"$"+path.Substring(2);
    }
    public BrowserPane(){
        InitializeComponent();
        Up.Click+=(o,e)=>ParentFolder();
        Reload.Click+=async(o,e)=>await RefreshFolder();
        Go.Click+=async(o,e)=>await Browse(Address.Text);
        Address.TextChanged+=(o,e)=>{if(Ready)Count();};
        Address.GotKeyboardFocus+=(o,e)=>Address.SelectAll();
        Address.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape&&Ready){Address.Text=Current;e.Handled=true;}};
        Address.KeyDown+=async(o,e)=>{if(e.Key==Key.Enter){e.Handled=true;await Browse(Address.Text);}};
        Items.PreviewKeyDown+=async(o,e)=>{
            if(e.Key==Key.Back){e.Handled=true;ParentFolder();}
            if(e.Key==Key.Enter){e.Handled=true;await OpenSelected();}
        };
        Items.MouseDoubleClick+=async(o,e)=>{
            if(ItemsControl.ContainerFromElement(Items,e.OriginalSource as DependencyObject) is DataGridRow)await OpenSelected();
        };
        Items.SelectionChanged+=(o,e)=>Count();
        SearchBox.TextChanged+=(o,e)=>{
            if(!Ready)return;
            Items.UnselectAll();
            Items.Items.Filter=x=>((FileRow)x).Name.IndexOf(SearchBox.Text,StringComparison.CurrentCultureIgnoreCase)>=0;
            Count();
        };
        Disks.Click+=(o,e)=>ShowDrives();
        Places.Click+=(o,e)=>ShowPlaces();
        IsKeyboardFocusWithinChanged+=(o,e)=>{
            if(IsKeyboardFocusWithin)Frame.BorderBrush=Badge.Background;
            else Frame.SetResourceReference(Border.BorderBrushProperty,"Card");
        };
        PreviewKeyDown+=async(o,e)=>{if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.R){e.Handled=true;await RefreshFolder();}};
    }
    internal async void Setup(Station target){
        station=target;
        host=target==null?null:target.Target;
        Machine.Text=host??Environment.MachineName;
        Role.Text=host==null?Ui.T("МОЙ КОМПЬЮТЕР"):Ui.T("УДАЛЁННЫЙ КОМПЬЮТЕР");
        if(host!=null){Badge.Background=Brushes.RoyalBlue;Glyph.Text="\uE839";}
        string first=Desktop.Get(host==null?"Left":"Right",@"C:\");
        if(host!=null)first=Ui.T(Ui.PathKey(first));
        await Browse(first);
    }
    async Task OpenSelected(){
        var row=Items.SelectedItem as FileRow;
        if(row!=null&&row.Folder)await Browse(row.Path);
    }
    async void ParentFolder(){
        if(Current==null)return;
        var parent=new DirectoryInfo(Current).Parent;
        if(parent!=null)await Browse(parent.FullName);
    }
    internal Task RefreshFolder(){return Browse(Current??Address.Text);}
    void Count(){
        Changed();
        if(!Ready)return;
        if(!Confirmed){Info.Text=Ui.T("Enter — открыть путь. Esc — вернуть текущую папку.");return;}
        Info.Text=Ui.T("Объектов   ")+Items.Items.Count+Ui.T("     Выбрано   ")+Items.SelectedItems.Count;
        Empty.Text=Items.Items.Count==0?(SearchBox.Text==""?Ui.T("Папка пуста"):Ui.T("Нет совпадений")):"";
    }
    async Task Browse(string path) {
        int request=++generation;
        Ready=false;Changed();
        if(Items.ItemsSource!=null)Items.Items.Filter=null;
        Items.ItemsSource=null;SearchBox.Clear();
        Address.Text=path;Empty.Text=Ui.T("Открываем папку…");Info.Text="";
        try{
            string location=await Task.Run(()=>{
                if(host!=null&&!path.Contains(":")&&!path.StartsWith(@"\\")){
                    if(!new[]{Ui.T("Профиль владельца"),Ui.T("Рабочий стол"),Ui.T("Документы"),Ui.T("Загрузки")}.Contains(path))throw new IOException(Ui.T("Укажите путь с буквой диска."));
                    string profile=DirectoryReader.Profile(station);
                    return Resolve(Path.Combine(profile,path==Ui.T("Рабочий стол")?"Desktop":path==Ui.T("Документы")?"Documents":path==Ui.T("Загрузки")?"Downloads":""),host);
                }
                return Resolve(path,host);
            });
            if(request!=generation)return;
            if(Address.Text!=path){Empty.Text=Ui.T("Нажмите Enter для перехода.");return;}
            Address.Text=location;
            var rows=await Task.Run(()=>{
                var list=new List<FileRow>();
                foreach(var item in new DirectoryInfo(location).EnumerateFileSystemInfos()){
                    if(request!=System.Threading.Volatile.Read(ref generation))break;
                    var file=item as FileInfo;
                    list.Add(new FileRow{Name=item.Name,Path=item.FullName,Folder=file==null,Bytes=file==null?0:file.Length,Modified=item.LastWriteTime});
                }
                return list.OrderByDescending(x=>x.Folder).ThenBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
            });
            if(request!=generation)return;
            if(Address.Text!=location){Empty.Text=Ui.T("Нажмите Enter для перехода.");return;}
            Current=location;Items.ItemsSource=rows;Ready=true;
            Address.Text=location;Address.CaretIndex=location.Length;
            if(SearchBox.Text.Length>0)Items.Items.Filter=x=>((FileRow)x).Name.IndexOf(SearchBox.Text,StringComparison.CurrentCultureIgnoreCase)>=0;
            Count();
        }catch(Exception ex){
            if(request!=generation)return;
            Empty.Text=Ui.T("Не удалось открыть папку.\n")+ex.Message;
            Info.Text=Ui.T("Выберите диск или введите другой путь.");Changed();
        }
    }
    ContextMenu MenuFor(Button button){
        var menu=new ContextMenu{PlacementTarget=button,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom};
        button.ContextMenu=menu;
        return menu;
    }
    void Link(ContextMenu menu,string caption,string path){
        var item=new MenuItem{Header=caption};
        item.Click+=async(o,e)=>await Browse(path);
        menu.Items.Add(item);
    }
    async void ShowDrives(){
        var menu=MenuFor(Disks);
        if(host==null){
            foreach(string drive in Environment.GetLogicalDrives())Link(menu,drive,drive);
            menu.IsOpen=true;return;
        }
        var drives=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string root in new[]{@"C:\",@"D:\"}){drives.Add(root);Link(menu,root,root);}
        var note=new MenuItem{Header=Ui.T("Поиск других дисков…"),IsEnabled=false};
        menu.Items.Add(note);menu.IsOpen=true;
        try{
            var found=await Task.Run(()=>{
                var result=new List<string>();
                using(var q=new ManagementObjectSearcher(@"\\"+host+@"\root\cimv2","SELECT DeviceID FROM Win32_LogicalDisk WHERE DriveType=3 OR DriveType=2"))
                using(var rows=q.Get())foreach(ManagementBaseObject row in rows)using(row)result.Add(row["DeviceID"]+@"\");
                return result;
            });
            menu.Items.Remove(note);
            foreach(var root in found)if(drives.Add(root))Link(menu,root,root);
        }catch{note.Header=Ui.T("WMI недоступен. Другой диск можно ввести вручную.");}
    }
    void ShowPlaces(){
        var menu=MenuFor(Places);
        if(host==null){
            Link(menu,Ui.T("Моя стартовая папка"),Desktop.Get("Left",@"C:\"));
            Link(menu,Ui.T("Рабочий стол"),Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            Link(menu,Ui.T("Документы"),Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            Link(menu,Ui.T("Загрузки"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"));
        }else foreach(var p in Desktop.Paths())Link(menu,p,p);
        menu.IsOpen=true;
    }
}
}
