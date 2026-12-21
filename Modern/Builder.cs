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
        Title="FixBuilder • АИС Налог-3";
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
        Folder.Text=Desktop.Get("Source",Folder.Text);
        VersionBox.Text=Desktop.Get("BuildVersion",VersionBox.Text);
        Delay.Text=Desktop.Get("Delay",Delay.Text); Duration.Text=Desktop.Get("Duration",Duration.Text);
        Many.IsChecked=Desktop.Get("BuildMultiple","0")=="1";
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
        All.Click+=(o,e)=>SelectAll(true);
        None.Click+=(o,e)=>SelectAll(false);
        Validate.Click+=async(o,e)=>await Run(false);
        Create.Click+=async(o,e)=>await Run(true);
        Cancel.Click+=(o,e)=>RequestCancel();
        History.Click+=(o,e)=>Desktop.Journal(true);
        ResetList();
    }
    void ResetList(){
        List.Items.Clear();
        bool many=Many.IsChecked==true;
        Discover.IsEnabled=many;
        SelectionBar.Visibility=many?Visibility.Visible:Visibility.Collapsed;
        Guide.Visibility=Visibility.Visible;
        GuideText.Text=many?"Нажмите «Найти», чтобы выбрать исправления.":"Один каталог Client";
        Hint.Text=many?"При совпадении путей используется файл из исправления с наибольшим номером.":"Выберите саму папку Client. Для папок вида 1\\Client включите режим по номерам.";
        Count.Text="0 / 0";
        All.IsEnabled=None.IsEnabled=false;
    }
    void MarkChanged(){
        if(!Busy&&(Activity.Text=="Проверка завершена"||Activity.Text=="Пакет создан"))SetActivity("Параметры изменены. Повторите проверку.");
    }
    void SelectAll(bool value){
        MarkChanged();
        foreach(CheckBox box in List.Items)box.IsChecked=value;
        Count.Text=(value?List.Items.Count:0)+" / "+List.Items.Count;
    }
    void CountSelection(){
        MarkChanged();
        Count.Text=List.Items.Cast<CheckBox>().Count(b=>b.IsChecked==true)+" / "+List.Items.Count;
    }
    void SetActivity(string text){
        Activity.Text=text;
        if(ActivityChanged!=null)ActivityChanged();
    }
    void StartWork(string text){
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
        SetActivity("Остановка…");
        cancel.Cancel();
    }
    internal bool CanClose(){
        if(!Busy)return true;
        if(!closeAfterCancel&&Dialog.Show(Window.GetWindow(this),"FixBuilder ещё работает. Отменить операцию и закрыть окно?",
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
                if(folders.ContainsKey(n))throw new InvalidDataException("Повторяется номер "+n);
                folders.Add(n,path);
            }
        }
        return folders;
    }
    internal async Task DiscoverFolders(){
        if(Busy)return;
        var chosen=new HashSet<int>(List.Items.Cast<CheckBox>().Where(b=>b.IsChecked==true)
            .Select(b=>((KeyValuePair<int,string>)b.Tag).Key));
        ResetList();
        if(Many.IsChecked!=true||String.IsNullOrWhiteSpace(Folder.Text)){
            Report.Text=Many.IsChecked==true?"Укажите каталог с исправлениями.":"Один каталог Client.";
            SetActivity("Ожидание");return;
        }
        string folder=Folder.Text.Trim();
        StartWork("Поиск исправлений…");
        var token=cancel.Token;
        try{
            var folders=await Task.Run(()=>FindFolders(folder,token),token);
            token.ThrowIfCancellationRequested();
            foreach(var item in folders){
                var box=new CheckBox{Content="Исправление "+item.Key,Tag=item,Margin=new Thickness(4),IsChecked=chosen.Contains(item.Key)};
                box.Click+=(o,e)=>CountSelection();
                List.Items.Add(box);
            }
            Guide.Visibility=folders.Count==0?Visibility.Visible:Visibility.Collapsed;
            GuideText.Text="Нет папок вида 1\\Client, 2\\Client.";
            All.IsEnabled=None.IsEnabled=folders.Count>0;
            CountSelection();
            Report.Text="Доступно исправлений • "+folders.Count;
            SetActivity("Поиск завершён");
        }catch(OperationCanceledException){SetActivity("Поиск отменён");}
         catch(Exception ex){SetActivity("Ошибка поиска");Report.Text=ex.Message;}
        finally{EndWork();}
    }
    // Do not open a modal dialog over a different workspace while inspection finishes.
    async Task WaitForTab(CancellationToken token){
        token.ThrowIfCancellationRequested();
        if(IsVisible)return;
        SetActivity("Вернитесь в FixBuilder для продолжения");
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
        StartWork("Проверка состава…");
        var token=cancel.Token;
        try{
            var job=new Package{Version=VersionBox.Text.Trim(),Delay=Delay.Text.Trim(),Duration=Duration.Text.Trim(),Token=token};
            if(Many.IsChecked==true){
                foreach(CheckBox box in List.Items)if(box.IsChecked==true){
                    var pair=(KeyValuePair<int,string>)box.Tag;
                    job.Numbers.Add(pair.Key);
                    job.Sources.Add(Path.Combine(pair.Value,"Client"));
                }
            }else job.Sources.Add(Folder.Text.Trim().TrimEnd('\\','/'));
            var warnings=await Task.Run(()=>job.Inspect(),token);
            token.ThrowIfCancellationRequested();
            Note(job.Summary);
            foreach(var warning in warnings.Take(30))Note(warning);
            if(warnings.Count>30)Note("Ещё предупреждений • "+(warnings.Count-30));
            if(!build){SetActivity("Проверка завершена");return;}
            job.RequireTools();
            await WaitForTab(token);
            var owner=Window.GetWindow(this);
            SetActivity("Выбор файла");
            if(warnings.Count>0&&Dialog.Show(owner,"Предупреждений • "+warnings.Count+". Продолжить сборку?","FixBuilder",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes){
                SetActivity("Сборка отменена");return;
            }
            var dialog=new Microsoft.Win32.SaveFileDialog{Filter="Программа установки|*.exe",FileName="AIS3_"+job.Version+(job.Numbers.Count==0?"":"_FIX_"+String.Join("-",job.Numbers.Take(12)))+".exe"};
            if(dialog.ShowDialog(owner)!=true){SetActivity("Сборка отменена");return;}
            var output=dialog.FileName;
            SetActivity("Сборка пакета…");
            IProgress<string> progress=new Progress<string>(Note);
            string hash=await Task.Run(()=>job.Build(output,progress),token);
            Note("Создано • "+output+"\nSHA-256 • "+hash);
            SetActivity("Пакет создан");
            Desktop.Save("Source",Folder.Text);Desktop.Save("BuildVersion",job.Version);
            Desktop.Save("BuildMultiple",Many.IsChecked==true?"1":"0");
            Desktop.Save("Delay",job.Delay);Desktop.Save("Duration",job.Duration);
            Desktop.Log("FixBuilder • "+job.Version+" • "+String.Join(",",job.Numbers)+" • "+Path.GetFileName(output)+" • SHA-256 "+hash);
        }catch(OperationCanceledException){SetActivity("Операция отменена");Note("Отменено.");}
         catch(Exception ex){SetActivity("Ошибка");Note("Ошибка • "+ex.Message);if(build)Desktop.Log("FixBuilder • ошибка "+ex.GetType().Name);}
        finally{EndWork();}
    }
}
internal class Package {
    internal string Version,Delay,Duration,Summary;
    internal CancellationToken Token;
    internal List<string> Sources=new List<string>();
    internal List<int> Numbers=new List<int>();
    readonly Dictionary<string,string> files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly string zip=Path.Combine(Desktop.Utils,@"7z\7z.exe"),stub=Path.Combine(Desktop.Utils,@"7z\7zS.sfx");
    long bytes;
    internal void RequireTools(){
        if(!File.Exists(zip)||!File.Exists(stub)||!File.Exists(Path.Combine(Desktop.Utils,@"7z\7z.dll")))throw new FileNotFoundException("Нужны 7z.exe, 7z.dll и 7zS.sfx в каталоге utils\\7z.");
    }
    internal List<string> Inspect(){
        Token.ThrowIfCancellationRequested();
        files.Clear();bytes=0;Summary="";
        if(!Regex.IsMatch(Version,@"\A[0-9]{1,8}(\.[0-9]{1,8}){1,5}\z"))throw new InvalidDataException("Проверьте версию АИС.");
        if(!Regex.IsMatch(Delay,@"\A[0-9]{1,5}\z")||!Regex.IsMatch(Duration,@"\A[1-9][0-9]{0,4}\z"))throw new InvalidDataException("Проверьте интервалы в секундах.");
        if(Sources.Count==0)throw new InvalidDataException("Выберите исправления.");
        var warnings=new List<string>();
        for(int i=1;i<Numbers.Count;i++)if(Numbers[i]-Numbers[i-1]>1)warnings.Add("Пропуск между "+Numbers[i-1]+" и "+Numbers[i]);
        foreach(string source in Sources){
            if(!String.Equals(Path.GetFileName(source),"Client",StringComparison.OrdinalIgnoreCase)||!Path.IsPathRooted(source))
                throw new InvalidDataException("Укажите полный путь к папке Client.");
            var root=new DirectoryInfo(source);
            if(!root.Exists)throw new DirectoryNotFoundException("Папка не найдена или недоступна • "+source);
            int count=0;
            foreach(var file in Walk(root)){
                string rel=file.FullName.Substring(root.FullName.Length+1);
                if(files.ContainsKey(rel))warnings.Add("Замена • "+rel);
                files[rel]=file.FullName;count++;
            }
            if(count==0)throw new InvalidDataException("Нет файлов • "+source);
        }
        foreach(var file in files.Values){
            Token.ThrowIfCancellationRequested();
            bytes+=new FileInfo(file).Length;
        }
        string size=bytes<1024?bytes+" Б":bytes<1048576?(bytes/1024.0).ToString("F1")+" КБ":(bytes/1048576.0).ToString("F1")+" МБ";
        Summary=String.Format("Файлов • {0}    Размер • {1}    Предупреждений • {2}",files.Count,size,warnings.Count);
        return warnings;
    }
    IEnumerable<FileInfo> Walk(DirectoryInfo dir){
        Token.ThrowIfCancellationRequested();
        if((dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Ссылка в исходных данных • "+dir.Name);
        foreach(var file in dir.EnumerateFiles()){
            Token.ThrowIfCancellationRequested();
            if((file.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Ссылка • "+file.Name);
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
            if(proc.ExitCode!=0)throw new IOException("7-Zip • код "+proc.ExitCode);
        }
    }
    internal string Build(string output,IProgress<string> progress){
        Token.ThrowIfCancellationRequested();
        RequireTools();
        if(!String.Equals(Path.GetExtension(output),".exe",StringComparison.OrdinalIgnoreCase)||
            Sources.Any(x=>output.StartsWith(Path.GetFullPath(x)+"\\",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Сохраните EXE вне исходных папок.");
        string id=Guid.NewGuid().ToString("N"),work=Path.Combine(Path.GetTempPath(),"ADFix-"+id);
        string part=Path.Combine(Path.GetDirectoryName(output),id+".partial");
        if(new DriveInfo(Path.GetPathRoot(work)).AvailableFreeSpace<bytes*2+10485760)throw new IOException("Недостаточно места во временной папке.");
        Directory.CreateDirectory(work);
        try{
            progress.Report("Подготовка файлов…");
            foreach(var file in files){
                Token.ThrowIfCancellationRequested();
                var path=Path.Combine(work,"Client",file.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(path));File.Copy(file.Value,path);
                File.SetAttributes(path,FileAttributes.Normal);
            }
            var enc=Encoding.GetEncoding(1251);
            File.WriteAllText(Path.Combine(work,"install.bat"),Script(),enc);
            if(Numbers.Count>0)File.WriteAllText(Path.Combine(work,"FixBuilder.Info.conf"),"[FixInfo]\r\nversion="+Version+"\r\nInstalled_fix="+String.Join(",",Numbers)+"\r\n",enc);
            progress.Report("Создание архива…");
            Seven(work,"a -mx5 bundle.7z Client install.bat"+(Numbers.Count>0?" FixBuilder.Info.conf":""));
            progress.Report("Проверка архива…");Seven(work,"t bundle.7z");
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
            catch(IOException){progress.Report("Проверьте временную папку "+work);}
            catch(UnauthorizedAccessException){progress.Report("Нет доступа для очистки "+work);}
        }
    }
    string Script(){
        string[] script={
            "@echo off","chcp 1251 >nul","cd /d \"%~dp0\" || exit /b 1",
            "set \"APP=%ProgramFiles%\\Ais3Prom\"","if defined ProgramFiles(x86) set \"APP=%ProgramFiles(x86)%\\Ais3Prom\"",
            "set \"CLIENT=%APP%\\Client\"",
            "findstr /L /C:\""+Version+"\" \"%CLIENT%\\ApplicationProfilingSettings.xml\" >nul || exit /b 2",
            "set \"NOTIFY=msg.exe\"","if exist \"%SystemRoot%\\Sysnative\\msg.exe\" set \"NOTIFY=%SystemRoot%\\Sysnative\\msg.exe\"",
            "\"%NOTIFY%\" console /time:"+Duration+" \"Через "+Delay+" с начнётся установка обновления АИС "+Version+". Сохраните документы и закройте клиент.\"",
            "timeout /t "+Delay+" /nobreak >nul || exit /b 3",
            "\"%NOTIFY%\" console /time:"+Duration+" \"Идёт установка. Дождитесь завершения.\"",
            "taskkill /f /t /im CommonComponents.UnifiedClient.exe 2>nul",
            "taskkill /f /t /im CommonComponents.Distribution.DeploymentAgent.exe 2>nul",
            "xcopy Client \"%CLIENT%\\\" /Y /R /H /E >nul || exit /b 4",
            "\"%CLIENT%\\CommonComponents.Catalog.IndexationUtility.exe\" || exit /b 5",
            Numbers.Count>0?"copy /Y FixBuilder.Info.conf \"%APP%\\FixBuilder.Info.conf\" >nul || exit /b 6":"rem Single Client",
            "\"%NOTIFY%\" console /time:"+Duration+" \"Обновление установлено. Можно запустить АИС.\"","exit /b 0"};
        return String.Join("\r\n",script)+"\r\n";
    }
}
}
