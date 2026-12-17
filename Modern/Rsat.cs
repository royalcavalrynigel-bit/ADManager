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
    internal static string Install(string archive){
        string path=Path.GetFullPath(archive);
        if(path.StartsWith(@"\\")||new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Network)
            throw new InvalidDataException("Выберите архив на локальном диске.");
        var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"ADManager-FoD-"+Guid.NewGuid().ToString("N")));
        try{
            string source=Extract(path,dir.FullName);
            var command=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"dism.exe"),
                "/Online /Add-Capability /CapabilityName:Rsat.ActiveDirectory.DS-LDS.Tools~~~~0.0.1.0 /Source:\""+source+"\" /LimitAccess /NoRestart"){
                UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory
            };
            using(var process=Process.Start(command)){
                process.WaitForExit();
                if(process.ExitCode==3010)return "Установлено. Требуется перезагрузка компьютера.";
                if(process.ExitCode!=0)return "Ошибка DISM 0x"+process.ExitCode.ToString("X8")+". Проверьте версию и состав репозитория, включая Server Manager и языковые пакеты. Подробности в Windows\\Logs\\DISM\\dism.log.";
                return "DISM завершил установку.";
            }
        }finally{
            try{dir.Delete(true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}
}
