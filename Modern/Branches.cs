using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Xml.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.DirectoryServices;

namespace Modern {
public sealed class DirectoryRow {
    internal FavoriteEntry Entry;
    internal string Role,Department,Room,Telephone;
    internal Station PC;
    public string Domain {get;set;}
    public string Machine {get{return PC==null?"":PC.Name;}}
    public string Reachability {get{return PC==null?LinkHint:PC.Online;}}
    internal string LinkHint=Ui.T("ПК не найден");
    internal static void Link(List<DirectoryRow> entries,IEnumerable<Station> machines){
        // Mirror the displayName prefix lookup in DirectoryReader.Account, rejecting ambiguity in either direction.
        var users=entries.Where(r=>r.Type=="user"&&!String.IsNullOrWhiteSpace(r.Name)).ToList();
        foreach(var user in users){user.PC=null;user.LinkHint=Ui.T("ПК не найден");}
        var names=new Dictionary<string,DirectoryRow>(StringComparer.OrdinalIgnoreCase);
        foreach(var user in users){
            for(int i=1;i<=user.Name.Length;i++){
                string prefix=user.Name.Substring(0,i);
                names[prefix]=names.ContainsKey(prefix)?null:user;
            }
        }
        var ambiguous=new HashSet<DirectoryRow>();
        foreach(var machine in machines.GroupBy(m=>m.DeviceKey,StringComparer.OrdinalIgnoreCase).Select(g=>g.First())){
            DirectoryRow user;
            if(String.IsNullOrWhiteSpace(machine.Owner)||!names.TryGetValue(machine.Owner.Trim(),out user)||user==null)continue;
            if(user.PC!=null||ambiguous.Contains(user)){
                ambiguous.Add(user);user.PC=null;user.LinkHint=Ui.T("Несколько ПК");
            }else user.PC=machine;
        }
    }
    public string Name {get;set;}
    public string Login {get;set;}
    public string Description {get;set;}
    public string State {get;set;}
    public string Type {get;set;}
}
internal sealed class Branch {
    internal string Path,Kind;
    public string Label {get{return Path;}}
    internal bool Machines {get{return Kind=="pc"||Kind=="server";}}
    internal static List<Branch> Parse(string text){
        var list=new List<Branch>();
        foreach(string line in text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
            string[] parts=line.Split('|');
            string path=parts[0].Trim(),kind=parts.Length<2?"all":parts[1].Trim().ToLowerInvariant();
            if(path.Length==0||parts.Length>2||!new[]{"pc","server","user","all"}.Contains(kind))
                throw new InvalidDataException(Ui.T("Укажите путь и тип ветки, например Workstations|pc."));
            DirectoryScope.Nodes(path);
            if(list.Any(b=>String.Equals(b.Path,path,StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException(Ui.T("Повторяется ветка ")+path);
            list.Add(new Branch{Path=path,Kind=kind=="all"?"pc":kind});
        }
        if(list.Count==0)throw new InvalidDataException(Ui.T("Добавьте хотя бы одну ветку."));
        return list;
    }
}
internal sealed class DirectoryScope {
    internal string Domain,Root,Pattern,Branches;
    internal bool Legacy;
    internal static string Ini(string key,string fallback=""){
        string value=Config.ReadOption(Path.Combine(Desktop.Config,"optiones.ini"),key);
        return value.Length==0?fallback:value;
    }
    static IEnumerable<XElement> Read(string file){
        string path=Path.Combine(Desktop.Config,file.TrimStart('\\','/'));
        return File.Exists(path)?XDocument.Load(path).Descendants("AD"):Enumerable.Empty<XElement>();
    }
    static string Attr(XElement node,string attr){return node==null?"":((string)node.Attribute(attr)??"").Trim();}
    internal static string LastCode(){return Desktop.Get("Office",Attr(Read("last.xml").FirstOrDefault(),"desc"));}
    static string Key(string domain){ return "AD_"+System.Xml.XmlConvert.EncodeLocalName(domain.ToLowerInvariant()); }
    internal void Remember(Action<string,string> save=null){
        if(String.IsNullOrEmpty(Domain))return;
        if(save==null)save=Desktop.Save;
        save(Key(Domain),new XElement("profile",new XAttribute("root",Root),new XAttribute("pattern",Pattern),
            new XAttribute("legacy",Legacy),Branches).ToString(SaveOptions.DisableFormatting));
    }
    internal static DirectoryScope Profile(string domain){
        string saved=Desktop.Get(Key(domain));
        if(saved=="")return new DirectoryScope{Domain=domain,Root="",Pattern="",Branches="CN=Computers|pc\nCN=Users|user"};
        var data=XElement.Parse(saved);
        return new DirectoryScope{Domain=domain,Root=(string)data.Attribute("root"),Pattern=(string)data.Attribute("pattern"),
            Legacy=(bool)data.Attribute("legacy"),Branches=data.Value};
    }
    internal static DirectoryScope Current(){
        string domain=Desktop.Get("Domain",Ini("domain",Environment.GetEnvironmentVariable("USERDNSDOMAIN")??""));
        if(domain!=""&&Desktop.Get(Key(domain))!="")return Profile(domain);
        if(Desktop.Get("RootOU")==""&&Desktop.Get("OfficeOU")==""&&Desktop.Get("Branches")==""&&Ini("domain")=="")
            return Profile(domain);

        var last=Read("last.xml").FirstOrDefault();
        var region=Desktop.Get("Region",Attr(last,"reg"));
        var reg=Read("regions.xml").FirstOrDefault(r=>Attr(r,"desc")==region);
        string pc=Ini("domain_computerName","Workstations"),server=Ini("domain_serverName","Servers");
        return new DirectoryScope{
            Domain=domain,
            Root=Desktop.Get("RootOU",Attr(reg,"reg")),Pattern=Desktop.Get("OfficeOU",reg==null?"{код}":"IFNS{код}"),
            Branches=Desktop.Get("Branches",(pc=="workstations"?"Workstations":pc)+"|pc\n"+(server=="servers"?"Servers":server)+"|server\nUsers|user"),
            Legacy=Desktop.Get("UseCodes","1")=="1"
        };
    }
    internal static string Nodes(string path){
        if(String.IsNullOrWhiteSpace(path))return "";
        return String.Concat(path.Split('/').Reverse().Select(n=>{
            string value=n.Trim();
            bool cn=value.StartsWith("CN=",StringComparison.OrdinalIgnoreCase);
            if(cn||value.StartsWith("OU=",StringComparison.OrdinalIgnoreCase))value=value.Substring(3).Trim();
            if(value.Length==0||value.StartsWith("#")||value.Any(Char.IsControl)||value.IndexOfAny(",+\"\\<>;={}".ToCharArray())>=0)
                throw new InvalidDataException(Ui.T("Недопустимое имя ветки AD. Вложенные уровни разделяются через /."));
            return (cn?"CN=":"OU=")+value+",";
        }));
    }
    internal static List<string> Children(string domain,string parent){
        string suffix=new DirectoryScope{Domain=domain,Root="",Pattern=""}.Suffix("");
        var paths=new List<string>();
        using(var root=new DirectoryEntry("LDAP://"+domain+"/"+Nodes(parent)+suffix))
        using(var search=new DirectorySearcher(root,"(|(objectClass=organizationalUnit)(objectClass=container))",
            new[]{"name","objectClass"},SearchScope.OneLevel)){
            search.ReferralChasing=ReferralChasingOption.None;
            search.PageSize=200;
            search.ClientTimeout=TimeSpan.FromSeconds(15);
            search.ServerTimeLimit=TimeSpan.FromSeconds(12);
            using(var rows=search.FindAll())foreach(SearchResult row in rows){
                string name=Convert.ToString(row.Properties["name"][0]);
                bool unit=row.Properties["objectClass"].Cast<string>().Contains("organizationalUnit");
                string path=(parent==""?"":parent+"/")+(unit?"":"CN=")+name;
                if(name.Contains("/")||name.Contains("|")||name.Contains("=")||name.Trim()!=name)continue;
                try{Nodes(path);}catch(InvalidDataException){continue;}
                paths.Add(path);
            }
        }
        paths.Sort(StringComparer.CurrentCultureIgnoreCase);
        return paths;
    }
    internal string Suffix(string code){
        if(!Regex.IsMatch(Domain,@"\A[\p{L}0-9_-]+(\.[\p{L}0-9_-]+)*\z"))throw new InvalidDataException(Ui.T("Проверьте DNS-имя домена в настройках."));
        if(code.Contains("/")||code.Contains("="))throw new InvalidDataException(Ui.T("Введите только код или имя подразделения."));
        string pattern=Pattern;
        if(pattern.Contains("{код}")&&code.Length==0)throw new InvalidDataException(Ui.T("Введите код подразделения."));
        string root=Root,unit=pattern.Replace("{код}",code),extra="";
        if(Legacy&&code.Length>0&&pattern.Contains("{код}")&&String.Equals(Domain,Ini("domain"),StringComparison.OrdinalIgnoreCase)){
            foreach(var entry in Read("code.xml")){
                var records=Attr(entry,"desc")=="file"?Read(Attr(entry,"code")):new[]{entry};
                var found=records.FirstOrDefault(x=>String.Equals(Attr(x,"desc"),code,StringComparison.OrdinalIgnoreCase));
                if(found==null)continue;
                var region=Read("regions.xml").FirstOrDefault(x=>Attr(x,"desc")==Attr(entry,"reg"));
                if(region==null)continue;
                root=Attr(region,"reg");unit=Attr(found,"code");extra=Attr(found,"code_other");
                if(extra=="(no item)")extra="";
                break;
            }
        }
        return Nodes(extra)+Nodes(unit)+Nodes(root)+"DC="+Domain.Replace(".",",DC=");
    }
    internal static List<DirectoryRow> ReadRows(string path,bool disabled,CancellationToken token){
        var result=new List<DirectoryRow>();
        string bit="(userAccountControl:1.2.840.113556.1.4.803:=2)";
        string filter="(&(objectCategory=person)(objectClass=user)"+(disabled?bit:"(!"+bit+")")+")";
        using(var root=new DirectoryEntry("LDAP://"+path))
        using(var query=new DirectorySearcher(root,filter,new[]{"name","displayName","sAMAccountName","description","objectClass","userAccountControl","distinguishedName","dNSHostName","title","department","physicalDeliveryOfficeName","telephoneNumber"})){
            query.PageSize=500;query.ClientTimeout=TimeSpan.FromSeconds(40);
            using(var matches=query.FindAll())foreach(SearchResult row in matches){
                token.ThrowIfCancellationRequested();
                Func<string,string> get=key=>row.Properties.Contains(key)?Convert.ToString(row.Properties[key][0]):"";
                if(String.Equals(get("distinguishedName"),path.Substring(path.IndexOf('/')+1),StringComparison.OrdinalIgnoreCase))continue;
                int flags;
                string domain=path.Split('/')[0];
                var type=row.Properties["objectClass"].Cast<string>().LastOrDefault();
                result.Add(new DirectoryRow{Domain=domain,PC=type=="computer"?new Station{Domain=domain,Name=get("name"),Owner=get("description"),DnsName=get("dNSHostName")}:null,Name=get("displayName")==""?get("name"):get("displayName"),Login=get("sAMAccountName"),
                    Role=get("title"),Department=get("department"),Room=get("physicalDeliveryOfficeName"),Telephone=get("telephoneNumber"),
                    Type=type,Description=get("description"),
                    State=Int32.TryParse(get("userAccountControl"),out flags)?((flags&2)==0?Ui.T("Активна"):Ui.T("Отключена")):"—"});
            }
        }
        return result.OrderBy(r=>r.Name).ToList();
    }
}
}
