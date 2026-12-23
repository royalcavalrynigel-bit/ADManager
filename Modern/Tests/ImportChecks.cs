using System;
using System.IO;
using System.Text;

namespace Modern {
internal static partial class NetworkTests {
    internal static void CheckImport(){
        string path=Path.GetTempFileName();
        try{
            File.WriteAllText(path,"Status,Name,IP,Manufacturer,MAC Address,Comments\r\n"+
                "On,\"pc, \"\"A\"\"\",192.0.2.2,Dell,02-32-66-00-AB-FF,\"line 1\r\nline 2\"\r\n"+
                "Off,=SUM(1),192.0.2.3,,00:00:00:00:00:00,",Encoding.UTF8);
            var rows=NetworkImport.Read(path);
            Assert(rows.Count==2&&rows[0].Name=="pc, \"A\""&&rows[0].Vendor=="Dell"&&rows[0].Kind=="","CSV quoted columns and ambiguous vendor");
            Assert(rows[0].Mac=="02:32:66:00:AB:FF"&&rows[1].Mac=="","CSV MAC normalization");
            NetworkImport.Write(path,rows);
            Assert(File.ReadAllText(path).Contains("\"'=SUM(1)\""),"CSV formula protection");
            var exported=NetworkImport.Read(path);
            Assert(exported[0].Name==rows[0].Name&&exported[0].Mac==rows[0].Mac,"CSV round trip");
            File.WriteAllText(path,"sep=;\nИмя;IP-адрес;Модель\nОфис;192.0.2.3;HP LaserJet Pro",Encoding.GetEncoding(1251));
            var printer=NetworkImport.Read(path)[0];
            Assert(printer.Kind=="Принтер"&&printer.Vendor=="HP"&&printer.Name=="Офис","CSV Russian CP1251 model");
            File.WriteAllText(path,"IP\tИмя\tМодель\n192.0.2.8\tОтдел\tKyocera ECOSYS M2040dn",Encoding.Unicode);
            printer=NetworkImport.Read(path)[0];
            Assert(printer.Kind=="Принтер"&&printer.Vendor=="Kyocera","CSV UTF16 TSV");
            var laptop=new NetworkDevice{Name="NB-7"};
            NetworkImport.Enrich(laptop,"Lenovo ThinkPad T490");
            Assert(laptop.Kind=="Ноутбук"&&laptop.Vendor=="Lenovo","CSV laptop model");
            foreach(string invalid in new[]{"","Name\nPC1","IP\n192.0.2.256","IP\n192.0.2.4\n192.0.2.4",
                "IP;MAC\n192.0.2.4;invalid","IP;Name\n192.0.2.4;\"open"}){
                File.WriteAllText(path,invalid);
                bool rejected=false;
                try{NetworkImport.Read(path);}catch(InvalidDataException){rejected=true;}
                Assert(rejected,"Reject broken CSV: "+invalid);
            }
        }finally{File.Delete(path);}
    }
}
}
