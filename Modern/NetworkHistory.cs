using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;

namespace Modern {
internal static class NetworkHistory {
    static string Folder { get { return Path.Combine(Desktop.Store,"Network"); } }
    const long Limit=64L*1024*1024;
    const int MaxDevices=131072;
    internal static string[] Files(){ return Files(Folder); }
    internal static string[] Files(string folder){
        if(!Directory.Exists(folder))return new string[0];
        return Directory.GetFiles(folder,"*.xml").OrderByDescending(File.GetLastWriteTimeUtc)
            .ThenByDescending(p=>p,StringComparer.Ordinal).ToArray();
    }

    internal static string Save(IEnumerable<NetworkDevice> rows){ return Save(rows,Folder); }
    internal static string Save(IEnumerable<NetworkDevice> rows,string folder){
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff",CultureInfo.InvariantCulture)
            +"_"+Guid.NewGuid().ToString("N").Substring(0,8)+".xml");
        string temp=path+".tmp";
        bool created=false;
        try {
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;
                using(var xml=XmlWriter.Create(stream,new XmlWriterSettings{Indent=true,NewLineHandling=NewLineHandling.Entitize})){
                    xml.WriteStartElement("network");
                    xml.WriteAttributeString("version","1");
                    int count=0;
                    foreach(var d in rows){
                        if(++count>MaxDevices)throw new InvalidDataException(Ui.T("Слишком много устройств в снимке."));
                        if(!NetworkDevice.ValidIp(d.Ip))throw new InvalidDataException(Ui.T("Неверный IPv4: ")+d.Ip);
                        xml.WriteStartElement("device");
                        xml.WriteAttributeString("ip",d.Ip);
                        xml.WriteAttributeString("name",d.Name);
                        xml.WriteAttributeString("mac",d.Mac);
                        xml.WriteAttributeString("vendor",d.Vendor);
                        xml.WriteAttributeString("kind",Ui.DeviceKey(d.Kind));
                        xml.WriteAttributeString("source",d.Source);
                        xml.WriteEndElement();
                    }
                    xml.WriteEndElement();
                }
                CheckSize(stream);
                stream.Flush(true);
            }
            File.Move(temp,path);
            return path;
        } catch {
            if(created)try { File.Delete(temp); } catch(IOException){} catch(UnauthorizedAccessException){}
            throw;
        }
    }

    static void CheckSize(Stream file){
        if(file.Length>Limit)throw new InvalidDataException(Ui.T("Снимок сети превышает 64 МБ."));
    }
    internal static List<NetworkDevice> Load(string path){
        var rows=new List<NetworkDevice>();
        var options=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=Limit};
        using(var stream=File.OpenRead(path)){
            CheckSize(stream);
            using(var xml=XmlReader.Create(stream,options)){
                xml.MoveToContent();
                if(!xml.IsStartElement("network") || xml["version"]!="1")
                    throw new InvalidDataException(Ui.T("Неизвестный формат снимка сети."));
                bool empty=xml.IsEmptyElement;
                xml.ReadStartElement();
                if(!empty){
                    while(xml.IsStartElement("device")){
                        if(rows.Count>=MaxDevices)throw new InvalidDataException(Ui.T("Слишком много устройств в снимке."));
                        if(!xml.IsEmptyElement || !NetworkDevice.ValidIp(xml["ip"]) || xml["name"]==null || xml["mac"]==null
                            || xml["vendor"]==null || xml["kind"]==null || xml["source"]==null)
                            throw new InvalidDataException(Ui.T("Повреждена запись устройства в снимке."));
                        rows.Add(new NetworkDevice{Ip=xml["ip"],Name=xml["name"],Mac=xml["mac"],Vendor=xml["vendor"],
                            Kind=Ui.DeviceLabel(xml["kind"]),Source=xml["source"]});
                        xml.ReadStartElement();
                    }
                    xml.ReadEndElement();
                }
                if(xml.MoveToContent()!=XmlNodeType.None)throw new InvalidDataException(Ui.T("Повреждён снимок сети."));
            }
        }
        return rows;
    }

    static string Key(string value){
        string text=(value??"").Trim();
        return text=="—" || text=="-" ? "" : text.ToUpperInvariant();
    }
    static string Mac(NetworkDevice row){
        string mac=Key(row.Mac).Replace(":","").Replace("-","").Replace(".","");
        return mac.Length==12 && mac.All(Uri.IsHexDigit) && mac!="000000000000" && mac!="FFFFFFFFFFFF" ? mac : "";
    }
    static string Name(NetworkDevice row){
        string name=Key(row.Name).TrimEnd('.');
        return name==Key(row.Ip) ? "" : name;
    }
    static bool Conflict(string a,string b){ return a!="" && b!="" && a!=b; }
    static Dictionary<string,int> Index(List<NetworkDevice> rows,Func<NetworkDevice,string> key){
        var result=new Dictionary<string,int>();
        for(int i=0;i<rows.Count;i++){
            string value=key(rows[i]);
            if(value!="")result[value]=result.ContainsKey(value)?-1:i;
        }
        return result;
    }

    // Match all strong identities before considering weaker ones. Never pair two
    // records just because DHCP has reassigned the same IP to a different device.
    internal static List<NetworkDevice> Compare(IEnumerable<NetworkDevice> before,IEnumerable<NetworkDevice> after){
        var old=before.ToList();
        var result=after.Select(d=>d.Copy()).ToList();
        foreach(var row in result)row.Change=Ui.T("Новое");
        bool[] used=new bool[old.Count], matched=new bool[result.Count];
        Action<Func<NetworkDevice,string>,Func<NetworkDevice,NetworkDevice,bool>> match=(key,allowed)=>{
            var prior=Index(old,key);
            foreach(var pair in Index(result,key)){
                int i,j=pair.Value;
                if(j<0 || matched[j] || !prior.TryGetValue(pair.Key,out i) || i<0 || used[i])continue;
                if(!allowed(old[i],result[j]))continue;
                matched[j]=used[i]=true;
                result[j].Change=Changes(old[i],result[j]);
            }
        };
        match(Mac,(a,b)=>true);
        match(Name,(a,b)=>!Conflict(Mac(a),Mac(b)) || (Key(a.Ip)!="" && Key(a.Ip)==Key(b.Ip)));
        match(d=>Key(d.Ip),(a,b)=>!Conflict(Mac(a),Mac(b)) && !Conflict(Name(a),Name(b)));
        for(int i=0;i<old.Count;i++)if(!used[i]){
            var missing=old[i].Copy();
            missing.Change=Ui.T("Отсутствует");
            result.Add(missing);
        }
        return result;
    }
    static string Changes(NetworkDevice a,NetworkDevice b){
        var parts=new List<string>();
        Action<string,string,string> add=(title,x,y)=>{
            if(Key(x)!=Key(y))parts.Add(title+": "+(Key(x)==""?"—":x)+" → "+(Key(y)==""?"—":y));
        };
        add("IP",a.Ip,b.Ip);
        add(Ui.T("Имя"),a.Name,b.Name);
        if(Mac(a)=="" || Mac(a)!=Mac(b))add("MAC",a.Mac,b.Mac);
        add(Ui.T("Производитель"),a.Vendor,b.Vendor);
        add(Ui.T("Тип"),a.Kind,b.Kind);
        add(Ui.T("Источник"),a.Source,b.Source);
        return String.Join(", ",parts);
    }
}
}
