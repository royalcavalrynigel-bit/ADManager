using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Modern {
internal sealed class PingEntry {
    public string Line {get;private set;}
    public override string ToString(){return Line;}
    public string Target {get;private set;}
    public string Result {get;private set;}
    public string Tone {get;private set;}
    internal readonly bool Success;
    internal PingEntry(Station pc){
        Target=pc.Name;
        Success=pc.Latency.HasValue;
        Result=Success?"is up":"is down";
        Tone=Success?"#58E695":"#FF737C";
        Line=Target+" "+Result;
    }
}

public partial class SessionJournal:UserControl {
    const double DefaultCellWidth=196;
    double minCellWidth=DefaultCellWidth;
    double viewport;
    double scale=1;

    public SessionJournal(){
        InitializeComponent();
        NewLog.Click+=(o,e)=>ShowLog();
        ClearLog.Click+=(o,e)=>{
            Rows.Items.Clear();
            minCellWidth=DefaultCellWidth;
            FitColumns();
        };
    }

    internal void Append(PingEntry ping){
        if(!String.IsNullOrEmpty(ping.Target)){
            var name=new FormattedText(ping.Target,System.Globalization.CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,new Typeface("Segoe UI Semibold"),FontSize,Brushes.White,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            // Leave room for the status, gap and padding even on long workstation names.
            double needed=Math.Ceiling(name.Width)+94;
            if(needed>minCellWidth){
                minCellWidth=needed;
                FitColumns();
            }
        }
        Rows.Items.Add(ping);
    }

    // Base the layout on the space remaining after the scrollbar is measured.
    void ViewportChanged(object sender,SizeChangedEventArgs e){
        if(!e.WidthChanged||e.NewSize.Width<=0)return;
        viewport=e.NewSize.Width;
        scale=VisualTreeHelper.GetDpi(this).DpiScaleX;
        FitColumns();
    }

    void FitColumns(){
        if(viewport<=0)return;
        int columns=Math.Max(1,(int)(viewport/minCellWidth));
        Rows.Resources["PingWidth"]=Math.Floor(viewport*scale/columns)/scale;
    }

    void CopySelection(object sender,KeyEventArgs e){
        if(e.Key!=Key.C||Keyboard.Modifiers!=ModifierKeys.Control||Rows.SelectedItems.Count==0)return;
        e.Handled=true;
        var selected=new System.Collections.Generic.HashSet<PingEntry>(Rows.SelectedItems.Cast<PingEntry>());
        var lines=Rows.Items.Cast<PingEntry>().Where(selected.Contains).Select(x=>x.Line);
        try{Clipboard.SetText(String.Join(Environment.NewLine,lines));}
        catch(System.Runtime.InteropServices.ExternalException){
            MessageBox.Show(Ui.T("Буфер обмена занят. Повторите копирование."),"Log");
        }
    }

    internal LogWindow CreateLog(){
        var log=new LogWindow();
        log.Journal.minCellWidth=minCellWidth;
        log.Journal.Rows.ItemsSource=Rows.Items.Cast<PingEntry>().ToArray();
        return log;
    }
    internal void ShowLog(){
        var window=CreateLog();
        window.Owner=Window.GetWindow(this);
        window.ShowDialog();
    }
}

public partial class LogWindow:Window {
    internal LogWindow(){
        InitializeComponent();
        CaptionButtons.Attach(this,Workspace);
        Journal.Actions.Visibility=Visibility.Collapsed;
    }
}
}
