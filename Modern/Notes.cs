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
    internal string Person,Login,Dns;
    internal bool User;
    internal Station PC;
    internal PCNote Copy(){return (PCNote)MemberwiseClone();}
    public string Label {get{return User?Login:Computer;}}
    public string Domain {get;set;}
    public string Computer {get;set;}
    public string Text {get;set;}
    public string Changed {get;set;}
    public string Preview {get{return (Text??"").Replace("\r"," ").Replace("\n"," ");}}
    internal string Key {get{return (Domain+"\\"+(User?"user\\"+Login:Computer)).ToUpperInvariant();}}
    internal bool Matches(string text){
        return String.Join(" ",Key,Person,Computer,Login,Text).IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0;
    }
    internal static PCNote From(Station pc){
        return new PCNote{Domain=pc.Domain,Computer=pc.Name,Person=pc.Person??pc.Owner,Login=pc.Login,Dns=pc.DnsName,PC=pc};
    }
    internal static PCNote From(DirectoryRow row){
        if(row==null)return null;
        if(row.Entry!=null)return row.Entry;
        if(row.Type=="computer")return From(row.PC);
        if(row.Type!="user"||String.IsNullOrWhiteSpace(row.Login))return null;
        return new PCNote{User=true,Domain=row.Domain,Person=row.Name,Login=row.Login,PC=row.PC,
            Computer=row.PC==null?"":row.PC.Name,Dns=row.PC==null?"":row.PC.DnsName};
    }
    internal static void Migrate(string domain,string stars){
        using(var db=new LocalDb())db.Transaction(()=>{
            // The previous test build kept a single edited body in favorites.
            if(db.Query("SELECT 1 FROM migrations WHERE name='inline-notes'").Count==0){
                foreach(var row in db.Query("SELECT domain,pc,body,changed FROM favorites WHERE isuser=0 AND body<>''")){
                    var old=db.Query("SELECT body,changed FROM notes WHERE domain=? COLLATE NOCASE AND pc=? COLLATE NOCASE ORDER BY changed DESC,rowid DESC",row[0],row[1]);
                    if(old.Any(n=>n[0]==row[2])||String.Join("\n\n",old.Select(n=>n[1]+"\n"+n[0]))==row[2])continue;
                    db.Query("INSERT INTO notes VALUES(?,?,?,?,?)",Guid.NewGuid().ToString("N"),row[0],row[1],row[2],row[3]);
                }
                // Qualified stars may have been added in main after the first test migration.
                foreach(string name in stars.Split(',').Select(x=>x.Trim()).Where(x=>x.Contains('\\'))){
                    int split=name.IndexOf('\\');
                    new PCNote{Domain=name.Substring(0,split),Computer=name.Substring(split+1)}.Write(db,true);
                }
                db.Query("INSERT INTO migrations VALUES('inline-notes')");
            }
            bool migrated=db.Query("SELECT 1 FROM migrations WHERE name='favorites'").Count>0;
            if(migrated&&db.Query("SELECT 1 FROM migrations WHERE name='pending-domain'").Count==0)return;
            if(!migrated){
                var old=db.Query("SELECT domain,pc,body,changed FROM notes ORDER BY changed DESC,rowid DESC");
                foreach(var group in old.GroupBy(r=>(r[0]+"\\"+r[1]).ToUpperInvariant())){
                    var first=group.First();
                    var note=new PCNote{Domain=first[0],Computer=first[1]};
                    note.Write(db,true);
                }
                db.Query("INSERT INTO migrations VALUES('favorites')");
            }
            bool pending=false;
            foreach(string name in stars.Split(',').Select(x=>x.Trim()).Where(x=>x.Length>0))
            {
                int split=name.IndexOf('\\');
                if(split>=0)continue;
                if(String.IsNullOrWhiteSpace(domain)){pending=true;continue;}
                new PCNote{Computer=name,Domain=domain}.Write(db,true);
            }
            db.Query(pending?"INSERT OR IGNORE INTO migrations VALUES('pending-domain')":"DELETE FROM migrations WHERE name='pending-domain'");
        });
    }
    internal static List<PCNote> Favorites(){
        using(var db=new LocalDb())return db.Query("SELECT domain,pc,person,login,dns,body,isuser,changed FROM favorites ORDER BY changed DESC,rowid DESC")
            .Select(r=>{
                var n=new PCNote{Domain=r[0],Computer=r[1],Person=r[2],Login=r[3],Dns=r[4],Text=r[5],User=r[6]=="1",Changed=r[7]};
                if(n.Computer!="")n.PC=new Station{Domain=n.Domain,Name=n.Computer,Owner=n.Person,Login=n.Login,
                    DnsName=n.Dns!=""?n.Dns:n.Computer.Contains(".")||n.Domain==""?n.Computer:n.Computer+"."+n.Domain};
                return n;
            }).ToList();
    }
    void Write(LocalDb db,bool starOnly=false){
        db.Query("INSERT OR "+(starOnly?"IGNORE":"REPLACE")+" INTO favorites (id,domain,pc,person,login,dns,body,isuser,changed) VALUES(?,?,?,?,?,?,?,?,?)",
            Key,Domain,Computer,Person,Login,Dns,User?Text??"":"",User?"1":"0",LocalDb.Now);
    }
    internal void Starred(bool add){
        using(var db=new LocalDb()){
            if(add)Write(db,true);
            else db.Query("DELETE FROM favorites WHERE id=?",Key);
        }
        Notify();
    }
    internal static List<PCNote> All(){
        List<PCNote> items;
        using(var db=new LocalDb())items=db.Query("SELECT id,domain,pc,body,changed FROM notes ORDER BY changed DESC,rowid DESC")
            .Select(r=>new PCNote{Id=r[0],Domain=r[1],Computer=r[2],Text=r[3],Changed=r[4]}).ToList();
        foreach(var user in Favorites().Where(n=>n.User&&!String.IsNullOrEmpty(n.Text))){
            user.Id=user.Key;
            items.Add(user);
        }
        return items.OrderByDescending(n=>n.Changed).ToList();
    }
    internal void Save(){
        if(String.IsNullOrWhiteSpace(Text))throw new InvalidOperationException("Введите текст заметки.");
        Text=Text.Trim();
        DirectoryReader.Host(Domain);
        if(!User)DirectoryReader.Host(Computer);
        Id=User?Key:Id??Guid.NewGuid().ToString("N");
        using(var db=new LocalDb())db.Transaction(()=>{
            if(!User)db.Query("INSERT OR REPLACE INTO notes VALUES(?,?,?,?,?)",Id,Domain,Computer,Text,LocalDb.Now);
            Write(db,!User);
        });
        Notify();
    }
    internal void Delete(){
        using(var db=new LocalDb()){
            if(User)db.Query("UPDATE favorites SET body='' WHERE id=?",Key);
            else db.Query("DELETE FROM notes WHERE id=?",Id);
        }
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
        CopyName.Click+=(o,e)=>{if(Current!=null)Clipboard.SetText(Current.Label);};
        Remove.Click+=(o,e)=>{
            var note=Current;
            if(note!=null&&MessageBox.Show(Window.GetWindow(this),"Удалить выбранную заметку для "+note.Label+"?","Заметки",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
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
        Table.Columns[0].Header=items.Any(n=>n.User)?"ПК / логин":"Компьютер";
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
        CopyName.ToolTip=n!=null&&n.User?"Копировать логин":"Копировать имя ПК";
        System.Windows.Automation.AutomationProperties.SetName(CopyName,(string)CopyName.ToolTip);
        SelectedPC.Text=n==null?"":n.Label;
        SelectedDomain.Text=n==null?"":n.Domain;
        Timestamp.Text=n==null?"":"Изменено  ·  "+n.Changed;
        Body.Text=n==null?"":n.Text;
        Body.ScrollToHome();
    }
    internal void BeginEdit(PCNote note){
        if(Editing)return;
        original=note;
        EditorTitle.Text=note==null||note.Id==null?"Новая заметка":"Редактирование";
        HostCaption.Text=note!=null&&note.User?"Логин":"Имя ПК";
        System.Windows.Automation.AutomationProperties.SetName(Host,HostCaption.Text);
        Host.Text=note!=null?note.Label:pc==null?"":pc.Name;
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
        var note=original!=null?original.Copy():pc!=null?PCNote.From(pc):new PCNote{Domain=Domain.Text.Trim(),Computer=Host.Text.Trim()};
        note.Text=Draft.Text;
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
        bool dirty=Draft.Text!=(original==null?"":original.Text??"")||
            (original==null&&pc==null&&(Host.Text.Length>0||Domain.Text!=domain));
        if(dirty&&MessageBox.Show(Window.GetWindow(this),"Выйти без сохранения изменений?","Заметки",
            MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
        EndEdit();
        return true;
    }
}
internal static class Ratings {
    internal static readonly string[] Faces={"","💩","😕","😐","🙂","🥶"};
    internal static readonly string[] Colors={"Transparent","#E53935","#F58218","#FACC15","#A3E635","#16A34A"};
    internal static Dictionary<string,int> Load(){
        using(var db=new LocalDb())return db.Query("SELECT id,score FROM ratings").ToDictionary(r=>r[0],r=>Int32.Parse(r[1]),StringComparer.OrdinalIgnoreCase);
    }
    internal static void Save(string key,int value){
        using(var db=new LocalDb()){
            if(value==0)db.Query("DELETE FROM ratings WHERE id=?",key.ToUpperInvariant());
            else db.Query("INSERT OR REPLACE INTO ratings VALUES(?,?)",key.ToUpperInvariant(),value.ToString());
        }
    }
}
}
