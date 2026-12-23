using System;
using System.Collections.Generic;
using System.Linq;

namespace Modern {
internal sealed class DeviceInfo {
    internal string Key,Endpoint,Alias,Model,Room,Toner,Memo;
}
public sealed class SupplyEntry {
    internal string Key;
    public string Time {get;set;}
    public string Model {get;set;}
    public string Action {get;set;}
    public string DisplayAction {get{return Ui.T(Action);}}
    public int Qty {get;set;}
    public string Memo {get;set;}
}
internal sealed class PrinterBook {
    readonly string scope;
    internal List<DeviceInfo> Devices=new List<DeviceInfo>();
    internal List<SupplyEntry> Entries=new List<SupplyEntry>();
    internal PrinterBook(string id){scope=id;}
    internal void Read(){
        using(var db=new LocalDb()){
            Devices=db.Query("SELECT device,endpoint,alias,model,room,toner,memo FROM devices WHERE scope=?",scope)
                .Select(r=>new DeviceInfo{Key=r[0],Endpoint=r[1],Alias=r[2],Model=r[3],Room=r[4],Toner=r[5],Memo=r[6]}).ToList();
            Entries=db.Query("SELECT device,model,action,quantity,changed,memo FROM supplies WHERE scope=? ORDER BY rowid DESC",scope)
                .Select(r=>new SupplyEntry{Key=r[0],Model=r[1],Action=r[2],Qty=Int32.Parse(r[3]),Time=r[4],Memo=r[5]}).ToList();
        }
    }
    internal void Save(DeviceInfo info){
        using(var db=new LocalDb())
            db.Query("INSERT OR REPLACE INTO devices VALUES(?,?,?,?,?,?,?,?)",scope,info.Key.ToUpperInvariant(),info.Endpoint,info.Alias,info.Model,info.Room,info.Toner,info.Memo);
        Read();
    }
    internal int Balance(string toner){
        return Entries.Where(e=>String.Equals(e.Model,toner,StringComparison.OrdinalIgnoreCase)).Sum(e=>e.Qty);
    }
    internal void Record(DeviceInfo info,bool receipt,int amount,string memo){
        string model=(info.Toner??"").Trim().ToUpperInvariant();
        if(model==""||amount<0||amount>100000||(receipt?amount==0:amount>1))
            throw new InvalidOperationException(Ui.T("Проверьте модель и количество картриджей."));
        using(var db=new LocalDb()){
            db.Transaction(()=>{
                if(!receipt&&amount>0){
                    int left=Int32.Parse(db.Query("SELECT COALESCE(sum(quantity),0) FROM supplies WHERE scope=? AND model=?",scope,model)[0][0]);
                    if(left<amount)throw new InvalidOperationException(Ui.T("Нет запаса. Внесите приход или отключите списание."));
                }
                db.Query("INSERT INTO supplies VALUES(?,?,?,?,?,?,?)",scope,info.Key.ToUpperInvariant(),model,receipt?"Приход":"Замена",
                    (receipt?amount:-amount).ToString(),LocalDb.Now,memo);
            });
        }
        Read();
    }
    internal static string MachineKey(Station pc){return pc.Name.ToUpperInvariant();}
    internal Dictionary<string,PrintReport> Load(List<Station> targets){
        var current=targets.ToDictionary(MachineKey,StringComparer.OrdinalIgnoreCase);
        var reports=new Dictionary<string,PrintReport>(StringComparer.OrdinalIgnoreCase);
        using(var db=new LocalDb()){
            foreach(var row in db.Query("SELECT pc,dns,room,name,address,port,driver,seen FROM queues WHERE scope=?",scope)){
                Station pc;
                if(!current.TryGetValue(row[0],out pc)){
                    if(current.Count!=0)continue;
                    pc=new Station{Name=row[0],DnsName=row[1],Location=row[2],Domain=scope.Split('/')[0]};
                }
                if(String.IsNullOrWhiteSpace(pc.Location)&&row[2].Length>0){
                    pc=pc.Copy();pc.Location=row[2];
                }
                PrintReport report;
                if(!reports.TryGetValue(row[0],out report))reports[row[0]]=report=new PrintReport{PC=pc};
                report.Items.Add(new PrintQueueInfo{PC=pc,Name=row[3],Address=row[4],Port=row[5],Driver=row[6],Seen=row[7],Cached=true});
            }
        }
        return reports;
    }
    // Failed or interrupted probes never remove the last complete snapshot for a computer.
    internal void Store(IEnumerable<PrintReport> reports){
        using(var db=new LocalDb())db.Transaction(()=>{
            foreach(var report in reports.Where(r=>r.Error==null)){
                string pc=MachineKey(report.PC);
                db.Query("DELETE FROM queues WHERE scope=? AND pc=?",scope,pc);
                foreach(var item in report.Items)
                    db.Query("INSERT INTO queues VALUES(?,?,?,?,?,?,?,?,?)",scope,pc,report.PC.DnsName,report.PC.Location,item.Name,item.Address,item.Port,item.Driver,item.Seen);
            }
        });
    }
}
}
