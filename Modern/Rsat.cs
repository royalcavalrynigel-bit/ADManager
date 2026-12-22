using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Microsoft.Win32;

namespace Modern {
internal static class Rsat {
    internal static string Build {get{return Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuildNumber",""));}}
    internal static string Extract(string archive,string folder){
        string root=Path.GetFullPath(folder)+Path.DirectorySeparatorChar;
        string source=null;
        using(var zip=ZipFile.OpenRead(archive)){
            if(zip.Entries.Count>12000||zip.Entries.Sum(e=>e.Length)>8L*1024*1024*1024)
                throw new InvalidDataException("Выберите компактный репозиторий FoD для AD DS.");
            foreach(var item in zip.Entries){
                string name=item.FullName.Replace('/','\\');
                if(Path.IsPathRooted(name)||name.Contains(":")||name.Split('\\').Any(p=>p=="."||p==".."||p.EndsWith(".")||p.EndsWith(" ")))
                    throw new InvalidDataException("Недопустимый путь в архиве.");
                string dest=Path.GetFullPath(Path.Combine(root,name));
                if(!dest.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Недопустимый путь в архиве.");
                if(name.EndsWith("\\"))continue;
                string dir=Path.GetDirectoryName(dest);
                Directory.CreateDirectory(dir);
                item.ExtractToFile(dest,false);
                if(Path.GetFileName(dest).StartsWith("Microsoft-Windows-ActiveDirectory-DS-LDS-Tools-FoD-Package~",StringComparison.OrdinalIgnoreCase)&&dest.EndsWith(".cab",StringComparison.OrdinalIgnoreCase))source=dir;
            }
        }
        if(source==null)throw new InvalidDataException("В архиве отсутствуют пакеты средств AD DS и AD LDS.");
        return source;
    }
    internal static string Install(string target,string archive,IProgress<string> progress){
        DirectoryReader.Host(target);
        bool local=String.Equals(target,Environment.MachineName,StringComparison.OrdinalIgnoreCase);
        var script=Path.Combine(Desktop.Home,"Install-Rsat.ps1");
        if(!File.Exists(script))throw new FileNotFoundException("Отсутствует Install-Rsat.ps1 рядом с программой.");
        using(var expected=typeof(Rsat).Assembly.GetManifestResourceStream("Modern.Install-Rsat.ps1"))
        using(var reader=new StreamReader(expected)){
            if(reader.ReadToEnd().Replace("\r\n","\n")!=File.ReadAllText(script).Replace("\r\n","\n"))
                throw new InvalidDataException("Сценарий RSAT отличается от комплекта сборки. Восстановите исходный файл.");
        }
        var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"ADManager-FoD-"+Guid.NewGuid().ToString("N")));
        try{
            var log=Path.Combine(dir.FullName,"status.log");
            var args="-NoProfile -NonInteractive -File \""+script+"\" -Target "+target+" -StatusFile \""+log+"\"";
            if(archive!=""){
                var path=Path.GetFullPath(archive);
                if(path.StartsWith(@"\\")||new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Network)
                    throw new InvalidDataException("Выберите архив на локальном диске.");
                progress.Report("Распаковка источника FoD…");
                args+=" -Source \""+Extract(path,Path.Combine(dir.FullName,"FoD"))+"\"";
            }
            var command=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),args){
                UseShellExecute=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=Environment.SystemDirectory
            };
            if(local)command.Verb="runas";
            using(var process=Process.Start(command)){
                string last="";
                while(!process.WaitForExit(400)){
                    try{
                        if(File.Exists(log)){
                            var line=File.ReadAllLines(log).LastOrDefault();
                            if(line!=null&&line!=last){last=line;progress.Report(line);}
                        }
                    }catch(IOException){}
                }
                var lines=File.Exists(log)?File.ReadAllLines(log):new string[0];
                if(lines.Length==0)throw new InvalidOperationException("PowerShell не запустил сценарий. Проверьте разрешение запуска и права. Код "+process.ExitCode);
                if(process.ExitCode!=0)throw new InvalidOperationException("Установка не завершена. "+String.Join(" • ",lines));
                return String.Join(" • ",lines);
            }
        }finally{
            try{dir.Delete(true);}catch(IOException ex){progress.Report(ex.Message);}catch(UnauthorizedAccessException ex){progress.Report(ex.Message);}
        }
    }
}
}
