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
        Room=majority?rooms[0].Key.Split(',').Last().Trim():"—";
        Estimate=known==0?"Нет данных":majority?rooms[0].Count()+" из "+known:"Нет большинства";
        RoomHint=(majority?"По ПК • "+rooms[0].Key+"   ·   ":"")+Estimate+
            (known<Count?"   ·   Без кабинета "+(Count-known):"");
        if(!String.IsNullOrWhiteSpace(Info.Room)){
            Room=Info.Room;RoomHint="Вручную • "+Room+"   /   "+RoomHint;
        }
        DisplayStock=String.IsNullOrEmpty(Toner)||book==null?"—":book.Balance(Toner).ToString();
    }
    internal static List<PrinterGroup> Group(IEnumerable<PrintReport> results,PrinterBook book=null){
        var map=new Dictionary<string,PrinterGroup>(StringComparer.OrdinalIgnoreCase);
        foreach(var g in results.SelectMany(r=>r.Items).GroupBy(q=>q.Key,StringComparer.OrdinalIgnoreCase)){
            var items=g.OrderBy(i=>i.PC.Name).ThenBy(i=>i.Name).ToList();
            var endpoint=items[0].Endpoint;
            map[g.Key]=new PrinterGroup{Key=g.Key,Items=items,Endpoint=endpoint,Info=new DeviceInfo{Key=g.Key,Endpoint=endpoint}};
        }
        if(book!=null)foreach(var info in book.Devices){
            PrinterGroup group;
            if(!map.TryGetValue(info.Key,out group))
                map[info.Key]=group=new PrinterGroup{Key=info.Key,Endpoint=info.Endpoint,Items=new List<PrintQueueInfo>()};
            group.Info=info;
        }
        foreach(var group in map.Values)group.Describe(book);
        return map.Values.OrderByDescending(g=>g.Count).ThenBy(g=>g.Name).ToList();
    }
    internal bool Matches(string term){
        return String.Join(" ",Name,Endpoint,Model,Room,Toner,Info.Memo).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0||
            Items.Any(q=>String.Join(" ",q.Name,q.Port,q.Driver,q.PC.Name,q.PC.Location,q.PC.Owner).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0);
    }
}
}
