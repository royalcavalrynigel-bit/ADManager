using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Modern {
public sealed class PCNote {
    internal static event Action ChangedNotes;
    static void Notify(){if(ChangedNotes!=null)ChangedNotes();}
    public string Domain,Computer,Person,Login,Dns,Text;
    internal bool User;
    internal Station PC;
    internal string Key {get{return (Domain+"\\"+(User?"user\\"+Login:Computer)).ToUpperInvariant();}}
    internal bool Matches(string text){
        return String.Join(" ",Key,Person,Computer,Login,Text).IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0;
    }
    internal static PCNote From(Station pc){
        return new PCNote{Domain=pc.Domain,Computer=pc.Name,Person=pc.Person??pc.Owner,Login=pc.Login,Dns=pc.DnsName,PC=pc};
    }
    internal static PCNote From(DirectoryRow row){
        if(row==null)return null;
        if(row.Entry!=null)return row.Entry;
        if(row.Type=="computer")return From(row.PC);
        if(row.Type!="user"||String.IsNullOrWhiteSpace(row.Login))return null;
        return new PCNote{User=true,Domain=row.Domain,Person=row.Name,Login=row.Login,PC=row.PC,
            Computer=row.PC==null?"":row.PC.Name,Dns=row.PC==null?"":row.PC.DnsName};
    }
    internal static void Migrate(string domain,string stars){
        using(var db=new LocalDb())db.Transaction(()=>{
            bool migrated=db.Query("SELECT 1 FROM migrations WHERE name='favorites'").Count>0;
            if(migrated&&db.Query("SELECT 1 FROM migrations WHERE name='pending-domain'").Count==0)return;
            if(!migrated){
                var old=db.Query("SELECT domain,pc,body,changed FROM notes ORDER BY changed DESC,rowid DESC");
                foreach(var group in old.GroupBy(r=>(r[0]+"\\"+r[1]).ToUpperInvariant())){
                    var first=group.First();
                    var note=new PCNote{Domain=first[0],Computer=first[1]};
                    note.Text=group.Count()==1?first[2]:String.Join("\n\n",group.Select(r=>r[3]+"\n"+r[2]));
                    note.Write(db);
                }
                db.Query("INSERT INTO migrations VALUES('favorites')");
            }
            bool pending=false;
            foreach(string name in stars.Split(',').Select(x=>x.Trim()).Where(x=>x.Length>0))
            {
                int split=name.IndexOf('\\');
                if(migrated&&split>=0)continue;
                if(split<0&&String.IsNullOrWhiteSpace(domain)){pending=true;continue;}
                new PCNote{Computer=name.Substring(split+1),Domain=split<0?domain:name.Substring(0,split)}.Write(db,true);
            }
            db.Query(pending?"INSERT OR IGNORE INTO migrations VALUES('pending-domain')":"DELETE FROM migrations WHERE name='pending-domain'");
        });
    }
    internal static List<PCNote> All(){
        using(var db=new LocalDb())return db.Query("SELECT domain,pc,person,login,dns,body,isuser FROM favorites ORDER BY changed DESC,rowid DESC")
            .Select(r=>{
                var n=new PCNote{Domain=r[0],Computer=r[1],Person=r[2],Login=r[3],Dns=r[4],Text=r[5],User=r[6]=="1"};
                if(n.Computer!="")n.PC=new Station{Domain=n.Domain,Name=n.Computer,Owner=n.Person,Login=n.Login,
                    DnsName=n.Dns!=""?n.Dns:n.Computer.Contains(".")||n.Domain==""?n.Computer:n.Computer+"."+n.Domain};
                return n;
            }).ToList();
    }
    void Write(LocalDb db,bool starOnly=false){
        db.Query("INSERT OR "+(starOnly?"IGNORE":"REPLACE")+" INTO favorites (id,domain,pc,person,login,dns,body,isuser,changed) VALUES(?,?,?,?,?,?,?,?,?)",
            Key,Domain,Computer,Person,Login,Dns,Text,User?"1":"0",LocalDb.Now);
    }
    internal void Save(bool starOnly=false){
        if(!starOnly&&String.IsNullOrWhiteSpace(Text))throw new InvalidOperationException("Введите текст заметки.");
        using(var db=new LocalDb())Write(db,starOnly);
        Notify();
    }
    internal void Delete(){
        using(var db=new LocalDb()){
            db.Query("DELETE FROM favorites WHERE id=? AND body=?",Key,Text);
            if(db.Query("SELECT changes()")[0][0]=="0")throw new InvalidOperationException("Запись изменилась. Обновите избранное.");
        }
        Notify();
    }
    internal static void Edit(Window owner,PCNote target){
        if(target==null)return;
        try{
            var saved=All().FirstOrDefault(n=>n.Key==target.Key);
            var dialog=new LedgerForm(owner,saved==null||saved.Text==""?"Новая заметка":"Редактирование заметки","Сохранить");
            dialog.Hint((target.User?"Пользователь":"Компьютер")+"   ·   "+target.Domain);
            dialog.Hint("ПК   "+target.Computer+"\nИмя   "+target.Person+"\nЛогин   "+target.Login);
            var body=dialog.Field("Заметка",saved==null?"":saved.Text,175);
            body.MaxLength=0;
            body.Loaded+=(o,e)=>{body.Focus();body.CaretIndex=body.Text.Length;};
            dialog.Hint("Сохранение добавит объект в избранное. Данные хранятся локально.");
            dialog.Submit(()=>{target.Text=body.Text.Trim();target.Save();});
        }catch(Exception ex){MessageBox.Show(owner,ex.Message,"Заметка");}
    }
}
internal static class Ratings {
    internal static readonly string[] Faces={"","💩","😕","😐","🙂","🥶"};
    internal static readonly string[] Colors={"Transparent","#E53935","#F58218","#FACC15","#A3E635","#16A34A"};
    internal static Dictionary<string,int> Load(){
        using(var db=new LocalDb())return db.Query("SELECT id,score FROM ratings").ToDictionary(r=>r[0],r=>Int32.Parse(r[1]),StringComparer.OrdinalIgnoreCase);
    }
    internal static void Save(string key,int value){
        using(var db=new LocalDb()){
            if(value==0)db.Query("DELETE FROM ratings WHERE id=?",key.ToUpperInvariant());
            else db.Query("INSERT OR REPLACE INTO ratings VALUES(?,?)",key.ToUpperInvariant(),value.ToString());
        }
    }
}
}
