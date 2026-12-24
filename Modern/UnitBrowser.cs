using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Modern {
public partial class UnitBrowser : UserControl {
    internal Func<string,string,List<string>> ChildrenOf=DirectoryScope.Children;
    int revision;
    bool restoring;

    public UnitBrowser(){
        InitializeComponent();
        Catalog.SelectedItemChanged+=(o,e)=>{
            var item=Catalog.SelectedItem as TreeViewItem;
            if(item!=null)UnitPath.Text=(string)item.Tag;
        };
        UnitPath.TextChanged+=(o,e)=>{
            SelectedBranch.Text=UnitPath.Text.Trim();
            var node=Catalog.SelectedItem as TreeViewItem;
            if(node!=null&&!String.Equals((string)node.Tag,SelectedBranch.Text,StringComparison.OrdinalIgnoreCase))
                node.IsSelected=false;
        };
        ClearTree();
    }
    internal void ClearTree(){
        revision++;
        Catalog.Items.Clear();
        Catalog.IsEnabled=true;
        TreeInfo.Text=Ui.T("Откройте дерево для выбора ветки.");
    }
    internal Task Browse(string domain){
        string path=UnitPath.Text.Trim();
        ClearTree();
        return Expand(Catalog,domain,"",path);
    }
    async Task Expand(ItemsControl parent,string domain,string path,string restore){
        int id=revision;
        Catalog.IsEnabled=false;
        TreeInfo.Text=Ui.T("Загрузка одного уровня…");
        try{
            while(true){
                var paths=await Task.Run(()=>ChildrenOf(domain,path));
                if(id!=revision)return;
                parent.Items.Clear();
                TreeViewItem next=null;
                foreach(string item in paths){
                    var node=new TreeViewItem{Header=item.Substring(item.LastIndexOf('/')+1),Tag=item,ToolTip=item};
                    node.Items.Add("…");
                    node.Expanded+=async(o,e)=>{
                        if(!restoring&&e.OriginalSource==node&&node.Items.Count==1&&node.Items[0] is string)
                            await Expand(node,domain,(string)node.Tag,"");
                    };
                    parent.Items.Add(node);
                    if(String.Equals(item,restore,StringComparison.OrdinalIgnoreCase)||restore.StartsWith(item+"/",StringComparison.OrdinalIgnoreCase))next=node;
                }
                TreeInfo.Text=Ui.T("Доступно веток на уровне: ")+paths.Count;
                if(restore==""||UnitPath.Text.Trim()!=restore)return;
                if(next==null){
                    TreeInfo.Text=Ui.T("Путь не найден в дереве. Выберите другую папку.");
                    return;
                }
                path=(string)next.Tag;
                if(String.Equals(path,restore,StringComparison.OrdinalIgnoreCase)){
                    next.IsSelected=true;
                    await Dispatcher.InvokeAsync(()=>{if(id==revision&&next.IsSelected)next.BringIntoView();});
                    return;
                }
                restoring=true;
                try{next.IsExpanded=true;}finally{restoring=false;}
                parent=next;
            }
        }catch(Exception ex){
            if(id==revision){
                TreeInfo.Text=ex.Message;
                var node=parent as TreeViewItem;
                if(node!=null)node.IsExpanded=false;
            }
        }finally{if(id==revision)Catalog.IsEnabled=true;}
    }
}

public partial class UnitPicker : Window {
    internal UnitPicker(DirectoryScope current){
        InitializeComponent();
        WindowButtons.Frame(this);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        Host.Text=current.Domain;
        Browser.UnitPath.Text=current.Unit;
        Browser.DirectOnly.IsChecked=current.Direct;
        Browser.UnitPath.TextChanged+=(o,e)=>Error.Text="";
        RefreshTree.Click+=async(o,e)=>await Browser.Browse(current.Domain);
        ContentRendered+=async(o,e)=>await Browser.Browse(current.Domain);
        Closed+=(o,e)=>Browser.ClearTree();
        Apply.Click+=(o,e)=>{
            try{
                SaveChoice(current);
                DialogResult=true;
            }catch(Exception ex){Error.Text=ex.Message;}
        };
    }
    internal void SaveChoice(DirectoryScope current){
        string unit=Browser.UnitPath.Text.Trim();
        if(unit=="")throw new InvalidOperationException(Ui.T("Выберите ветку в дереве."));
        DirectoryScope.Nodes(unit);
        var next=new DirectoryScope{Domain=current.Domain,Unit=unit,Direct=Browser.DirectOnly.IsChecked==true,Objects=current.Objects};
        var changes=new Dictionary<string,string>();
        next.Remember((k,v)=>changes[k]=v);
        Desktop.SaveSettings(changes);
    }
}
}
