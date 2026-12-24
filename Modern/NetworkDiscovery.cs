using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Modern {
public partial class NetworkView {
    List<NetworkDevice> original;
    string originalTitle;
    CancellationTokenSource discovery;

    void InitDiscovery(){
        Discover.Click+=(o,e)=>{
            try{
                var menu=new ContextMenu{Tag=Ui.T("Выберите локальную подсеть"),PlacementTarget=Discover,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom};
                foreach(var subnet in LocalSubnet.Available()){
                    var item=new MenuItem{Header=new TextBlock{Text=subnet.ToString()},
                        Icon=new Image{Source=(System.Windows.Media.ImageSource)FindResource("Glyph.Network"),Width=19,Height=19}};
                    item.Click+=async(s,args)=>await DiscoverSubnet(subnet);
                    menu.Items.Add(item);
                }
                if(menu.Items.Count==0){
                    Status.Text=message=Ui.T("Нет активной частной IPv4-подсети Ethernet или Wi-Fi с префиксом от /16 до /30.");
                    return;
                }
                menu.IsOpen=true;
            }catch(Exception ex){Status.Text=message=ex.Message;}
        };
        CancelScan.Click+=(o,e)=>StopDiscovery();
        OnlyUnknown.Click+=(o,e)=>Filter();
        BackToInventory.Click+=(o,e)=>{
            current=original;title=originalTitle;original=null;
            Present(null,title);
        };
    }

    async Task DiscoverSubnet(LocalSubnet subnet){
        if(discovery!=null||!IsEnabled)return;
        string question=String.Format(Ui.T("Проверить всю подсеть {0} через {1}? Адресов: {2}. Фильтры списка не ограничивают поиск. Продолжайте только в своей сети."),
            subnet.Cidr,subnet.Adapter,subnet.Count);
        if(Dialog.Show(Window.GetWindow(this),question,Ui.T("Поиск в подсети"),MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        await ReadSubnet(subnet,LocalInventory.Resolve);
    }

    internal void StopDiscovery(){
        if(discovery==null)return;
        discovery.Cancel();
        CancelScan.IsEnabled=false;
        ScanStatus.Text=Ui.T("Завершаем текущие запросы…");
    }

    internal async Task ReadSubnet(LocalSubnet subnet,Func<string,string,string> read){
        if(discovery!=null)return;
        using(var owner=new CancellationTokenSource()){
            StopMacReads();
            discovery=owner;
            Workspace.IsEnabled=false;
            DiscoveryOverlay.Visibility=Visibility.Visible;
            ScanScope.Text=subnet.ToString();
            ScanBar.Maximum=subnet.Count;ScanBar.Value=0;
            CancelScan.IsEnabled=true;
            ScanStatus.Text=Ui.T("Проверяем адреса…");
            try{
                var baseline=(original??current).Concat(known()).ToList();
                var progress=new Progress<Tuple<int,int>>(p=>{
                    if(discovery!=owner||owner.IsCancellationRequested)return;
                    ScanBar.Value=p.Item1;
                    ScanStatus.Text=String.Format(Ui.T("Проверено {0} из {1} · Найдено {2}"),p.Item1,subnet.Count,p.Item2);
                });
                var hits=await Task.Run(()=>LocalInventory.Read(subnet,read,owner.Token,progress));
                owner.Token.ThrowIfCancellationRequested();
                if(hits.Count==0){
                    Status.Text=message=Ui.T("Нет ответов ARP. Предыдущий список сохранён.");
                    return;
                }
                var results=await Task.Run(()=>LocalInventory.Reconcile(hits,baseline));
                owner.Token.ThrowIfCancellationRequested();
                if(original==null){original=current;originalTitle=title;}
                current=results;
                title=subnet.Cidr+" · ARP";
                Present(null,title);
                Status.Text=message=String.Format(Ui.T("Найдено: {0} · Неизвестные: {1} · Только IP: {2} · Сверка с текущим списком и ADManager."),
                    results.Count,results.Count(r=>r.Unrecognized),results.Count(r=>r.Match==Ui.T("Только IP")));
            }catch(OperationCanceledException){
                Status.Text=message=Ui.T("Поиск отменён");
            }catch(Exception ex){
                Status.Text=message=Ui.T("Ошибка поиска")+" · "+ex.Message;
            }finally{
                discovery=null;
                DiscoveryOverlay.Visibility=Visibility.Collapsed;
                Workspace.IsEnabled=true;
            }
        }
    }
}
}
