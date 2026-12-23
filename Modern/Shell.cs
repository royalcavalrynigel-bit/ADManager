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
    sealed class ScanState {
        internal List<Station> Rows=new List<Station>();
        internal CancellationTokenSource Source;
        internal string Error,Status="",Query="";
        internal bool Loaded,Checking;
        internal int Finished,Connectivity;
        internal Station Selection;
    }
    ScanState computers=new ScanState(),aisScan=new ScanState();
    ScanState ActiveScan {get{return monitor?aisScan:computers;}}
    bool AnyScan {get{return computers.Source!=null||aisScan.Source!=null;}}
    List<Station> rows {get{return ActiveScan.Rows;}set{ActiveScan.Rows=value;}}
    CancellationTokenSource scan {get{return favorite?null:ActiveScan.Source;}}
    bool loaded {get{return ActiveScan.Loaded;}set{ActiveScan.Loaded=value;}}
    bool checking {get{return ActiveScan.Checking;}set{ActiveScan.Checking=value;}}
    string loadError {get{return ActiveScan.Error;}set{ActiveScan.Error=value;}}
    bool monitor,favorite;
    int connectivity;
    enum Page { Directory, Builder, Network }
    Page page;
    BuilderView builderView;

    private string directoryQuery="";
    private Station Selected {get{return Table.SelectedItem as Station;}}
    DirectoryScope scope;
    Branch Current {get{return Kind.SelectedItem as Branch;}}
    bool Compact {get{return Current!=null&&!Current.Machines;}}
    List<DirectoryRow> records=new List<DirectoryRow>();
    void ReloadFavorites(){
        try{
            FavoriteEntry.Migrate(scope.Domain,Desktop.Get("Stars"));
            favorites=FavoriteEntry.Favorites().ToDictionary(n=>n.Key,StringComparer.OrdinalIgnoreCase);
            Filter();Describe();
        }catch(Exception ex){
            Status.Text=Ui.T("Не удалось прочитать избранное. ")+ex.Message;
        }
    }
    void UpdateHeader(){
        var active=page==Page.Network?NetworkTab:page==Page.Builder?Builder:monitor?Monitor:favorite?Favorites:Machines;
        foreach(var button in new[]{Machines,Monitor,Favorites,Builder,NetworkTab})
            button.Tag=button==active?"active":"";
        TitleText.Text=favorite?Ui.T("Избранное"):Compact?(Current.Kind=="user"?Ui.T("Пользователи"):Ui.T("Объекты AD")):
            monitor?Ui.T("Контроль АИС"):Ui.T("Рабочие места");
        SearchHint.Text=favorite?Ui.T("Имя, логин, домен"):Compact?Ui.T("Имя, логин, отдел, должность"):Ui.T("ПК, кабинет, IP, телефон");
        Search.ToolTip=SearchHint.Text;
        System.Windows.Automation.AutomationProperties.SetName(Search,Ui.T("Поиск: ")+SearchHint.Text);
    }
    void ShowPage(Page next){
        page=next;
        BuilderHost.Visibility=next==Page.Builder?Visibility.Visible:Visibility.Collapsed;
        NetworkHost.Visibility=next==Page.Network?Visibility.Visible:Visibility.Collapsed;
        DirectoryPanel.Visibility=next==Page.Directory?Visibility.Visible:Visibility.Collapsed;
        UpdateHeader();
    }
    void OpenBuilder(){
        if(page==Page.Builder)return;
        if(builderView==null){
            builderView=new BuilderView();
            BuilderHost.Content=builderView;
            builderView.ActivityChanged+=()=>{
                BuilderIcon.SetResourceReference(Image.SourceProperty,builderView.Busy?"Glyph.Clock":"Glyph.Box");
                Builder.ToolTip=builderView.Activity.Text;
            };
        }
        ShowPage(Page.Builder);
        if(!builderView.Busy)builderView.Folder.Focus();
    }
    void NavigateDirectory(bool ais,bool fav){
        if(page!=Page.Directory){
            ShowPage(Page.Directory);
            if(ais==monitor&&fav==favorite)return;
        }
        if(fav){Mode(false,true);Search.Clear();ReloadFavorites();return;}
        if(Compact&&!AnyScan){
            var first=Kind.Items.Cast<Branch>().FirstOrDefault(b=>b.Machines);
            if(first!=null)Kind.SelectedItem=first;
        }
        if(!Compact||!ais)Mode(ais,fav);
    }
    string PrinterScope(){
        string path=scope.Domain+"/"+DirectoryScope.Nodes(Current.Path)+scope.Suffix(Office.IsReadOnly?"":Office.Text.Trim());
        return path.ToUpperInvariant()+(Disabled.IsChecked==true?"|disabled":"");
    }
    void OpenPrinters(){
        if(Current==null||Compact)return;
        try{
            string key=PrinterScope();
            var existing=Application.Current.Windows.OfType<Printers>().FirstOrDefault(w=>w.ScopeId==key);
            if(existing!=null){
                if(existing.WindowState==WindowState.Minimized)existing.WindowState=WindowState.Normal;
                existing.Activate();
                if(loaded)existing.UpdateTargets(rows.Select(x=>x.Copy()).ToList());
                return;
            }
            new Printers(loaded?rows.Select(x=>x.Copy()).ToList():new List<Station>(),Office.Text+"   /   "+Current.Path,key).Show();
        }catch(Exception ex){Dialog.Show(this,ex.Message,Ui.T("Принтеры"));}
    }
    void Configure(){
        scope=DirectoryScope.Current();
        DomainName.Text=String.IsNullOrWhiteSpace(scope.Domain)?Ui.T("Не настроен"):scope.Domain;
        Office.IsReadOnly=!scope.Pattern.Contains("{код}");
        Office.ToolTip=Ui.T("Подразделение");
        if(Office.IsReadOnly)Office.Text=scope.Pattern.Length==0?Ui.T("Корень"):scope.Pattern;
        else Office.Text=DirectoryScope.LastCode();
        Kind.ItemsSource=Branch.Parse(scope.Branches);
        Kind.SelectedIndex=0;
    }
    void SwitchBranch(){
        Fields.Children.Clear();
        InvalidateScope();
        bool compact=Compact;
        Mode(!compact&&monitor,false);
        Disabled.IsEnabled=Current!=null;
        if(!Disabled.IsEnabled)Disabled.IsChecked=false;
    }
    void HeaderSizeChanged(object sender,SizeChangedEventArgs e){
        BrandName.Visibility=e.NewSize.Width<1130?Visibility.Collapsed:Visibility.Visible;
    }
    public Shell() {
        InitializeComponent();
        CaptionButtons.Attach(this,Workspace);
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
        SetupFiltersAndTimer();
        SearchFrame.MouseLeftButtonDown+=(o,e)=>{if(!e.Handled)Search.Focus();};
        Search.TextChanged+=(o,e)=>{
        directoryQuery=Search.Text;Filter();
        };
        ClearSearch.Click+=(o,e)=>{Fields.Children.Clear();Search.Clear();Filter();Search.Focus();};
        Search.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape&&Search.Text.Length>0){Search.Clear();e.Handled=true;}};
        Table.SelectionChanged+=(o,e)=>Describe();
        BindRows(Table);BindRows(Records);
        Records.MouseDoubleClick+=(o,e)=>{
            if(e.ChangedButton==MouseButton.Left&&ItemsControl.ContainerFromElement(Records,e.OriginalSource as DependencyObject) is DataGridRow)
        if(Active!=null)Card(Active.PC);
        };
        Table.MouseDoubleClick+=(o,e)=>{if(e.ChangedButton==MouseButton.Left&&Selected!=null && ItemsControl.ContainerFromElement(Table,e.OriginalSource as DependencyObject) is DataGridRow) Card(Selected);};
        More.Click+=(o,e)=>Card(Selected);
        Connect.Click+=(o,e)=>Desktop.Connect(Selected);
        PrintersButton.Click+=(o,e)=>OpenPrinters();
        Files.Click+=(o,e)=>new Exchange(Selected).Show();
        ShowAll.Click+=(o,e)=>{connectivity=0;Filter();};
        ShowOnline.Click+=(o,e)=>{connectivity=1;Filter();};
        ShowOffline.Click+=(o,e)=>{connectivity=2;Filter();};
        Extra.ContextMenu.PreviewKeyDown+=(o,e)=>{
            if(e.Key==Key.Escape){Extra.ContextMenu.IsOpen=false;e.Handled=true;Extra.Focus();}
        };
        Extra.Click+=(o,e)=>{
            Extra.ContextMenu.PlacementTarget=Extra;
            Extra.ContextMenu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;
            Extra.ContextMenu.IsOpen=true;
        };
        Restart.Click+=(o,e)=>RestartWindow.Open(Selected);
        Ping.Click+=async(o,e)=>await CheckNetwork(Selected);
        CopyHost.Click+=(o,e)=>{
            if(Selected==null)return;
            Clipboard.SetText(Selected.Name);
            Status.Text=Ui.T("Имя ПК скопировано • ")+Selected.Name;
        };
        CopyIp.Click+=(o,e)=>{
            if(Selected!=null&&!String.IsNullOrEmpty(Selected.Ip)){
                Clipboard.SetText(Selected.Ip);
                Status.Text=Ui.T("IP скопирован • ")+Selected.Name;
            }
        };
        Star.Click+=(o,e)=>Toggle(Active);
        Check.Click+=async(o,e)=>{
            var s=Selected;
            if(s==null||checking||scan!=null)return;
            var state=ActiveScan;
            state.Checking=true;
            Refresh.IsEnabled=Ping.IsEnabled=Check.IsEnabled=false;
            try{
                await DirectoryReader.BoundedProbe(s,true,CancellationToken.None,null,6500,false,true,true);
                if(rows.Contains(s)){Filter();Describe();}
            }finally{
                state.Checking=false;
                Ping.IsEnabled=Check.IsEnabled=scan==null&&!checking;
                UpdateRefresh();
            }
        };
        Machines.Click+=(o,e)=>NavigateDirectory(false,false);
        Monitor.Click+=(o,e)=>NavigateDirectory(true,false);
        Favorites.Click+=(o,e)=>NavigateDirectory(false,true);
        Builder.Click+=(o,e)=>OpenBuilder();
        NetworkTab.Click+=(o,e)=>{
            if(NetworkHost.Content==null)NetworkHost.Content=new NetworkView(KnownDevices);
            ShowPage(Page.Network);
        };
        DirectoryTools.Click+=(o,e)=>Desktop.DirectoryConsole(this);
        Book.Click+=(o,e)=>Desktop.PhoneBook(this);
        Phones.Click+=(o,e)=>OpenPhoneTools();
        ArchiveLog.Click+=(o,e)=>Desktop.Journal(false,true);
        PingHistory.Click+=(o,e)=>Desktop.Journal(false,false,true);
        History.Click+=(o,e)=>Desktop.Journal();
        Theme.Click+=(o,e)=>{
            bool dark=Desktop.Get("Theme")!="dark";
            Desktop.Save("Theme",dark?"dark":"light");Desktop.Palette(dark);
        };
        Prefs.Click+=(o,e)=>Desktop.Preferences();
        Export.Click+=(o,e)=>Csv();
        Refresh.Click+=async(o,e)=>await Load(Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
        Stop.Click+=(o,e)=>{if(scan!=null){ActiveScan.Status=Ui.T("Остановка проверки…");scan.Cancel();ShowScan();}};
        Closing+=(o,e)=>{
            var network=NetworkHost.Content as NetworkView;
            if(network!=null&&(!network.IsEnabled||!network.CanDiscard())){e.Cancel=true;return;}
            if(builderView!=null&&!builderView.CanClose()){e.Cancel=true;return;}
            if(network!=null)network.StopDiscovery();
        foreach(var state in new[]{computers,aisScan})if(state.Source!=null)state.Source.Cancel();
            Desktop.Save("Width",RestoreBounds.Width.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Desktop.Save("AdminColumns",String.Join(",",Table.Columns.Select(c=>c.Width.IsStar?0:(int)c.ActualWidth)));
        };
        var widths=Desktop.Get("AdminColumns").Split(',');
        for(int i=0;i<Math.Min(widths.Length,Table.Columns.Count);i++) {
            int value; if(Int32.TryParse(widths[i],out value)&&value>=45&&value<=900) Table.Columns[i].Width=value;
        }
        Mode(false,false);Describe();
        Office.ToolTipOpening+=(o,e)=>Office.ToolTip=Office.IsReadOnly?Ui.T("Фиксированный путь · ")+Office.Text:Ui.T("Введите код и нажмите Enter. ")+Office.Text;
        Office.TextChanged+=(o,e)=>InvalidateScope();
        Office.KeyDown+=async(o,e)=>{if(e.Key==Key.Enter&&scan==null){e.Handled=true;await Load(Keyboard.Modifiers.HasFlag(ModifierKeys.Control));}};
        Kind.SelectionChanged+=(o,e)=>SwitchBranch();
        Disabled.Click+=(o,e)=>InvalidateScope();
        Configure();
        ReloadFavorites();
        FavoriteEntry.FavoritesChanged+=ReloadFavorites;
        Closed+=(o,e)=>FavoriteEntry.FavoritesChanged-=ReloadFavorites;
        Desktop.SettingsChanged+=OnPreferences;
        Closed+=(o,e)=>Desktop.SettingsChanged-=OnPreferences;
        PreviewKeyDown+=async(o,e)=>{
        if(page!=Page.Directory)return;
        if(e.Key==Key.F5&&scan==null){e.Handled=true;await Load(Keyboard.Modifiers.HasFlag(ModifierKeys.Control));}
            else if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){Search.Focus();Search.SelectAll();e.Handled=true;}
            else if(e.Key==Key.F8&&Active!=null&&Active.PC!=null){Desktop.Connect(Active.PC);e.Handled=true;}
        };
    }
    void OnPreferences(){
        var next=DirectoryScope.Current();
        if(next.Domain==scope.Domain&&next.Root==scope.Root&&next.Pattern==scope.Pattern&&next.Branches==scope.Branches&&next.Legacy==scope.Legacy)return;
        if(AnyScan)return;
        string entered=Office.IsReadOnly||next.Domain!=scope.Domain?null:Office.Text;
        Configure();ReloadFavorites();
        if(entered!=null&&!Office.IsReadOnly)Office.Text=entered;
    }
    void Mode(bool ais,bool fav) {
        bool changed=monitor!=ais||favorite!=fav;
        if(changed&&!favorite){
            ActiveScan.Selection=Selected;ActiveScan.Query=directoryQuery;
            ActiveScan.Connectivity=connectivity;ActiveScan.Status=Status.Text;
        }
        if(changed)Fields.Children.Clear();
        monitor=ais;favorite=fav;
        RefreshLabel.Text=ais?Ui.T("Проверка"):Ui.T("Обновить");
        System.Windows.Automation.AutomationProperties.SetName(Refresh,RefreshLabel.Text);
        Refresh.ToolTip=Ui.T("F5 — перечитать AD с кэшем ПК. Ctrl+F5 — повторить опрос без кэша.");
        MachinesLabel.Text=Compact?Ui.T("Каталог AD"):Ui.T("Компьютеры");
        Monitor.IsEnabled=!Compact;
        Filters.Visibility=Table.Visibility=PrintersButton.Visibility=Listing?Visibility.Collapsed:Visibility.Visible;
        Records.Visibility=Listing?Visibility.Visible:Visibility.Collapsed;
        Records.Columns[2].Visibility=Records.Columns[3].Visibility=fav?Visibility.Collapsed:Visibility.Visible;
        Records.Columns[4].Visibility=fav||Current==null||Current.Kind!="user"?Visibility.Visible:Visibility.Collapsed;
        for(int i=5;i<7;i++)Records.Columns[i].Visibility=fav?Visibility.Visible:Visibility.Collapsed;
        connectivity=fav?0:ActiveScan.Connectivity;
        if(changed&&!fav&&page==Page.Directory)Search.Text=ActiveScan.Query;
        UpdateHeader();
        for(int i=3;i<Table.Columns.Count;i++) Table.Columns[i].Visibility=(i<7? !ais:ais)?Visibility.Visible:Visibility.Collapsed;
        Filter();
        if(changed&&!fav&&ActiveScan.Selection!=null&&Table.Items.Contains(ActiveScan.Selection))
            Table.SelectedItem=ActiveScan.Selection;
        ShowScan();
        Describe();
        if(fav)Status.Text=Ui.T("Избранное всех доменов · локальные данные");
    }
    void InvalidateScope(){
        if(AnyScan)return;
        computers=new ScanState();aisScan=new ScanState();records.Clear();
        connectivity=0;ScanProgress.Value=0;
        Table.SelectedItem=null;
        Describe();Filter();
        Status.Text=String.IsNullOrWhiteSpace(scope.Domain)?Ui.T("Домен не настроен"):
            !Office.IsReadOnly&&String.IsNullOrWhiteSpace(Office.Text)?Ui.T("Ожидание ввода подразделения"):Ui.T("F5  ·  Загрузить список");
    }
    static string Present(string s){return String.IsNullOrWhiteSpace(s)?"—":s;}
    void Describe(){
        var s=Selected;
        Details.Visibility=s==null?Visibility.Collapsed:Visibility.Visible;
        NoSelection.Visibility=s==null?Visibility.Visible:Visibility.Collapsed;
        if(s==null)return;
        Computer.Text=s.Name;
        OwnerName.Text=Present(s.Owner);
        Network.Text=s.Online+(s.Latency.HasValue?"  ·  "+s.Latency+Ui.T(" мс"):"");
        Network.SetResourceReference(TextBlock.ForegroundProperty,s.Online==Ui.T("В сети")?"Good":NoAnswer(s)?"Danger":"Muted");
        Network.ToolTip=s.NetworkHint+"  "+s.NetworkStamp;
        IpValue.Text=Present(s.Ip);CopyIp.IsEnabled=!String.IsNullOrEmpty(s.Ip);
        Contact.Text=Ui.T("Каб. ")+Present(s.Location)+Ui.T("     Тел. ")+Present(s.Phone);
        OSValue.Text=Present(s.Os);
        AisValue.Text=Present(s.Version);
        AisValue.ToolTip=s.AisStamp;
        AisError.Text=s.Error;
        StarIcon.SetResourceReference(Image.SourceProperty,favorites.ContainsKey(s.DeviceKey)?"Glyph.Star":"Glyph.StarOutline");
        Star.ToolTip=favorites.ContainsKey(s.DeviceKey)?Ui.T("Убрать из избранного"):Ui.T("В избранное");
        RestartWindow.Configure(Restart,s);
    }
    bool VisibleInScope(Station s,string text){

        return MatchesFields(s,null)&&
            String.Join(" ",s.Name,s.Owner,s.Login,s.Person,s.Ip,s.Location,s.Phone,s.Os,s.Version).IndexOf(text,StringComparison.CurrentCultureIgnoreCase)>=0;
    }
    bool NoAnswer(Station s){return s.Online==Ui.T("Нет ICMP")||s.Online==Ui.T("Ошибка DNS")||s.Online==Ui.T("Тайм-аут");}
    enum NextStep { None, Settings, Office, Refresh, ClearSearch, Machines }
    NextStep nextStep;

    async void EmptyActionClick(object sender,RoutedEventArgs e){
        switch(nextStep){
            case NextStep.Settings: Desktop.Preferences();break;
            case NextStep.Office: Office.Focus();Office.SelectAll();break;
            case NextStep.Refresh: await Load();break;
            case NextStep.ClearSearch: Fields.Children.Clear();Search.Clear();Filter();Search.Focus();break;
            case NextStep.Machines: NavigateDirectory(false,false);break;
        }
    }

    void EmptyMessage(string title,string hint,string icon,NextStep step=NextStep.None,string action=null){
        EmptyTitle.Text=title;
        EmptyHint.Text=hint;
        EmptyIcon.Text=icon;
        DirectoryArt.Visibility=icon==null?Visibility.Visible:Visibility.Collapsed;
        EmptyIcon.Visibility=icon==null?Visibility.Collapsed:Visibility.Visible;
        nextStep=step;
        EmptyAction.Content=action;
        EmptyAction.Visibility=step==NextStep.None?Visibility.Collapsed:Visibility.Visible;
    }

    void UpdateRefresh(){
        Refresh.IsEnabled=scan==null&&!checking&&(favorite||scope!=null&&!String.IsNullOrWhiteSpace(scope.Domain)
            &&(Office.IsReadOnly||!String.IsNullOrWhiteSpace(Office.Text)));
    }

    void UpdateResults(int visible){
        int total=favorite?favorites.Count:Compact?records.Count:rows.Count;
        bool hasList=favorite||loaded||total>0;
        bool showDetails=!Listing&&visible>0;
        SidePanel.Visibility=showDetails?Visibility.Visible:Visibility.Collapsed;
        Grid.SetColumnSpan(ResultPanel,showDetails?1:3);
        ResultTables.Visibility=ResultsBar.Visibility=hasList?Visibility.Visible:Visibility.Collapsed;
        ScanProgress.Visibility=scan!=null?Visibility.Visible:Visibility.Collapsed;
        OfficeHint.Visibility=Office.Text.Length==0&&!Office.IsReadOnly?Visibility.Visible:Visibility.Collapsed;
        Export.IsEnabled=visible>0;
        UpdateRefresh();
        Empty.Visibility=visible==0?Visibility.Visible:Visibility.Collapsed;
        if(visible>0)return;
        Empty.Margin=new Thickness(18,hasList?34:0,18,0);
        if(favorite&&total==0)
            EmptyMessage(Ui.T("Нет избранных объектов"),Ui.T("Поставьте звезду."),"\uE734",NextStep.Machines,Ui.T("К компьютерам"));
        else if(favorite)
            EmptyMessage(Ui.T("Нет совпадений"),Ui.T("Измените запрос."),"\uE721",NextStep.ClearSearch,Ui.T("Очистить поиск"));
        else if(scan!=null)
            EmptyMessage(Ui.T("Чтение Active Directory"),Ui.T("Результаты появятся по мере загрузки."),"\uE895");
        else if(loadError!=null)
            EmptyMessage(loadError,Ui.T("Проверьте подразделение и путь к ветке в настройках."),"\uE7BA",NextStep.Settings,Ui.T("Открыть настройки"));
        else if(!loaded){
            if(scope==null||String.IsNullOrWhiteSpace(scope.Domain))
                EmptyMessage(Ui.T("Настройте подключение к домену"),Ui.T("Укажите DNS-имя домена, чтобы загрузить объекты из Active Directory."),null,NextStep.Settings,Ui.T("Настроить домен"));
            else if(!Office.IsReadOnly&&String.IsNullOrWhiteSpace(Office.Text))
                EmptyMessage(Ui.T("Введите подразделение"),Ui.T("Укажите код или название подразделения и нажмите Enter."),null,NextStep.Office,Ui.T("Перейти к вводу"));
            else
                EmptyMessage(Ui.T("Загрузите список из Active Directory"),Ui.T("Проверьте выбранную ветку и нажмите F5."),null,NextStep.Refresh,Ui.T("Загрузить список"));
        }else if(total==0)
            EmptyMessage(Compact?Ui.T("Ветка пуста"):Ui.T("Нет устройств в AD"),Ui.T("Проверьте подразделение, ветку и фильтр отключённых записей."),"\uE8B7");
        else if(Fields.Children.Count>0||!String.IsNullOrWhiteSpace(directoryQuery))
            EmptyMessage(Ui.T("Нет совпадений"),Ui.T("Измените запрос или проверьте фильтры."),"\uE721",NextStep.ClearSearch,Ui.T("Очистить поиск"));
        else
            EmptyMessage(Ui.T("Нет совпадений"),Ui.T("Проверьте активные фильтры списка."),"\uE71C");
    }
    void Filter(){
        string text=directoryQuery.Trim();
        if(Listing){ShowList(text);return;}
        var allowed=new HashSet<Station>();
        int total=0,online=0,offline=0;
        foreach(var s in rows) {
            if(!VisibleInScope(s,text))continue;
            total++;
            if(s.Online==Ui.T("В сети"))online++;
            if(NoAnswer(s))offline++;
            if(connectivity==1&&s.Online!=Ui.T("В сети")||connectivity==2&&!NoAnswer(s))continue;
            allowed.Add(s);
        }
        if(Table.ItemsSource!=rows)Table.ItemsSource=rows;
        var saved=Selected;
        var view=CollectionViewSource.GetDefaultView(rows);
        view.Filter=item=>allowed.Contains((Station)item);
        if(saved!=null&&allowed.Contains(saved)&&Selected!=saved)Table.SelectedItem=saved;
        TotalCount.Text=Ui.T("Все   ")+total; OnlineCount.Text=Ui.T("В сети   ")+online; OfflineCount.Text=Ui.T("Без ответа   ")+offline;
        ShowAll.Tag=connectivity==0?"active":""; ShowOnline.Tag=connectivity==1?"active":""; ShowOffline.Tag=connectivity==2?"active":"";
        Counts.Text=Ui.T("Показано ")+allowed.Count+Ui.T(" из ")+rows.Count;
        UpdateResults(allowed.Count);
    }
    void ShowScan(){
        bool busy=scan!=null;
        Prefs.IsEnabled=Office.IsEnabled=Kind.IsEnabled=!AnyScan;
        Disabled.IsEnabled=!AnyScan&&Current!=null;
        Ping.IsEnabled=Check.IsEnabled=!busy&&!checking;
        Stop.IsEnabled=busy&&!scan.IsCancellationRequested;
        Stop.Visibility=busy?Visibility.Visible:Visibility.Collapsed;
        Refresh.Visibility=busy?Visibility.Collapsed:Visibility.Visible;
        ScanProgress.Visibility=busy?Visibility.Visible:Visibility.Collapsed;
        ScanProgress.IsIndeterminate=busy&&!loaded;
        ScanProgress.Maximum=Math.Max(1,rows.Count);
        ScanProgress.Value=busy?ActiveScan.Finished:0;
        if(!favorite)Status.Text=ActiveScan.Status;
        UpdateRefresh();
    }
    Task Load(bool force=false){
        if(favorite){ReloadFavorites();return Task.FromResult(false);}
        return monitor?RunScan(aisScan,true,force):RunScan(computers,false,force);
    }
    async Task RunScan(ScanState state,bool ais,bool force){
        if(state.Source!=null||state.Checking||Current==null)return;
        string code=Office.IsReadOnly?"":Office.Text.Trim();
        var branch=Current;
        var users=Kind.Items.Cast<Branch>().FirstOrDefault(b=>b.Kind=="user");
        bool disabled=Disabled.IsChecked==true;
        state.Source=new CancellationTokenSource();
        var token=state.Source.Token;
        state.Error=null;state.Loaded=false;state.Finished=0;state.Selection=null;
        state.Rows=new List<Station>();
        if(!branch.Machines)records.Clear();
        state.Status=Ui.T("Чтение Active Directory…");
        ShowScan();Filter();
        string path="";
        try{
            var config=scope;
            string suffix=await Task.Run(()=>config.Suffix(code),token);
            token.ThrowIfCancellationRequested();
            path=config.Domain+"/"+DirectoryScope.Nodes(branch.Path)+suffix;
            string profiles=config.Domain+"/"+DirectoryScope.Nodes(users==null?"Users":users.Path)+suffix;
            if(!Office.IsReadOnly)Desktop.Save("Office",code);
            if(!branch.Machines){
                var paths=Kind.Items.Cast<Branch>().Where(b=>b.Kind=="pc").Select(b=>scope.Domain+"/"+DirectoryScope.Nodes(b.Path)+suffix).ToArray();
                string warning="";
                var resultRows=await Task.Run(()=>{
                    var result=DirectoryScope.ReadRows(path,disabled,token);
                    if(!disabled&&result.Any(r=>r.Type=="user")){
                        try{
                            var machines=paths.SelectMany(p=>DirectoryReader.Load(p,profiles,false,true,token)).ToList();
                            DirectoryRow.Link(result,machines);
                        }catch(COMException ex){warning=Ui.T("Связь с ПК не определена • ")+ex.Message;}
                    }
                    return result;
                });
                token.ThrowIfCancellationRequested();
                records=resultRows;state.Loaded=true;state.Status=warning!=""?warning:Ui.T("Объектов в AD   ")+records.Count+"   ·   "+path;return;
            }
            var devices=await Task.Run(()=>DirectoryReader.Load(path,profiles,disabled,branch.Kind=="pc",token),token);
            token.ThrowIfCancellationRequested();
        
            state.Rows=devices;state.Loaded=true;
        if(state==ActiveScan&&!favorite){Filter();ShowScan();}
            await Poll(state,ais,token,(pc,checkAis,ct)=>DirectoryReader.BoundedProbe(pc,checkAis,ct,force:force));
            token.ThrowIfCancellationRequested();
            state.Status=Ui.T("Список от ")+DateTime.Now.ToShortTimeString()+Ui.T(" • Из кэша: сеть ")+devices.Count(p=>p.NetworkReused)
                +(ais?Ui.T(", АИС ")+devices.Count(p=>p.AisReused):"")+Ui.T(" • Ctrl+F5 без кэша • ")+path;
        }catch(OperationCanceledException){
            foreach(var item in state.Rows.Where(x=>x.Online==Ui.T("Ожидание"))){item.Online=Ui.T("Остановлено");item.Notify();}
            state.Status=Ui.T("Обновление остановлено.");
        }catch(COMException ex){
            state.Error=ex.ErrorCode==unchecked((int)0x80072030)?Ui.T("Ветка не найдена"):Ui.T("Ошибка чтения AD");
            state.Status=state.Error+"   ·   "+path+"   ·   "+ex.Message;
        }catch(Exception ex){state.Error=Ui.T("Ошибка загрузки");state.Status=state.Error+" • "+ex.Message;}
        finally{
            state.Source.Dispose();state.Source=null;
            if(!AnyScan)OnPreferences();
            if(state==ActiveScan&&!favorite){Filter();Describe();}
            ShowScan();
        }
    }
    delegate Task ProbeStation(Station pc,bool ais,CancellationToken token);
    async Task Poll(ScanState state,bool ais,CancellationToken token,ProbeStation probe){
        var queue=new Queue<Station>(state.Rows);
        // Workers dequeue on the dispatcher. Only the I/O runs off the UI thread.
        await Task.WhenAll(Enumerable.Range(0,8).Select(async i=>{
            while(queue.Count>0&&!token.IsCancellationRequested){
                var pc=queue.Dequeue();
                await probe(pc,ais,token);
                if(token.IsCancellationRequested)break;
                state.Finished++;
                state.Status=Ui.T("Проверено ")+state.Finished+Ui.T(" из ")+state.Rows.Count;
                if(state!=ActiveScan||favorite)continue;
                ScanProgress.Value=state.Finished;
                Status.Text=state.Status;
                if(ReferenceEquals(pc,Selected))Describe();
                if(state.Finished%8==0||state.Rows.Count<25)Filter();
            }
        }));
    }
    List<string> CsvSnapshot(){
        var lines=new List<string>();
        if(favorite){
            lines.Add(Ui.T("Имя;Логин;Тип;Компьютер;Домен"));
            foreach(var r in Records.Items.Cast<DirectoryRow>())
                lines.Add(String.Join(";",new[]{r.Name,r.Login,r.Type,r.Machine,r.Domain}.Select(Cell)));
        }else if(Compact){
            lines.Add(Ui.T("Имя;Логин;Описание;Состояние;Тип"));
            foreach(var r in Records.Items.Cast<DirectoryRow>())
                lines.Add(String.Join(";",new[]{r.Name,r.Login,r.Description,r.State,r.Type}.Select(Cell)));
        }else{
            lines.Add(Ui.T("Компьютер;Связь;Описание;Кабинет;IP;Телефон;ОС;Версия АИС"));
            foreach(var s in Table.Items.Cast<Station>())
                lines.Add(String.Join(";",new[]{s.Name,s.Online,s.Owner,s.Location,s.Ip,s.Phone,s.Os,s.Version}.Select(Cell)));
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
            Status.Text=Ui.T("Сохранено строк в CSV: ")+(lines.Count-1);
        }catch(UnauthorizedAccessException ex){Dialog.Show(this,Ui.T("Нет прав на запись. ")+ex.Message,Ui.T("Экспорт CSV"));}
         catch(IOException ex){Dialog.Show(this,Ui.T("Не удалось сохранить файл. ")+ex.Message,Ui.T("Экспорт CSV"));}
    }
    static string Cell(string value) {
        string t=(value??"").Trim();
        if(t.Length>0&&"=+-@".Contains(t[0])) t="'"+t;
        return "\""+t.Replace("\"","\"\"")+"\"";
    }
    void Card(Station s) {
        if(s!=null)new StationCard(s){Owner=this}.Show();
    }
}
}
