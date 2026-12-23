using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace Modern {
public partial class WindowButtons:UserControl {
    public WindowButtons(){InitializeComponent();}

    internal static void Frame(Window window){
        var body=window.Content as UIElement;
        if(body==null||System.Windows.Shell.WindowChrome.GetWindowChrome(window)!=null)return;
        window.Content=null;
        var root=new DockPanel();
        var bar=new DockPanel{Height=38};
        bar.SetResourceReference(BackgroundProperty,"DeskPanel");
        var buttons=new WindowButtons();
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(buttons,true);
        DockPanel.SetDock(buttons,Dock.Right);
        bar.Children.Add(buttons);
        var title=new TextBlock{Margin=new Thickness(15,0,8,0),VerticalAlignment=VerticalAlignment.Center,
            FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis};
        title.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Title"){Source=window});
        title.SetResourceReference(ForegroundProperty,"Ink");
        bar.Children.Add(title);
        DockPanel.SetDock(bar,Dock.Top);
        root.Children.Add(bar);root.Children.Add(body);
        window.Content=root;
        System.Windows.Shell.WindowChrome.SetWindowChrome(window,new System.Windows.Shell.WindowChrome{
            CaptionHeight=33,GlassFrameThickness=new Thickness(0),ResizeBorderThickness=new Thickness(5),
            UseAeroCaptionButtons=false,CornerRadius=new CornerRadius(0)});
        buttons.Attach(window,root);
        if(window.ResizeMode!=ResizeMode.CanResize&&window.ResizeMode!=ResizeMode.CanResizeWithGrip)
            buttons.MaximizeWindow.Visibility=Visibility.Collapsed;
    }
    internal void Attach(Window window, FrameworkElement workspace){
        MinimizeWindow.Click+=(o,e)=>SystemCommands.MinimizeWindow(window);
        MaximizeWindow.Click+=(o,e)=>{
            if(window.WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(window);
            else SystemCommands.MaximizeWindow(window);
        };
        CloseWindow.Click+=(o,e)=>SystemCommands.CloseWindow(window);
        window.StateChanged+=(o,e)=>{
            if(window.WindowState==WindowState.Minimized)return;
            bool full=window.WindowState==WindowState.Maximized;
            // Windows places the invisible resize frame outside the work area when maximized.
            workspace.Margin=full?MaximizedFrame(window):new Thickness(0);
            MaximizeWindow.Content=full?"\uE923":"\uE922";
            MaximizeWindow.ToolTip=full?Ui.T("Восстановить"):Ui.T("Развернуть");
        };
    }

    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int index);
    static Thickness MaximizedFrame(Window window){
        // The native frame includes the padded border. Both metrics are in device pixels.
        const int SM_CXSIZEFRAME=32, SM_CYSIZEFRAME=33, SM_CXPADDEDBORDER=92;
        int padding=GetSystemMetrics(SM_CXPADDEDBORDER);
        var scale=System.Windows.Media.VisualTreeHelper.GetDpi(window);
        double x=(GetSystemMetrics(SM_CXSIZEFRAME)+padding)/scale.DpiScaleX;
        double y=(GetSystemMetrics(SM_CYSIZEFRAME)+padding)/scale.DpiScaleY;
        return new Thickness(x,y,x,y);
    }
}
}
