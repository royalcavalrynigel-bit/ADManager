using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Modern {
internal static partial class NetworkTests {
    static void Assert(bool condition,string name){Smoke.Check(condition,name);}
    static void Reject(Action action,string name){
        try{action();}catch(FormatException){Assert(true,name);return;}
        Assert(false,name);
    }
    internal static void CheckCore(){
        CheckHistory();CheckImport();
        var pc=new Station{Ip="192.0.2.19",Name="TEST-19",Os="Windows 11"};
        var hardware=new HardwareInventory{Vendor="Lenovo",Model="ThinkPad"};
        hardware.Record(pc.Ip,"02:01:02:03:04:05");
        SessionCache.Shared.Read(pc,"inventory",30,true,()=>hardware);
        var d=NetworkDevice.FromStation(pc);
        Assert(d.Mac=="02:01:02:03:04:05"&&d.Kind=="Ноутбук"&&d.Vendor=="Lenovo","Network cached inventory by exact IPv4");
        hardware.Record(pc.Ip,"02:01:02:03:04:06");
        Assert(NetworkDevice.FromStation(pc).Mac=="","Network ambiguous MAC not selected");
        pc.Ip="192.0.2.1";
        Assert(NetworkDevice.FromStation(pc).Mac=="","Network no MAC reuse on other IP");
        Assert(NetworkDevice.Range("192.0.2.1-192.0.2.19")(d)&&!NetworkDevice.Range("192.0.2.2-192.0.2.18")(d),"Network inclusive range");
        Assert(NetworkDevice.Range("198.51.100.0/24, 192.0.2.16/28")(d)&&NetworkDevice.Range("0.0.0.0/0")(d)
            &&!NetworkDevice.Range("192.0.2.1/32")(d),"Network multiple ranges and CIDR extremes");
        foreach(var input in new[]{"192.0.2.17-192.0.2.1","127.1","192.0.2.300","192.0.2.0/33","::1"})
            Reject(()=>NetworkDevice.Range(input),"Network invalid range "+input);
        var packet=WakePacket.Build("02-01-02-03-04-05");
        Assert(packet.Length==102&&packet.Take(6).All(b=>b==255)&&Enumerable.Range(0,16).All(i=>
            packet.Skip(6+i*6).Take(6).SequenceEqual(new byte[]{2,1,2,3,4,5})),"Network magic packet exact bytes");
        foreach(var bad in new[]{"","ff:ff:ff:ff:ff:ff","01:00:00:00:00:01","000000000000","00-00-00-00:00-11"})
            Reject(()=>WakePacket.Build(bad),"Network reject MAC "+bad);
        Func<string,IPAddress> broadcast=ip=>WakePacket.Broadcast(IPAddress.Parse("192.0.2.129"),IPAddress.Parse("255.255.255.128"),IPAddress.Parse(ip));
        Assert(broadcast("192.0.2.130").ToString()=="192.0.2.255"&&broadcast("192.0.2.127")==null&&
            broadcast("192.0.2.128")==null&&broadcast("192.0.2.255")==null&&broadcast("192.0.2.129")==null,"Network local subnet boundaries");
    }
    static void Press(Button b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    static void WaitFor(NetworkView view){
        var timeout=System.Diagnostics.Stopwatch.StartNew();
        while(!view.IsEnabled){
            if(timeout.Elapsed.TotalSeconds>10)throw new TimeoutException("Network IO");
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            Thread.Sleep(5);
        }
    }
    internal static Shell Screen(bool comparison){
        var shell=new Shell();shell.Identity.Text=@"DEMO\admin";
        Press(shell.NetworkTab);
        var v=(NetworkView)shell.NetworkHost.Content;
        Assert(shell.DirectoryPanel.Visibility==Visibility.Collapsed&&v!=null,"Network tab isolation");
        var vendors=new[]{"Lenovo","HP","Dell","Kyocera","ASUS","Canon"};
        var kinds=new[]{"Ноутбук","Компьютер","Сервер","Принтер","Ноутбук","Принтер"};
        var rows=Enumerable.Range(1,16).Select(i=>new NetworkDevice{Ip="192.0.2."+i,Name=new[]{"NB","WS","SRV","PRN","NB","PRN"}[(i-1)%6]+"-"+(100+i),
            Mac="02:00:00:AB:10:"+i.ToString("X2"),Kind=kinds[(i-1)%6],Vendor=vendors[(i-1)%6],Source="CSV"}).ToList();
        v.Replace(rows,"Офис · устройства.csv");
        v.RangeBox.Text="192.0.2.1-192.0.2.4";
        v.Query.Text="Kyocera";
        Assert(v.Devices.Items.Count==1,"Network UI filter intersection");
        Press(shell.Builder);Press(shell.Machines);Press(shell.NetworkTab);
        Assert(shell.NetworkHost.Content==v&&v.Devices.Items.Count==1&&shell.BuilderHost.Visibility==Visibility.Collapsed,"Network state survives navigation");
        Press(v.Reset);
        var old=SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        try{
            Press(v.Save);WaitFor(v);
            Assert(v.Snapshots.Items.Count>0&&v.Status.Text.StartsWith("Снимок сохранён"),"Network UI save");
            rows[0].Ip="192.0.2.27";
            Press(v.Compare);WaitFor(v);
            Assert(v.Devices.Items.Count==1&&v.WakePanel.Visibility==Visibility.Collapsed,"Network UI compare");
            if(comparison)return shell;
            Press(v.EndComparison);
            Press(v.Open);WaitFor(v);
            Assert(((NetworkDevice)v.Devices.Items[0]).Ip=="192.0.2.1","Network UI open history");
            v.Replace(rows,"Офис · устройства.csv");
            v.RangeBox.Text="192.0.2.0/24";
            v.Devices.SelectedIndex=1;
        }finally{SynchronizationContext.SetSynchronizationContext(old);}
        return shell;
    }
}
}
