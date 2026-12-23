using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Modern {
public partial class Printers {
    Dictionary<string,NetworkPrinter> devices;
    readonly List<string> diagnostic=new List<string>();
    int checkedCount;
    void InitDiscovery(){
        PoolSettings.Click+=(o,e)=>Desktop.Preferences("printers");
        Ledger.Click+=(o,e)=>{NetworkOnly.IsChecked=false;RefreshList();};
        Discover.Click+=async(o,e)=>{
            if(stop!=null){stop.Cancel();Discover.IsEnabled=false;Status.Text=Ui.T("Завершаем проверку…");return;}
            List<string> addresses;
            try{addresses=NetworkPrinter.Pool(Desktop.Get("PrinterPool"));}
            catch(FormatException ex){Status.Text=ex.Message;return;}
            if(addresses.Count==0){Desktop.Preferences("printers");return;}
            await DiscoverPool(addresses);
        };
    }
    async Task DiscoverPool(List<string> addresses){
        var pool=new Queue<string>(addresses);
        var stations=new HashSet<string>(targets.SelectMany(pc=>new[]{pc.Name,pc.DnsName,pc.Ip})
            .Where(x=>!String.IsNullOrWhiteSpace(x)),StringComparer.OrdinalIgnoreCase);
        var community=NetworkPrinter.Community;
        var changes=new List<NetworkPrinter>();
        diagnostic.RemoveAll(line=>!line.StartsWith(Ui.T("Нет адреса • ")));checkedCount=0;
        stop=new CancellationTokenSource();
        Ledger.IsChecked=NetworkOnly.IsChecked=false;
        Progress.Maximum=pool.Count;Progress.Value=0;
        Scan.IsEnabled=PoolSettings.IsEnabled=Ledger.IsEnabled=Add.IsEnabled=false;
        Discover.Content=Ui.T("Остановить");
        Status.Text=Ui.T("Проверяем адреса…");
        RefreshList();
        string failure=null;
        try{
            await Task.WhenAll(Enumerable.Range(0,12).Select(i=>ProbeWorker(pool,stations,community,changes,stop.Token)));
            await Task.Run(()=>NetworkPrinter.Save(ScopeId,changes));
        }catch(Exception ex){failure=ex.Message;}
        finally{
            bool cancelled=stop.IsCancellationRequested;
            stop.Dispose();stop=null;
            Discover.Content=Ui.T("Сканировать сеть");
            Discover.IsEnabled=PoolSettings.IsEnabled=Ledger.IsEnabled=Add.IsEnabled=true;
            Scan.IsEnabled=targets.Count>0;
            RefreshList();
            Status.Text=failure??((cancelled?Ui.T("Остановлено"):Ui.T("Готово"))+" • IP: "+checkedCount+" / "+addresses.Count+
                Ui.T(" • Подтверждено: ")+changes.Count(p=>p.Online)+Ui.T(" • Связи обновляет «Опросить ПК»"));
            Status.ToolTip=Status.Text;
            if(closeRequested&&failure==null)Close();
            closeRequested=false;
        }
    }
    async Task ProbeWorker(Queue<string> pool,HashSet<string> stations,string community,List<NetworkPrinter> changes,CancellationToken token){
        // Queue and UI state stay on the dispatcher. Each worker owns one detached observation.
        while(pool.Count>0&&!token.IsCancellationRequested){
            var p=new NetworkPrinter{Ip=pool.Dequeue()};
            try{await Task.Run(()=>p.Probe(stations,community,token),token);}
            catch(OperationCanceledException){return;}
            catch(Exception ex){
                // A local exception is not an observation of an offline device.
                if(token.IsCancellationRequested)return;
                diagnostic.Add(p.Ip+Ui.T(" • Ошибка проверки: ")+ex.Message);
                Progress.Value=++checkedCount;
                continue;
            }
            if(token.IsCancellationRequested)return;
            if(!p.Online)diagnostic.Add(p.Diagnostic);
            p.Merge(devices);
            if(devices.ContainsKey(p.Ip))changes.Add(devices[p.Ip]);
            Progress.Value=++checkedCount;
            Status.Text=Ui.T("Проверено адресов: ")+checkedCount+" / "+Progress.Maximum;
        }
    }
    internal static void ResolveShares(IEnumerable<PrintReport> reports){
        var queues=reports.SelectMany(r=>r.Items).ToList();
        var published=queues.Where(q=>!String.IsNullOrWhiteSpace(q.Published)&&NetworkPrinter.Address(q)!="")
            .SelectMany(q=>new[]{q.PC.Name,q.PC.DnsName}.Where(n=>!String.IsNullOrWhiteSpace(n))
                .Select(n=>new {Path=@"\\"+n+@"\"+q.Published,Address=NetworkPrinter.Address(q)}))
            .ToLookup(x=>x.Path,StringComparer.OrdinalIgnoreCase);
        foreach(var q in queues.Where(q=>q.Share!=""&&NetworkPrinter.Address(q)=="")){
            var matches=published[q.Share].Select(x=>x.Address).Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
            if(matches.Length==1)q.Address=matches[0];
        }
    }
}
}
