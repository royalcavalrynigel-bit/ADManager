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
public partial class Notes:UserControl {
    Station pc;
    string domain,query="";
    List<PCNote> items=new List<PCNote>();
    PCNote original;
    PCNote Current {get{return Table.SelectedItem as PCNote;}}
    internal bool Editing {get{return EditorPanel.Visibility==Visibility.Visible;}}
    internal event Action<bool> EditingChanged;
    internal event Action ClearQuery;

    public Notes(){
        InitializeComponent();
        OnlyPC.Click+=(o,e)=>Filter();
        Table.SelectionChanged+=(o,e)=>ShowNote();
        Table.MouseDoubleClick+=(o,e)=>{
            if(Current!=null&&ItemsControl.ContainerFromElement(Table,e.OriginalSource as DependencyObject) is DataGridRow)
                BeginEdit(Current);
        };
        Edit.Click+=(o,e)=>{if(Current!=null)BeginEdit(Current);};
        CopyName.Click+=(o,e)=>{if(Current!=null)Clipboard.SetText(Current.Computer);};
        Remove.Click+=(o,e)=>{
            var note=Current;
            if(note!=null&&MessageBox.Show(Window.GetWindow(this),"Удалить выбранную заметку для "+note.Computer+"?","Заметки",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
                note.Delete();
        };
        Save.Click+=(o,e)=>SaveDraft();
        Cancel.Click+=(o,e)=>EndEdit();
        EditorPanel.PreviewKeyDown+=(o,e)=>{
            if(e.Key==System.Windows.Input.Key.Enter&&System.Windows.Input.Keyboard.Modifiers==System.Windows.Input.ModifierKeys.Control){
                e.Handled=true; SaveDraft();
            }
        };
    }
    internal void Open(Station target,string currentDomain,string text){
        pc=target;
        domain=pc==null?currentDomain:pc.Domain;
        OnlyPC.Visibility=pc==null?Visibility.Collapsed:Visibility.Visible;
        OnlyPC.IsChecked=pc!=null;
        query=text.Trim();
        SetItems(PCNote.All());
    }
    internal void SetItems(List<PCNote> data){
        items=data;
        Filter();
    }
    internal void SearchFor(string text){
        query=text.Trim();
        Filter();
    }
    void Filter(string selectedId=null){
        if(selectedId==null&&Current!=null)selectedId=Current.Id;
        bool scoped=pc!=null&&OnlyPC.IsChecked==true;
        Subtitle.Text=scoped?pc.Name+"   ·   "+domain:"Все подразделения";
        var list=items.Where(n=>(!scoped||String.Equals(n.Key,pc.NoteKey,StringComparison.OrdinalIgnoreCase))&&n.Matches(query)).ToList();
        Table.ItemsSource=list;
        Table.SelectedItem=list.FirstOrDefault(n=>n.Id==selectedId)??list.FirstOrDefault();
        if(Current!=null)Table.ScrollIntoView(Current);
        Count.Text="Показано "+list.Count+" из "+items.Count;
        Empty.Text=list.Count>0?"":query.Length>0?"Нет подходящих заметок":scoped?"У этого ПК пока нет заметок":"Здесь появятся ваши заметки";
        ShowNote();
    }
    void ShowNote(){
        var n=Current;
        Reader.Visibility=!Editing&&n!=null?Visibility.Visible:Visibility.Collapsed;
        Placeholder.Visibility=!Editing&&n==null?Visibility.Visible:Visibility.Collapsed;
        SelectedPC.Text=n==null?"":n.Computer;
        SelectedDomain.Text=n==null?"":n.Domain;
        Timestamp.Text=n==null?"":"Изменено  ·  "+n.Changed;
        Body.Text=n==null?"":n.Text;
        Body.ScrollToHome();
    }
    internal void BeginEdit(PCNote note){
        if(Editing)return;
        original=note;
        EditorTitle.Text=note==null?"Новая заметка":"Редактирование";
        Host.Text=note!=null?note.Computer:pc==null?"":pc.Name;
        Domain.Text=note!=null?note.Domain:domain;
        Host.IsReadOnly=Domain.IsReadOnly=note!=null||pc!=null;
        Draft.Text=note==null?"":note.Text;
        Error.Text="";
        EditorPanel.Visibility=Visibility.Visible;
        Table.IsEnabled=OnlyPC.IsEnabled=false;
        ShowNote();
        if(EditingChanged!=null)EditingChanged(true);
        if(Host.Text.Length==0)Host.Focus();else Draft.Focus();
    }
    void SaveDraft(){
        if(!Editing)return;
        var note=new PCNote{Id=original==null?Guid.NewGuid().ToString("N"):original.Id,
            Domain=Domain.Text.Trim(),Computer=Host.Text.Trim(),Text=Draft.Text};
        try{note.Save();}
        catch(Exception ex){Error.Text=ex.Message;return;}
        EndEdit();
        if(!note.Matches(query)&&ClearQuery!=null)ClearQuery();
        Filter(note.Id);
    }
    void EndEdit(){
        EditorPanel.Visibility=Visibility.Collapsed;
        Table.IsEnabled=OnlyPC.IsEnabled=true;
        original=null;Draft.Clear();
        ShowNote();
        if(EditingChanged!=null)EditingChanged(false);
        Table.Focus();
    }
    internal bool CanLeave(){
        if(!Editing)return true;
        bool dirty=Draft.Text!=(original==null?"":original.Text)||
            (original==null&&pc==null&&(Host.Text.Length>0||Domain.Text!=domain));
        if(dirty&&MessageBox.Show(Window.GetWindow(this),"Выйти без сохранения изменений?","Заметки",
            MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
        EndEdit();
        return true;
    }
}
}
