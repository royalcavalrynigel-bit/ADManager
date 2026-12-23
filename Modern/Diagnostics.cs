using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Modern {
public sealed class ProductStatus {
    public string Product {get;set;}
    public string Status {get;set;}
    public string Version {get;set;}
    public string Source {get;set;}
}
internal sealed class Diagnostics {
    internal const string DefaultPaths=@"C:\Install\ABBYY FineReader\FineReader.exe
C:\Portable\ABBYY FineReader\FineReader.exe
C:\Portable\FineReaderPortable.exe";
    internal readonly List<ProductStatus> Rows=new List<ProductStatus>();
    internal readonly List<string> Errors=new List<string>();
    internal static IEnumerable<string> Paths(string text){
        foreach(var path in text.Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries)){
            string p=path.Trim();
            if(!Regex.IsMatch(p,@"^[a-zA-Z]:\\[^:*?""<>|]+\.exe$",RegexOptions.IgnoreCase)||p.Split('\\').Contains(".."))
                throw new InvalidDataException(Ui.T(@"Укажите путь к EXE на диске ПК, например C:\Portable\FineReader.exe."));
            yield return Path.GetFullPath(p);
        }
    }
    internal readonly List<string> Stamps=new List<string>();
    internal static Reading<KeyValuePair<string,string>[]> Installed(Station pc,RegistryView view,bool force){
        return SessionCache.Shared.Read(pc,"registry/"+view,1440,force,()=>ReadRegistry(pc,view).ToArray());
    }
    static IEnumerable<KeyValuePair<string,string>> ReadRegistry(Station pc,RegistryView view){
        using(var hive=RegistryKey.OpenRemoteBaseKey(RegistryHive.LocalMachine,pc.Target,view))
        using(var entries=hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",false)){
            if(entries==null)throw new IOException(Ui.T("Раздел установленных программ недоступен."));
            foreach(string key in entries.GetSubKeyNames())using(var item=entries.OpenSubKey(key,false)){
                if(item==null)continue;
                var name=item.GetValue("DisplayName") as string;
                if(!String.IsNullOrWhiteSpace(name))yield return new KeyValuePair<string,string>(name,Convert.ToString(item.GetValue("DisplayVersion")));
            }
        }
    }
    static readonly string[] Products={"ABBYY FineReader","KES","КриптоПро CSP","Справки БК","Lotus Notes 6.5","Lotus Notes 8.5"};
    internal static int Match(string name,string version){
        var flags=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
        if(Regex.IsMatch(name,@"\bFine\s*Reader\b",flags)&&!Regex.IsMatch(name,@"(license server|licensing service|shell extension)",flags))return 0;
        if(Regex.IsMatch(name,@"^(Kaspersky Endpoint Security\b|KES\b)",flags))return 1;
        if(Regex.IsMatch(name,@"^(Крипто\s*Про|Crypto\s*Pro)\s*CSP\b",flags))return 2;
        if(Regex.IsMatch(name,@"Справки[\s\-«»""]*БК\b",flags))return 3;
        if(Regex.IsMatch(name,@"\b(Lotus|IBM)\s+(Lotus\s+)?Notes\b",flags)){
            var match=Regex.Match(version??"",@"^([68])\.5(?:\d?)(?:\D|$)");
            if(!match.Success)match=Regex.Match(name,@"\b([68])\.5(?:\D|$)");
            if(match.Success)return match.Groups[1].Value=="6"?4:5;
            return -2;
        }
        return -1;
    }
    internal static Diagnostics Check(Station pc,string paths,bool force=false){
        var result=new Diagnostics();
        var found=Products.Select(p=>new SortedSet<string>()).ToArray();
        bool notesUnknown=false;
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32}){
            try{
                var registry=Installed(pc,view,force);
                result.Stamps.Add(view+" "+registry.Stamp);
                foreach(var pair in registry.Value){
                    int id=Match(pair.Key,pair.Value);
                    if(id>=0)found[id].Add(String.IsNullOrWhiteSpace(pair.Value)?Ui.T("Версия не указана"):pair.Value);
                    if(id==-2&&!Regex.IsMatch(pair.Value,@"^\d+\.\d+"))notesUnknown=true;
                }
            }catch(Exception ex){result.Errors.Add(Ui.T("Реестр ")+view+" • "+ex.Message);}
        }
        bool incomplete=result.Errors.Count>0;
        string portable=null;
        if(found[0].Count==0){
            try{
                var location=SessionCache.Shared.Read(pc,"abbyy\0"+paths,1440,force,()=>FindPortable(pc,paths));
                result.Stamps.Add("ABBYY "+location.Stamp);
                portable=location.Value.Key;
                if(portable!=null)found[0].Add(location.Value.Value);
            }catch(Exception ex){result.Errors.Add("ABBYY • "+ex.Message);}
        }
        for(int i=0;i<Products.Length;i++){
            bool yes=found[i].Count>0,unknown=incomplete||(i==0&&result.Errors.Count>0)||(i>=4&&notesUnknown);
            result.Rows.Add(new ProductStatus{Product=Ui.T(Products[i]),Status=yes?Ui.T("Да"):unknown?Ui.T("Нет данных"):Ui.T("Не найдено"),
                Version=yes?String.Join(", ",found[i]):"—",Source=i==0&&portable!=null?Ui.T("Файл • ")+portable:
                i==0&&!yes?Ui.T("Реестр и заданные пути"):i>=4&&!yes&&notesUnknown?Ui.T("Не определена версия Notes"):Ui.T("Реестр ПК")});
        }
        return result;
    }
    static KeyValuePair<string,string> FindPortable(Station pc,string paths){
            foreach(string path in Paths(paths)){
                try{
                    string unc=BrowserPane.Resolve(path,pc.Target);
                    File.GetAttributes(unc);
                    var info=FileVersionInfo.GetVersionInfo(unc);
                    if(!Regex.IsMatch((info.ProductName??"")+" "+Path.GetFileName(path),@"fine\s*reader",RegexOptions.IgnoreCase))continue;
                    return new KeyValuePair<string,string>(path,String.IsNullOrWhiteSpace(info.FileVersion)?Ui.T("Версия не указана"):info.FileVersion);
                }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
            }
            return default(KeyValuePair<string,string>);
    }
}
}
