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
    internal bool Disabled;
    public string Domain {get;set;}
    public string Machine {get{return PC==null?"":PC.Name;}}
    public string Reachability {get{return PC==null?LinkHint:PC.Online;}}
    internal string LinkHint=Ui.T("ПК не найден");
    internal static void Link(List<DirectoryRow> entries,IEnumerable<Station> machines){
        // Mirror the displayName prefix lookup in DirectoryReader.Account, rejecting ambiguity in either direction.
        var users=entries.Where(r=>r.Type=="user"&&!r.Disabled&&!String.IsNullOrWhiteSpace(r.Name)).ToList();
        foreach(var user in users){user.PC=null;user.LinkHint=Ui.T("ПК не найден");}
        var names=new Dictionary<string,DirectoryRow>(StringComparer.OrdinalIgnoreCase);
        foreach(var user in users){
            for(int i=1;i<=user.Name.Length;i++){
                string prefix=user.Name.Substring(0,i);
                names[prefix]=names.ContainsKey(prefix)?null:user;
            }
        }
        var ambiguous=new HashSet<DirectoryRow>();
        foreach(var machine in machines.Where(pc=>!pc.Disabled).GroupBy(m=>m.DeviceKey,StringComparer.OrdinalIgnoreCase).Select(g=>g.First())){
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
    public string TypeLabel {get{return Type=="user"?Ui.T("Пользователь"):Type=="computer"?(PC!=null&&PC.Server?Ui.T("Сервер"):Ui.T("Компьютер")):Type=="group"?Ui.T("Группа"):Type;}}
}
[Flags]
internal enum AdObjects { Computers=1, Users=2, Groups=4 }

internal enum AccountFilter { All, Active, Disabled }
internal class DirectoryScope {
    internal string Domain="",Unit="";
    internal AdObjects Objects=AdObjects.Computers;
    internal bool Direct;
    internal static AdObjects Selection(System.Windows.Controls.CheckBox pcs,System.Windows.Controls.CheckBox users,System.Windows.Controls.CheckBox groups){
        return (pcs.IsChecked==true?AdObjects.Computers:0)|(users.IsChecked==true?AdObjects.Users:0)|(groups.IsChecked==true?AdObjects.Groups:0);
    }
    internal SearchScope Depth {get{return Direct?SearchScope.OneLevel:SearchScope.Subtree;}}
    internal bool Ready {get{return !String.IsNullOrWhiteSpace(Domain)&&!String.IsNullOrWhiteSpace(Unit);}}
    internal string LdapPath {
        get{
            if(!Ready)throw new InvalidDataException(Ui.T("Выберите OU в настройках."));
            return Domain+"/"+Nodes(Unit)+DomainDn(Domain);
        }
    }
    internal static string DomainDn(string domain){
        if(!Regex.IsMatch(domain,@"\A[\p{L}0-9_-]+(\.[\p{L}0-9_-]+)*\z"))throw new InvalidDataException(Ui.T("Проверьте DNS-имя домена в настройках."));
        return "DC="+domain.Replace(".",",DC=");
    }
    internal static string Ini(string key,string fallback=""){
        string value=Config.ReadOption(Path.Combine(Desktop.Config,"optiones.ini"),key);
        return value.Length==0?fallback:value;
    }
    static string Key(string domain){return "OU_"+System.Xml.XmlConvert.EncodeLocalName(domain.ToLowerInvariant());}
    internal void Remember(Action<string,string> save=null){
        if(Domain=="")return;
        if(save==null)save=Desktop.Save;
        save(Key(Domain),new XElement("scope",new XAttribute("unit",Unit),new XAttribute("direct",Direct),
            new XAttribute("objects",(int)Objects)).ToString(SaveOptions.DisableFormatting));
    }
    internal static DirectoryScope Profile(string domain){
        var profile=new DirectoryScope{Domain=domain};
        if(domain=="")return profile;
        string saved=Desktop.Get(Key(domain));
        if(saved=="")return profile;
        var data=XElement.Parse(saved);
        profile.Unit=(string)data.Attribute("unit")??"";
        profile.Direct=(bool?)data.Attribute("direct")??false;
        int mask=(int?)data.Attribute("objects")??1;
        if(mask>=1&&mask<=7)profile.Objects=(AdObjects)mask;
        return profile;
    }
    internal static DirectoryScope Current(){
        return Profile(Desktop.Get("Domain",Ini("domain",Environment.GetEnvironmentVariable("USERDNSDOMAIN")??"")));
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
        string suffix=DomainDn(domain);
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
    internal DirectorySearcher Search(DirectoryEntry root,string filter,string[] fields){
        return new DirectorySearcher(root,filter,fields,Depth){
            ReferralChasing=ReferralChasingOption.None,PageSize=500,ClientTimeout=TimeSpan.FromSeconds(40)};
    }
    // Keep the search parameters and mapping identical for LDAP and offline tests.
    internal virtual IEnumerable<Func<string,string>> Read(DirectorySearcher query){
        using(var matches=query.FindAll())foreach(SearchResult row in matches){
            yield return key=>{
                if(!row.Properties.Contains(key))return "";
                if(key=="objectClass")return row.Properties[key].Cast<string>().Contains("group")?"group":"user";
                return Convert.ToString(row.Properties[key][0]);
            };
        }
    }
    internal static string AccountClause(AccountFilter filter){
        const string bit="(userAccountControl:1.2.840.113556.1.4.803:=2)";
        return filter==AccountFilter.All?"":filter==AccountFilter.Disabled?bit:"(!"+bit+")";
    }
    internal static string RowFilter(AdObjects objects,AccountFilter status){
        string users="(&(objectCategory=person)(objectClass=user)"+AccountClause(status)+")";
        const string groups="(objectCategory=group)";
        if(!objects.HasFlag(AdObjects.Users))return groups;
        return objects.HasFlag(AdObjects.Groups)&&status!=AccountFilter.Disabled?"(|"+users+groups+")":users;
    }
    internal List<DirectoryRow> ReadRows(AdObjects objects,AccountFilter status,CancellationToken token){
        var result=new List<DirectoryRow>();
        if(!objects.HasFlag(AdObjects.Users)&&(!objects.HasFlag(AdObjects.Groups)||status==AccountFilter.Disabled))return result;
        string path=LdapPath;
        string filter=RowFilter(objects,status);
        using(var root=new DirectoryEntry("LDAP://"+path))
        using(var query=Search(root,filter,new[]{"name","displayName","sAMAccountName","description","objectClass","userAccountControl","distinguishedName","dNSHostName","title","department","physicalDeliveryOfficeName","telephoneNumber"})){
            foreach(var get in Read(query)){
                token.ThrowIfCancellationRequested();
                if(String.Equals(get("distinguishedName"),path.Substring(path.IndexOf('/')+1),StringComparison.OrdinalIgnoreCase))continue;
                int flags;
                string domain=path.Split('/')[0];
                var type=get("objectClass");
                result.Add(new DirectoryRow{Domain=domain,LinkHint=type=="group"?"—":Ui.T("ПК не найден"),Name=get("displayName")==""?get("name"):get("displayName"),Login=get("sAMAccountName"),
                    Role=get("title"),Department=get("department"),Room=get("physicalDeliveryOfficeName"),Telephone=get("telephoneNumber"),
                    Type=type,Description=get("description"),Disabled=Int32.TryParse(get("userAccountControl"),out flags)&&(flags&2)!=0,
                    State=Int32.TryParse(get("userAccountControl"),out flags)?((flags&2)==0?Ui.T("Активна"):Ui.T("Отключена")):"—"});
            }
        }
        return result;
    }
    internal static List<DirectoryRow> Combine(List<DirectoryRow> entries,List<Station> machines,AdObjects objects){
        if(objects.HasFlag(AdObjects.Users))DirectoryRow.Link(entries,machines);
        if(objects.HasFlag(AdObjects.Computers))entries.AddRange(machines.Select(pc=>new DirectoryRow{
            PC=pc,Name=pc.Name,Domain=pc.Domain,Description=pc.Owner,Type="computer",Login=pc.LoginName,
            Disabled=pc.Disabled,State=pc.Disabled?Ui.T("Отключена"):Ui.T("Активна")}));
        return entries.OrderBy(r=>r.Name).ToList();
    }
}
}
