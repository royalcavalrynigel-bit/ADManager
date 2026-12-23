using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Modern {
internal sealed class NetworkPrinter {
    internal static string Community="";
    internal string Ip,Host="",Model="",Manufacturer="",Serial="",Seen="",Diagnostic="";
    internal bool Online;
    static long Number(string value){
        var s=value.Trim();
        if(PrintQueueInfo.Literal(s)!=s||s==""||s.Contains(":"))throw new FormatException(Ui.T("Ожидается IPv4: ")+s);
        return IPAddress.Parse(s).GetAddressBytes().Aggregate(0L,(n,b)=>256*n+b);
    }
    internal static List<string> Pool(string input){
        var result=new SortedSet<long>();
        foreach(var part in input.Split(';',',','\n','\r')){
            if(String.IsNullOrWhiteSpace(part))continue;
            var pair=part.Split('-','/');
            if(pair.Length>2)throw new FormatException(Ui.T("Проверьте диапазон: ")+part);
            long first=Number(pair[0]),last=first;
            if(part.Contains("/")){
                int bits;
                if(!int.TryParse(pair[1],out bits)||bits<0||bits>32)throw new FormatException(Ui.T("Префикс CIDR: от 0 до 32."));
                long size=1L<<(32-bits);
                first=first/size*size;last=first+size-1;
                if(size>2){first++;last--;}
            }else if(pair.Length==2)last=Number(pair[1]);
            if(first<0x01000000||last>=0xe0000000L||first>last)throw new FormatException(Ui.T("Проверьте границы IPv4: ")+part);
            for(long i=first;i<=last;i++)
                if(result.Add(i)&&result.Count>65536)throw new FormatException(Ui.T("Не более 65 536 адресов за опрос."));
        }
        return result.Select(n=>new IPAddress(new[]{(byte)(n>>24),(byte)(n>>16),(byte)(n>>8),(byte)n}).ToString()).ToList();
    }
    internal static bool Virtual(string name){
        return Regex.IsMatch(name??"",@"PDF|XPS Document|OneNote|\bFax\b|Факс|Virtual|Print to File|Document Writer",RegexOptions.IgnoreCase);
    }
    internal static string Address(PrintQueueInfo q){
        if(Virtual(q.Name)||Virtual(q.Driver)||Regex.IsMatch((q.Port??"").Trim(),@"^(USB\d+|LPT\d+|COM\d+|FILE|PORTPROMPT|NUL):?$",RegexOptions.IgnoreCase))return "";
        if(!String.IsNullOrWhiteSpace(q.Address))return q.Address.Trim().TrimEnd('.');
        Uri uri;
        if(Uri.TryCreate(q.Port,UriKind.Absolute,out uri)&&uri.UserInfo==""&&
            (uri.Scheme=="ipp"||uri.Scheme=="ipps"||
            ((uri.Scheme=="http"||uri.Scheme=="https")&&(uri.Port==631||uri.AbsolutePath.StartsWith("/ipp/",StringComparison.OrdinalIgnoreCase)))))
            return uri.Host.TrimEnd('.');
        return "";
    }
    internal static Dictionary<string,NetworkPrinter> Load(string scope){
        using(var db=new LocalDb())return db.Query("SELECT ip,host,model,maker,serial,seen,online FROM netprinters WHERE scope=?",scope)
            .Select(r=>new NetworkPrinter{Ip=r[0],Host=r[1],Model=r[2],Manufacturer=r[3],Serial=r[4],Seen=r[5],Online=r[6]=="1"}).ToDictionary(p=>p.Ip);
    }
    internal static void Save(string scope,IEnumerable<NetworkPrinter> changes){
        using(var db=new LocalDb())db.Transaction(()=>{
            foreach(var p in changes)db.Query("INSERT OR REPLACE INTO netprinters VALUES(?,?,?,?,?,?,?,?)",scope,p.Ip,p.Host,p.Model,p.Manufacturer,p.Serial,p.Seen,p.Online?"1":"0");
        });
    }
    internal void Merge(Dictionary<string,NetworkPrinter> devices){
        NetworkPrinter old;
        if(devices.TryGetValue(Ip,out old)){
            if(!Online){old.Online=false;return;}
            if(Serial==""||old.Serial==""||Serial==old.Serial){
                if(Model=="")Model=old.Model;
                if(Manufacturer=="")Manufacturer=old.Manufacturer;
                if(Serial=="")Serial=old.Serial;
            }
        }
        if(Online)devices[Ip]=this;
    }
    async Task<bool> Tcp(int port,CancellationToken token){
        using(var client=new TcpClient()){
            try{
                var connect=client.ConnectAsync(Ip,port);
                if(await Task.WhenAny(connect,Task.Delay(750,token))!=connect)return false;
                await connect;return true;
            }catch(SocketException){return false;}
        }
    }
    async Task<bool> Echo(){
        try{using(var ping=new Ping())return (await ping.SendPingAsync(Ip,800)).Status==IPStatus.Success;}
        catch(PingException){return false;}
    }
    async Task<string> Reverse(CancellationToken token){
        try{
            var lookup=Dns.GetHostEntryAsync(Ip);
            if(await Task.WhenAny(lookup,Task.Delay(1200,token))==lookup){
                var entry=await lookup;
                if(entry.AddressList.Count(a=>a.AddressFamily==AddressFamily.InterNetwork)==1&&entry.AddressList.Any(a=>a.ToString()==Ip))
                    return entry.HostName.TrimEnd('.');
            }
        }catch(SocketException){}
        return "";
    }
    internal string Classify(bool pc,bool mib,bool ipp){
        Online=!pc&&!Virtual(Model)&&(mib||ipp);
        if(Online){Seen=LocalDb.Now;return Ui.T("Сетевой принтер");}
        return pc||Virtual(Model)?Ui.T("Другое устройство"):Ui.T("Не определено");
    }
    internal async Task Probe(HashSet<string> stations,string community,CancellationToken token){
        token.ThrowIfCancellationRequested();
        var echo=Echo();
        var dns=Reverse(token);
        int[] ports={9100,631,515};
        var open=ports.Select(n=>Tcp(n,token)).ToArray();
        var snmp=Task.Run(()=>PrinterMib.Read(this,community,token),token);
        await Task.WhenAll(open);
        var attributes=new NetworkPrinter{Ip=Ip};
        bool ipp=open[1].Result&&!token.IsCancellationRequested&&PrinterIpp.Read(attributes,token);
        bool mib=await snmp;
        Host=await dns;
        bool alive=await echo;
        token.ThrowIfCancellationRequested();
        if(ipp){Model=attributes.Model;Manufacturer=attributes.Manufacturer;Serial=attributes.Serial;}
        if(Manufacturer=="")Manufacturer=Regex.Match(Model,@"^(Hewlett[- ]Packard|HP|Canon|Brother|Xerox|Kyocera|Ricoh|Epson|Pantum|Samsung|Lexmark|Konica Minolta|Sharp|OKI)\b",RegexOptions.IgnoreCase).Value;
        bool pc=stations.Contains(Ip)||stations.Contains(Host)||stations.Contains(Host.Split('.')[0]);
        Diagnostic=Classify(pc,mib,ipp)+" • "+Ip+" "+Host+" • ICMP "+(alive?"+":"–")+
            " • TCP "+String.Join(", ",ports.Where((n,i)=>open[i].Result))+" • SNMP "+(community==""?Ui.T("выкл"):mib?"+":"–")+" • IPP "+(ipp?"+":"–");
    }
}
}
