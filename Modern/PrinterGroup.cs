using System;
using System.Linq;
using System.Collections.Generic;

namespace Modern {
public sealed class PrinterGroup {
    internal List<PrintQueueInfo> Items;
    internal DeviceInfo Info;
    internal string Key;
    public string Name {get;private set;}
    public string Endpoint {get;private set;}
    public string Model {get;private set;}
    public string Room {get;private set;}
    public string RoomHint {get;private set;}
    public string Toner {get{return Info.Toner;}}
    public int Count {get;private set;}
    public int Cached {get;private set;}
    public string Seen {get;private set;}
    public string LastDay {get{return Seen.Split(' ')[0];}}
    public string LastTime {get{return Seen.Length>10?Seen.Substring(11):"";}}
    public string Estimate {get;private set;}
    public string Source {get{return !String.IsNullOrEmpty(Info.Room)?"Вручную":Estimate;}}
    public string DisplayStock {get;private set;}

    static string Common(IEnumerable<string> values){
        return values.Where(s=>!String.IsNullOrWhiteSpace(s)).GroupBy(s=>s.Trim(),StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key).Select(g=>g.Key).FirstOrDefault()??"";
    }
    static string Location(string raw){
        if(String.IsNullOrWhiteSpace(raw))return "";
        var parts=raw.Split(',').Select(x=>x.Trim()).ToArray();
        if(parts.Last()==""||parts.Last()=="-"||parts.Last()=="—")return "";
        return String.Join(", ",parts);
    }
    void Describe(PrinterBook book){
        var pcs=Items.GroupBy(i=>i.PC.Name,StringComparer.OrdinalIgnoreCase).ToList();
        Count=pcs.Count;
        Cached=pcs.Count(g=>g.All(i=>i.Cached));
        Seen=Items.Select(q=>q.Seen).OrderByDescending(t=>t).FirstOrDefault()??"—";
        string title=Common(Items.Select(q=>q.Name));
        Name=String.IsNullOrWhiteSpace(Info.Alias)?(title.Length>0?title:Endpoint):Info.Alias;
        Model=String.IsNullOrWhiteSpace(Info.Model)?Common(pcs.Select(g=>Common(g.Select(q=>q.Driver)))):Info.Model;
        var rooms=pcs.Select(g=>Location(g.First().PC.Location)).Where(r=>r.Length>0).GroupBy(r=>r,StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key).ToList();
        int known=rooms.Sum(g=>g.Count());
        bool majority=known>0&&rooms[0].Count()*2>known;
        var numbers=rooms.Select(g=>g.Key.Split(',').Last().Trim()).ToList();
        Room=known==0?"Не указан":majority?numbers[0]:String.Join(" / ",
            numbers.Distinct().Count()==numbers.Count?numbers:rooms.Select(g=>g.Key).ToList());
        Estimate=known==0?"Нет данных":majority?rooms[0].Count()+" из "+known:"Кабинетов: "+rooms.Count;
        RoomHint=(known==0?"Кабинет неизвестен": "По ПК • "+String.Join("   ·   ",rooms.Select(g=>g.Key+" ("+g.Count()+")")))+
            (known<Count?"   ·   Без кабинета "+(Count-known):"");
        if(!String.IsNullOrWhiteSpace(Info.Room)){
            Room=Info.Room;RoomHint="Вручную • "+Room+"   /   "+RoomHint;
        }
        DisplayStock=String.IsNullOrEmpty(Toner)||book==null?"—":book.Balance(Toner).ToString();
    }
    internal static List<PrinterGroup> Group(IEnumerable<PrintReport> results,PrinterBook book=null){
        var map=new Dictionary<string,PrinterGroup>(StringComparer.OrdinalIgnoreCase);
        var queues=results.SelectMany(r=>r.Items).ToList();
        var shares=queues.Where(q=>q.Share!=""&&q.Endpoint!="").GroupBy(q=>q.Share,StringComparer.OrdinalIgnoreCase)
            .Where(g=>g.Select(q=>q.Endpoint).Distinct().Count()==1)
            .ToDictionary(g=>g.Key,g=>g.First().Key,StringComparer.OrdinalIgnoreCase);
        foreach(var g in queues.GroupBy(q=>q.Key.StartsWith("share:")&&shares.ContainsKey(q.Share)?shares[q.Share]:q.Key,StringComparer.OrdinalIgnoreCase)){
            var items=g.OrderBy(i=>i.PC.Name).ThenBy(i=>i.Name).ToList();
            var endpoint=items.Select(i=>i.Endpoint).FirstOrDefault(s=>s!="")??"";
            map[g.Key]=new PrinterGroup{Key=g.Key,Items=items,Endpoint=endpoint,Info=new DeviceInfo{Key=g.Key,Endpoint=endpoint}};
        }
        if(book!=null)foreach(var info in book.Devices){
            PrinterGroup group;
            if(!map.TryGetValue(info.Key,out group))
                map[info.Key]=group=new PrinterGroup{Key=info.Key,Endpoint=PrintQueueInfo.Literal(info.Endpoint),Items=new List<PrintQueueInfo>()};
            group.Info=info;
        }
        foreach(var group in map.Values)group.Describe(book);
        return map.Values.OrderByDescending(g=>g.Count).ThenBy(g=>g.Name).ToList();
    }
    internal IEnumerable<PrintQueueInfo> ByComputer(){
        return Items.GroupBy(i=>i.PC.Name,StringComparer.OrdinalIgnoreCase).Select(g=>new PrintQueueInfo{
            PC=g.First().PC,Name=String.Join(", ",g.Select(q=>q.Name).Distinct()),
            Driver=String.Join(", ",g.Select(q=>q.Driver).Distinct()),Address=Endpoint,
            Seen=g.First().Seen,Cached=g.All(q=>q.Cached)
        });
    }
    internal bool Matches(string term){
        return String.Join(" ",Name,Endpoint,Model,Room,Toner,Info.Memo).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0||
            Items.Any(q=>String.Join(" ",q.Name,q.Port,q.Driver,q.PC.Name,q.PC.Location,q.PC.Owner).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0);
    }
}
}
