using System;
using System.Collections.Generic;
using System.Linq;
using System.DirectoryServices;
using System.Management;
using System.IO;
using System.Xml.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Modern {
public class Station : System.ComponentModel.INotifyPropertyChanged {
    public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
    internal void Notify(){
        var handler=PropertyChanged;
        if(handler!=null)handler(this,new System.ComponentModel.PropertyChangedEventArgs(""));
    }
    public string Name {get;set;}
    public string Owner {get;set;}
    public string Location {get;set;}
    public string Phone {get;set;}
    public string Os {get;set;}
    public string Ip {get;set;}
    public string Online {get;set;}
    public string Version {get;set;}
    internal string Person,Login;
    internal string Users, Error, DnsName, Domain;
    internal string DeviceKey {get{return Domain+"\\"+Name;}}
    internal bool Workstation,Disabled;
    internal bool Server {get{return (Os??"").IndexOf("Server",StringComparison.OrdinalIgnoreCase)>=0;}}
    internal string LoginName;
    internal SearchScope UserDepth=SearchScope.Subtree;
    internal string Target {get{return DirectoryReader.Host(String.IsNullOrWhiteSpace(DnsName)?Name:DnsName);}}
    internal long? Latency;
    internal string NetworkStamp,AisStamp;
    internal bool NetworkReused,AisReused;
    public string NetworkHint {
        get { return Latency.HasValue ? Ui.T("Ответ ICMP за ")+Latency+Ui.T(" мс") :
            Online==Ui.T("Нет ICMP") ? Ui.T("Нет ответа на ping. Другие службы могут быть доступны.") : Online; }
    }
    internal Station Copy() {
        var snapshot=(Station)MemberwiseClone();
        snapshot.PropertyChanged=null;
        return snapshot;
    }
    internal void Apply(Station s) {
        NetworkStamp=s.NetworkStamp;AisStamp=s.AisStamp;
        NetworkReused=s.NetworkReused;AisReused=s.AisReused;
        Login=s.Login;Person=s.Person;Ip=s.Ip; Online=s.Online; Latency=s.Latency; Version=s.Version;
        Error=s.Error; Phone=s.Phone; Location=s.Location; Notify();
    }
}

internal static class DirectoryReader {
    internal static string Host(string name) {
        if (String.IsNullOrEmpty(name) || !Regex.IsMatch(name,@"\A[a-zA-Z0-9][a-zA-Z0-9_-]{0,62}(\.[a-zA-Z0-9][a-zA-Z0-9_-]{0,62})*\z"))
            throw new InvalidDataException(Ui.T("Некорректное имя компьютера."));
        return name;
    }
    static string Value(SearchResult r,string key) {
        return r.Properties.Contains(key) ? Convert.ToString(r.Properties[key][0]) : "";
    }
    static string Escape(string s) {
        return s.Replace("\\",@"\5c").Replace("*",@"\2a").Replace("(",@"\28").Replace(")",@"\29").Replace("\0",@"\00");
    }
    internal static List<Station> Load(DirectoryScope scope,AccountFilter status,CancellationToken token) {
        string path=scope.LdapPath;
        var list=new List<Station>();
        using(var root=new DirectoryEntry("LDAP://"+path))
        using(var search=scope.Search(root,"(&(objectCategory=computer)"+DirectoryScope.AccountClause(status)+")",
            new[]{"cn","description","location","operatingSystem","operatingSystemVersion","dNSHostName","userAccountControl","sAMAccountName"})) {
            foreach(var get in scope.Read(search)){
                token.ThrowIfCancellationRequested();
                int flags;
                bool known=Int32.TryParse(get("userAccountControl"),out flags);
                bool disabled=known&&(flags&2)!=0;
                var pc=new Station{Domain=scope.Domain,Disabled=disabled,DnsName=get("dNSHostName"),Name=get("cn"),Owner=get("description"),Location=get("location"),
                    Os=(get("operatingSystem")+" "+get("operatingSystemVersion")).Trim(),Users=path,UserDepth=scope.Depth,LoginName=get("sAMAccountName"),
                    Online=disabled?Ui.T("Отключена"):Ui.T("Ожидание")};
                pc.Workstation=known&&!pc.Server&&(flags&0x2002)==0;
                list.Add(pc);
            }
        }
        return list.OrderBy(s=>s.Name).ToList();
    }
    internal static string Account(Station s,bool full) {
        if(String.IsNullOrWhiteSpace(s.Owner)) return full?Ui.T("Описание компьютера не заполнено."):"";
        return LookupAccount(s,full,(path,depth)=>ReadAccount(s,full,path,depth));
    }
    // A null result means zero matches. Errors and ambiguous matches must not widen the search.
    internal static string LookupAccount(Station s,bool full,Func<string,SearchScope,string> read) {
        var result=read(s.Users,s.UserDepth);
        if(result!=null || !full)return result??"";
        var path=s.Users??"";
        int slash=path.IndexOf('/');
        if(slash>0){
            var region=Regex.Match(path.Substring(slash+1),@"(?:^|,)(OU=(?:UFNS|УФНС)\s*\d{2}(?:,.*)?)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            if(region.Success){
                var root=path.Substring(0,slash+1)+region.Groups[1].Value;
                if(root!=path || s.UserDepth!=SearchScope.Subtree)
                    result=read(root,SearchScope.Subtree);
            }
        }
        return result??Ui.T("Нет совпадения в AD.");
    }
    static string ReadAccount(Station s,bool full,string path,SearchScope depth) {
        string[] fields={"displayName","sAMAccountName","telephoneNumber","mail","title","department","company",
            "physicalDeliveryOfficeName","manager","whenCreated","pwdLastSet","lastLogonTimestamp","memberOf","userAccountControl",
            "msDS-User-Account-Control-Computed","msDS-UserPasswordExpiryTimeComputed","accountExpires"};
        using(var root=new DirectoryEntry("LDAP://"+path))
        using(var search=new DirectorySearcher(root,"(&(objectCategory=person)(objectClass=user)(displayName="+Escape(s.Owner)+"*)(!(userAccountControl:1.2.840.113556.1.4.803:=2)))",
            full?fields:new[]{"telephoneNumber","physicalDeliveryOfficeName","displayName","sAMAccountName"})) {
            search.SearchScope=depth;search.ReferralChasing=ReferralChasingOption.None;search.SizeLimit=2;
            search.ClientTimeout=TimeSpan.FromSeconds(8);
            using(var matches=search.FindAll()) {
                if(matches.Count==0)return null;
                if(matches.Count>1)return full?Ui.T("Найдено несколько пользователей. Уточните ФИО."):"";
                var r=matches[0];
                if(!full){
                    s.Person=Value(r,"displayName");s.Login=Value(r,"sAMAccountName");
                    if(String.IsNullOrWhiteSpace(s.Location))s.Location=Value(r,"physicalDeliveryOfficeName");
                    return Value(r,"telephoneNumber");
                }
                string[] captions={Ui.T("ФИО"),Ui.T("Логин"),Ui.T("Телефон"),Ui.T("Почта"),Ui.T("Должность"),Ui.T("Отдел"),Ui.T("Организация"),Ui.T("Кабинет"),Ui.T("Руководитель"),Ui.T("Создана"),Ui.T("Смена пароля"),Ui.T("Вход (приблизительно)")};
                var lines=new List<string>{Ui.T("Активная учётная запись • совпадение по началу ФИО")};
                for(int i=0;i<captions.Length;i++) {
                    string val=Value(r,fields[i]); long number;
                    if(i>=10 && Int64.TryParse(val,out number)) val=number>0?DateTime.FromFileTime(number).ToString():"—";
                    if(val.Length>0) lines.Add(captions[i]+"    "+val);
                }
                long bits;
                if(Int64.TryParse(Value(r,"msDS-User-Account-Control-Computed"),out bits))
                    lines.Add(Ui.T("Блокировка    ")+((bits&16)!=0?Ui.T("Да"):Ui.T("Нет")));
                foreach(var key in new[]{"accountExpires","msDS-UserPasswordExpiryTimeComputed"}){
                    long ticks;
                    if(!Int64.TryParse(Value(r,key),out ticks))continue;
                    var date=ticks==Int64.MaxValue||ticks==0&&key=="accountExpires"?Ui.T("Бессрочно"):
                        ticks<=0?Ui.T("Требуется смена"):DateTime.FromFileTime(ticks).ToString();
                    lines.Add((key=="accountExpires"?Ui.T("Срок учётной записи    "):Ui.T("Срок пароля    "))+date);
                }
                if(r.Properties.Contains("memberOf")) lines.Add(Ui.T("Прямое членство\n")+String.Join("\n",r.Properties["memberOf"].Cast<string>().Select(x=>x.Split(',')[0])));
                return String.Join("\n",lines);
            }
        }
    }
    internal static string Profile(Station s) {
        Host(s.Target);
        if(String.IsNullOrWhiteSpace(s.Owner))throw new InvalidDataException(Ui.T("Нет владельца в AD."));
        string sid;
        using(var root=new DirectoryEntry("LDAP://"+s.Users))
        using(var search=new DirectorySearcher(root,"(&(objectCategory=person)(objectClass=user)(displayName="+Escape(s.Owner)+"*)(!(userAccountControl:1.2.840.113556.1.4.803:=2)))",new[]{"objectSid"})){
            search.SearchScope=s.UserDepth;search.ReferralChasing=ReferralChasingOption.None;search.SizeLimit=2;
            using(var matches=search.FindAll()){
                if(matches.Count!=1)throw new InvalidDataException(Ui.T("Для открытия профиля нужен один однозначно определённый пользователь."));
                sid=new System.Security.Principal.SecurityIdentifier((byte[])matches[0].Properties["objectSid"][0],0).Value;
            }
        }
        using(var query=new ManagementObjectSearcher(@"\\"+s.Target+@"\root\cimv2","SELECT LocalPath FROM Win32_UserProfile WHERE SID='"+sid+"'"))
        using(var result=query.Get())foreach(ManagementBaseObject row in result)using(row)return (string)row["LocalPath"];
        throw new DirectoryNotFoundException(Ui.T("На этом компьютере не найден локальный профиль владельца."));
    }
    internal static Reading<string> Software(Station s,bool force) {
        var result=new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        var readings=new[]{Microsoft.Win32.RegistryView.Registry64,Microsoft.Win32.RegistryView.Registry32}
            .Select(view=>Diagnostics.Installed(s,view,force)).ToArray();
        foreach(var entry in readings.SelectMany(x=>x.Value))result.Add(entry.Key+"    "+entry.Value);
        return new Reading<string>{Time=readings.Min(x=>x.Time),Reused=readings.Any(x=>x.Reused),
            Value=Ui.T("Программы из реестра компьютера • ")+result.Count+"\n\n"+String.Join("\n",result)};
    }
    const string AdapterQuery="SELECT MACAddress,IPAddress FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled=True";
    static void RecordAdapter(HardwareInventory result,ManagementBaseObject row){
        foreach(var ip in (row["IPAddress"] as string[])??new string[0])
            if(NetworkDevice.ValidIp(ip))result.Record(ip,Convert.ToString(row["MACAddress"]));
    }
    internal static HardwareInventory ReadAdapters(Station pc){
        var result=new HardwareInventory();
        var timeout=TimeSpan.FromSeconds(5);
        var scope=new ManagementScope(@"\\"+pc.Target+@"\root\cimv2",new ConnectionOptions{Timeout=timeout});
        using(var query=new ManagementObjectSearcher(scope,new ObjectQuery(AdapterQuery),
            new EnumerationOptions{Timeout=timeout,ReturnImmediately=true}))
        using(var rows=query.Get())foreach(ManagementBaseObject row in rows)using(row)RecordAdapter(result,row);
        return result;
    }
    internal static HardwareInventory Inventory(Station s) {
        var result=new HardwareInventory();
        var scope=new ManagementScope(@"\\"+s.Target+@"\root\cimv2",new ConnectionOptions{Timeout=TimeSpan.FromSeconds(10)});
        var lines=new List<string>();
        Action<string,Action<ManagementBaseObject>> query=(sql,read)=>{
            using(var q=new ManagementObjectSearcher(scope,new ObjectQuery(sql),new EnumerationOptions{Timeout=TimeSpan.FromSeconds(10),ReturnImmediately=true}))
            using(var rows=q.Get()) foreach(ManagementBaseObject row in rows) using(row) read(row);
        };
        query("SELECT UserName,Manufacturer,Model,TotalPhysicalMemory FROM Win32_ComputerSystem",r=>{
            lines.Add(Ui.T("Пользователь консоли    ")+r["UserName"]);
            result.Vendor=Convert.ToString(r["Manufacturer"]);
            result.Model=Convert.ToString(r["Model"]);
            lines.Add(Ui.T("Производитель    ")+result.Vendor);
            lines.Add(Ui.T("Модель    ")+r["Model"]);
            lines.Add(Ui.T("ОЗУ    ")+Gb(r["TotalPhysicalMemory"]));
        });
        query("SELECT SerialNumber FROM Win32_BIOS",r=>lines.Add(Ui.T("Серийный номер    ")+r["SerialNumber"]));
        query("SELECT Name FROM Win32_Processor",r=>lines.Add(Ui.T("Процессор    ")+r["Name"]));
        query("SELECT LastBootUpTime FROM Win32_OperatingSystem",r=>lines.Add(Ui.T("Загрузка    ")+ManagementDateTimeConverter.ToDateTime((string)r["LastBootUpTime"])));
        query("SELECT DeviceID,FreeSpace,Size FROM Win32_LogicalDisk WHERE DriveType=3",r=>lines.Add(r["DeviceID"]+Ui.T("    свободно ")+Gb(r["FreeSpace"])+Ui.T(" из ")+Gb(r["Size"])));
        query(AdapterQuery,r=>{
            lines.Add("MAC    "+r["MACAddress"]);
            RecordAdapter(result,r);
        });
        query("SELECT Name FROM Win32_Printer",r=>lines.Add(Ui.T("Принтер    ")+r["Name"]));
        result.Details=String.Join("\n",lines);
        return result;
    }
    static string Gb(object value) { return (Convert.ToDouble(value)/1073741824).ToString("0.0")+Ui.T(" ГБ"); }
    // A timed-out synchronous LDAP or UNC call can outlive the UI deadline.
    // Its permit stays occupied until the OS actually returns.
    static readonly SemaphoreSlim devices=new SemaphoreSlim(10),versions=new SemaphoreSlim(10);
    internal static async Task BoundedProbe(Station pc,bool ais,CancellationToken token,
        Action<Station> testProbe=null,int deadline=6500,bool networkOnly=false,bool includeAccount=false,bool force=false){
        var pool=ais?versions:devices;
        if(ais&&!token.IsCancellationRequested){pc.Version=pc.Error=pc.AisStamp="";pc.AisReused=false;}
        var copy=pc.Copy();
        if(!await pool.WaitAsync(1200,token)){
            pc.Online=Ui.T("Тайм-аут");pc.Error=Ui.T("Заняты сетевые запросы");pc.Notify();return;
        }
        using(var stop=CancellationTokenSource.CreateLinkedTokenSource(token)){
            var ct=stop.Token;
            var work=Task.Run(()=>{
                try{
                    if(ct.IsCancellationRequested)return;
                    if(testProbe!=null){testProbe(copy);return;}
                    CachedNetwork(copy,force||networkOnly,ct);
                    if(ct.IsCancellationRequested||networkOnly)return;
                    if(ais){
                        CachedAis(copy,force,true,ct);
                        if(!String.IsNullOrEmpty(copy.Error))return;
                    }
                    if((!ais||includeAccount)&&!ct.IsCancellationRequested){
                        try{CachedContact(copy,force,ct);}catch{copy.Phone=Ui.T("Ошибка AD");}
                    }
                }catch(Exception ex){copy.Online=Ui.T("Ошибка");copy.Error=ex.Message;}
                finally{pool.Release();}
            });
            if(await Task.WhenAny(work,Task.Delay(deadline,ct))==work){
                stop.Cancel();
                if(!token.IsCancellationRequested)pc.Apply(copy);
            }else{
                stop.Cancel();
                if(token.IsCancellationRequested)return;
                pc.Error=Ui.T("Истекло время ожидания");pc.Online=Ui.T("Тайм-аут");pc.Latency=null;pc.Notify();
            }
        }
    }
    internal static void CachedContact(Station pc,bool force,CancellationToken token){
        var result=SessionCache.Shared.Read(pc,"contact\0"+pc.UserDepth+"|"+pc.Users+"\0"+pc.Owner+"\0"+pc.Location,10,force,()=>{
            var data=pc.Copy();
            data.Phone=Account(data,false);
            return data;
        },data=>!token.IsCancellationRequested&&!String.IsNullOrWhiteSpace(data.Login));
        pc.Login=result.Value.Login;pc.Person=result.Value.Person;
        pc.Phone=result.Value.Phone;pc.Location=result.Value.Location;
    }
    internal static void CachedNetwork(Station pc,bool force,CancellationToken token){
        var result=SessionCache.Shared.Read(pc,"network",10,force,()=>{
            var data=pc.Copy();Network(data);return data;
        },data=>!token.IsCancellationRequested&&data.Online==Ui.T("В сети"));
        pc.Online=result.Value.Online;pc.Ip=result.Value.Ip;pc.Latency=result.Value.Latency;
        pc.NetworkStamp=result.Stamp;pc.NetworkReused=result.Reused;
    }
    internal static void CachedAis(Station pc,bool force,bool checkPort,CancellationToken token){
        var result=SessionCache.Shared.Read(pc,"ais",30,force,()=>{
            var data=pc.Copy();
            if(checkPort&&!CanReadAis(data,SmbAvailable)){
                data.Version="";
                data.Error=String.IsNullOrEmpty(data.Ip)?Ui.T("Ошибка DNS"):Ui.T("SMB недоступен (445)");
            }else if(!token.IsCancellationRequested)ReadAis(data);
            else throw new OperationCanceledException(token);
            return data;
        },data=>!token.IsCancellationRequested&&String.IsNullOrEmpty(data.Error)&&!String.IsNullOrWhiteSpace(data.Version));
        pc.Version=result.Value.Version;pc.Error=result.Value.Error;
        pc.AisStamp=result.Stamp;pc.AisReused=result.Reused;
    }
    internal static bool CanReadAis(Station pc,Func<string,bool> reachable){
        return !String.IsNullOrEmpty(pc.Ip)&&reachable(pc.Ip);
    }
    static bool SmbAvailable(string ip){
        var address=IPAddress.Parse(ip);
        using(var socket=new System.Net.Sockets.TcpClient(address.AddressFamily)){
            try{
                var connect=socket.BeginConnect(address,445,null,null);
                using(var handle=connect.AsyncWaitHandle){
                    if(!handle.WaitOne(900))return false;
                    socket.EndConnect(connect);
                    return socket.Connected;
                }
            }catch(System.Net.Sockets.SocketException){return false;}
        }
    }
    internal static void Network(Station s) {
        Host(s.Target);
        s.Ip="";s.Latency=null;
        try {
            var ips=Dns.GetHostAddresses(s.Target);
            var ip=ips.FirstOrDefault(a=>a.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork)??ips.First();
            s.Ip=ip.ToString();
            using(var ping=new Ping()) {
                var reply=ping.Send(ip,800);
                s.Online=reply.Status==IPStatus.Success?Ui.T("В сети"):Ui.T("Нет ICMP");
                if(reply.Status==IPStatus.Success)s.Latency=reply.RoundtripTime;
            }
        } catch { s.Online=s.Ip==""?Ui.T("Ошибка DNS"):Ui.T("Нет ICMP"); }
        Desktop.PingLog(s);
    }
    internal static void ReadAis(Station s){
        Host(s.Target);
        s.Version=s.Error="";
        string folder=@"\\"+s.Target+@"\C$\Program Files (x86)\Ais3Prom\";
        try {
            var settings=new System.Xml.XmlReaderSettings{
                DtdProcessing=System.Xml.DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4194304
            };
            using(var file=File.OpenRead(folder+@"configurations\master.vars.xml"))
            using(var reader=System.Xml.XmlReader.Create(file,settings)){
                var xml=XDocument.Load(reader);
                s.Version=xml.Descendants("var").Where(v=>(string)v.Attribute("name")=="CSC.Client.Version").Select(v=>v.Value.Trim()).FirstOrDefault();
            }
            if(String.IsNullOrEmpty(s.Version)) s.Error=Ui.T("Нет версии");
        } catch(UnauthorizedAccessException) { s.Error=Ui.T("Нет доступа"); }
          catch(FileNotFoundException) { s.Error=Ui.T("Нет файла"); }
          catch(DirectoryNotFoundException) { s.Error=Ui.T("Нет каталога"); }
          catch(System.Xml.XmlException) { s.Error=Ui.T("Ошибка XML"); }
          catch(IOException) { s.Error=Ui.T("Ошибка SMB"); }
    }
}
}
