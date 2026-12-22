using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Modern {
public sealed class FavoriteEntry {
    internal static event Action FavoritesChanged;
    static void Notify(){if(FavoritesChanged!=null)FavoritesChanged();}
    internal string Person,Login,Dns;
    internal bool User;
    internal Station PC;
    public string Domain {get;set;}
    public string Computer {get;set;}
    internal string Key {get{return (Domain+"\\"+(User?"user\\"+Login:Computer)).ToUpperInvariant();}}
    internal bool Matches(string text){
        return String.Join(" ",Key,Person,Computer,Login).IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0;
    }
    internal static FavoriteEntry From(Station pc){
        return new FavoriteEntry{Domain=pc.Domain,Computer=pc.Name,Person=pc.Person??pc.Owner,Login=pc.Login,Dns=pc.DnsName,PC=pc};
    }
    internal static FavoriteEntry From(DirectoryRow row){
        if(row==null)return null;
        if(row.Entry!=null)return row.Entry;
        if(row.Type=="computer")return From(row.PC);
        if(row.Type!="user"||String.IsNullOrWhiteSpace(row.Login))return null;
        return new FavoriteEntry{User=true,Domain=row.Domain,Person=row.Name,Login=row.Login,PC=row.PC,
            Computer=row.PC==null?"":row.PC.Name,Dns=row.PC==null?"":row.PC.DnsName};
    }
    internal static void Migrate(string domain,string stars){
        using(var db=new LocalDb())db.Transaction(()=>{
            if(db.Query("SELECT 1 FROM migrations WHERE name='inline-notes'").Count==0){
                foreach(string name in stars.Split(',').Select(x=>x.Trim()).Where(x=>x.Contains('\\'))){
                    int split=name.IndexOf('\\');
                    new FavoriteEntry{Domain=name.Substring(0,split),Computer=name.Substring(split+1)}.Write(db,true);
                }
                db.Query("INSERT INTO migrations VALUES('inline-notes')");
            }
            bool migrated=db.Query("SELECT 1 FROM migrations WHERE name='favorites'").Count>0;
            if(migrated&&db.Query("SELECT 1 FROM migrations WHERE name='pending-domain'").Count==0)return;
            if(!migrated){
                db.Query("INSERT INTO migrations VALUES('favorites')");
            }
            bool pending=false;
            foreach(string name in stars.Split(',').Select(x=>x.Trim()).Where(x=>x.Length>0))
            {
                int split=name.IndexOf('\\');
                if(split>=0)continue;
                if(String.IsNullOrWhiteSpace(domain)){pending=true;continue;}
                new FavoriteEntry{Computer=name,Domain=domain}.Write(db,true);
            }
            db.Query(pending?"INSERT OR IGNORE INTO migrations VALUES('pending-domain')":"DELETE FROM migrations WHERE name='pending-domain'");
        });
    }
    internal static List<FavoriteEntry> Favorites(){
        using(var db=new LocalDb())return db.Query("SELECT domain,pc,person,login,dns,isuser FROM favorites ORDER BY changed DESC,rowid DESC")
            .Select(r=>{
                var n=new FavoriteEntry{Domain=r[0],Computer=r[1],Person=r[2],Login=r[3],Dns=r[4],User=r[5]=="1"};
                if(n.Computer!="")n.PC=new Station{Domain=n.Domain,Name=n.Computer,Owner=n.Person,Login=n.Login,
                    DnsName=n.Dns!=""?n.Dns:n.Computer.Contains(".")||n.Domain==""?n.Computer:n.Computer+"."+n.Domain};
                return n;
            }).ToList();
    }
    void Write(LocalDb db,bool starOnly=false){
        db.Query("INSERT OR "+(starOnly?"IGNORE":"REPLACE")+" INTO favorites (id,domain,pc,person,login,dns,body,isuser,changed) VALUES(?,?,?,?,?,?,?,?,?)",
            Key,Domain,Computer,Person,Login,Dns,"",User?"1":"0",LocalDb.Now);
    }
    internal void Starred(bool add){
        using(var db=new LocalDb()){
            if(add)Write(db,true);
            else db.Query("DELETE FROM favorites WHERE id=?",Key);
        }
        Notify();
    }
}
}
