using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Modern {
internal partial class Smoke {
    static void TestDiscovery(){
        var ip=IPAddress.Parse("192.168.10.1");
        var mask=IPAddress.Parse("255.255.255.0");
        var subnet=LocalSubnet.Create("Office",ip,mask);
        Check(subnet.Count==253&&subnet.Cidr=="192.168.10.0/24"&&subnet.Hosts().First()=="192.168.10.2"&&
            subnet.Hosts().Last()=="192.168.10.254","LAN excludes local, network and broadcast addresses");
        foreach(string value in new[]{"8.8.8.8","127.0.0.1","169.254.1.1","172.32.0.1","192.168.10.255","::1"})
            Check(LocalSubnet.Create("Demo",IPAddress.Parse(value),mask)==null,"LAN excludes "+value);
        Check(LocalSubnet.Create("Demo",ip,IPAddress.Parse("255.0.255.0"))==null&&
            LocalSubnet.Create("Demo",ip,IPAddress.Parse("255.255.255.254"))==null,"LAN rejects invalid or point-to-point mask");
        Check(LocalSubnet.Create("Demo",IPAddress.Parse("172.31.0.10"),IPAddress.Parse("255.255.0.0")).Count==65533,"LAN private /16");
        Check(LocalSubnet.Create("Demo",IPAddress.Parse("10.1.2.2"),IPAddress.Parse("255.255.255.252")).Hosts().Single()=="10.1.2.1","LAN private /30");
        var old=SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        try{
            Desktop.Palette(true);
            var shell=new Shell();Click(shell.NetworkTab);
            var view=(NetworkView)shell.NetworkHost.Content;
            var baseline=new List<NetworkDevice>{
                new NetworkDevice{Ip="192.168.10.2",Name="PC-002",Vendor="Dell",Kind="Компьютер",Mac="02:00:00:00:00:02"},
                new NetworkDevice{Ip="192.168.10.3",Name="PC-003",Mac="02:00:00:00:FF:03"},
                new NetworkDevice{Ip="192.168.10.4",Name="PC-004"},
                new NetworkDevice{Ip="192.168.10.70",Name="PRN-01",Vendor="HP",Kind="Принтер",Mac="02-00-00-00-00-05"}
            };
            view.Replace(baseline,"Office");
            int calls=0;
            Func<string,string,string> read=(local,address)=>{
                if(local!="192.168.10.1")throw new InvalidOperationException();
                Interlocked.Increment(ref calls);
                int n=Int32.Parse(address.Split('.')[3]);
                return n<=8?"02:00:00:00:00:"+n.ToString("X2"):null;
            };
            view.RangeBox.Text="192.168.10.2";
            Complete(view.ReadSubnet(subnet,read));
            var rows=view.Devices.Items.Cast<NetworkDevice>().ToList();
            Check(calls==253&&rows.Count==7&&rows[0].Name=="PC-002","LAN checks entire selected subnet and matches by MAC");
            Check(rows[1].Name==""&&rows[1].Unrecognized&&rows[1].Match=="Другой MAC","LAN does not assign stale identity");
            Check(rows[2].Match=="Только IP"&&rows[3].Match=="Смена IP"&&rows[3].Name=="PRN-01","LAN IP-only and moved devices");
            Check(rows[4].Unrecognized&&rows[4].Match=="Неизвестное"&&baseline.Count==4,"LAN finds unknown hosts outside inventory");
            var proxy=rows[0].Copy();proxy.Ip="192.168.10.90";
            var repeated=LocalInventory.Reconcile(new[]{rows[0],proxy},baseline);
            Check(repeated.All(d=>d.Match=="Общий MAC"&&d.Unrecognized),"LAN flags ambiguous shared MAC addresses");
            Check(LocalInventory.Reconcile(new[]{new NetworkDevice{Ip="192.168.10.4",Mac="02:00:00:00:00:04"}},
                baseline.Concat(baseline)).Single().Name=="PC-004","LAN duplicate AD records keep unambiguous IP label");
            view.OnlyUnknown.IsChecked=true;
            view.OnlyUnknown.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Check(view.Devices.Items.Count==4,"LAN unknown filter");
            Click(view.Reset);
            string csv=Path.GetTempFileName();
            try{
                NetworkImport.Write(csv,rows);
                Check(File.ReadAllText(csv).Contains("Другой MAC")&&NetworkImport.Read(csv).Count==7,"LAN CSV roundtrip");
            }finally{File.Delete(csv);}
            var path=NetworkHistory.Save(rows);
            Check(NetworkHistory.Load(path).Count==7,"LAN snapshots");
            Click(view.BackToInventory);
            Check(view.Devices.Items.Count==4&&view.Origin.Text=="Office","LAN restore previous list");
            Complete(view.ReadSubnet(subnet,(a,b)=>null));
            Check(view.Devices.Items.Count==4&&view.Status.Text.Contains("Нет ответов"),"LAN no replies preserve original list");
            Complete(view.ReadSubnet(subnet,(a,b)=>{throw new IOException("test");}));
            Check(view.Workspace.IsEnabled&&view.Devices.Items.Count==4&&view.Status.Text.Contains("test"),"LAN error recovery");
            var job=view.ReadSubnet(subnet,(a,b)=>{Thread.Sleep(10);return null;});
            Click(view.CancelScan);Complete(job);
            Check(view.DiscoveryOverlay.Visibility==Visibility.Collapsed&&view.Devices.Items.Count==4&&view.Status.Text=="Поиск отменён","LAN cancel restores UI");
            Complete(view.ReadSubnet(subnet,read));
            view.Devices.SelectedIndex=4;
            Render(shell,"SubnetDiscovery",1380,780);
            var empty=new NetworkView(()=>new List<NetworkDevice>());
            Complete(empty.ReadSubnet(subnet,read));
            Check(empty.Devices.Items.Count==7&&empty.Devices.Items.Cast<NetworkDevice>().All(d=>d.Unrecognized),"LAN works without an AD connection");
        }finally{SynchronizationContext.SetSynchronizationContext(old);}
    }
}
}
