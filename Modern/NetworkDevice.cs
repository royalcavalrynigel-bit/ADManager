using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Windows;

namespace Modern {
internal sealed class HardwareInventory {
    internal string Vendor="",Model="",Details="";
    readonly Dictionary<string,string> adapters=new Dictionary<string,string>();
    internal void Record(string ip,string mac){
        string previous;
        if(adapters.TryGetValue(ip,out previous)&&!String.Equals(previous,mac,StringComparison.OrdinalIgnoreCase))
            mac=""; // Multiple adapters claim this address. Do not select one for WoL.
        adapters[ip]=mac;
    }
    internal string MacFor(string ip){
        string mac;
        return adapters.TryGetValue(ip,out mac)?mac:"";
    }
}
internal sealed class NetworkDevice : System.ComponentModel.INotifyPropertyChanged {
    public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
    internal Station Computer;
    internal void SetMac(string value){
        Mac=value;
        var handler=PropertyChanged;
        if(handler!=null)handler(this,new System.ComponentModel.PropertyChangedEventArgs("Mac"));
    }
    public string Ip {get;set;}
    public string Name {get;set;}
    public string Mac {get;set;}
    public string Vendor {get;set;}
    public string Kind {get;set;}
    public string Source {get;set;}
    public string Change {get;set;}
    public string Match {get;set;}
    internal bool Unrecognized;
    public long Address {get{return Number(Ip);}}
    internal NetworkDevice(){Ip=Name=Mac=Vendor=Kind=Source=Change="";}
    internal NetworkDevice Copy(){var copy=(NetworkDevice)MemberwiseClone();copy.PropertyChanged=null;return copy;}
    internal static bool ValidIp(string ip){
        IPAddress value;
        return IPAddress.TryParse(ip,out value)&&value.AddressFamily==AddressFamily.InterNetwork&&ip==value.ToString();
    }
    static long Number(string ip){
        if(!ValidIp(ip))throw new FormatException(Ui.T("Неверный IPv4: ")+ip);
        return IPAddress.Parse(ip).GetAddressBytes().Aggregate(0L,(v,b)=>v*256+b);
    }
    // Test membership directly, including /0, without enumerating the address space.
    internal static Func<NetworkDevice,bool> Range(string input){
        if(String.IsNullOrWhiteSpace(input))return d=>true;
        var blocks=new List<Tuple<long,long>>();
        foreach(var part in input.Split(',', ';')){
            var pair=part.Split('-','/');
            if(pair.Length>2)throw new FormatException(Ui.T("Проверьте диапазон IP."));
            long low=Number(pair[0].Trim()),high=low;
            if(part.Contains("/")){
                int bits;
                if(!Int32.TryParse(pair[1].Trim(),out bits)||bits<0||bits>32)throw new FormatException(Ui.T("Префикс CIDR должен быть от 0 до 32."));
                long size=1L<<(32-bits);
                low=low/size*size;high=low+size-1;
            }else if(pair.Length==2)high=Number(pair[1].Trim());
            if(low>high)throw new FormatException(Ui.T("Начало диапазона больше конца."));
            blocks.Add(Tuple.Create(low,high));
        }
        return d=>{long n=d.Address;return blocks.Any(b=>n>=b.Item1&&n<=b.Item2);};
    }
    internal static NetworkDevice FromStation(Station pc){
        var d=new NetworkDevice{Computer=pc.Copy(),Ip=pc.Ip,Name=pc.Name??"",Source="AD"};
        HardwareInventory inventory;
        if(SessionCache.Shared.TryGet(pc,"inventory",out inventory)){
            d.Vendor=inventory.Vendor;
            d.Mac=inventory.MacFor(pc.Ip);
            NetworkImport.Enrich(d,inventory.Model);
        }
        if((pc.Os??"").IndexOf("Server",StringComparison.OrdinalIgnoreCase)>=0)d.Kind=Ui.T("Сервер");
        if(d.Kind=="")d.Kind=Ui.T("Компьютер");
        return d;
    }
}
public partial class Printers {
    internal IEnumerable<NetworkDevice> KnownPrinters(){
        foreach(var p in devices.Values){
            var row=new NetworkDevice{Ip=p.Ip,Name=p.Host??"",Vendor=p.Manufacturer??"",Kind=Ui.T("Принтер"),Source="PrintManager"};
            NetworkImport.Enrich(row,p.Model);
            yield return row;
        }
        foreach(var p in book.Devices){
            var row=new NetworkDevice{Ip=p.Endpoint,Name=p.Alias??"",Kind=Ui.T("Принтер"),Source="PrintManager"};
            NetworkImport.Enrich(row,p.Model);
            yield return row;
        }
    }
}
public partial class Shell {
    internal List<NetworkDevice> KnownDevices(){
        var all=computers.Rows.Concat(aisScan.Rows).Concat(records.Where(r=>r.Type=="computer"&&r.PC!=null).Select(r=>r.PC)).Where(pc=>NetworkDevice.ValidIp(pc.Ip))
            .GroupBy(pc=>pc.DeviceKey,StringComparer.OrdinalIgnoreCase).Select(g=>NetworkDevice.FromStation(g.First())).ToList();
        if(scope.Ready&&!Compact){
            var windows=Application.Current.Windows.OfType<Printers>().Where(w=>w.IsVisible).ToList();
            if(windows.Count==0)return all;
            var key=PrinterScope();
            var window=windows.FirstOrDefault(w=>w.ScopeId==key);
            if(window!=null)all.AddRange(window.KnownPrinters().Where(d=>NetworkDevice.ValidIp(d.Ip))
                .GroupBy(d=>d.Ip).Select(g=>g.OrderByDescending(d=>d.Vendor.Length).First()));
        }
        return all;
    }
}
internal static class WakePacket {
    internal static string Normalize(string mac){
        if(!Regex.IsMatch(mac??"", @"\A(?:[0-9a-fA-F]{12}|[0-9a-fA-F]{2}([:-])[0-9a-fA-F]{2}(?:\1[0-9a-fA-F]{2}){4})\z"))
            throw new FormatException(Ui.T("Введите MAC в формате AA:BB:CC:DD:EE:FF."));
        var hex=mac.Replace("-","").Replace(":","").ToUpperInvariant();
        if(hex=="000000000000"||(Convert.ToByte(hex.Substring(0,2),16)&1)!=0)
            throw new FormatException(Ui.T("Нужен индивидуальный MAC сетевого адаптера."));
        return String.Join(":",Enumerable.Range(0,6).Select(i=>hex.Substring(i*2,2)));
    }
    internal static byte[] Build(string mac){
        var bytes=Normalize(mac).Split(':').Select(s=>Convert.ToByte(s,16)).ToArray();
        return Enumerable.Repeat((byte)255,6).Concat(Enumerable.Range(0,16).SelectMany(i=>bytes)).ToArray();
    }
    internal static IPAddress Broadcast(IPAddress local,IPAddress mask,IPAddress target){
        var a=local.GetAddressBytes();var m=mask.GetAddressBytes();var t=target.GetAddressBytes();
        if(a.Length!=4||m.Length!=4||t.Length!=4||t[0]==0||t[0]>=224||t[0]==127||target.Equals(local))return null;
        var b=new byte[4];bool network=true;
        for(int i=0;i<4;i++){
            if((t[i]&m[i])!=(a[i]&m[i]))return null;
            if((t[i]&~m[i])!=0)network=false;
            b[i]=(byte)(a[i]|(~m[i]&255));
        }
        if(network||b.SequenceEqual(t)||m.All(x=>x==0))return null;
        return new IPAddress(b);
    }
    internal static void Send(string ip,string mac){
        var packet=Build(mac);
        var target=IPAddress.Parse(ip);
        var routes=(from nic in NetworkInterface.GetAllNetworkInterfaces()
                    where nic.OperationalStatus==OperationalStatus.Up &&
                        (nic.NetworkInterfaceType==NetworkInterfaceType.Ethernet||nic.NetworkInterfaceType==NetworkInterfaceType.Wireless80211)
                    from u in nic.GetIPProperties().UnicastAddresses
                    where u.Address.AddressFamily==AddressFamily.InterNetwork&&u.IPv4Mask!=null
                    let dest=Broadcast(u.Address,u.IPv4Mask,target)
                    where dest!=null select new {Address=u.Address,Dest=dest}).Distinct().ToList();
        if(routes.Count!=1)throw new InvalidOperationException(Ui.T("Нужна одна подходящая локальная подсеть Ethernet или Wi-Fi. Пакет не отправлен."));
        using(var udp=new UdpClient(new IPEndPoint(routes[0].Address,0))){
            udp.EnableBroadcast=true;
            udp.Send(packet,packet.Length,new IPEndPoint(routes[0].Dest,9));
        }
    }
}
}
