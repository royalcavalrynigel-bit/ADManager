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
    Dictionary<string,PCNote> favorites=new Dictionary<string,PCNote>(StringComparer.OrdinalIgnoreCase);
    Dictionary<string,int> scores=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
    bool Listing {get{return Compact||favorite;}}
    DirectoryRow Record {get{return Records.SelectedItem as DirectoryRow;}}
    PCNote Active {get{return Listing?PCNote.From(Record):Selected==null?null:PCNote.From(Selected);}}
    void EditEntry(PCNote item){
        if(item==null)return;
        List<PCNote> group;
        var note=notes.TryGetValue(item.Key,out group)?group.First():item.Copy();
        if(note.Id==null)note.Text="";
        OpenNotes(item.User?null:item.PC);
        if(item.User)Search.Text=item.Login;
        NotesView.BeginEdit(note);
    }
    void Toggle(PCNote item){
        if(item==null)return;
        PCNote saved;
        bool remove=favorites.TryGetValue(item.Key,out saved);
        if(remove&&saved.User&&!String.IsNullOrEmpty(saved.Text)&&Dialog.Show(this,
            "Убрать "+saved.Login+" из избранного и удалить заметку пользователя?","Избранное",
            MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        try{item.Starred(!remove);}
        catch(Exception ex){ReloadNotes();Dialog.Show(this,ex.Message,"Избранное");}
    }
    static string NetworkText(Station pc){
        return pc.Online+(pc.Latency.HasValue?"  ·  "+pc.Latency+" мс":"");
    }
    async Task CheckNetwork(Station pc){
        if(pc==null||checking||scan!=null)return;
        var state=ActiveScan;
        state.Checking=true;
        Refresh.IsEnabled=Ping.IsEnabled=Check.IsEnabled=false;
        Describe();
        try{
            await DirectoryReader.BoundedProbe(pc,false,System.Threading.CancellationToken.None,null,3200,true);
            Activity.Append(new PingEntry(pc));
            if(ActiveScan==state){
                Status.Text=pc.Name+"   ·   "+NetworkText(pc)+"   "+pc.Ip;
                if(!Listing)Filter();
            }
        }catch(Exception ex){Status.Text=pc.Name+"   ·   "+ex.Message;}
        finally{state.Checking=false;Ping.IsEnabled=Check.IsEnabled=scan==null&&!checking;UpdateRefresh();Describe();}
    }
    void Rate(Station pc,int score){
        try{
            Ratings.Save(pc.NoteKey,score);
            if(score==0)scores.Remove(pc.NoteKey);else scores[pc.NoteKey]=score;
            ApplyRating(pc);
            foreach(var row in computers.Rows.Concat(aisScan.Rows).Where(x=>String.Equals(x.NoteKey,pc.NoteKey,StringComparison.OrdinalIgnoreCase)))ApplyRating(row);
            UpdateRatingColumn();
            Table.Items.Refresh();
        }catch(Exception ex){Dialog.Show(this,ex.Message,"Оценка");}
    }
    void UpdateRatingColumn(){
        Table.Columns.Last().Visibility=rows.Any(pc=>pc.Rating.HasValue)?Visibility.Visible:Visibility.Collapsed;
    }
    void ApplyRating(Station pc){
        int score;
        pc.Rating=scores.TryGetValue(pc.NoteKey,out score)?(int?)score:null;
        pc.Notify();
    }
    static Image MenuIcon(string glyph){
        return new Image{Width=18,Height=18,Source=(ImageSource)Application.Current.FindResource("Glyph."+glyph)};
    }
    static MenuItem Command(string label,Action action,bool enabled=true,string glyph=null){
        var item=new MenuItem{Header=label,IsEnabled=enabled};
        if(glyph!=null)item.Icon=MenuIcon(glyph);
        item.Click+=(o,e)=>action();
        return item;
    }
    ContextMenu QuickMenu(PCNote item){
        var pc=item.PC;
        var menu=new ContextMenu();
        menu.Items.Add(Command("Проверить доступность",async()=>await CheckNetwork(pc),pc!=null&&!checking&&scan==null,"Ping"));
        menu.Items.Add(Command("Подключиться",()=>Desktop.Connect(pc),pc!=null,"Monitor"));
        var memo=new MenuItem{Header="Заметки + Избранное",Icon=MenuIcon("Note")};
        PCNote saved;
        favorites.TryGetValue(item.Key,out saved);
        memo.Items.Add(Command(!notes.ContainsKey(item.Key)?"Добавить заметку":"Изменить заметку",()=>EditEntry(item),true,notes.ContainsKey(item.Key)?"Edit":"NewNote"));
        memo.Items.Add(Command(saved==null?"В избранное":"Убрать из избранного",()=>Toggle(item),true,saved==null?"StarOutline":"Star"));
        menu.Items.Add(memo);
        var rating=new MenuItem{Header="Оценка",IsEnabled=pc!=null};
        for(int i=1;i<=5;i++){
            int score=i;
            var choice=Command(i+"   "+Ratings.Faces[i],()=>Rate(pc,score));
            int current;
            choice.IsChecked=scores.TryGetValue(pc.NoteKey,out current)&&current==score;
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
        var list=favorite?favorites.Values.Where(n=>n.Matches(text)).Select(FavoriteRow).ToList():
            records.Where(r=>String.Join(" ",r.Name,r.Login,r.Description,r.Type,r.State,r.Machine).IndexOf(text,StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
        Records.ItemsSource=list;
        if(previous!=null)Records.SelectedItem=list.FirstOrDefault(r=>{var entry=PCNote.From(r);return entry!=null&&entry.Key==previous.Key;});
        Counts.Text="Показано "+list.Count+" из "+(favorite?favorites.Count:records.Count);
        UpdateResults(list.Count);
        Describe();
    }
}
}
