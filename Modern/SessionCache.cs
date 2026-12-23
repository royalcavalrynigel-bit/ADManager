using System;
using System.Collections.Generic;
using System.Linq;

namespace Modern {
internal sealed class Reading<T> {
    internal T Value;
    internal DateTime Time;
    internal bool Reused;
    internal string Stamp {get{return (Reused?Ui.T("кэш "):"")+Time.ToLocalTime().ToString("dd.MM HH:mm:ss");}}
}

// Only call Read from worker threads. A concurrent refresh joins an active read.
// The lock protects the index only. No LDAP, DNS, registry or WMI work under it.
internal sealed class SessionCache {
    internal static readonly SessionCache Shared=new SessionCache(()=>DateTime.UtcNow);
    readonly Func<DateTime> clock;
    readonly object gate=new object();
    readonly Dictionary<string,Entry> entries=new Dictionary<string,Entry>();
    DateTime nextTrim;
    sealed class Entry {
        internal Lazy<object> Work;
        internal DateTime Time,Expires;
        internal bool Complete;
    }
    internal SessionCache(Func<DateTime> utcNow){clock=utcNow;}
    internal static string Key(Station pc,string kind){
        return (pc.DeviceKey+"\0"+(String.IsNullOrWhiteSpace(pc.DnsName)?pc.Name:pc.DnsName)).ToUpperInvariant()+"\0"+kind;
    }
    static bool Valid(Entry e,DateTime now){return e.Complete&&now>=e.Time&&now<e.Expires;}
    void Trim(DateTime now){
        if(now>=nextTrim){
            foreach(var key in entries.Where(x=>x.Value.Complete&&!Valid(x.Value,now)).Select(x=>x.Key).ToList())
                entries.Remove(key);
            nextTrim=now.AddMinutes(1);
        }
        if(entries.Count<8192)return;
        foreach(var key in entries.Where(x=>x.Value.Complete).OrderBy(x=>x.Value.Expires).Take(1024).Select(x=>x.Key).ToList())
            entries.Remove(key);
    }
    internal bool TryGet<T>(Station pc,string kind,out T value){
        lock(gate){
            Entry e;
            if(entries.TryGetValue(Key(pc,kind),out e)&&Valid(e,clock())){
                value=(T)e.Work.Value;return true;
            }
        }
        value=default(T);return false;
    }
    internal Reading<T> Read<T>(Station pc,string kind,int minutes,bool force,Func<T> read,Func<T,bool> usable=null){
        var key=Key(pc,kind);
        Entry entry;
        bool reused;
        lock(gate){
            var now=clock();
            reused=entries.TryGetValue(key,out entry)&&(!entry.Complete||(!force&&Valid(entry,now)));
            if(!reused){
                Trim(now);
                entry=new Entry{Work=new Lazy<object>(()=>read())};
                entries[key]=entry;
            }
        }
        try{
            T value=(T)entry.Work.Value;
            bool keep=usable==null||usable(value);
            lock(gate){
                if(!entry.Complete){
                    entry.Time=clock();
                    entry.Expires=entry.Time.AddMinutes(minutes);
                    entry.Complete=true;
                    if(!keep)Remove(key,entry);
                }
                return new Reading<T>{Value=value,Time=entry.Time,Reused=reused&&keep};
            }
        }catch{
            lock(gate)Remove(key,entry);
            throw;
        }
    }
    void Remove(string key,Entry entry){
        Entry current;
        if(entries.TryGetValue(key,out current)&&current==entry)entries.Remove(key);
    }
}
}
