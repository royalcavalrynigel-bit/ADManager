using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Modern {
internal static class NetworkImport {
    const int FileLimit=16*1024*1024, DeviceLimit=65536;
    const RegexOptions IgnoreCase=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    static readonly Regex Brand=new Regex(@"^(Hewlett[ -]Packard|HP|Kyocera|Canon|Epson|Brother|Xerox|Ricoh|Pantum|Lexmark|Konica Minolta|OKI|Samsung|Sharp|Dell|Lenovo|ASUS|Acer|Apple|Microsoft|Cisco|MikroTik|Ubiquiti|Huawei|Synology|QNAP|TP-Link|D-Link|Zebra|Hikvision)\b",IgnoreCase);
    static readonly Regex Printer=new Regex(@"\b(printer|принтер|МФУ|LaserJet|DeskJet|OfficeJet|PIXMA|ECOSYS|TASKalfa|WorkCentre|i-SENSYS|imageRUNNER|VersaLink|AltaLink|Phaser|ColorQube|SureColor|EcoTank|Stylus|MFC|DCP)\b",IgnoreCase);
    static readonly Regex Laptop=new Regex(@"\b(laptop|notebook|ноутбук|ThinkPad|IdeaPad|Latitude|EliteBook|ProBook|MacBook|VivoBook|ZenBook)\b",IgnoreCase);
    static readonly Regex Server=new Regex(@"\b(PowerEdge|ProLiant|ThinkSystem|server|сервер)\b",IgnoreCase);
    static readonly Regex Desktop=new Regex(@"\b(OptiPlex|ThinkCentre|EliteDesk|ProDesk|iMac|desktop|компьютер)\b",IgnoreCase);

    internal static void Enrich(NetworkDevice row){ Enrich(row,""); }
    internal static void Enrich(NetworkDevice row,string model){
        // Keep supplied values. A NIC vendor alone does not identify a device class.
        string label=String.IsNullOrWhiteSpace(model)?(row.Name??"").Trim():model.Trim();
        if(String.IsNullOrWhiteSpace(row.Vendor))row.Vendor=Brand.Match(label).Value;
        if(!String.IsNullOrWhiteSpace(row.Kind))return;
        string text=label+" "+row.Vendor;
        if(Printer.IsMatch(text))row.Kind=Ui.T("Принтер");
        else if(Laptop.IsMatch(text))row.Kind=Ui.T("Ноутбук");
        else if(Server.IsMatch(text))row.Kind=Ui.T("Сервер");
        else if(Desktop.IsMatch(text))row.Kind=Ui.T("Компьютер");
        else if(Regex.IsMatch(text,@"\b(router|маршрутизатор|роутер)\b",IgnoreCase))row.Kind=Ui.T("Маршрутизатор");
        else if(Regex.IsMatch(text,@"\b(switch|коммутатор)\b",IgnoreCase))row.Kind=Ui.T("Коммутатор");
        else if(Regex.IsMatch(text,@"\b(NAS|DiskStation|RackStation)\b",IgnoreCase))row.Kind="NAS";
    }

    static string ReadText(string path){
        byte[] bytes;
        using(var file=File.OpenRead(path)){
            if(file.Length>FileLimit)throw new InvalidDataException(Ui.T("Размер CSV превышает 16 МБ."));
            using(var reader=new BinaryReader(file))bytes=reader.ReadBytes((int)file.Length);
        }
        if(bytes.Length>=2){
            if(bytes[0]==255&&bytes[1]==254)return new UnicodeEncoding(false,false,true).GetString(bytes,2,bytes.Length-2);
            if(bytes[0]==254&&bytes[1]==255)return new UnicodeEncoding(true,false,true).GetString(bytes,2,bytes.Length-2);
        }
        var utf8=new UTF8Encoding(false,true);
        if(bytes.Length>=3&&bytes[0]==239&&bytes[1]==187&&bytes[2]==191)return utf8.GetString(bytes,3,bytes.Length-3);
        try{return utf8.GetString(bytes);}
        catch(DecoderFallbackException){return Encoding.GetEncoding(1251).GetString(bytes);}
    }

    // CSV supports embedded separators, doubled quotes and multi-line comments.
    static IEnumerable<string[]> Records(string text,char separator){
        var fields=new List<string>();
        var value=new StringBuilder();
        bool quoted=false,closed=false;
        for(int i=0;i<=text.Length;i++){
            char ch=i==text.Length?'\n':text[i];
            if(quoted){
                if(ch!='"')value.Append(ch);
                else if(i+1<text.Length&&text[i+1]=='"'){value.Append('"');i++;}
                else{quoted=false;closed=true;}
            }else if(ch==separator||ch=='\r'||ch=='\n'){
                if(fields.Count>=256)throw new InvalidDataException(Ui.T("В CSV больше 256 столбцов."));
                fields.Add(value.ToString().Trim());
                value.Clear();closed=false;
                if(ch!=separator){
                    if(fields.Count>1||fields[0]!="")yield return fields.ToArray();
                    fields.Clear();
                    if(ch=='\r'&&i+1<text.Length&&text[i+1]=='\n')i++;
                }
            }else if(closed){
                if(!Char.IsWhiteSpace(ch))throw new InvalidDataException(Ui.T("Лишний текст после закрывающей кавычки CSV."));
            }else if(ch=='"'){
                if(value.Length!=0)throw new InvalidDataException(Ui.T("Некорректная кавычка в CSV."));
                quoted=true;
            }else value.Append(ch);
            if(value.Length>32768)throw new InvalidDataException(Ui.T("Слишком длинное поле CSV."));
        }
        if(quoted)throw new InvalidDataException(Ui.T("Незакрытые кавычки в CSV."));
    }

    static int Column(string[] names,params string[] aliases){
        foreach(var alias in aliases){
            int index=Array.IndexOf(names,alias);
            if(index>=0)return index;
        }
        return -1;
    }
    static string Field(string[] values,int index,int record){
        if(index<0||index>=values.Length)return "";
        string s=values[index];
        if(s.Length>256||s.Any(Char.IsControl))
            throw new InvalidDataException(Ui.T("CSV, запись ")+record+Ui.T(". Проверьте длину и символы поля ")+(index+1)+".");
        return s=="—"||s=="-"?"":s;
    }
    static string Mac(string input,int record){
        if(input==""||input.Equals("n/a",StringComparison.OrdinalIgnoreCase))return "";
        if(!Regex.IsMatch(input,@"^(?:[0-9A-F]{12}|[0-9A-F]{2}([:-])[0-9A-F]{2}(?:\1[0-9A-F]{2}){4}|[0-9A-F]{4}\.[0-9A-F]{4}\.[0-9A-F]{4})$",IgnoreCase))
            throw new InvalidDataException(Ui.T("CSV, запись ")+record+Ui.T(". Проверьте MAC-адрес."));
        string hex=input.Replace("-","").Replace(":","").Replace(".","").ToUpperInvariant();
        if(hex=="000000000000"||hex=="FFFFFFFFFFFF")return "";
        return String.Join(":",Enumerable.Range(0,6).Select(i=>hex.Substring(i*2,2)));
    }

    internal static List<NetworkDevice> Read(string path){
        string text=ReadText(path).TrimStart('\r','\n');
        string header=new StringReader(text).ReadLine()??"";
        char separator=new[]{';',',','\t'}.OrderByDescending(c=>header.Count(ch=>ch==c)).First();
        if(header.Length==5&&header.StartsWith("sep=",StringComparison.OrdinalIgnoreCase)&&header[4]==separator)
            text=text.Substring(5);
        var result=new List<NetworkDevice>();
        var ips=new HashSet<string>();
        using(var records=Records(text,separator).GetEnumerator()){
            if(!records.MoveNext())throw new InvalidDataException(Ui.T("Пустой CSV."));
            string[] names=records.Current.Select(s=>Regex.Replace(s.ToLowerInvariant(),@"[\s_-]+","")).ToArray();
            int ip=Column(names,"ip","ipaddress","ipадрес","адресip","ipv4","ipv4address","адресipv4"),
                name=Column(names,"имя","name","hostname","имяузла","имякомпьютера","компьютер","computer","dnsname"),
                mac=Column(names,"mac","macaddress","macадрес","физическийадрес"),
                vendor=Column(names,"производитель","производительоборудования","manufacturer","vendor","maker"),
                kind=Column(names,"тип","типустройства","type","devicetype","kind"),
                model=Column(names,"модель","model","product");
            if(ip<0)throw new InvalidDataException(Ui.T("Нужна строка заголовков со столбцом IP или IP-адрес."));
            while(records.MoveNext()){
                string[] cells=records.Current;
                int record=result.Count+2;
                if(result.Count>=DeviceLimit)throw new InvalidDataException(Ui.T("Не более 65 536 устройств в CSV."));
                string address=Field(cells,ip,record);
                if(!NetworkDevice.ValidIp(address))throw new InvalidDataException(Ui.T("CSV, запись ")+record+Ui.T(". Проверьте адрес IPv4."));
                if(!ips.Add(address))throw new InvalidDataException(Ui.T("CSV, запись ")+record+Ui.T(". Повтор адреса ")+address+".");
                var device=new NetworkDevice{Ip=address,Name=Field(cells,name,record),Mac=Mac(Field(cells,mac,record),record),
                    Vendor=Field(cells,vendor,record),Kind=Field(cells,kind,record),Source="CSV"};
                device.Kind=Ui.DeviceLabel(device.Kind);
                Enrich(device,Field(cells,model,record));
                result.Add(device);
            }
        }
        if(result.Count==0)throw new InvalidDataException(Ui.T("В CSV нет устройств."));
        return result;
    }

    static string Cell(string value){
        string s=(value??"").Trim();
        if(s.Length!=0&&"=+-@".Contains(s[0]))s="'"+s;
        return "\""+s.Replace("\"","\"\"")+"\"";
    }
    internal static void Write(string path,IEnumerable<NetworkDevice> rows){
        using(var file=new StreamWriter(path,false,new UTF8Encoding(true))){
            var data=rows.ToList();
            bool matches=data.Any(r=>!String.IsNullOrEmpty(r.Match));
            file.WriteLine(Ui.T("IP;Имя;MAC-адрес;Производитель;Тип устройства;Источник;Изменения")+(matches?";"+Ui.T("Сверка"):""));
            foreach(var r in data)file.WriteLine(String.Join(";",new[]{r.Ip,r.Name,r.Mac,r.Vendor,r.Kind,r.Source,r.Change}.Select(Cell))+
                (matches?";"+Cell(r.Match):""));
        }
    }
}
}
