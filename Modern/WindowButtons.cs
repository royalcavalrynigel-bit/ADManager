using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace Modern {
public partial class WindowButtons:UserControl {
    public WindowButtons(){InitializeComponent();}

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
            MaximizeWindow.ToolTip=full?"Восстановить":"Развернуть";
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
