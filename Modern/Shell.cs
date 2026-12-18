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
    private HashSet<string> stars=new HashSet<string>(Desktop.Get("Stars").Split(new[]{','},StringSplitOptions.RemoveEmptyEntries),StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource scan;
    private bool monitor, favorite, loaded, checking;
    private int connectivity,finished;
    enum Page { Directory, Notes, Builder }
    Page page;
    bool inNotes {get{return page==Page.Notes;}}
    BuilderView builderView;

    private string directoryQuery="";
    private Station Selected {get{return Table.SelectedItem as Station;}}
    DirectoryScope scope;
    Branch Current {get{return Kind.SelectedItem as Branch;}}
    bool Compact {get{return Current!=null&&!Current.Machines;}}
    List<DirectoryRow> records=new List<DirectoryRow>();
    string loadError;
    Dictionary<string,List<PCNote>> notes=new Dictionary<string,List<PCNote>>(StringComparer.OrdinalIgnoreCase);
    void ReloadNotes(){
        try{
            var items=PCNote.All();
            notes=items.GroupBy(n=>n.Key,StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g=>g.Key,g=>g.ToList(),StringComparer.OrdinalIgnoreCase);
            if(inNotes)NotesView.SetItems(items);
            Filter();Describe();
        }catch(Exception ex){
            Status.Text="Не удалось прочитать заметки. "+ex.Message;
            if(inNotes)MessageBox.Show(this,Status.Text,"Заметки");
        }
    }
    void UpdateHeader(){
        var active=page==Page.Builder?Builder:inNotes?NotesButton:monitor?Monitor:favorite?Favorites:Machines;
        foreach(var button in new[]{Machines,Monitor,Favorites,NotesButton,Builder})
            button.Tag=button==active?"active":"";
        TitleText.Text=inNotes?"Заметки":Compact?(Current.Kind=="user"?"Пользователи":"Объекты AD"):
            monitor?"Контроль АИС":favorite?"Избранное":"Рабочие места";
        SearchHint.Text=inNotes?"Текст заметки, компьютер или домен":Compact?"Имя, логин или описание":"ПК, кабинет, IP, телефон, заметка";
        Search.ToolTip=SearchHint.Text;
        System.Windows.Automation.AutomationProperties.SetName(Search,"Поиск: "+SearchHint.Text);
    }
    void ShowPage(Page next){
        if(inNotes&&next!=Page.Notes){
            // Restore the query while the search handler still points to notes.
            Search.Text=directoryQuery;
        }
        page=next;
        BuilderHost.Visibility=next==Page.Builder?Visibility.Visible:Visibility.Collapsed;
        DirectoryAndNotes.Visibility=next==Page.Builder?Visibility.Collapsed:Visibility.Visible;
        DirectoryView.Visibility=DirectoryActions.Visibility=Status.Visibility=inNotes?Visibility.Collapsed:Visibility.Visible;
        NotesView.Visibility=inNotes?Visibility.Visible:Visibility.Collapsed;
        UpdateHeader();
    }
    void OpenBuilder(){
        if(page==Page.Builder||(inNotes&&!NotesView.CanLeave()))return;
        if(builderView==null){
            builderView=new BuilderView();
            BuilderHost.Content=builderView;
            builderView.ActivityChanged+=()=>{
                BuilderIcon.Text=builderView.Busy?"\uE895":"\uE90F";
                Builder.ToolTip=builderView.Activity.Text;
                BuilderIcon.SetResourceReference(TextBlock.ForegroundProperty,builderView.Busy?"DeskSignal":"Muted");
            };
        }
        ShowPage(Page.Builder);
        if(!builderView.Busy)builderView.Folder.Focus();
    }
    internal void OpenNotes(Station target){
        if(inNotes&&NotesView.Editing){
            if(target==null||!NotesView.CanLeave())return;
        }
        var query=target!=null?"":inNotes?Search.Text:directoryQuery;
        NotesView.Open(target,scope.Domain,query);
        ShowPage(Page.Notes);
        Search.Text=query;
        Search.Focus();Search.SelectAll();
    }
    void NavigateDirectory(bool ais,bool fav){
        if(page!=Page.Directory){
            if(inNotes&&!NotesView.CanLeave())return;
            ShowPage(Page.Directory);
            if(ais==monitor&&fav==favorite)return;
        }
        if(Compact&&scan==null){
            var first=Kind.Items.Cast<Branch>().FirstOrDefault(b=>b.Machines);
            if(first!=null)Kind.SelectedItem=first;
        }
        if(!Compact)Mode(ais,fav);
    }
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
    // Existing profiles stored only computer names. Bind them once to the configured domain.
    void QualifyFavorites(string domain){
        if(String.IsNullOrWhiteSpace(domain))return;
        var legacy=stars.Where(name=>!name.Contains('\\')).ToArray();
        if(legacy.Length==0)return;
        foreach(var name in legacy){
            stars.Remove(name);
            stars.Add(domain+"\\"+name);
        }
        Desktop.Save("Stars",String.Join(",",stars));
    }
    void Configure(){
        scope=DirectoryScope.Current();
        QualifyFavorites(scope.Domain);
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
        bool compact=Compact;
        if(compact)Mode(false,false);
        MachinesLabel.Text=compact?"Каталог AD":"Компьютеры";
        SidePanel.Visibility=Filters.Visibility=Table.Visibility=PrintersButton.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
        Records.Visibility=compact?Visibility.Visible:Visibility.Collapsed;
        Grid.SetColumnSpan(ResultPanel,compact?3:1);
        Favorites.IsEnabled=Monitor.IsEnabled=!compact;
        Disabled.IsEnabled=Current!=null&&Current.Kind!="all";
        if(!Disabled.IsEnabled)Disabled.IsChecked=false;
        Records.Columns[4].Visibility=Current!=null&&Current.Kind=="user"?Visibility.Collapsed:Visibility.Visible;
        UpdateHeader();
        Filter();
    }
    void HeaderSizeChanged(object sender,SizeChangedEventArgs e){
        BrandName.Visibility=e.NewSize.Width<1110?Visibility.Collapsed:Visibility.Visible;
    }
    void MinimizeClick(object sender,RoutedEventArgs e){SystemCommands.MinimizeWindow(this);}
    void MaximizeClick(object sender,RoutedEventArgs e){
        if(WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }
    void CloseClick(object sender,RoutedEventArgs e){SystemCommands.CloseWindow(this);}
    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int index);
    Thickness MaximizedFrame(){
        // The native frame includes the padded border. Both metrics are in device pixels.
        const int SM_CXSIZEFRAME=32, SM_CYSIZEFRAME=33, SM_CXPADDEDBORDER=92;
        int padding=GetSystemMetrics(SM_CXPADDEDBORDER);
        var scale=System.Windows.Media.VisualTreeHelper.GetDpi(this);
        double x=(GetSystemMetrics(SM_CXSIZEFRAME)+padding)/scale.DpiScaleX;
        double y=(GetSystemMetrics(SM_CYSIZEFRAME)+padding)/scale.DpiScaleY;
        return new Thickness(x,y,x,y);
    }
    protected override void OnStateChanged(EventArgs e){
        base.OnStateChanged(e);
        if(Workspace==null || WindowState==WindowState.Minimized)return;
        bool full=WindowState==WindowState.Maximized;
        // Windows places the invisible resize frame outside the work area when maximized.
        Workspace.Margin=full?MaximizedFrame():new Thickness(0);
        MaximizeWindow.Content=full?"\uE923":"\uE922";
        MaximizeWindow.ToolTip=full?"Восстановить":"Развернуть";
    }
    public Shell() {
        InitializeComponent();
        Identity.Text=System.Security.Principal.WindowsIdentity.GetCurrent().Name;
        double width;
        if(Double.TryParse(Desktop.Get("Width"),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out width)&&width>=MinWidth)Width=width;
        Width=Math.Min(SystemParameters.WorkArea.Width,Width);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        if(!SystemParameters.HighContrast){
            var uri=new Uri("/ADManager.Modern;component/SearchIBeam.cur",UriKind.Relative);
            using(var resource=Application.GetResourceStream(uri).Stream)
                Search.Cursor=new Cursor(resource,true);
            Search.ForceCursor=true;
        }
        SearchFrame.MouseLeftButtonDown+=(o,e)=>{if(!e.Handled)Search.Focus();};
        Search.TextChanged+=(o,e)=>{
            if(inNotes)NotesView.SearchFor(Search.Text);
            else{directoryQuery=Search.Text;Filter();}
        };
        NotesView.ClearQuery+=()=>Search.Clear();
        NotesView.EditingChanged+=editing=>SearchFrame.IsEnabled=NewNote.IsEnabled=!editing;
        NewNote.Click+=(o,e)=>NotesView.BeginEdit(null);
        ClearSearch.Click+=(o,e)=>{Search.Clear();Search.Focus();};
        Search.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape&&Search.Text.Length>0){Search.Clear();e.Handled=true;}};
        Table.SelectionChanged+=(o,e)=>Describe();
        Table.MouseDoubleClick+=(o,e)=>{if(Selected!=null && ItemsControl.ContainerFromElement(Table,e.OriginalSource as DependencyObject) is DataGridRow) Card(Selected);};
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
        PCNotes.Click+=(o,e)=>OpenNotes(Selected);
        NotesButton.Click+=(o,e)=>OpenNotes(null);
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
        Star.Click+=(o,e)=>{
            var s=Selected;
            if(!stars.Remove(s.NoteKey)) stars.Add(s.NoteKey);
            Desktop.Save("Stars",String.Join(",",stars)); Filter(); Describe();
        };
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
        Machines.Click+=(o,e)=>NavigateDirectory(false,false);
        Monitor.Click+=(o,e)=>NavigateDirectory(true,false);
        Favorites.Click+=(o,e)=>NavigateDirectory(false,true);
        Problems.Click+=(o,e)=>Filter();
        Target.Text=Desktop.Get("Version");Fixes.Text=Desktop.Get("Fixes");
        Target.TextChanged+=(o,e)=>Filter();Fixes.TextChanged+=(o,e)=>Filter();
        Builder.Click+=(o,e)=>OpenBuilder();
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
            if(builderView!=null&&!builderView.CanClose()){e.Cancel=true;return;}
            if(inNotes&&!NotesView.CanLeave()){e.Cancel=true;return;}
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
            if(e.Key==Key.F&&Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)){e.Handled=true;OpenNotes(null);return;}
            if(page==Page.Builder)return;
            if(inNotes&&e.Key==Key.F5){e.Handled=true;if(!NotesView.Editing)ReloadNotes();}
            else if(e.Key==Key.F5&&scan==null) {e.Handled=true;await Load();}
            else if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){Search.Focus();Search.SelectAll();e.Handled=true;}
            else if(!inNotes&&e.Key==Key.F8&&Selected!=null){Desktop.Connect(Selected);e.Handled=true;}
        };
    }
    void OnPreferences(){
        ConnectionLabel.Text=Desktop.UseVnc?"Подключиться · VNC":"Подключиться";
        var next=DirectoryScope.Current();
        if(next.Domain==scope.Domain&&next.Root==scope.Root&&next.Pattern==scope.Pattern&&next.Branches==scope.Branches&&next.Legacy==scope.Legacy)return;
        if(scan!=null){scan.Cancel();return;}
        Configure();
    }
    void Mode(bool ais,bool fav) {
        monitor=ais;favorite=fav;
        connectivity=0;
        UpdateHeader();
        Baseline.Visibility=ais?Visibility.Visible:Visibility.Collapsed;
        for(int i=3;i<10;i++) Table.Columns[i].Visibility=(i<7? !ais:ais)?Visibility.Visible:Visibility.Collapsed;
        Filter();
        if(ais) Status.Text="Нажмите «Обновить» для чтения версий и отчётов FixBuilder. Сравнение по отчёту не подтверждает целостность файлов.";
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
        var s=Selected;
        Details.Visibility=s==null?Visibility.Collapsed:Visibility.Visible;
        NoSelection.Visibility=s==null?Visibility.Visible:Visibility.Collapsed;
        if(s==null)return;
        List<PCNote> savedNotes;
        PCNotes.Content=notes.TryGetValue(s.NoteKey,out savedNotes)?"Заметки о ПК   ·   "+savedNotes.Count:"+  Заметка о ПК";
        OwnerName.Text=Present(s.Owner);
        Computer.Text=s.Name;
        Network.Text=s.Online+(s.Latency.HasValue?"  ·  "+s.Latency+" мс":"");
        Network.SetResourceReference(TextBlock.ForegroundProperty,s.Online=="В сети"?"Good":"Muted");
        Network.ToolTip=s.NetworkHint;
        IpValue.Text=Present(s.Ip);CopyIp.IsEnabled=!String.IsNullOrEmpty(s.Ip);
        Contact.Text="Каб. "+Present(s.Location)+"     Тел. "+Present(s.Phone);
        OSValue.Text=Present(s.Os);
        AisValue.Text=Present(s.Version);
        FixValue.Text=Present(s.Patches);
        AisError.Text=s.Error;
        Star.Content=stars.Contains(s.NoteKey)?"\uE735":"\uE734";
        Star.ToolTip=stars.Contains(s.NoteKey)?"Убрать из избранного":"В избранное";
        RestartWindow.Configure(Restart,s);
    }
    bool VisibleInScope(Station s,string text){
        List<PCNote> memo;
        return (!favorite||stars.Contains(s.NoteKey))&&(!monitor||Problems.IsChecked!=true||s.State!="Совпадает")&&
            (text.Length==0||String.Join(" ",s.Name,s.Owner,s.Ip,s.Location,s.Phone,s.Os,s.Version).IndexOf(text,StringComparison.CurrentCultureIgnoreCase)>=0||notes.TryGetValue(s.NoteKey,out memo)&&memo.Any(n=>n.Matches(text)));
    }
    bool NoAnswer(Station s){return s.Online=="Нет ICMP"||s.Online=="Ошибка DNS";}
    void Filter(){
        string text=directoryQuery.Trim();
        if(Compact){
            var visible=records.Where(r=>String.Join(" ",r.Name,r.Login,r.Description,r.Type,r.State).IndexOf(text,StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
            Records.ItemsSource=visible;
            Counts.Text="Показано "+visible.Count+" из "+records.Count;
            Empty.Visibility=visible.Count==0?Visibility.Visible:Visibility.Collapsed;
            EmptyTitle.Text=loadError??(scan!=null?"Чтение AD…":loaded?(records.Count==0?"Ветка пуста":"Нет совпадений"):Office.IsReadOnly?"Загрузите ветку":"Введите подразделение");
            EmptyHint.Text=loadError!=null?"Проверьте код подразделения и путь в настройках.":loaded?(records.Count==0?"В этой области AD нет объектов по заданным условиям.":"Проверьте фильтры и выбранную ветку."):"Enter или F5 для загрузки.";
            return;
        }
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
        bool noStars=favorite&&!rows.Any(s=>stars.Contains(s.NoteKey));
        EmptyTitle.Text=scan!=null?"Идёт проверка":!loaded?Office.IsReadOnly?"Загрузите ветку":"Введите подразделение":rows.Count==0?"Нет устройств в AD":noStars?"Нет избранных ПК":"Нет совпадений";
        EmptyHint.Text=scan!=null?"Подходящие компьютеры появятся здесь.":!loaded?"Нажмите «Обновить» или F5, чтобы загрузить список из AD.":rows.Count==0?"Проверьте подразделение, ветку и флажок отключённых записей.":noStars?"Нажмите звезду рядом с именем ПК в разделе «Компьютеры».":"Проверьте строку поиска, подразделение и фильтры.";
        if(loadError!=null){EmptyTitle.Text=loadError;EmptyHint.Text="Проверьте код подразделения и путь в настройках.";}
    }
    async Task Load() {
        if(scan!=null||checking||Current==null)return;
        string code=Office.IsReadOnly?"":Office.Text.Trim(),suffix;
        var branch=Current;
        try{suffix=scope.Suffix(code);}catch(Exception ex){Status.Text=ex.Message;return;}
        string path=scope.Domain+"/"+DirectoryScope.Nodes(branch.Path)+suffix;
        var users=Kind.Items.Cast<Branch>().FirstOrDefault(b=>b.Kind=="user");
        string profiles=scope.Domain+"/"+DirectoryScope.Nodes(users==null?"Users":users.Path)+suffix;
        bool disabled=Disabled.IsChecked==true,ais=monitor||DirectoryScope.Ini("LoadAISPromVersion")!="0";
        if(!Office.IsReadOnly)Desktop.Save("Office",code);
        loadError=null;records.Clear();
        scan=new CancellationTokenSource();var token=scan.Token;
        Refresh.IsEnabled=Prefs.IsEnabled=Office.IsEnabled=Kind.IsEnabled=Disabled.IsEnabled=Check.IsEnabled=false;
        Stop.IsEnabled=true; Stop.Visibility=Visibility.Visible;Refresh.Visibility=Visibility.Collapsed;
        finished=0;loaded=false;ScanProgress.Value=0;ScanProgress.IsIndeterminate=true;
        try {
            Status.Text="Чтение Active Directory…";rows=new List<Station>();Filter();
            if(!branch.Machines){
                records=await Task.Run(()=>DirectoryScope.ReadRows(path,branch.Kind=="user",disabled,token));
                token.ThrowIfCancellationRequested();
                loaded=true;Status.Text="Объектов в AD   "+records.Count+"   ·   "+path;return;
            }
            rows=await Task.Run(()=>DirectoryReader.Load(path,profiles,disabled,branch.Kind=="pc",token));
            loaded=true;
            ScanProgress.IsIndeterminate=false;ScanProgress.Maximum=Math.Max(1,rows.Count);
            token.ThrowIfCancellationRequested();Filter();
            var queue=new Queue<Station>(rows);
            await Task.WhenAll(Enumerable.Range(0,8).Select(i=>Worker(queue,ais,token)));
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
    async Task Worker(Queue<Station> queue,bool ais,CancellationToken token) {
        while(queue.Count>0&&!token.IsCancellationRequested) {
            var s=queue.Dequeue();
            await Update(s,ais,token);
            if(token.IsCancellationRequested)break;
            if(ReferenceEquals(s,Selected))Describe();
            ScanProgress.Value=++finished;
            if(finished%12==0||rows.Count<25){Filter();Describe();Status.Text="Проверено "+finished+" из "+rows.Count;}
        }
    }
    static async Task Update(Station s,bool ais,CancellationToken token) {
        var copy=s.Copy();
        try {await Task.Run(()=>DirectoryReader.Probe(copy,ais));}
        catch(Exception ex){copy.Error=ex.Message;copy.Online="Ошибка";}
        if(!token.IsCancellationRequested)s.Apply(copy);
    }
    List<string> CsvSnapshot(){
        var lines=new List<string>();
        if(Compact){
            lines.Add("Имя;Логин;Описание;Состояние;Тип");
            foreach(var r in Records.Items.Cast<DirectoryRow>())
                lines.Add(String.Join(";",new[]{r.Name,r.Login,r.Description,r.State,r.Type}.Select(Cell)));
        }else{
            lines.Add("Компьютер;Связь;Описание;Кабинет;IP;Телефон;ОС;Версия;Фиксы;Проверка");
            foreach(var s in Table.Items.Cast<Station>())
                lines.Add(String.Join(";",new[]{s.Name,s.Online,s.Owner,s.Location,s.Ip,s.Phone,s.Os,s.Version,s.Patches,s.State}.Select(Cell)));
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
