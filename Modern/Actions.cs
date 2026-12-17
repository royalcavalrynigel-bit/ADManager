using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Modern {
public partial class Shell {
    Dictionary<string,PCNote> notes=new Dictionary<string,PCNote>(StringComparer.OrdinalIgnoreCase);
    Dictionary<string,int> scores=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> checking=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    bool Listing {get{return Compact||favorite;}}
    DirectoryRow Record {get{return Records.SelectedItem as DirectoryRow;}}
    PCNote Active {get{return Listing?PCNote.From(Record):Selected==null?null:PCNote.From(Selected);}}
    void ReloadNotes(){
        try{
            PCNote.Migrate(scope.Domain,Desktop.Get("Stars"));
            notes=PCNote.All().ToDictionary(n=>n.Key,StringComparer.OrdinalIgnoreCase);
            scores=Ratings.Load();
            Filter();Describe();
        }catch(Exception ex){Status.Text="Не удалось прочитать избранное. "+ex.Message;}
    }
    void Toggle(PCNote item){
        if(item==null)return;
        try{
            PCNote saved;
            if(!notes.TryGetValue(item.Key,out saved)){item.Save(true);return;}
            if(saved.Text!=""&&MessageBox.Show(this,"Убрать "+(saved.User?saved.Login:saved.Computer)+" из избранного и безвозвратно удалить заметку?",
                "Удаление заметки",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            saved.Delete();
        }catch(Exception ex){ReloadNotes();MessageBox.Show(this,ex.Message,"Избранное");}
    }
    void SetStar(Button button,bool saved){
        button.Content=saved?"\uE735":"\uE734";
        button.ToolTip=saved?"Убрать из избранного":"В избранное";
    }
    void ShowRecord(PCNote item){
        var r=Record;
        RecordDetails.Visibility=r==null?Visibility.Collapsed:Visibility.Visible;
        if(r==null)return;
        var pc=r.PC;
        PCNote saved=null;
        if(item!=null)notes.TryGetValue(item.Key,out saved);
        RecordName.Text=r.Name;
        RecordInfo.Text=String.Join("\n",new[]{r.Domain,r.Login,r.Description,r.State}.Where(x=>!String.IsNullOrWhiteSpace(x)));
        RecordPC.Text=pc==null?r.LinkHint:"ПК   "+pc.Name;
        RecordNetwork.Text=pc==null?"":checking.Contains(pc.NoteKey)?"Проверка…":NetworkText(pc)+"  "+pc.Ip;
        RecordConnect.Content=ConnectionLabel.Text;
        RecordConnect.IsEnabled=pc!=null;
        RecordCheck.IsEnabled=pc!=null&&!checking.Contains(pc.NoteKey);
        RecordStar.IsEnabled=RecordNote.IsEnabled=item!=null;
        SetStar(RecordStar,saved!=null);
        RecordBody.Text=saved==null?"":saved.Text;
        RecordNote.Content=RecordBody.Text==""?"Добавить заметку":"Изменить заметку";
    }
    static string NetworkText(Station pc){
        return pc.Online+(pc.Latency.HasValue?"  ·  "+pc.Latency+" мс":"");
    }
    async Task CheckNetwork(Station pc){
        if(pc==null||!checking.Add(pc.NoteKey))return;
        Describe();
        try{
            var copy=pc.Copy();
            await Task.Run(()=>DirectoryReader.Network(copy));
            pc.Online=copy.Online;pc.Latency=copy.Latency;pc.Ip=copy.Ip;pc.Notify();
            Status.Text=pc.Name+"   ·   "+NetworkText(pc)+"   "+pc.Ip;
            if(!Listing)Filter();
        }catch(Exception ex){Status.Text=pc.Name+"   ·   "+ex.Message;}
        finally{checking.Remove(pc.NoteKey);Describe();}
    }
    void Rate(Station pc,int score){
        try{
            Ratings.Save(pc.NoteKey,score);
            if(score==0)scores.Remove(pc.NoteKey);else scores[pc.NoteKey]=score;
            ApplyRating(pc);
            foreach(var row in rows.Where(x=>String.Equals(x.NoteKey,pc.NoteKey,StringComparison.OrdinalIgnoreCase)))ApplyRating(row);
            Table.Items.Refresh();
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"Оценка");}
    }
    void ApplyRating(Station pc){
        int score;
        pc.Rating=scores.TryGetValue(pc.NoteKey,out score)?(int?)score:null;
        pc.Notify();
    }
    static MenuItem Command(string label,Action action,bool enabled=true){
        var item=new MenuItem{Header=label,IsEnabled=enabled};
        item.Click+=(o,e)=>action();
        return item;
    }
    ContextMenu QuickMenu(PCNote item){
        var pc=item.PC;
        var menu=new ContextMenu();
        menu.Items.Add(Command("Проверить доступность",async()=>await CheckNetwork(pc),pc!=null&&!checking.Contains(pc.NoteKey)));
        menu.Items.Add(Command("Подключиться",()=>Desktop.Connect(pc),pc!=null));
        var memo=new MenuItem{Header="Заметки + Избранное"};
        PCNote saved;
        notes.TryGetValue(item.Key,out saved);
        memo.Items.Add(Command(saved==null||saved.Text==""?"Добавить заметку":"Изменить заметку",()=>PCNote.Edit(this,item)));
        memo.Items.Add(Command(saved==null?"☆  В избранное":"★  Убрать из избранного",()=>Toggle(item)));
        menu.Items.Add(memo);
        var rating=new MenuItem{Header="Оценка",IsEnabled=pc!=null};
        for(int i=1;i<=5;i++){
            int score=i;
            var choice=Command(i+"   "+Ratings.Faces[i],()=>Rate(pc,score));
            choice.Icon=new Border{Width=13,Height=13,CornerRadius=new CornerRadius(6.5),
                Background=(Brush)new BrushConverter().ConvertFromString(Ratings.Colors[i])};
            rating.Items.Add(choice);
        }
        rating.Items.Add(new Separator());
        rating.Items.Add(Command("Сбросить оценку",()=>Rate(pc,0)));
        menu.Items.Add(rating);
        return menu;
    }
    void BindRows(DataGrid grid){
        grid.PreviewMouseRightButtonDown+=(o,e)=>{
            var row=ItemsControl.ContainerFromElement(grid,e.OriginalSource as DependencyObject) as DataGridRow;
            if(row==null)return;
            e.Handled=true;
            var item=grid==Table?PCNote.From((Station)row.Item):PCNote.From(row.Item as DirectoryRow);
            if(item==null)return;
            var menu=QuickMenu(item);
            menu.PlacementTarget=row;menu.IsOpen=true;
        };
    }
    DirectoryRow FavoriteRow(PCNote n){
        var linked=records.FirstOrDefault(r=>r.Type=="user"&&n.User&&String.Equals(r.Domain,n.Domain,StringComparison.OrdinalIgnoreCase)&&String.Equals(r.Login,n.Login,StringComparison.OrdinalIgnoreCase));
        if(linked!=null){
            var entry=PCNote.From(linked);
            entry.Text=n.Text;
            n=entry;
        }
        var pc=n.User?n.PC:rows.FirstOrDefault(s=>String.Equals(s.NoteKey,n.Key,StringComparison.OrdinalIgnoreCase))??n.PC;
        if(!n.User&&pc!=null&&rows.Contains(pc)){
            var current=PCNote.From(pc);current.Text=n.Text;n=current;
        }
        return new DirectoryRow{Entry=n,Name=n.User?n.Person:n.Computer,Domain=n.Domain,Login=n.Login,
            Description=n.User?"":n.Person,Type=n.User?"Пользователь":"ПК",PC=pc,LinkHint=linked==null?"ПК не найден":linked.LinkHint};
    }
    void ShowList(string text){
        var previous=PCNote.From(Record);
        var list=favorite?notes.Values.Where(n=>n.Matches(text)).Select(FavoriteRow).ToList():
            records.Where(r=>String.Join(" ",r.Name,r.Login,r.Description,r.Type,r.State,r.Machine).IndexOf(text,StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
        Records.ItemsSource=list;
        if(previous!=null)Records.SelectedItem=list.FirstOrDefault(r=>{var entry=PCNote.From(r);return entry!=null&&entry.Key==previous.Key;});
        Counts.Text="Показано "+list.Count+" из "+(favorite?notes.Count:records.Count);
        Empty.Visibility=list.Count==0?Visibility.Visible:Visibility.Collapsed;
        EmptyTitle.Text=favorite?(notes.Count==0?"Нет избранных объектов":"Нет совпадений"):loadError??(scan!=null?"Чтение AD…":loaded?"Нет совпадений":Office.IsReadOnly?"Загрузите ветку":"Введите подразделение");
        EmptyHint.Text=favorite?"Поставьте звезду или сохраните заметку.":loadError!=null?"Проверьте код подразделения и путь в настройках.":loaded?"Проверьте фильтры и выбранную ветку.":"Enter или F5 для загрузки.";
        Describe();
    }
}
}
