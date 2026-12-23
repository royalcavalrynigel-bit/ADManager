using System;
using System.Windows;
using System.Windows.Controls;

namespace Modern {
internal sealed class LedgerForm {
    readonly Window win;
    readonly StackPanel fields=new StackPanel();
    readonly TextBlock error=new TextBlock{TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    readonly Button save=new Button();
    internal LedgerForm(Window owner,string title,string button){
        win=Desktop.WindowFor(title,560,530);
        win.Owner=owner;
        win.WindowStartupLocation=WindowStartupLocation.CenterOwner;
        win.MinWidth=420;win.MinHeight=340;
        var root=new DockPanel{Margin=new Thickness(20)};
        win.Content=root;
        var header=new TextBlock{Text=title,Style=(Style)win.FindResource("Heading"),Margin=new Thickness(0,0,0,9)};
        DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
        var footer=new DockPanel{Margin=new Thickness(0,14,0,0)};
        DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        save.Content=button;save.Style=(Style)win.FindResource("Primary");
        var cancel=new Button{IsCancel=true,Content=Ui.T("Отмена"),Style=(Style)win.FindResource("Quiet")};
        DockPanel.SetDock(save,Dock.Right);footer.Children.Add(save);
        DockPanel.SetDock(cancel,Dock.Right);footer.Children.Add(cancel);
        error.SetResourceReference(TextBlock.ForegroundProperty,"Danger");footer.Children.Add(error);
        root.Children.Add(new ScrollViewer{Content=new Border{Child=fields,Style=(Style)win.FindResource("Panel"),Padding=new Thickness(14,6,14,16)},VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
    }
    internal void Hint(string text){
        var hint=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(2,10,0,3)};
        hint.SetResourceReference(TextBlock.ForegroundProperty,"Muted");fields.Children.Add(hint);
    }
    internal TextBox Field(string label,string value="",int height=0){
        fields.Children.Add(new TextBlock{Text=label,Style=(Style)win.FindResource("Caption"),Margin=new Thickness(2,10,0,0)});
        var box=new TextBox{Text=value??"",MaxLength=height>0?6000:150};
        if(height>0){box.Height=height;box.AcceptsReturn=true;box.TextWrapping=TextWrapping.Wrap;box.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;}
        fields.Children.Add(box);
        return box;
    }
    internal CheckBox Option(string label,bool initial){
        var box=new CheckBox{Content=label,IsChecked=initial,Margin=new Thickness(2,12,0,4)};
        fields.Children.Add(box);return box;
    }
    internal bool Submit(Action action){
        save.Click+=(o,e)=>{
            try{action();win.DialogResult=true;}
            catch(Exception ex){error.Text=ex.Message;}
        };
        return win.ShowDialog()==true;
    }
}
}
