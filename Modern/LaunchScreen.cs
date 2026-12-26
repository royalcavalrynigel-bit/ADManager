using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Modern {
public partial class LaunchScreen : Window {
    readonly TaskCompletionSource<bool> skip = new TaskCompletionSource<bool>();
    public LaunchScreen(){
        InitializeComponent();
        WindowButtons.AddOutline(this);
        var area=SystemParameters.WorkArea;
        double scale=Math.Min(1,Math.Min(area.Width/Width,area.Height/Height)*.90);
        Width*=scale;
        Height*=scale;
        ContentRendered+=Start;
        PreviewKeyDown+=(sender,e)=>{if(e.Key==Key.Escape)skip.TrySetResult(true);};
        Closed+=(sender,e)=>skip.TrySetResult(true);
    }

    async void Start(object sender,EventArgs args){
        ContentRendered-=Start;
        var clock=Stopwatch.StartNew();
        var sweep=(TranslateTransform)Light.RenderTransform;
        try{
            if(SystemParameters.ClientAreaAnimation){
                sweep.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(-218,514,TimeSpan.FromMilliseconds(1150)){
                        RepeatBehavior=RepeatBehavior.Forever
                    });
            }else sweep.X=148;
            // Keep the splash up while the actual shell is constructed.
            var main=new Shell();
            int remaining=(int)Math.Max(0,1650-clock.ElapsedMilliseconds);
            await Task.WhenAny(skip.Task,Task.Delay(remaining));
            if(!IsVisible)return;
            Application.Current.MainWindow=main;
            Application.Current.ShutdownMode=ShutdownMode.OnMainWindowClose;
            main.Show();
            Close();
        }catch(Exception ex){
            Dialog.Show(this,ex.Message,Ui.T("Ошибка запуска AD Manager"));
            Application.Current.Shutdown(1);
        }finally{
            sweep.BeginAnimation(TranslateTransform.XProperty,null);
        }
    }
}
}
