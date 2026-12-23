using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Modern {
// The -fix command-line mode and the main tab share exactly one implementation.
public sealed class BuilderWindow:Window {
    public BuilderWindow(){
        Title=Ui.T("FixBuilder • АИС Налог-3");
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Width=890;Height=710;MinWidth=730;MinHeight=580;
        SetResourceReference(BackgroundProperty,"DeskBase");
        var view=new BuilderView{Margin=new Thickness(16)};
        Content=view;
        WindowButtons.Frame(this);
        Closing+=(o,e)=>{if(!view.CanClose())e.Cancel=true;};
    }
}
public partial class BuilderView:UserControl {
    CancellationTokenSource cancel;
    bool closeAfterCancel;
    internal bool Busy {get{return cancel!=null;}}
    internal event Action ActivityChanged;

    public BuilderView(){
        InitializeComponent();
        try {
            string file=Path.Combine(Desktop.Config,"FixBuilder.xml");
            if(!File.Exists(file)){
                Folder.Text=Desktop.Get("Source",Folder.Text);
                VersionBox.Text=Desktop.Get("BuildVersion",VersionBox.Text);
                Delay.Text=Desktop.Get("Delay",Delay.Text);Duration.Text=Desktop.Get("Duration",Duration.Text);
            }
            if(File.Exists(file))foreach(var setting in XDocument.Load(file).Descendants("conf")){
                string value=(string)setting.Attribute("value");
                switch((string)setting.Attribute("id")){
                    case "path":Folder.Text=value;break;
                    case "version":VersionBox.Text=value;break;
                    case "start_time":Delay.Text=value;break;
                    case "msg_time":Duration.Text=value;break;
                }
            }
        } catch(Exception e){Report.Text=e.Message;}
        Many.IsChecked=Desktop.Get("BuildMultiple","0")=="1";
        ChooseZip.Click+=(o,e)=>{
            var pick=new Microsoft.Win32.OpenFileDialog{Title=Ui.T("Выберите 7z.exe из комплекта FixBuilder"),Filter="7-Zip|7z.exe"};
            if(pick.ShowDialog(Window.GetWindow(this))!=true)return;
            string dir=Path.GetDirectoryName(pick.FileName);
            try{
                if(!String.Equals(Path.GetFileName(pick.FileName),"7z.exe",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(Ui.T("Выберите именно 7z.exe."));
                Package.CheckTools(dir);
                Desktop.Save("FixBuilderTools",dir);
                Report.Text=Ui.T("Комплект найден • ")+dir+Ui.T("\nПовторите создание EXE.");
                ChooseZip.Visibility=Visibility.Collapsed;
                SetActivity(Ui.T("7-Zip найден"));
            }catch(Exception ex){Report.Text=ex.Message;}
        };
        Folder.TextChanged+=(o,e)=>ResetList();
        foreach(var field in new[]{Folder,VersionBox,Delay,Duration})
            field.TextChanged+=(o,e)=>MarkChanged();
        Browse.Click+=async(o,e)=>{
            using(var dlg=new System.Windows.Forms.FolderBrowserDialog()){
                dlg.SelectedPath=Folder.Text;
                if(dlg.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
                Folder.Text=dlg.SelectedPath;
                Many.IsChecked=!String.Equals(Path.GetFileName(Folder.Text),"Client",StringComparison.OrdinalIgnoreCase);
            }
            await DiscoverFolders();
        };
        Many.Click+=async(o,e)=>await DiscoverFolders();
        Discover.Click+=async(o,e)=>await DiscoverFolders();
        Include.Click+=(o,e)=>Transfer(List,true);
        Exclude.Click+=(o,e)=>Transfer(SelectedFixes,false);
        foreach(var list in new[]{List,SelectedFixes}){
            list.MouseDoubleClick+=(o,e)=>{
                if(ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) is ListBoxItem)
                    Transfer(list,list==List);
            };
        }
        All.Click+=(o,e)=>{selected.UnionWith(folders.Keys);RefreshLists();};
        None.Click+=(o,e)=>{selected.Clear();RefreshLists();};
        Validate.Click+=async(o,e)=>await Run(false);
        Create.Click+=async(o,e)=>await Run(true);
        Cancel.Click+=(o,e)=>RequestCancel();
        History.Click+=(o,e)=>Desktop.Journal(true);
        ResetList();
    }
    internal void SaveConfig(Package job){
        Directory.CreateDirectory(Desktop.Config);
        string file=Path.Combine(Desktop.Config,"FixBuilder.xml");
        var doc=File.Exists(file)?XDocument.Load(file):new XDocument(new XElement("appSettings"));
        var values=new Dictionary<string,string>{{"version",job.Version},{"path",Folder.Text.Trim()},
            {"start_time",job.Delay},{"msg_time",job.Duration}};
        foreach(var pair in values){
            var entry=doc.Root.Elements("conf").FirstOrDefault(x=>(string)x.Attribute("id")==pair.Key);
            if(entry==null){entry=new XElement("conf",new XAttribute("id",pair.Key));doc.Root.Add(entry);}
            entry.SetAttributeValue("value",pair.Value);
        }
        var tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            doc.Save(tmp);
            if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    SortedDictionary<int,string> folders=new SortedDictionary<int,string>();
    readonly SortedSet<int> selected=new SortedSet<int>();
    void RefreshLists(){
        List.ItemsSource=folders.Keys.Where(n=>!selected.Contains(n)).ToArray();
        SelectedFixes.ItemsSource=selected.ToArray();
        Picker.Visibility=folders.Count==0?Visibility.Hidden:Visibility.Visible;
        Count.Text=selected.Count+" / "+folders.Count;
        All.IsEnabled=Include.IsEnabled=List.Items.Count>0;
        None.IsEnabled=Exclude.IsEnabled=selected.Count>0;
        MarkChanged();
    }
    void Transfer(ListBox from,bool add){
        var numbers=from.SelectedItems.Cast<int>().ToArray();
        if(add)selected.UnionWith(numbers);else selected.ExceptWith(numbers);
        RefreshLists();
    }
    void ResetList(){
        folders.Clear();selected.Clear();RefreshLists();
        bool many=Many.IsChecked==true;
        Discover.IsEnabled=many;
        SelectionBar.Visibility=many?Visibility.Visible:Visibility.Collapsed;
        Guide.Visibility=Visibility.Visible;
        GuideText.Text=many?Ui.T("Нажмите «Найти», чтобы выбрать исправления."):Ui.T("Один каталог Client");
        Hint.Text=many?Ui.T("Слева — доступные номера, справа — включённые в пакет. При совпадении файлов используется больший номер."):Ui.T("Выберите саму папку Client. Для папок вида 1\\Client включите режим по номерам.");
    }
    void MarkChanged(){
        if(!Busy&&(Activity.Text==Ui.T("Проверка завершена")||Activity.Text==Ui.T("Пакет создан")))SetActivity(Ui.T("Параметры изменены. Повторите проверку."));
    }
    void SetActivity(string text){
        Activity.Text=text;
        if(ActivityChanged!=null)ActivityChanged();
    }
    void StartWork(string text){
        ChooseZip.Visibility=Visibility.Collapsed;
        cancel=new CancellationTokenSource();
        Inputs.IsEnabled=false;
        Create.Visibility=Validate.Visibility=Visibility.Collapsed;
        Cancel.Visibility=Visibility.Visible;Cancel.IsEnabled=true;
        Report.Clear();Progress.IsIndeterminate=true;
        SetActivity(text);
    }
    void EndWork(){
        cancel.Dispose();cancel=null;
        Inputs.IsEnabled=true;Progress.IsIndeterminate=false;
        Cancel.IsEnabled=false;Cancel.Visibility=Visibility.Collapsed;
        Create.Visibility=Validate.Visibility=Visibility.Visible;
        if(ActivityChanged!=null)ActivityChanged();
        if(closeAfterCancel){
            closeAfterCancel=false;
            var owner=Window.GetWindow(this);
            if(owner!=null)owner.Dispatcher.BeginInvoke(new Action(owner.Close));
        }
    }
    void RequestCancel(){
        if(!Busy)return;
        Cancel.IsEnabled=false;
        SetActivity(Ui.T("Остановка…"));
        cancel.Cancel();
    }
    internal bool CanClose(){
        if(!Busy)return true;
        if(!closeAfterCancel&&MessageBox.Show(Window.GetWindow(this),Ui.T("FixBuilder ещё работает. Отменить операцию и закрыть окно?"),
            "FixBuilder",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){
            closeAfterCancel=true;
            RequestCancel();
        }
        return false;
    }
    static SortedDictionary<int,string> FindFolders(string folder,CancellationToken token){
        var folders=new SortedDictionary<int,string>();
        foreach(string path in Directory.EnumerateDirectories(Path.GetFullPath(folder))){
            token.ThrowIfCancellationRequested();
            int n;
            if(Int32.TryParse(Path.GetFileName(path),out n)&&n>=0&&Directory.Exists(Path.Combine(path,"Client"))){
                if(folders.ContainsKey(n))throw new InvalidDataException(Ui.T("Повторяется номер ")+n);
                folders.Add(n,path);
            }
        }
        return folders;
    }
    internal async Task DiscoverFolders(){
        if(Busy)return;
        var chosen=selected.ToArray();
        ResetList();
        if(Many.IsChecked!=true||String.IsNullOrWhiteSpace(Folder.Text)){
            Report.Text=Many.IsChecked==true?Ui.T("Укажите каталог с исправлениями."):Ui.T("Один каталог Client.");
            SetActivity(Ui.T("Ожидание"));return;
        }
        string folder=Folder.Text.Trim();
        StartWork(Ui.T("Поиск исправлений…"));
        var token=cancel.Token;
        try{
            var folders=await Task.Run(()=>FindFolders(folder,token),token);
            token.ThrowIfCancellationRequested();
            this.folders=folders;
            selected.UnionWith(chosen.Where(folders.ContainsKey));
            RefreshLists();
            Guide.Visibility=folders.Count==0?Visibility.Visible:Visibility.Collapsed;
            GuideText.Text=Ui.T("Нет папок вида 1\\Client, 2\\Client.");


            Report.Text=Ui.T("Доступно исправлений • ")+folders.Count;
            SetActivity(Ui.T("Поиск завершён"));
        }catch(OperationCanceledException){SetActivity(Ui.T("Поиск отменён"));}
         catch(Exception ex){SetActivity(Ui.T("Ошибка поиска"));Report.Text=ex.Message;}
        finally{EndWork();}
    }
    // Do not open a modal dialog over a different workspace while inspection finishes.
    async Task WaitForTab(CancellationToken token){
        token.ThrowIfCancellationRequested();
        if(IsVisible)return;
        SetActivity(Ui.T("Вернитесь в FixBuilder для продолжения"));
        var ready=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        DependencyPropertyChangedEventHandler changed=(o,e)=>{if(IsVisible)ready.TrySetResult(true);};
        IsVisibleChanged+=changed;
        try{
            using(token.Register(()=>ready.TrySetCanceled()))await ready.Task;
        }finally{IsVisibleChanged-=changed;}
        token.ThrowIfCancellationRequested();
    }
    void Note(string text){Report.AppendText(text+Environment.NewLine);Report.ScrollToEnd();}
    internal async Task Run(bool build){
        if(Busy)return;
        StartWork(Ui.T("Проверка состава…"));
        var token=cancel.Token;
        try{
            var job=new Package{Version=VersionBox.Text.Trim(),Delay=Delay.Text.Trim(),Duration=Duration.Text.Trim(),Token=token};
            if(Many.IsChecked==true){
                foreach(int n in selected){
                    job.Numbers.Add(n);
                    job.Sources.Add(Path.Combine(folders[n],"Client"));
                }
            }else job.Sources.Add(Folder.Text.Trim().TrimEnd('\\','/'));
            var warnings=await Task.Run(()=>job.Inspect(),token);
            token.ThrowIfCancellationRequested();
            Note(job.Summary);
            foreach(var warning in warnings.Take(30))Note(warning);
            if(warnings.Count>30)Note(Ui.T("Ещё предупреждений • ")+(warnings.Count-30));
            if(!build){SetActivity(Ui.T("Проверка завершена"));return;}
            try{job.RequireTools();}
            catch(FileNotFoundException ex){
                SetActivity(Ui.T("Нет полного комплекта 7-Zip"));
                Note(ex.Message);
                ChooseZip.Visibility=Visibility.Visible;
                Desktop.Log("FixBuilder • "+ex.Message);
                return;
            }
            Note("7-Zip • "+job.ToolFolder);
            await WaitForTab(token);
            var owner=Window.GetWindow(this);
            SetActivity(Ui.T("Выбор файла"));
            if(warnings.Count>0&&MessageBox.Show(owner,Ui.T("Предупреждений • ")+warnings.Count+Ui.T(". Продолжить сборку?"),"FixBuilder",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes){
                SetActivity(Ui.T("Сборка отменена"));return;
            }
            var dialog=new Microsoft.Win32.SaveFileDialog{Filter=Ui.T("Программа установки|*.exe"),FileName="AIS3_"+job.Version+(job.Numbers.Count==0?"":"_FIX_"+String.Join("-",job.Numbers.Take(12)))+".exe"};
            if(dialog.ShowDialog(owner)!=true){SetActivity(Ui.T("Сборка отменена"));return;}
            var output=dialog.FileName;
            SetActivity(Ui.T("Сборка пакета…"));
            IProgress<string> progress=new Progress<string>(Note);
            string hash=await Task.Run(()=>job.Build(output,progress),token);
            Note(Ui.T("Создано • ")+output+"\nSHA-256 • "+hash);
            SetActivity(Ui.T("Пакет создан"));
            try{SaveConfig(job);}catch(Exception ex){Note(Ui.T("Не удалось сохранить FixBuilder.xml • ")+ex.Message);}
            Desktop.Save("BuildMultiple",Many.IsChecked==true?"1":"0");

            Desktop.Log("FixBuilder • "+job.Version+" • "+String.Join(",",job.Numbers)+" • "+Path.GetFileName(output)+" • SHA-256 "+hash);
        }catch(OperationCanceledException){SetActivity(Ui.T("Операция отменена"));Note(Ui.T("Отменено."));}
         catch(Exception ex){SetActivity(Ui.T("Ошибка"));Note(Ui.T("Ошибка • ")+ex.Message);if(build)Desktop.Log(Ui.T("FixBuilder • ошибка ")+ex.GetType().Name);}
        finally{EndWork();}
    }
}
internal class Package {
    internal string Version,Delay,Duration,Summary;
    internal CancellationToken Token;
    internal List<string> Sources=new List<string>();
    internal List<int> Numbers=new List<int>();
    readonly Dictionary<string,string> files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    internal string ToolFolder {get;private set;}
    string zip {get{return Path.Combine(ToolFolder,"7z.exe");}}
    string stub {get{return Path.Combine(ToolFolder,"7zS.sfx");}}
    long bytes;
    internal static void CheckTools(string dir){
        var missing=new[]{"7z.exe","7z.dll","7zS.sfx"}.Where(f=>!File.Exists(Path.Combine(dir,f))).ToArray();
        if(missing.Length!=0)throw new FileNotFoundException(dir+Ui.T("\nОтсутствуют или недоступны • ")+String.Join(", ",missing));
    }
    internal void RequireTools(){
        if(ToolFolder!=null){CheckTools(ToolFolder);return;}
        var paths=new[]{Path.Combine(Desktop.Utils,"7z"),Path.Combine(Desktop.Home,@"data\utils\7z"),Desktop.Get("FixBuilderTools")};
        var errors=new List<string>();
        foreach(var dir in paths.Where(p=>!String.IsNullOrWhiteSpace(p)&&Path.IsPathRooted(p)).Distinct(StringComparer.OrdinalIgnoreCase)){
            try{CheckTools(dir);ToolFolder=dir;return;}
            catch(FileNotFoundException ex){errors.Add(ex.Message);}
        }
        throw new FileNotFoundException(String.Join("\n\n",errors)+Ui.T("\nРаспакуйте папку portable целиком или укажите 7z.exe из полного комплекта."));
    }
    internal List<string> Inspect(){
        Token.ThrowIfCancellationRequested();
        files.Clear();bytes=0;Summary="";
        if(!Regex.IsMatch(Version,@"\A[0-9]{1,8}(\.[0-9]{1,8}){1,5}\z"))throw new InvalidDataException(Ui.T("Проверьте версию АИС."));
        if(!Regex.IsMatch(Delay,@"\A[0-9]{1,5}\z")||!Regex.IsMatch(Duration,@"\A[1-9][0-9]{0,4}\z"))throw new InvalidDataException(Ui.T("Проверьте интервалы в секундах."));
        if(Sources.Count==0)throw new InvalidDataException(Ui.T("Выберите исправления."));
        var warnings=new List<string>();
        for(int i=1;i<Numbers.Count;i++)if(Numbers[i]-Numbers[i-1]>1)warnings.Add(Ui.T("Пропуск между ")+Numbers[i-1]+Ui.T(" и ")+Numbers[i]);
        foreach(string source in Sources){
            if(!String.Equals(Path.GetFileName(source),"Client",StringComparison.OrdinalIgnoreCase)||!Path.IsPathRooted(source))
                throw new InvalidDataException(Ui.T("Укажите полный путь к папке Client."));
            var root=new DirectoryInfo(source);
            if(!root.Exists)throw new DirectoryNotFoundException(Ui.T("Папка не найдена или недоступна • ")+source);
            int count=0;
            foreach(var file in Walk(root)){
                string rel=file.FullName.Substring(root.FullName.Length+1);
                if(files.ContainsKey(rel))warnings.Add(Ui.T("Замена • ")+rel);
                files[rel]=file.FullName;count++;
            }
            if(count==0)throw new InvalidDataException(Ui.T("Нет файлов • ")+source);
        }
        foreach(var file in files.Values){
            Token.ThrowIfCancellationRequested();
            bytes+=new FileInfo(file).Length;
        }
        string size=bytes<1024?bytes+Ui.T(" Б"):bytes<1048576?(bytes/1024.0).ToString("F1")+Ui.T(" КБ"):(bytes/1048576.0).ToString("F1")+Ui.T(" МБ");
        Summary=String.Format(Ui.T("Файлов • {0}    Размер • {1}    Предупреждений • {2}"),files.Count,size,warnings.Count);
        return warnings;
    }
    IEnumerable<FileInfo> Walk(DirectoryInfo dir){
        Token.ThrowIfCancellationRequested();
        if((dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException(Ui.T("Ссылка в исходных данных • ")+dir.Name);
        foreach(var file in dir.EnumerateFiles()){
            Token.ThrowIfCancellationRequested();
            if((file.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException(Ui.T("Ссылка • ")+file.Name);
            yield return file;
        }
        foreach(var sub in dir.EnumerateDirectories())foreach(var file in Walk(sub))yield return file;
    }
    void Seven(string work,string args){
        Token.ThrowIfCancellationRequested();
        using(var proc=Process.Start(new ProcessStartInfo(zip,args){WorkingDirectory=work,UseShellExecute=false,CreateNoWindow=true})){
            while(!proc.WaitForExit(200))if(Token.IsCancellationRequested){
                if(!proc.HasExited)proc.Kill();
                proc.WaitForExit();Token.ThrowIfCancellationRequested();
            }
            if(proc.ExitCode!=0)throw new IOException(Ui.T("7-Zip • код ")+proc.ExitCode);
        }
    }
    internal string Build(string output,IProgress<string> progress){
        Token.ThrowIfCancellationRequested();
        RequireTools();
        if(!String.Equals(Path.GetExtension(output),".exe",StringComparison.OrdinalIgnoreCase)||
            Sources.Any(x=>output.StartsWith(Path.GetFullPath(x)+"\\",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException(Ui.T("Сохраните EXE вне исходных папок."));
        string id=Guid.NewGuid().ToString("N"),work=Path.Combine(Path.GetTempPath(),"ADFix-"+id);
        string part=Path.Combine(Path.GetDirectoryName(output),id+".partial");
        if(new DriveInfo(Path.GetPathRoot(work)).AvailableFreeSpace<bytes*2+10485760)throw new IOException(Ui.T("Недостаточно места во временной папке."));
        Directory.CreateDirectory(work);
        try{
            progress.Report(Ui.T("Подготовка файлов…"));
            var enc=Encoding.GetEncoding(1251);
            File.WriteAllText(Path.Combine(work,"install.bat"),Script(),enc);
            if(Numbers.Count>0)File.WriteAllText(Path.Combine(work,"FixBuilder.Info.conf"),"[FixInfo]\r\nversion="+Version+"\r\nInstalled_fix="+String.Join(",",Numbers)+"\r\n",enc);
            // VS2022 updates one archive per Client, adding metadata only on the last pass.
            for(int i=0;i<Sources.Count;i++){
                progress.Report(Ui.T("Упаковка Client • ")+(i+1)+" / "+Sources.Count);
                string args="a -mx5 -r0 bundle.7z \""+Path.GetFullPath(Sources[i])+"\"";
                if(i==Sources.Count-1){
                    if(Numbers.Count>0)args+=" FixBuilder.Info.conf";
                    args+=" install.bat";
                }
                Seven(work,args);
            }
            progress.Report(Ui.T("Проверка архива…"));Seven(work,"t bundle.7z");
            string hash;
            using(var stream=new FileStream(part,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                using(var src=File.OpenRead(stub))src.CopyTo(stream);
                byte[] config=Encoding.UTF8.GetBytes(";!@Install@!UTF-8!\r\nRunProgram=\"install.bat\"\r\n;!@InstallEnd@!\r\n");
                stream.Write(config,0,config.Length);
                using(var src=File.OpenRead(Path.Combine(work,"bundle.7z")))src.CopyTo(stream);
                stream.Position=0;
                using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
            }
            Token.ThrowIfCancellationRequested();
            if(File.Exists(output))File.Replace(part,output,null);else File.Move(part,output);
            return hash;
        }finally{
            try{if(File.Exists(part))File.Delete(part);Directory.Delete(work,true);}
            catch(IOException){progress.Report(Ui.T("Проверьте временную папку ")+work);}
            catch(UnauthorizedAccessException){progress.Report(Ui.T("Нет доступа для очистки ")+work);}
        }
    }
    // Keep the Windows-1251 batch file compatible with the VS2022 FixBuilder.
    string Script(){
        var script=new StringBuilder();
        script.AppendLine("@ECHO OFF");
        script.AppendLine("CHCP 1251");
        script.AppendLine("SET VERSION=\""+Version+"\"");
        script.AppendLine("SET DIRECTORY=c:\\Program Files");
        script.AppendLine("IF DEFINED PROGRAMFILES(x86) SET DIRECTORY=c:\\Program Files (x86)");
        script.AppendLine("IF EXIST \"%DIRECTORY%\\Ais3Prom\\Client\\ApplicationProfilingSettings.xml\" (");
        script.AppendLine("FINDSTR %VERSION% \"%DIRECTORY%\\Ais3Prom\\Client\\ApplicationProfilingSettings.xml\" && GOTO INSTALLING");
        script.AppendLine(")");
        script.AppendLine("GOTO CLEAN");
        script.AppendLine(":INSTALLING");
        script.AppendLine("SET NATIVEMSG=%SYSTEMROOT%\\SYSNATIVE\\MSG.EXE");
        script.AppendLine("SET MSGINFO=CONSOLE /TIME:"+Duration+Ui.T(" \"ЧЕРЕЗ ")+Delay+Ui.T(" СЕКУНД НАЧНЁТСЯ УСТАНОВКА HOTFIX'А ДЛЯ АИС НАЛОГ-3 ВЕРСИИ %VERSION%. НЕОБХОДИМО ЗАКРЫТЬ ВСЕ ОТКРЫТЫЕ ДОКУМЕНТЫ, А ТАКЖЕ САМ КЛИЕНТ АИС НАЛОГ-3.\""));
        script.AppendLine("SET MSGINSTALL=CONSOLE /TIME:"+Duration+Ui.T(" \"ПРОИЗВОДИТСЯ УСТАНОВКА HOTFIX'А ДЛЯ АИС НАЛОГ-3 ВЕРСИИ %VERSION%. ДО ЗАВЕРШЕНИЯ УСТАНОВКИ КЛИЕНТ АИС НАЛОГ-3 НЕ ЗАПУСКАТЬ! ОБЯЗАТЕЛЬНО ДОЖДИТЕСЬ СООБЩЕНИЯ О ЗАВЕРШЕНИИ УСТАНОВКИ HOTFIX'А.\""));
        script.AppendLine("SET MSGEND=CONSOLE /TIME:"+Duration+Ui.T(" \"HOTFIX ДЛЯ АИС НАЛОГ-3 ВЕРСИИ %VERSION% УСПЕШНО УСТАНОВЛЕН. ДЛЯ НАЧАЛА РАБОТЫ В АИС НАЛОГ-3 ЗАПУСТИТЕ ЯРЛЫК ''КЛИЕНТ АИС НАЛОГ-3 ПРОМ'' НА РАБОЧЕМ СТОЛЕ.\""));
        script.AppendLine("IF EXIST %NATIVEMSG% (");
        script.AppendLine("%NATIVEMSG% %MSGINFO%");
        script.AppendLine(") ELSE (");
        script.AppendLine("MSG %MSGINFO%");
        script.AppendLine(")");
        script.AppendLine("TIMEOUT /T "+Delay+" /NOBREAK");
        script.AppendLine("IF EXIST %NATIVEMSG% (");
        script.AppendLine("%NATIVEMSG% %MSGINSTALL%");
        script.AppendLine(") ELSE (");
        script.AppendLine("MSG %MSGINSTALL%");
        script.AppendLine(")");
        script.AppendLine("TASKKILL /F /T /IM CommonComponents.UnifiedClient.exe 2>NUL");
        script.AppendLine("TASKKILL /F /T /IM CommonComponents.Distribution.DeploymentAgent.exe 2>NUL");
        script.AppendLine("XCOPY Client \"%DIRECTORY%\\Ais3Prom\\Client\\\"  /Y /R /H /E  2>&1>NUL");
        script.AppendLine("\"%DIRECTORY%\\Ais3Prom\\Client\\CommonComponents.Catalog.IndexationUtility.exe\"  2>&1>NUL");
        if(Numbers.Count>0)script.AppendLine("XCOPY \"FixBuilder.Info.conf\" \"%DIRECTORY%\\Ais3Prom\"  /Y /R 2>&1>NUL");
        script.AppendLine("IF EXIST %NATIVEMSG% (");
        script.AppendLine("%NATIVEMSG% %MSGEND%");
        script.AppendLine(") ELSE (");
        script.AppendLine("MSG %MSGEND%");
        script.AppendLine(")");
        script.AppendLine(":CLEAN");
        script.AppendLine("CD /D %TEMP%\\ais3fix && RD /Q /S %TEMP%\\ais3fix");
        script.AppendLine("EXIT");
        return script.ToString();
    }
}
}
