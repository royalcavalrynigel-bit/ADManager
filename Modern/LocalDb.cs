using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Modern {
// One short-lived connection per operation. Values are bound as UTF-16, including Cyrillic.
internal sealed class LocalDb:IDisposable {
    const string Lib="winsqlite3.dll";
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true,CharSet=CharSet.Unicode)] static extern int sqlite3_open16(string path,out IntPtr db);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_busy_timeout(IntPtr db,int ms);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true,CharSet=CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int length,out IntPtr stmt,IntPtr tail);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl,ExactSpelling=true,CharSet=CharSet.Unicode)] static extern int sqlite3_bind_text16(IntPtr stmt,int n,string val,int length,IntPtr destructor);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_count(IntPtr stmt);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text16(IntPtr stmt,int n);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr stmt);

    internal static string FilePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ADManager.Modern","inventory.sqlite3");
    internal static string Now {get{return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);}}
    IntPtr db;
    internal LocalDb(){
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
        try{
            Check(sqlite3_open16(FilePath,out db));
            Check(sqlite3_busy_timeout(db,3000));
            Query("CREATE TABLE IF NOT EXISTS migrations(name TEXT PRIMARY KEY)");
            Query("CREATE TABLE IF NOT EXISTS favorites(id TEXT PRIMARY KEY, domain TEXT, pc TEXT, person TEXT, login TEXT, dns TEXT, body TEXT, isuser INTEGER, changed TEXT)");
            Query("CREATE TABLE IF NOT EXISTS ratings(id TEXT PRIMARY KEY, score INTEGER CHECK(score BETWEEN 1 AND 5))");
            Query("CREATE TABLE IF NOT EXISTS notes(id TEXT PRIMARY KEY, domain TEXT, pc TEXT, body TEXT, changed TEXT)");
            Query("CREATE TABLE IF NOT EXISTS queues(scope TEXT, pc TEXT, dns TEXT, room TEXT, name TEXT, address TEXT, port TEXT, driver TEXT, seen TEXT)");
            Query("CREATE INDEX IF NOT EXISTS queue_index ON queues(scope,pc)");
            Query("CREATE TABLE IF NOT EXISTS devices(scope TEXT, device TEXT, endpoint TEXT, alias TEXT, model TEXT, room TEXT, toner TEXT, memo TEXT, PRIMARY KEY(scope,device))");
            Query("CREATE TABLE IF NOT EXISTS supplies(scope TEXT, device TEXT, model TEXT, action TEXT, quantity INTEGER, changed TEXT, memo TEXT)");
            Query("CREATE INDEX IF NOT EXISTS supplies_index ON supplies(scope,device)");
        }catch{Dispose();throw;}
    }
    void Check(int code){
        if(code!=0)throw new IOException("Локальная база SQLite • "+(db==IntPtr.Zero?code.ToString():Marshal.PtrToStringUni(sqlite3_errmsg16(db))));
    }
    internal List<string[]> Query(string sql,params string[] values){
        var result=new List<string[]>();
        IntPtr stmt;
        Check(sqlite3_prepare16_v2(db,sql,-1,out stmt,IntPtr.Zero));
        try{
            for(int i=0;i<values.Length;i++){
                string value=values[i]??"";
                Check(sqlite3_bind_text16(stmt,i+1,value,value.Length*2,new IntPtr(-1)));
            }
            int status;
            while((status=sqlite3_step(stmt))==100){
                var row=new string[sqlite3_column_count(stmt)];
                for(int i=0;i<row.Length;i++)row[i]=Marshal.PtrToStringUni(sqlite3_column_text16(stmt,i))??"";
                result.Add(row);
            }
            if(status!=101)Check(status);
            return result;
        }finally{sqlite3_finalize(stmt);}
    }
    internal void Transaction(Action work){
        Query("BEGIN IMMEDIATE");
        try{work();Query("COMMIT");}catch{Query("ROLLBACK");throw;}
    }
    public void Dispose(){
        if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}
    }
}
}
