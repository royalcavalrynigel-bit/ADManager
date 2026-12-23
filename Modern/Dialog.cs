using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Modern {
internal static class Dialog {
    internal static MessageBoxResult Show(string text,string title="AD Manager"){
        return Show(null,text,title);
    }
    internal static MessageBoxResult Show(Window owner,string text,string title,
        MessageBoxButton buttons=MessageBoxButton.OK,MessageBoxImage image=MessageBoxImage.None,
        MessageBoxResult defaultResult=MessageBoxResult.No){
        var app=Application.Current;
        if(app==null||app.Resources.MergedDictionaries.Count==0)
            return System.Windows.MessageBox.Show(text,title,buttons,image,defaultResult);
        if(!app.Dispatcher.CheckAccess())
            return app.Dispatcher.Invoke(()=>Show(null,text,title,buttons,image,defaultResult));
        var window=Desktop.WindowFor(title,482,250);
        window.ResizeMode=ResizeMode.NoResize;
        window.ShowInTaskbar=false;
        owner=owner??app.Windows.Cast<Window>().FirstOrDefault(w=>w.IsActive);
        if(owner!=null&&owner.IsVisible){window.Owner=owner;window.WindowStartupLocation=WindowStartupLocation.CenterOwner;}
        var panel=new DockPanel{Margin=new Thickness(20,18,20,14)};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
        DockPanel.SetDock(actions,Dock.Bottom);
        panel.Children.Add(actions);
        var answer=MessageBoxResult.No;
        bool confirm=buttons==MessageBoxButton.YesNo;
        if(confirm){
            var no=new Button{Content=Ui.T("Нет"),MinWidth=96,IsDefault=true,IsCancel=true};
            no.Click+=(o,e)=>window.DialogResult=false;
            actions.Children.Add(no);
            window.Loaded+=(o,e)=>no.Focus();
        }
        var yes=new Button{Content=confirm?Ui.T("Да"):"OK",MinWidth=96,IsDefault=!confirm,Style=(Style)app.FindResource("Primary")};
        yes.Click+=(o,e)=>{answer=confirm?MessageBoxResult.Yes:MessageBoxResult.OK;window.DialogResult=true;};
        actions.Children.Add(yes);
        panel.Children.Add(new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Content=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,LineHeight=21}});
        window.Content=panel;
        window.ShowDialog();
        return answer;
    }
}
}
