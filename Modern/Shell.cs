using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Runtime.InteropServices;
using System.Windows.Data;

namespace Modern {
public partial class Shell:Window {
    private List<Station> rows=new List<Station>();
    private bool aisRequested;
    private CancellationTokenSource scan;
    private bool monitor, favorite, loaded, checking;
    private int connectivity,finished;
    private Station Selected {get{return Table.SelectedItem as Station;}}
    DirectoryScope scope;
    Branch Current {get{return Kind.SelectedItem as Branch;}}
    bool Compact {get{return Current!=null&&!Current.Machines;}}
    List<DirectoryRow> records=new List<DirectoryRow>();
    string loadError;
    void OpenPrinters(){
        if(Current==null||Compact)return;
        try{
            string path=scope.Domain+"/"+DirectoryScope.Nodes(Current.Path)+scope.Suffix(Office.IsReadOnly?"":Office.Text.Trim());
            string key=path.ToUpperInvariant()+(Disabled.IsChecked==true?"|disabled":"");
            var existing=Application.Current.Windows.OfType<Printers>().FirstOrDefault(w=>w.ScopeId==key);
            if(existing!=null){
                if(existing.WindowState==WindowState.Minimized)existing.WindowState=WindowState.Normal;
                existing.Activate();
                if(loaded)existing.UpdateTargets(rows.Select(x=>x.Copy()).ToList());
                return;
            }
            new Printers(loaded?rows.Select(x=>x.Copy()).ToList():new List<Station>(),Office.Text+"   /   "+Current.Path,key).Show();
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"Принтеры");}
    }
    void Configure(){
        scope=DirectoryScope.Current();
        DomainName.Text=String.IsNullOrWhiteSpace(scope.Domain)?"Укажите в настройках":scope.Domain;
        Office.IsReadOnly=!scope.Pattern.Contains("{код}");
        Office.ToolTip="Подразделение";
        if(Office.IsReadOnly)Office.Text=scope.Pattern.Length==0?"Корень":scope.Pattern;
        else Office.Text=DirectoryScope.LastCode();
        Kind.ItemsSource=Branch.Parse(scope.Branches);
        Kind.SelectedIndex=0;
        ConnectionLabel.Text=Desktop.UseVnc?"Подключиться · VNC":"Подключиться";
    }
    void SwitchBranch(){
        InvalidateScope();
        Mode(false,false);
        Disabled.IsEnabled=Current!=null&&Current.Kind!="all";
        if(!Disabled.IsEnabled)Disabled.IsChecked=false;
    }
    public Shell() {
        InitializeComponent();
        Identity.Text=System.Security.Principal.WindowsIdentity.GetCurrent().Name;
        double width;
        if(Double.TryParse(Desktop.Get("Width"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out width)&&width>=MinWidth)Width=width;
        Width=Math.Min(SystemParameters.WorkArea.Width,Width);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        SearchFrame.MouseLeftButtonDown+=(o,e)=>{if(!e.Handled)Search.Focus();};
        Search.TextChanged+=(o,e)=>Filter();
        ClearSearch.Click+=(o,e)=>{Search.Clear();Search.Focus();};
        Search.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape&&Search.Text.Length>0){Search.Clear();e.Handled=true;}};
        Search.ToolTip="Поиск по компьютеру, ФИО, IP, телефону и кабинету";
        Table.SelectionChanged+=(o,e)=>Describe();
        Table.MouseDoubleClick+=(o,e)=>{if(e.ChangedButton==MouseButton.Left&&Selected!=null && ItemsControl.ContainerFromElement(Table,e.OriginalSource as DependencyObject) is DataGridRow) Card(Selected);};
        More.Click+=(o,e)=>Card(Selected);
        Connect.Click+=(o,e)=>Desktop.Connect(Selected);
        ChooseConnection.Click+=(o,e)=>{
            var menu=new ContextMenu{PlacementTarget=ChooseConnection,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom};
            foreach(var method in new[]{"Configuration Manager","VNC"}){
                var item=new MenuItem{Header=method};
                item.Click+=(sender,args)=>Desktop.Connect(Selected,method=="VNC");
                menu.Items.Add(item);
            }
            menu.IsOpen=true;
        };
        PrintersButton.Click+=(o,e)=>OpenPrinters();
        BindRows(Table);BindRows(Records);
        Records.SelectionChanged+=(o,e)=>Describe();
        PCNotes.Click+=RecordNote_Click;
        NotesButton.Click+=(o,e)=>{Mode(false,true);Search.Focus();Search.SelectAll();};
        Records.MouseDoubleClick+=(o,e)=>{
            if(e.ChangedButton==MouseButton.Left&&ItemsControl.ContainerFromElement(Records,e.OriginalSource as DependencyObject) is DataGridRow)
                PCNote.Edit(this,Active);
        };
        Files.Click+=(o,e)=>new Exchange(Selected).Show();
        ShowAll.Click+=(o,e)=>{connectivity=0;Filter();};
        ShowOnline.Click+=(o,e)=>{connectivity=1;Filter();};
        ShowOffline.Click+=(o,e)=>{connectivity=2;Filter();};
        Extra.Click+=(o,e)=>{
            Extra.ContextMenu.PlacementTarget=Extra;
            Extra.ContextMenu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;
            Extra.ContextMenu.IsOpen=true;
        };
        Restart.Click+=(o,e)=>RestartWindow.Open(Selected);
        CopyIp.Click+=(o,e)=>{
            if(Selected!=null&&!String.IsNullOrEmpty(Selected.Ip)){
                Clipboard.SetText(Selected.Ip);
                Status.Text="IP скопирован • "+Selected.Name;
            }
        };
        Star.Click+=Star_Click;
        Check.Click+=async(o,e)=>{
            var s=Selected;
            if(s==null||checking||scan!=null)return;
            checking=true;
            Refresh.IsEnabled=Check.IsEnabled=false;
            try{
                await Update(s,true,CancellationToken.None);
                if(rows.Contains(s)){Filter();Describe();}
            }finally{
                checking=false;
                Refresh.IsEnabled=Check.IsEnabled=scan==null;
            }
        };
        Machines.Click+=(o,e)=>{if(Compact&&scan==null){var first=Kind.Items.Cast<Branch>().FirstOrDefault(b=>b.Machines);if(first!=null)Kind.SelectedItem=first;}if(!Compact)Mode(false,false);};
        Monitor.Click+=async(o,e)=>{
            if(monitor||checking)return;
            Mode(true,false);
            if(scan==null)await Load();
            else aisRequested=true;
        };
        Favorites.Click+=(o,e)=>{Mode(false,true);Search.Clear();ReloadNotes();};
        Problems.Click+=(o,e)=>Filter();
        Target.Text=Desktop.Get("Version");Fixes.Text=Desktop.Get("Fixes");
        Target.TextChanged+=(o,e)=>Filter();Fixes.TextChanged+=(o,e)=>Filter();
        Builder.Click+=(o,e)=>new BuilderWindow().Show();
        if(!Desktop.HasClassic){
            foreach(var entry in new[]{Legacy,Book,Phones}){
                entry.IsEnabled=false;
                entry.ToolTip="Требуется дополнительный модуль AD_manager.exe";
                System.Windows.Controls.ToolTipService.SetShowOnDisabled(entry,true);
            }
        }
        Legacy.Click+=(o,e)=>Desktop.Legacy("");
        Book.Click+=(o,e)=>Desktop.Legacy("telbook");
        Phones.Click+=(o,e)=>Desktop.Legacy("ip");
        History.Click+=(o,e)=>Desktop.Journal();
        Theme.Click+=(o,e)=>{
            bool dark=Desktop.Get("Theme")!="dark";
            Desktop.Save("Theme",dark?"dark":"light");Desktop.Palette(dark);
        };
        Prefs.Click+=(o,e)=>Desktop.Preferences();
        Export.Click+=(o,e)=>Csv();
        Refresh.Click+=async(o,e)=>await Load();
        Stop.Click+=(o,e)=>{if(scan!=null)scan.Cancel();Status.Text="Ожидание завершения текущих запросов…";};
        Closing+=(o,e)=>{
            if(scan!=null) scan.Cancel();
            Desktop.Save("Version",Target.Text); Desktop.Save("Fixes",Fixes.Text);
            Desktop.Save("Width",RestoreBounds.Width.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Desktop.Save("AdminColumns",String.Join(",",Table.Columns.Select(c=>c.Width.IsStar?0:(int)c.ActualWidth)));
        };
        var widths=Desktop.Get("AdminColumns").Split(',');
        for(int i=0;i<Math.Min(widths.Length,Table.Columns.Count);i++) {
            int value; if(Int32.TryParse(widths[i],out value)&&value>=45&&value<=900) Table.Columns[i].Width=value;
        }
        Mode(false,false);Describe();
        Status.Text="Введите подразделение и нажмите Enter. Двойной щелчок открывает карточку.";
        Office.ToolTipOpening+=(o,e)=>Office.ToolTip=Office.IsReadOnly?"Фиксированный путь · "+Office.Text:"Введите код и нажмите Enter. "+Office.Text;
        Office.TextChanged+=(o,e)=>InvalidateScope();
        Office.KeyDown+=async(o,e)=>{if(e.Key==Key.Enter&&scan==null){e.Handled=true;await Load();}};
        Kind.SelectionChanged+=(o,e)=>SwitchBranch();
        Disabled.Click+=(o,e)=>InvalidateScope();
        Configure();
        ReloadNotes();
        PCNote.ChangedNotes+=ReloadNotes;
        Closed+=(o,e)=>PCNote.ChangedNotes-=ReloadNotes;
        Desktop.SettingsChanged+=OnPreferences;
        Closed+=(o,e)=>Desktop.SettingsChanged-=OnPreferences;
        PreviewKeyDown+=async(o,e)=>{
            if(e.Key==Key.F5&&scan==null) {e.Handled=true;await Load();}
            else if(e.Key==Key.F&&Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)){e.Handled=true;Mode(false,true);Search.Focus();Search.SelectAll();}
            else if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){Search.Focus();Search.SelectAll();e.Handled=true;}
            else if(e.Key==Key.F8&&Active!=null&&Active.PC!=null){Desktop.Connect(Active.PC);e.Handled=true;}
        };
    }
    void RecordNote_Click(object sender,RoutedEventArgs e){PCNote.Edit(this,Active);}
    void Star_Click(object sender,RoutedEventArgs e){Toggle(Active);}
    void OnPreferences(){
        ConnectionLabel.Text=Desktop.UseVnc?"Подключиться · VNC":"Подключиться";
        var next=DirectoryScope.Current();
        if(next.Domain==scope.Domain&&next.Root==scope.Root&&next.Pattern==scope.Pattern&&next.Branches==scope.Branches&&next.Legacy==scope.Legacy)return;
        if(scan!=null){scan.Cancel();return;}
        Configure();ReloadNotes();
    }
    void Mode(bool ais,bool fav) {
        monitor=ais;favorite=fav;
        connectivity=0;
        foreach(var button in new[]{Machines,Monitor,Favorites})
            button.Tag=button==(ais?Monitor:fav?Favorites:Machines)?"active":"";
        MachinesLabel.Text=Compact?"Каталог AD":"Компьютеры";
        Monitor.IsEnabled=!Compact;
        SidePanel.Visibility=Listing?Visibility.Collapsed:Visibility.Visible;
        Grid.SetColumnSpan(ResultPanel,Listing?3:1);
        SearchHint.Text=fav?"Имя, домен, логин, заметка":Compact?"Имя, логин или описание":"ПК, кабинет, IP, телефон, заметка";
        Search.ToolTip=SearchHint.Text;
        Filters.Visibility=Table.Visibility=PrintersButton.Visibility=Listing?Visibility.Collapsed:Visibility.Visible;
        Records.Visibility=Listing?Visibility.Visible:Visibility.Collapsed;
        Records.Columns[2].Visibility=Records.Columns[3].Visibility=fav?Visibility.Collapsed:Visibility.Visible;
        Records.Columns[4].Visibility=fav||Current!=null&&Current.Kind!="user"?Visibility.Visible:Visibility.Collapsed;
        Records.Columns[5].Visibility=Records.Columns[6].Visibility=Records.Columns[7].Visibility=fav?Visibility.Visible:Visibility.Collapsed;
        TitleText.Text=ais?"Контроль АИС":fav?"Избранное":Compact?(Current.Kind=="user"?"Пользователи":"Объекты AD"):"Рабочие места";
        Baseline.Visibility=ais?Visibility.Visible:Visibility.Collapsed;
        for(int i=3;i<10;i++) Table.Columns[i].Visibility=(i<7? !ais:ais)?Visibility.Visible:Visibility.Collapsed;
        Filter();
        Describe();
        if(fav)Status.Text="Избранное всех доменов • локальные данные";
    }
    void InvalidateScope(){
        if(scan!=null)return;
        loadError=null;records.Clear();
        connectivity=0;
        loaded=false;
        rows=new List<Station>();
        finished=0;ScanProgress.Value=0;
        Table.SelectedItem=null;
        Describe();Filter();
        Status.Text="Область поиска изменилась. Нажмите «Обновить».";
    }
    static string Present(string s){return String.IsNullOrWhiteSpace(s)?"—":s;}
    void Describe(){
        var s=Listing?null:Selected;
        Details.Visibility=s==null?Visibility.Collapsed:Visibility.Visible;
        NoSelection.Visibility=(Listing?Record==null:s==null)?Visibility.Visible:Visibility.Collapsed;
        if(s==null)return;
        PCNote saved;
        PCNotes.Content=notes.TryGetValue(s.NoteKey,out saved)&&saved.Text!=""?"Заметки о ПК   ·   1":"+  Заметка о ПК";
        OwnerName.Text=Present(s.Owner);
        Computer.Text=s.Name;
        Network.Text=NetworkText(s);
        Network.SetResourceReference(TextBlock.ForegroundProperty,s.Online=="В сети"?"Good":"Muted");
        Network.ToolTip=s.NetworkHint;
        IpValue.Text=Present(s.Ip);CopyIp.IsEnabled=!String.IsNullOrEmpty(s.Ip);
        Contact.Text="Каб. "+Present(s.Location)+"     Тел. "+Present(s.Phone);
        OSValue.Text=Present(s.Os);
        AisValue.Text=Present(s.Version);
        FixValue.Text=Present(s.Patches);
        AisError.Text=s.Error;
        SetStar(Star,notes.ContainsKey(s.NoteKey));
        RestartWindow.Configure(Restart,s);
    }
    bool VisibleInScope(Station s,string text){
        PCNote memo;
        return (!monitor||Problems.IsChecked!=true||s.State!="Совпадает")&&
            (text.Length==0||String.Join(" ",s.Name,s.Owner,s.Ip,s.Location,s.Phone,s.Os,s.Version).IndexOf(text,StringComparison.CurrentCultureIgnoreCase)>=0||notes.TryGetValue(s.NoteKey,out memo)&&memo.Matches(text));
    }
    bool NoAnswer(Station s){return s.Online=="Нет ICMP"||s.Online=="Ошибка DNS";}
    void Filter(){
        string text=Search.Text.Trim();
        if(Listing){ShowList(text);return;}
        UpdateRatingColumn();
        int total=0,online=0,offline=0,match=0;
        var allowed=new HashSet<Station>();
        foreach(var s in rows) {
            var state=s.Compare(Target.Text.Trim(),Fixes.Text.Trim());
            if(s.State!=state){s.State=state;s.Notify();}
            if(!VisibleInScope(s,text))continue;
            total++;
            if(s.Online=="В сети")online++;
            if(NoAnswer(s))offline++;
            if(connectivity==1&&s.Online!="В сети"||connectivity==2&&!NoAnswer(s))continue;
            if(s.State=="Совпадает")match++;
            allowed.Add(s);
        }
        if(Table.ItemsSource!=rows)Table.ItemsSource=rows;
        var saved=Selected;
        var view=CollectionViewSource.GetDefaultView(rows);
        view.Filter=item=>allowed.Contains((Station)item);
        if(saved!=null&&allowed.Contains(saved)&&Selected!=saved)Table.SelectedItem=saved;
        ShowAll.Content="Все   "+total; ShowOnline.Content="В сети   "+online;ShowOffline.Content="Без ответа   "+offline;
        ShowAll.Tag=connectivity==0?"active":""; ShowOnline.Tag=connectivity==1?"active":""; ShowOffline.Tag=connectivity==2?"active":"";
        Counts.Text=monitor?"Совпадает "+match:"Показано "+allowed.Count+" из "+rows.Count;
        Empty.Visibility=allowed.Count==0?Visibility.Visible:Visibility.Collapsed;
        EmptyTitle.Text=scan!=null?"Идёт проверка":!loaded?Office.IsReadOnly?"Загрузите ветку":"Введите подразделение":rows.Count==0?"Нет устройств в AD":"Нет совпадений";
        EmptyHint.Text=scan!=null?"Подходящие компьютеры появятся здесь.":!loaded?"Нажмите «Обновить» или F5, чтобы загрузить список из AD.":rows.Count==0?"Проверьте подразделение, ветку и флажок отключённых записей.":"Проверьте строку поиска, подразделение и фильтры.";
        if(loadError!=null){EmptyTitle.Text=loadError;EmptyHint.Text="Проверьте код подразделения и путь в настройках.";}
    }
    async Task Load() {
        if(scan!=null||checking||Current==null)return;
        if(favorite){ReloadNotes();return;}
        string code=Office.IsReadOnly?"":Office.Text.Trim(),suffix;
        var branch=Current;
        string path="";
        var users=Kind.Items.Cast<Branch>().FirstOrDefault(b=>b.Kind=="user");
        bool disabled=Disabled.IsChecked==true;
        aisRequested=monitor;
        loadError=null;records.Clear();
        scan=new CancellationTokenSource();var token=scan.Token;
        Refresh.IsEnabled=Prefs.IsEnabled=Office.IsEnabled=Kind.IsEnabled=Disabled.IsEnabled=Check.IsEnabled=false;
        Stop.IsEnabled=true; Stop.Visibility=Visibility.Visible;Refresh.Visibility=Visibility.Collapsed;
        finished=0;loaded=false;ScanProgress.Value=0;ScanProgress.IsIndeterminate=true;
        try {
            Status.Text="Чтение Active Directory…";
            try{
                var config=scope;
                var route=await Task.Run(()=>Tuple.Create(config.Suffix(code),DirectoryScope.Ini("LoadAISPromVersion")!="0"));
                suffix=route.Item1;aisRequested|=route.Item2;
            }catch(Exception ex){Status.Text=ex.Message;return;}
            token.ThrowIfCancellationRequested();
            path=scope.Domain+"/"+DirectoryScope.Nodes(branch.Path)+suffix;
            string profiles=scope.Domain+"/"+DirectoryScope.Nodes(users==null?"Users":users.Path)+suffix;
            if(!Office.IsReadOnly)Desktop.Save("Office",code);
            rows=new List<Station>();Filter();
            if(!branch.Machines){
                var paths=Kind.Items.Cast<Branch>().Where(b=>b.Kind=="pc").Select(b=>scope.Domain+"/"+DirectoryScope.Nodes(b.Path)+suffix).ToArray();
                string warning="";
                records=await Task.Run(()=>{
                    var result=DirectoryScope.ReadRows(path,branch.Kind=="user",disabled,token);
                    if(!disabled&&result.Any(r=>r.Type=="user")){
                        try{
                            var machines=paths.SelectMany(p=>DirectoryReader.Load(p,profiles,false,true,token)).ToList();
                            DirectoryRow.Link(result,machines);
                        }catch(COMException ex){warning="Связь с ПК не определена • "+ex.Message;}
                    }
                    return result;
                });
                token.ThrowIfCancellationRequested();
                loaded=true;Status.Text=warning!=""?warning:"Объектов в AD   "+records.Count+"   ·   "+path;return;
            }
            rows=await Task.Run(()=>DirectoryReader.Load(path,profiles,disabled,branch.Kind=="pc",token));
            foreach(var pc in rows)ApplyRating(pc);
            loaded=true;
            ScanProgress.IsIndeterminate=false;ScanProgress.Maximum=Math.Max(1,rows.Count);
            token.ThrowIfCancellationRequested();Filter();
            await Poll(token,Update);
            token.ThrowIfCancellationRequested();
            Status.Text="Обновлено в "+DateTime.Now.ToShortTimeString()+" • "+path;
        } catch(OperationCanceledException){
            foreach(var item in rows.Where(x=>x.Online=="Ожидание")){item.Online="Остановлено";item.Notify();}
            Status.Text="Обновление остановлено.";
        }
          catch(COMException ex){
              loadError=ex.ErrorCode==unchecked((int)0x80072030)?"Ветка не найдена":"Ошибка чтения AD";
              Status.Text=loadError+"   ·   "+path+"   ·   "+ex.Message;
          }
          catch(Exception ex){loadError="Ошибка загрузки";Status.Text="Ошибка • "+ex.Message;}
        finally {
            scan.Dispose();scan=null;
            Refresh.IsEnabled=Prefs.IsEnabled=Office.IsEnabled=Kind.IsEnabled=Disabled.IsEnabled=Check.IsEnabled=true;
            Disabled.IsEnabled=branch.Kind!="all";

            OnPreferences();
            Stop.IsEnabled=false;Stop.Visibility=Visibility.Collapsed;Refresh.Visibility=Visibility.Visible;
            ScanProgress.IsIndeterminate=false;ScanProgress.Value=0;Filter();Describe();
        }
    }
    // Each station gets one network probe. A late switch only adds missing AIS reads.
    delegate Task ProbeStation(Station pc,bool ais,CancellationToken token,bool onlyAis);
    async Task Poll(CancellationToken token,ProbeStation probe){
        var queue=new Queue<Station>(rows);
        var pending=new Queue<Station>();
        await Task.WhenAll(Enumerable.Range(0,8).Select(i=>Worker(queue,pending,token,probe)));
        if(aisRequested&&pending.Count>0&&!token.IsCancellationRequested){
            finished=rows.Count-pending.Count;
            Status.Text="Чтение АИС для ранее проверенных ПК…";
            await Task.WhenAll(Enumerable.Range(0,8).Select(i=>Worker(pending,null,token,probe)));
        }
    }
    async Task Worker(Queue<Station> queue,Queue<Station> pending,CancellationToken token,ProbeStation probe) {
        while(queue.Count>0&&!token.IsCancellationRequested) {
            var s=queue.Dequeue();
            bool ais=aisRequested;
            await probe(s,ais,token,pending==null);
            if(!ais)pending.Enqueue(s);
            if(token.IsCancellationRequested)break;
            if(ReferenceEquals(s,Selected))Describe();
            ScanProgress.Value=++finished;
            if(!favorite&&(finished%12==0||rows.Count<25)){Filter();Describe();Status.Text="Проверено "+finished+" из "+rows.Count;}
        }
    }
    static async Task Update(Station s,bool ais,CancellationToken token,bool onlyAis=false) {
        var copy=s.Copy();
        try {await Task.Run(()=>{if(onlyAis)DirectoryReader.ReadAis(copy);else DirectoryReader.Probe(copy,ais);});}
        catch(Exception ex){copy.Error=ex.Message;if(!onlyAis)copy.Online="Ошибка";}
        if(!token.IsCancellationRequested)s.Apply(copy);
    }
    List<string> CsvSnapshot(){
        var lines=new List<string>();
        if(favorite){
            lines.Add("Имя;Логин;Тип;Компьютер;Домен;Заметка");
            foreach(var r in Records.Items.Cast<DirectoryRow>())
                lines.Add(String.Join(";",new[]{r.Name,r.Login,r.Type,r.Machine,r.Domain,r.Memo}.Select(Cell)));
        }else if(Compact){
            lines.Add("Имя;Логин;Описание;Состояние;Тип");
            foreach(var r in Records.Items.Cast<DirectoryRow>())
                lines.Add(String.Join(";",new[]{r.Name,r.Login,r.Description,r.State,r.Type}.Select(Cell)));
        }else{
            lines.Add("Компьютер;Связь;Описание;Кабинет;IP;Телефон;ОС;Версия;Фиксы;Проверка;Оценка");
            foreach(var s in Table.Items.Cast<Station>())
                lines.Add(String.Join(";",new[]{s.Name,s.Online,s.Owner,s.Location,s.Ip,s.Phone,s.Os,s.Version,s.Patches,s.State,s.Rating.ToString()}.Select(Cell)));
        }
        return lines;
    }
    void Csv(){
        // The modal dialog can dispatch progress callbacks which change the visible rows.
        var lines=CsvSnapshot();
        var dlg=new Microsoft.Win32.SaveFileDialog{Filter="CSV|*.csv",FileName="AD-Manager.csv"};
        if(dlg.ShowDialog(this)!=true)return;
        try{
            File.WriteAllLines(dlg.FileName,lines,new UTF8Encoding(true));
            Status.Text="Сохранено строк в CSV: "+(lines.Count-1);
        }catch(UnauthorizedAccessException ex){MessageBox.Show(this,"Нет прав на запись. "+ex.Message,"Экспорт CSV");}
         catch(IOException ex){MessageBox.Show(this,"Не удалось сохранить файл. "+ex.Message,"Экспорт CSV");}
    }
    static string Cell(string value) {
        string t=(value??"").Trim();
        if(t.Length>0&&"=+-@".Contains(t[0])) t="'"+t;
        return "\""+t.Replace("\"","\"\"")+"\"";
    }
    void Card(Station s) {
        if(s!=null)new StationCard(s).Show();
    }
}
}
