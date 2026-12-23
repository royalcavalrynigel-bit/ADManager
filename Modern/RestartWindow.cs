using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Modern {
    public partial class RestartWindow:Window {
        // Only one named request can be prepared or pending in this application.
        static RestartWindow active;
        readonly Station target;
        readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(400)};
        readonly Stopwatch elapsed=new Stopwatch();
        WorkstationInfo checkedInfo;
        uint seconds;
        bool sending, pending;

        internal static void Configure(Button button,Station station){
            var why=RestartService.Restriction(station);
            button.IsEnabled=why==null;
            button.ToolTip=why??Ui.T("Проверить компьютер и выбрать задержку");
            ToolTipService.SetShowOnDisabled(button,true);
        }
        internal static void Open(Station station) {
            if(active!=null){
                if(active.WindowState==WindowState.Minimized)active.WindowState=WindowState.Normal;
                active.Activate();
                if(station!=null&&!String.Equals(station.DnsName,active.target.DnsName,StringComparison.OrdinalIgnoreCase))
                    Dialog.Show(active,Ui.T("Уже открыта перезагрузка для ")+active.target.Name+Ui.T(". Выбранный ПК не изменён."),Ui.T("Перезагрузка ПК"));
                return;
            }
            string restriction=RestartService.Restriction(station);
            if(restriction!=null){Dialog.Show(restriction);return;}
            active=new RestartWindow(station.Copy());
            active.Show();
        }
        private RestartWindow(Station station){
            target=station;
            InitializeComponent();
        WindowButtons.Frame(this);
            Title=Ui.T("Перезагрузка • ")+target.Name;
            HostLabel.Text=target.DnsName;
            Description.Text=String.IsNullOrWhiteSpace(target.Owner)?Ui.T("Не заполнено"):target.Owner;
            ConsoleUser.Text=Ui.T("Проверка…");
            Height=Math.Min(Height,SystemParameters.WorkArea.Height);
            timer.Tick+=(o,e)=>Tick();
            Consent.Click+=(o,e)=>Schedule.IsEnabled=Consent.IsChecked==true&&checkedInfo!=null&&!sending;
            Reason.SelectionChanged+=(o,e)=>{Consent.IsChecked=false;Schedule.IsEnabled=false;};
            Delay.SelectionChanged+=(o,e)=>{Consent.IsChecked=false;Schedule.IsEnabled=false;};
            Loaded+=async(o,e)=>await Inspect();
            Retry.Click+=async(o,e)=>await Inspect();
            Schedule.Click+=async(o,e)=>await Submit();
            Abort.Click+=async(o,e)=>await Withdraw();
            VerifyBoot.Click+=async(o,e)=>await CheckBoot();
            CloseDialog.Click+=(o,e)=>Close();
            Closing+=(o,e)=>{
                if(sending){e.Cancel=true;return;}
                if(pending&&Dialog.Show(this,Ui.T("На ")+target.Name+Ui.T(" отправлен запрос. Закрытие окна не отменит перезагрузку. После закрытия кнопка отмены станет недоступна. Закрыть окно?"),
                    Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)e.Cancel=true;
            };
            Closed+=(o,e)=>{timer.Stop();active=null;};
        }
        async Task Inspect(){
            checkedInfo=null;
            Consent.IsChecked=false;
            Inputs.IsEnabled=Schedule.IsEnabled=false;
            Retry.Visibility=Visibility.Collapsed;
            Result.Text=Ui.T("Проверка имени, домена и типа Windows через WMI…");
            ConsoleUser.Text=Ui.T("Проверка…"); Boot.Text="";
            try{
                checkedInfo=await Task.Run(()=>RestartService.Verify(target));
                ConsoleUser.Text=String.IsNullOrEmpty(checkedInfo.ConsoleUser)?Ui.T("Windows не сообщила имя"):checkedInfo.ConsoleUser;
                Boot.Text=Ui.T("Без перезагрузки   ")+checkedInfo.Duration;
                Result.Text=Ui.T("Проверено в ")+DateTime.Now.ToString("HH:mm:ss")+Ui.T(". Запрос ещё не отправлен.");
                Inputs.IsEnabled=true;
            }catch(Exception ex){
                Result.Text=Ui.T("Отправка заблокирована. ")+RestartService.Explain(ex);
                ConsoleUser.Text=Ui.T("Проверка не пройдена");
                Retry.Visibility=Visibility.Visible;
            }
        }
        async Task Submit(){
            if(sending||pending||checkedInfo==null||Consent.IsChecked!=true)return;
            seconds=new uint[]{60,300,600}[Delay.SelectedIndex];
            string reason=((ComboBoxItem)Reason.SelectedItem).Content.ToString();
            sending=true;Inputs.IsEnabled=Schedule.IsEnabled=CloseDialog.IsEnabled=false;
            Result.Text=Ui.T("Повторная проверка ПК и отправка запроса…");
            try{
                await Task.Run(()=>RestartService.Schedule(target,checkedInfo,seconds,reason));
                pending=true;
                elapsed.Restart();
                Inputs.Visibility=Schedule.Visibility=Visibility.Collapsed;
                Countdown.Visibility=Abort.Visibility=Visibility.Visible;
                Result.Text=Ui.T("Windows приняла запрос. Показано примерное оставшееся время. Для отмены оставьте это окно открытым.");
                Tick();timer.Start();
                Desktop.Log(RestartService.Audit(target,Ui.T("запрос принят Windows")));
            }catch(Exception ex){
                checkedInfo=null;
                Result.Text=Ui.T("Перезагрузка не подтверждена. ")+RestartService.Explain(ex);
                Retry.Visibility=Visibility.Visible;
                Desktop.Log(RestartService.Audit(target,Ui.T("нет подтверждения • ")+Code(ex)));
            }finally{sending=false;CloseDialog.IsEnabled=true;}
        }
        static string Code(Exception ex){
            var win=ex as Win32Exception;
            return win==null?ex.GetType().Name+" "+ex.HResult:"Windows "+win.NativeErrorCode;
        }
        void Tick(){
            int remaining=Math.Max(0,(int)Math.Ceiling(seconds-elapsed.Elapsed.TotalSeconds));
            Countdown.Text=TimeSpan.FromSeconds(remaining).ToString(@"mm\:ss");
            if(remaining>0||sending)return;
            timer.Stop();pending=false;
            Countdown.Visibility=Abort.Visibility=Visibility.Collapsed;
            VerifyBoot.Visibility=Visibility.Visible;
            Result.Text=Ui.T("Задержка истекла. Когда компьютер вернётся в сеть, проверьте время загрузки.");
        }
        async Task CheckBoot(){
            VerifyBoot.IsEnabled=false;
            Result.Text=Ui.T("Чтение времени загрузки…");
            try{
                var current=await Task.Run(()=>RestartService.Verify(target));
                bool newer=current.Boot>checkedInfo.Boot;
                Result.Text=(newer?Ui.T("После исходной проверки Windows загружалась заново."):Ui.T("Новая загрузка Windows пока не подтверждена."))+
                    Ui.T("\nДо запроса   ")+checkedInfo.Boot.ToString("G")+Ui.T("\nСейчас   ")+current.Boot.ToString("G");
                Desktop.Log(RestartService.Audit(target,newer?Ui.T("зафиксирована новая загрузка"):Ui.T("новая загрузка не подтверждена")));
            }catch(Exception ex){
                Result.Text=Ui.T("Проверка недоступна. ")+RestartService.Explain(ex)+Ui.T(" Повторите позже.");
            }finally{VerifyBoot.IsEnabled=true;}
        }
        async Task Withdraw(){
            if(!pending||sending)return;
            if(Dialog.Show(this,Ui.T("Отменить ожидающую перезагрузку ")+target.Name+Ui.T("? Windows отменяет текущий отсчёт на ПК, даже если другой администратор заменил его."),
                Title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes||!pending)return;
            sending=true;Abort.IsEnabled=CloseDialog.IsEnabled=false;
            Result.Text=Ui.T("Ожидание ответа Windows…");
            try{
                await Task.Run(()=>RestartService.Cancel(target));
                pending=false;timer.Stop();
                Countdown.Visibility=Abort.Visibility=Visibility.Collapsed;
                Result.Text=Ui.T("Windows подтвердила отмену перезагрузки.");
                Desktop.Log(RestartService.Audit(target,Ui.T("отмена подтверждена")));
            }catch(Exception ex){
                Result.Text=Ui.T("Отмена не подтверждена. ")+RestartService.Explain(ex);
                Desktop.Log(RestartService.Audit(target,Ui.T("ошибка отмены • ")+Code(ex)));
                var win=ex as Win32Exception;
                if(win!=null&&win.NativeErrorCode==1116){
                    pending=false;timer.Stop();
                    Countdown.Visibility=Abort.Visibility=Visibility.Collapsed;
                }
            }finally{sending=false;Abort.IsEnabled=CloseDialog.IsEnabled=true;}
        }
    }
}
