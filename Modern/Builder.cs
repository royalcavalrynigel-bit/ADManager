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
public partial class BuilderWindow:Window {
    CancellationTokenSource cancel;
    public BuilderWindow(){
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
        Folder.TextChanged+=(o,e)=>List.Items.Clear();
        Browse.Click+=(o,e)=>{
            using(var dlg=new System.Windows.Forms.FolderBrowserDialog()){
                dlg.SelectedPath=Folder.Text;
                if(dlg.ShowDialog()==System.Windows.Forms.DialogResult.OK) {
                    Folder.Text=dlg.SelectedPath;
                    Many.IsChecked=!String.Equals(Path.GetFileName(Folder.Text),"Client",StringComparison.OrdinalIgnoreCase);
                    DiscoverFolders();
                }
            }
        };
        Many.Click+=(o,e)=>DiscoverFolders();
        Discover.Click+=(o,e)=>DiscoverFolders();
        All.Click+=(o,e)=>{foreach(CheckBox box in List.Items)box.IsChecked=true;};
        None.Click+=(o,e)=>{foreach(CheckBox box in List.Items)box.IsChecked=false;};
        Validate.Click+=async(o,e)=>await Run(false);
        Create.Click+=async(o,e)=>await Run(true);
        Cancel.Click+=(o,e)=>{if(cancel!=null)cancel.Cancel();};
        Closing+=(o,e)=>{if(cancel!=null){cancel.Cancel();e.Cancel=true;}};
        History.Click+=(o,e)=>Desktop.Journal(true);
    }
    void DiscoverFolders(){
        List.Items.Clear();
        try {
            if(Many.IsChecked!=true){Report.Text="Один каталог Client.";return;}
            var folders=new SortedDictionary<int,string>();
            foreach(string path in Directory.GetDirectories(Folder.Text)) {
                int n;
                if(Int32.TryParse(Path.GetFileName(path),out n)&&n>=0&&Directory.Exists(Path.Combine(path,"Client"))) {
                    if(folders.ContainsKey(n)) throw new InvalidDataException("Повторяется номер "+n);
                    folders.Add(n,path);
                }
            }
            foreach(var item in folders) List.Items.Add(new CheckBox{Content="Исправление "+item.Key,Tag=item,Margin=new Thickness(4)});
            Report.Text="Доступно исправлений • "+folders.Count;
        } catch(Exception ex){Report.Text=ex.Message;}
    }
    void Note(string text){Report.AppendText(text+Environment.NewLine);Report.ScrollToEnd();}
    async Task Run(bool build){
        Inputs.IsEnabled=Create.IsEnabled=Validate.IsEnabled=false; Cancel.IsEnabled=true;
        cancel=new CancellationTokenSource();var token=cancel.Token;
        Report.Clear();Progress.IsIndeterminate=true;
        try{
            var job=new Package{Version=VersionBox.Text.Trim(),Delay=Delay.Text.Trim(),Duration=Duration.Text.Trim(),Token=token};
            if(Many.IsChecked==true){
                foreach(CheckBox box in List.Items)if(box.IsChecked==true){
                    var pair=(KeyValuePair<int,string>)box.Tag;
                    job.Numbers.Add(pair.Key);
                    job.Sources.Add(Path.Combine(pair.Value,"Client"));
                }
            }else job.Sources.Add(Folder.Text.Trim().TrimEnd('\\'));
            var warnings=await Task.Run(()=>job.Inspect());
            Note(job.Summary);
            foreach(var warning in warnings.Take(30))Note(warning);
            if(warnings.Count>30)Note("Ещё предупреждений • "+(warnings.Count-30));
            if(!build)return;
            if(warnings.Count>0&&MessageBox.Show("Предупреждений • "+warnings.Count+". Продолжить сборку?","FixBuilder",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            var dialog=new Microsoft.Win32.SaveFileDialog{Filter="Программа установки|*.exe",FileName="AIS3_"+job.Version+(job.Numbers.Count==0?"":"_FIX_"+String.Join("-",job.Numbers.Take(12)))+".exe"};
            if(dialog.ShowDialog()!=true)return;
            var output=dialog.FileName;
            IProgress<string> progress=new Progress<string>(Note);
            string hash=await Task.Run(()=>job.Build(output,progress));
            Note("Создано • "+output+"\nSHA-256 • "+hash);
            Desktop.Save("Source",Folder.Text);Desktop.Save("BuildVersion",job.Version);
            Desktop.Save("Delay",job.Delay);Desktop.Save("Duration",job.Duration);
            Desktop.Log("FixBuilder • "+job.Version+" • "+String.Join(",",job.Numbers)+" • "+Path.GetFileName(output)+" • SHA-256 "+hash);
        }catch(OperationCanceledException){Note("Отменено.");}
         catch(Exception ex){Note("Ошибка • "+ex.Message);if(build)Desktop.Log("FixBuilder • ошибка "+ex.GetType().Name);}
        finally{cancel.Dispose();cancel=null;Progress.IsIndeterminate=false;Cancel.IsEnabled=false;Inputs.IsEnabled=Create.IsEnabled=Validate.IsEnabled=true;}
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
    internal List<string> Inspect(){
        if(!Regex.IsMatch(Version,@"\A[0-9]{1,8}(\.[0-9]{1,8}){1,5}\z"))throw new InvalidDataException("Проверьте версию АИС.");
        if(!Regex.IsMatch(Delay,@"\A[0-9]{1,5}\z")||!Regex.IsMatch(Duration,@"\A[1-9][0-9]{0,4}\z"))throw new InvalidDataException("Проверьте интервалы в секундах.");
        if(!File.Exists(zip)||!File.Exists(stub)||!File.Exists(Path.Combine(Desktop.Utils,@"7z\7z.dll")))throw new FileNotFoundException("Нужны 7z.exe, 7z.dll и 7zS.sfx в каталоге utils\\7z.");
        if(Sources.Count==0)throw new InvalidDataException("Выберите исправления.");
        var warnings=new List<string>();
        for(int i=1;i<Numbers.Count;i++)if(Numbers[i]-Numbers[i-1]>1)warnings.Add("Пропуск между "+Numbers[i-1]+" и "+Numbers[i]);
        foreach(string source in Sources){
            if(!String.Equals(Path.GetFileName(source),"Client",StringComparison.OrdinalIgnoreCase)||!Path.IsPathRooted(source))
                throw new InvalidDataException("Укажите полный путь к папке Client.");
            var root=new DirectoryInfo(source);
            int count=0;
            foreach(var file in Walk(root)){
                string rel=file.FullName.Substring(root.FullName.Length+1);
                if(files.ContainsKey(rel))warnings.Add("Замена • "+rel);
                files[rel]=file.FullName;count++;
            }
            if(count==0)throw new InvalidDataException("Нет файлов • "+source);
        }
        bytes=files.Values.Sum(f=>new FileInfo(f).Length);
        Summary=String.Format("Файлов • {0}    Размер • {1:F1} МБ    Предупреждений • {2}",files.Count,bytes/1048576.0,warnings.Count);
        return warnings;
    }
    IEnumerable<FileInfo> Walk(DirectoryInfo dir){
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
