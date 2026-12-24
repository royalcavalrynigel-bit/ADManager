using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Modern {
public partial class Shell {
    const string OfficeTest="UFNS61/IFNS6152";
    const string WorkTest=OfficeTest+"/Workstations";
    static List<string> TestChildren(string host,string parent){
        if(parent=="")return new List<string>{"UFNS61"};
        if(parent=="UFNS61")return new List<string>{OfficeTest};
        if(parent==OfficeTest)return new List<string>{WorkTest};
        return new List<string>();
    }
    string[] VisibleNames(){
        return Records.Items.Cast<DirectoryRow>().Select(x=>x.Name).OrderBy(n=>n,StringComparer.Ordinal).ToArray();
    }
    async Task WaitForRows(){
        for(int i=0;i<500&&AnyScan;i++)await Task.Delay(10);
        Smoke.Check(!AnyScan&&loaded&&loadError==null,"F4 finished loading "+scope.Unit+" "+scope.Depth+" "+loadError);
    }
    async Task ChangeWithF4(string unit,bool direct,bool cancel=false){
        var old=computers;
        var oldNames=VisibleNames();
        Exception error=null;
        bool opened=false;
        var operation=Dispatcher.BeginInvoke(DispatcherPriority.Send,new Action(async ()=>{
            var picker=OwnedWindows.OfType<UnitPicker>().SingleOrDefault();
            if(picker==null)return;
            opened=true;
            try{
                picker.Browser.ChildrenOf=TestChildren;
                for(int i=0;i<300&&picker.Browser.Catalog.SelectedItem==null;i++)await Task.Delay(10);
                var tree=picker.Browser.Catalog;
                if(tree.SelectedItem==null)throw new Exception("F4 tree selection missing: "+picker.Browser.TreeInfo.Text);
                var office=(TreeViewItem)((TreeViewItem)tree.Items[0]).Items[0];
                if(unit==OfficeTest)office.IsSelected=true;
                else{
                    office.IsExpanded=true;
                    for(int i=0;i<300&&office.Items[0] is string;i++)await Task.Delay(10);
                    ((TreeViewItem)office.Items[0]).IsSelected=true;
                }
                if(picker.Browser.UnitPath.Text!=unit)throw new Exception("Wrong OU selected");
                picker.Browser.DirectOnly.IsChecked=direct;
                if(!cancel)picker.Apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }catch(Exception ex){error=ex;}
            finally{if(picker.IsVisible)picker.Close();}
        }));
        var key=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this),Environment.TickCount,Key.F4){
            RoutedEvent=Keyboard.PreviewKeyDownEvent};
        RaiseEvent(key);
        operation.Abort();
        if(error!=null)throw error;
        Smoke.Check(key.Handled&&opened,"F4 opened picker");
        if(cancel){
            Smoke.Check(old==computers&&VisibleNames().SequenceEqual(oldNames)&&DirectoryScope.Current().Unit==scope.Unit&&DirectoryScope.Current().Direct==scope.Direct,"Cancel leaves scope and rows intact");
            return;
        }
        Smoke.Check(old!=computers&&(AnyScan||loaded)&&scope.Unit==unit&&scope.Direct==direct,"F4 starts reload immediately without F5");
        await WaitForRows();
    }
    async Task CompareSettings(string unit,bool direct,string[] expected){
        await ChangeWithF4(unit,direct);
        var actual=VisibleNames();
        Smoke.Check(actual.SequenceEqual(expected),"F4 result "+scope.Depth+" "+unit+" ["+String.Join(", ",actual)+"]");
        var settings=new PreferencesWindow{ShowInTaskbar=false,ShowActivated=false,
            WindowStartupLocation=WindowStartupLocation.Manual,Left=-5000,Top=-5000};
        bool same=settings.Browser.UnitPath.Text==unit&&settings.Browser.DirectOnly.IsChecked==direct;
        settings.ContentRendered+=(s,e)=>{
            settings.Browser.UnitPath.Text=unit;
            settings.Browser.DirectOnly.IsChecked=direct;
            settings.Save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(settings.IsVisible)settings.Close();
        };
        Smoke.Check(same&&settings.ShowDialog()==true,"OU and checkbox persisted to Settings");
        Configure();
        await Load();
        Smoke.Check(loaded&&loadError==null&&scope.Direct==direct&&scope.Unit==unit&&VisibleNames().SequenceEqual(actual),"Settings and F4 return identical rows");
    }
    internal async Task TestF4(){
        string domain=Desktop.Get("Domain");
        var initial=DirectoryScope.Profile("office.example");
        var changed=DependencyPropertyDescriptor.FromProperty(FrameworkElement.ToolTipProperty,typeof(Button));
        // Configure publishes the reloaded profile to ChooseUnit before Load starts.
        // Substitute only the directory transport while keeping the saved parameters.
        EventHandler inject=(s,e)=>scope=new SampleTree{Domain=scope.Domain,Unit=scope.Unit,Direct=scope.Direct,Objects=scope.Objects};
        changed.AddValueChanged(ChooseUnit,inject);
        try{
            Desktop.Save("Domain","office.example");
            new DirectoryScope{Domain="office.example",Unit=OfficeTest,Objects=AdObjects.Computers|AdObjects.Users}.Remember();
            Configure();
            Left=-5000;Top=-5000;WindowStartupLocation=WindowStartupLocation.Manual;ShowInTaskbar=false;ShowActivated=false;
            Show();
            await Load();
            Smoke.Check(loaded&&Records.Items.Count==8,"Initial mixed list before F4");
            Search.Text="Иван";
            await CompareSettings(WorkTest,true,new[]{"PC-01","PC-02"});
            await CompareSettings(WorkTest,false,new[]{"OLD-01","OLD-02","PC-01","PC-02"});
            await CompareSettings(OfficeTest,true,new string[0]);
            await CompareSettings(OfficeTest,false,new[]{"OLD-01","OLD-02","PC-01","PC-02","SRV-01","Анна","Архив","Иван"});
            await ChangeWithF4(WorkTest,true,true);
        }finally{
            changed.RemoveValueChanged(ChooseUnit,inject);
            Close();initial.Remember();Desktop.Save("Domain",domain);
        }
    }
}
}
