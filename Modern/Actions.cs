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
    Dictionary<string,FavoriteEntry> favorites=new Dictionary<string,FavoriteEntry>(StringComparer.OrdinalIgnoreCase);
    bool Listing {get{return Compact||favorite;}}
    DirectoryRow Record {get{return Records.SelectedItem as DirectoryRow;}}
    FavoriteEntry Active {get{return Listing?FavoriteEntry.From(Record):Selected==null?null:FavoriteEntry.From(Selected);}}
    void Toggle(FavoriteEntry item){
        if(item==null)return;
        FavoriteEntry saved;
        bool remove=favorites.TryGetValue(item.Key,out saved);
        try{item.Starred(!remove);}
        catch(Exception ex){ReloadFavorites();Dialog.Show(this,ex.Message,Ui.T("Избранное"));}
    }
    static string NetworkText(Station pc){
        return pc.Online+(pc.Latency.HasValue?"  ·  "+pc.Latency+Ui.T(" мс"):"");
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
                Filter();
            }
        }catch(Exception ex){Status.Text=pc.Name+"   ·   "+ex.Message;}
        finally{state.Checking=false;Ping.IsEnabled=Check.IsEnabled=scan==null&&!checking;UpdateRefresh();Describe();}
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
    ContextMenu QuickMenu(FavoriteEntry item){
        var pc=item.PC;
        var menu=new ContextMenu();
        menu.Items.Add(Command(Ui.T("Проверить доступность"),async()=>await CheckNetwork(pc),pc!=null&&!checking&&scan==null,"Ping"));
        menu.Items.Add(Command(Ui.T("Подключиться"),()=>Desktop.Connect(pc),pc!=null,"Monitor"));
        FavoriteEntry saved;
        favorites.TryGetValue(item.Key,out saved);
        System.Net.IPAddress address;
        menu.Items.Add(Command(Ui.T("Скопировать IP-адрес"),()=>Clipboard.SetText(pc.Ip),pc!=null&&System.Net.IPAddress.TryParse(pc.Ip,out address),"Copy"));
        menu.Items.Add(Command(Ui.T("Скопировать имя компьютера"),()=>Clipboard.SetText(pc.Name),pc!=null&&!String.IsNullOrWhiteSpace(pc.Name),"Monitor"));
        menu.Items.Add(Command(saved==null?Ui.T("В избранное"):Ui.T("Убрать из избранного"),()=>Toggle(item),true,saved==null?"StarOutline":"Star"));
        return menu;
    }
    void BindRows(DataGrid grid){
        grid.PreviewMouseRightButtonDown+=(o,e)=>{
            var row=ItemsControl.ContainerFromElement(grid,e.OriginalSource as DependencyObject) as DataGridRow;
            if(row==null)return;
            e.Handled=true;
            var item=grid==Table?FavoriteEntry.From((Station)row.Item):FavoriteEntry.From(row.Item as DirectoryRow);
            if(item==null)return;
            var menu=QuickMenu(item);
            menu.PlacementTarget=row;menu.IsOpen=true;
        };
    }
    DirectoryRow FavoriteRow(FavoriteEntry n){
        var linked=records.FirstOrDefault(r=>r.Type=="user"&&n.User&&String.Equals(r.Domain,n.Domain,StringComparison.OrdinalIgnoreCase)&&String.Equals(r.Login,n.Login,StringComparison.OrdinalIgnoreCase));
        if(linked!=null){
            var entry=FavoriteEntry.From(linked);
            n=entry;
        }
        var pc=n.User?n.PC:rows.FirstOrDefault(s=>String.Equals(s.DeviceKey,n.Key,StringComparison.OrdinalIgnoreCase))??n.PC;
        if(!n.User&&pc!=null&&rows.Contains(pc)){
            var current=FavoriteEntry.From(pc);n=current;
        }
        return new DirectoryRow{Entry=n,Name=n.User?n.Person:n.Computer,Domain=n.Domain,Login=n.Login,
            Description=n.User?"":n.Person,Type=n.User?Ui.T("Пользователь"):Ui.T("ПК"),PC=pc,LinkHint=linked==null?Ui.T("ПК не найден"):linked.LinkHint};
    }
    void ShowList(string text){
        var previous=FavoriteEntry.From(Record);
        var list=favorite?favorites.Values.Where(n=>n.Matches(text)).Select(FavoriteRow).ToList():
            records.Where(r=>String.Join(" ",r.Name,r.Login,r.Description,r.Type,r.TypeLabel,r.State,r.Machine,r.Role,r.Department,r.Room,r.Telephone).IndexOf(text,StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
        list=list.Where(r=>MatchesFields(r.PC,r)).ToList();
        Records.ItemsSource=list;
        if(previous!=null)Records.SelectedItem=list.FirstOrDefault(r=>{var entry=FavoriteEntry.From(r);return entry!=null&&entry.Key==previous.Key;});
        Counts.Text=Ui.T("Показано ")+Records.Items.Count+Ui.T(" из ")+(favorite?favorites.Count:records.Count);
        UpdateResults(Records.Items.Count);
        Describe();
    }
}
}
