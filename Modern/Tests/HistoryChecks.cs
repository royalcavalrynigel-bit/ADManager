using System;
using System.IO;
using System.Linq;
using System.Xml;

namespace Modern {
internal static partial class NetworkTests {
    internal static void CheckHistory(){
        var pc=new NetworkDevice{Ip="192.0.2.1",Name="ПК-1",Mac="02:00:00:00:00:01",
            Vendor="A & B",Kind="ПК",Source="Тест",Change="Старое сравнение"};
        var next=pc.Copy();
        next.Ip="192.0.2.2";
        next.Mac="02-00-00-00-00-01";
        next.Name="ПК-2";
        var comparison=NetworkHistory.Compare(new[]{pc},new[]{next});
        Assert(comparison.Count==1 && comparison[0].Change.Contains("IP: ") && comparison[0].Change.Contains("Имя: ")
            && !comparison[0].Change.Contains("MAC: "),"Network history tracks movement by MAC");
        Assert(pc.Change=="Старое сравнение" && next.Change==pc.Change && !Object.ReferenceEquals(comparison[0],next),
            "Network comparison preserves both inputs");
        next.Mac="02:00:00:00:00:02";
        next.Ip=pc.Ip;
        comparison=NetworkHistory.Compare(new[]{pc},new[]{next});
        Assert(comparison.Count==2 && comparison[0].Change=="Новое" && comparison[1].Change=="Отсутствует",
            "Network IP reassignment is not an identity");
        next.Name=pc.Name;
        Assert(NetworkHistory.Compare(new[]{pc},new[]{next}).Single().Change.StartsWith("MAC: "),
            "Network MAC changed on matching host");
        next.Mac="";
        next.Ip="192.0.2.3";
        Assert(NetworkHistory.Compare(new[]{pc},new[]{next}).Single().Change.StartsWith("IP: "),
            "Network IP change identified by name");
        var twin=next.Copy();
        twin.Ip="192.0.2.4";
        Assert(NetworkHistory.Compare(new[]{pc},new[]{next,twin}).Count==3,"Network ambiguous name not merged");
        next=pc.Copy();
        next.Kind="Ноутбук";next.Vendor="Другая";next.Source="Импорт";
        string changes=NetworkHistory.Compare(new[]{pc},new[]{next}).Single().Change;
        Assert(changes.Contains("Тип: ") && changes.Contains("Производитель: ") && changes.Contains("Источник: "),
            "Network metadata changes");

        string dir=Path.Combine(Path.GetTempPath(),"ADManager-Network-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            string path=NetworkHistory.Save(new[]{pc},dir);
            var loaded=NetworkHistory.Load(path).Single();
            Assert(loaded.Name==pc.Name && loaded.Vendor==pc.Vendor && String.IsNullOrEmpty(loaded.Change)
                && NetworkHistory.Compare(new[]{pc},new[]{loaded}).Single().Change=="","Network snapshot roundtrip");
            string second=NetworkHistory.Save(new NetworkDevice[0],dir);
            File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddMinutes(-5));
            Assert(NetworkHistory.Files(dir).SequenceEqual(new[]{second,path}) && NetworkHistory.Load(second).Count==0,
                "Network history newest first and empty snapshot");
            bool failed=false;
            try { NetworkHistory.Save(new[]{new NetworkDevice{Ip="192.0.2.1",Name="\u0001"}},dir); }
            catch(ArgumentException){ failed=true; }
            Assert(failed && Directory.GetFiles(dir).Length==2,"Network failed save leaves no partial file");
            failed=false;
            try { NetworkHistory.Save(new[]{new NetworkDevice{Ip="not-an-ip"}},dir); }
            catch(InvalidDataException){failed=true;}
            Assert(failed&&Directory.GetFiles(dir).Length==2,"Network rejects unreadable snapshot before publishing");
            File.WriteAllText(second,"<!DOCTYPE network><network version='1'/>");
            failed=false;
            try { NetworkHistory.Load(second); } catch(XmlException){ failed=true; }
            Assert(failed,"Network history rejects DTD");
        } finally {
            foreach(string file in Directory.GetFiles(dir))File.Delete(file);
            Directory.Delete(dir);
        }
    }
}
}
