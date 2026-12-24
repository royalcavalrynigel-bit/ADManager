using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Modern {
// A scope is obtained from a local adapter, never from a remote host name or a CSV.
internal sealed class LocalSubnet {
    internal readonly string Adapter,Local,Cidr;
    readonly uint start,end;
    internal int Count {get{return (int)(end-start-2);}}
    LocalSubnet(string adapter,string ip,uint first,uint last,int prefix){
        Adapter=adapter;Local=ip;start=first;end=last;
        Cidr=Address(start)+"/"+prefix;
    }
    static string Address(uint value){
        return new IPAddress(new[]{(byte)(value>>24),(byte)(value>>16),(byte)(value>>8),(byte)value}).ToString();
    }
    static uint Number(IPAddress ip){
        return ip.GetAddressBytes().Aggregate(0u,(a,b)=>(a<<8)|b);
    }
    internal static LocalSubnet Create(string adapter,IPAddress ip,IPAddress mask){
        if(ip==null||mask==null||ip.AddressFamily!=AddressFamily.InterNetwork||mask.AddressFamily!=AddressFamily.InterNetwork)return null;
        uint n=Number(ip),m=Number(mask),first=n&m,last=first|~m;
        if(!((n>>24)==10||(n>>20)==0xAC1||(n>>16)==0xC0A8))return null;
        int prefix=0;
        for(uint bit=0x80000000;bit!=0&&(m&bit)!=0;bit>>=1)prefix++;
        if(prefix<16||prefix>30||m!=(uint.MaxValue<<(32-prefix))||n==first||n==last)return null;
        return new LocalSubnet(adapter,ip.ToString(),first,last,prefix);
    }
    internal static IEnumerable<LocalSubnet> Available(){
        foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
            if(nic.OperationalStatus!=OperationalStatus.Up||
                (nic.NetworkInterfaceType!=NetworkInterfaceType.Ethernet&&nic.NetworkInterfaceType!=NetworkInterfaceType.Wireless80211))continue;
            foreach(var address in nic.GetIPProperties().UnicastAddresses){
                if(address.Address.AddressFamily!=AddressFamily.InterNetwork)continue;
                var scope=Create(nic.Name,address.Address,address.IPv4Mask);
                if(scope!=null)yield return scope;
            }
        }
    }
    internal bool IsNeighbor(string ip){
        if(!NetworkDevice.ValidIp(ip)||ip==Local)return false;
        uint value=Number(IPAddress.Parse(ip));
        return value>start&&value<end;
    }
    internal IEnumerable<string> Hosts(){
        for(uint value=start+1;value<end;value++){
            string ip=Address(value);
            if(ip!=Local)yield return ip;
        }
    }
    public override string ToString(){return Adapter+"   ·   "+Cidr+"   ("+Local+")";}
}

internal static class LocalInventory {
    [DllImport("iphlpapi.dll",ExactSpelling=true)]
    static extern uint SendARP(uint destination,uint source,[Out] byte[] physicalAddress,ref uint size);

    // Windows resolves a local IPv4 neighbor on the explicitly selected interface.
    internal static string Resolve(string local,string ip){
        byte[] address=new byte[8];
        uint size=(uint)address.Length;
        uint status=SendARP(BitConverter.ToUInt32(IPAddress.Parse(ip).GetAddressBytes(),0),
            BitConverter.ToUInt32(IPAddress.Parse(local).GetAddressBytes(),0),address,ref size);
        if(status==67)return null; // ERROR_BAD_NET_NAME: no ARP reply
        if(status!=0)throw new Win32Exception((int)status);
        if(size!=6||address.Take(6).All(b=>b==0)||(address[0]&1)!=0)return null;
        return BitConverter.ToString(address,0,6).Replace('-',':');
    }
    internal static string KnownNeighbor(string ip,IEnumerable<LocalSubnet> interfaces,Func<string,string,string> resolve){
        LocalSubnet selected=null;
        foreach(var subnet in interfaces){
            if(ip==subnet.Local)return null;
            if(!subnet.IsNeighbor(ip))continue;
            if(selected!=null)return null;
            selected=subnet;
        }
        return selected==null?null:resolve(selected.Local,ip);
    }
    static string MacKey(string value){
        return (value??"").Replace("-","").Replace(":","").Replace(".","").ToUpperInvariant();
    }
    internal static List<NetworkDevice> Reconcile(IEnumerable<NetworkDevice> observed,IEnumerable<NetworkDevice> known){
        var records=known.ToList();
        var byMac=records.Where(r=>!String.IsNullOrEmpty(r.Mac)).ToLookup(r=>MacKey(r.Mac));
        var byIp=records.ToLookup(r=>r.Ip);
        var responses=observed.OrderBy(d=>d.Address).ToList();
        var shared=new HashSet<string>(responses.GroupBy(d=>MacKey(d.Mac))
            .Where(g=>g.Count()>1).Select(g=>g.Key));
        var results=new List<NetworkDevice>();
        foreach(var hit in responses){
            var row=hit.Copy();
            var matches=byMac[MacKey(row.Mac)].ToList();
            var sameIp=byIp[row.Ip].ToList();
            if(matches.Any(r=>r.Ip==row.Ip))matches=matches.Where(r=>r.Ip==row.Ip).ToList();
            if(shared.Contains(MacKey(row.Mac))){
                // Proxy ARP and multi-address adapters can both produce this result.
                row.Match=Ui.T("Общий MAC");row.Unrecognized=true;
            }else if(matches.Count!=0){
                row.Match=matches.Any(r=>r.Ip==row.Ip)?Ui.T("Известное"):Ui.T("Смена IP");
                var reference=matches[0];
                if(matches.All(r=>r.Name==reference.Name&&r.Ip==reference.Ip)){
                    row.Name=reference.Name;row.Vendor=reference.Vendor;row.Kind=reference.Kind;
                }
            }else if(sameIp.Count==0){
                row.Match=Ui.T("Неизвестное");row.Unrecognized=true;
            }else if(sameIp.Any(r=>!String.IsNullOrEmpty(r.Mac))){
                row.Match=Ui.T("Другой MAC");row.Unrecognized=true;
            }else{
                row.Match=Ui.T("Только IP");
                if(sameIp.All(r=>r.Name==sameIp[0].Name))row.Name=sameIp[0].Name;
            }
            results.Add(row);
        }
        return results;
    }
    internal static async Task<List<NetworkDevice>> Read(LocalSubnet scope,Func<string,string,string> resolve,
        CancellationToken token,IProgress<Tuple<int,int>> progress){
        var hits=new List<NetworkDevice>();
        var pending=new Queue<string>(scope.Hosts());
        var gate=new object();
        int done=0;
        using(var stop=CancellationTokenSource.CreateLinkedTokenSource(token)){
            Action work=()=>{
                while(!stop.IsCancellationRequested){
                    string ip;
                    lock(gate){
                        if(pending.Count==0)return;
                        ip=pending.Dequeue();
                    }
                    string mac;
                    try{mac=resolve(scope.Local,ip);}
                    catch{stop.Cancel();throw;}
                    lock(gate){
                        if(!String.IsNullOrEmpty(mac))hits.Add(new NetworkDevice{Ip=ip,Mac=mac,Source="ARP"});
                        done++;
                        if(progress!=null&&(done==scope.Count||done%Math.Max(1,scope.Count/500)==0))
                            progress.Report(Tuple.Create(done,hits.Count));
                    }
                }
            };
            await Task.WhenAll(Enumerable.Range(0,Math.Min(8,scope.Count)).Select(i=>Task.Run(work))).ConfigureAwait(false);
        }
        token.ThrowIfCancellationRequested();
        return hits;
    }
}
}
