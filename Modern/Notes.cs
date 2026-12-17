using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Modern {
public sealed class PCNote {
    internal static event Action ChangedNotes;
    static void Notify(){if(ChangedNotes!=null)ChangedNotes();}
    internal string Id;
    public string Domain {get;set;}
    public string Computer {get;set;}
    public string Text {get;set;}
    public string Changed {get;set;}
    public string Preview {get{return Text.Replace("\r"," ").Replace("\n"," ");}}
    internal string Key {get{return Domain+"\\"+Computer;}}
    internal bool Matches(string text){
        return (Key+" "+Text).IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0;
    }
    internal static List<PCNote> All(){
        using(var db=new LocalDb())return db.Query("SELECT id,domain,pc,body,changed FROM notes ORDER BY changed DESC,rowid DESC")
            .Select(r=>new PCNote{Id=r[0],Domain=r[1],Computer=r[2],Text=r[3],Changed=r[4]}).ToList();
    }
    internal void Save(){
        if(String.IsNullOrWhiteSpace(Text))throw new InvalidOperationException("Введите текст заметки.");
        DirectoryReader.Host(Computer);DirectoryReader.Host(Domain);
        using(var db=new LocalDb())db.Query("INSERT OR REPLACE INTO notes VALUES(?,?,?,?,?)",Id??Guid.NewGuid().ToString("N"),Domain,Computer,Text.Trim(),LocalDb.Now);
        Notify();
    }
    internal void Delete(){
        using(var db=new LocalDb())db.Query("DELETE FROM notes WHERE id=?",Id);
        Notify();
    }
}
public partial class Notes:Window {
    readonly Station pc;
    readonly string domain;
    List<PCNote> notes;
    PCNote Current {get{return Table.SelectedItem as PCNote;}}
    internal Notes(Station target,string currentDomain,string text=""){
        InitializeComponent();
        pc=target;domain=pc==null?currentDomain:pc.Domain;
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        Subtitle.Text=pc==null?"Все подразделения   ·   На этом компьютере администратора":pc.Name+"   ·   "+domain;
        OnlyPC.Visibility=pc==null?Visibility.Collapsed:Visibility.Visible;OnlyPC.IsChecked=pc!=null;
        OnlyPC.Click+=(o,e)=>Filter();
        Search.Text=text;
        Search.TextChanged+=(o,e)=>Filter();
        Table.SelectionChanged+=(o,e)=>ShowNote();
        Table.MouseDoubleClick+=(o,e)=>{if(Current!=null&&ItemsControl.ContainerFromElement(Table,e.OriginalSource as DependencyObject) is DataGridRow)Editor(Current);};
        Add.Click+=(o,e)=>Editor(null);
        Edit.Click+=(o,e)=>Editor(Current);
        CopyName.Click+=(o,e)=>Clipboard.SetText(Current.Computer);
        Remove.Click+=(o,e)=>{
            var note=Current;
            if(note!=null&&MessageBox.Show(this,"Удалить выбранную заметку для "+note.Computer+"?","Заметки",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){
                note.Delete();Reload();
            }
        };
        Reload();
        Loaded+=(o,e)=>{Search.Focus();Search.SelectAll();};
    }
    void Reload(){notes=PCNote.All();Filter();}
    void Filter(){
        var list=notes.Where(n=>(OnlyPC.IsChecked!=true||String.Equals(n.Key,pc.NoteKey,StringComparison.OrdinalIgnoreCase))&&n.Matches(Search.Text.Trim())).ToList();
        Table.ItemsSource=list;Table.SelectedItem=list.FirstOrDefault();
        Count.Text="Найдено   "+list.Count+" из "+notes.Count+"    ·    Поиск без подключения к AD";
        Empty.Text=list.Count>0?"":notes.Count==0?"Здесь появятся ваши заметки":"Нет подходящих заметок";
        ShowNote();
    }
    void ShowNote(){
        var n=Current;
        SelectedPC.Text=n==null?"Заметка":n.Computer;
        Body.Text=n==null?"":n.Text;
        Edit.IsEnabled=Remove.IsEnabled=CopyName.IsEnabled=n!=null;
    }
    void Editor(PCNote note){
        var dialog=new LedgerForm(this,note==null?"Новая заметка":"Редактирование заметки","Сохранить");
        var host=dialog.Field("Имя ПК",note!=null?note.Computer:pc==null?"":pc.Name);
        var dns=dialog.Field("Домен",note!=null?note.Domain:domain);
        host.IsReadOnly=dns.IsReadOnly=note!=null||pc!=null;
        var body=dialog.Field("Заметка",note==null?"":note.Text,155);
        dialog.Hint("Текст хранится локально и не отправляется в Active Directory.");
        if(dialog.Submit(()=>new PCNote{Id=note==null?null:note.Id,Domain=dns.Text.Trim(),Computer=host.Text.Trim(),Text=body.Text}.Save())){
            Search.Clear();Reload();
        }
    }
}
}
