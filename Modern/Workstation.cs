using System;
using System.IO;
using System.Management;
using System.Net;
using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Security.Principal;

namespace Modern {
    // WMI is queried only for a single machine when its card or restart dialog is opened.
    internal sealed class WorkstationInfo {
        internal string Hostname, Domain, ConsoleUser, Drive;
        internal uint ProductType;
        internal bool DomainMember;
        internal DateTime Boot;
        internal TimeSpan Uptime;
        internal double TotalRam, FreeRam, DiskSize, DiskFree;
        internal string DiskError;

        internal string Duration {
            get { return (Uptime.Days>0?Uptime.Days+Ui.T(" дн. "):"")+Uptime.Hours+Ui.T(" ч ")+Uptime.Minutes+Ui.T(" мин"); }
        }
        internal static string Gb(double n){return n.ToString("0.#",CultureInfo.CurrentCulture)+Ui.T(" ГБ");}

        static void One(ManagementScope scope,string sql,Action<ManagementBaseObject> read) {
            var options=new EnumerationOptions{Timeout=TimeSpan.FromSeconds(10),ReturnImmediately=true};
            using(var query=new ManagementObjectSearcher(scope,new ObjectQuery(sql),options))
            using(var result=query.Get()){
                foreach(ManagementBaseObject item in result)using(item){read(item);return;}
            }
            throw new InvalidDataException(Ui.T("WMI не вернул сведения о компьютере."));
        }
        internal static WorkstationInfo Read(string host,bool withDisk) {
            var info=new WorkstationInfo();
            var scope=new ManagementScope(@"\\"+DirectoryReader.Host(host)+@"\root\cimv2",
                new ConnectionOptions{Timeout=TimeSpan.FromSeconds(10)});
            One(scope,"SELECT Name,Domain,PartOfDomain,UserName FROM Win32_ComputerSystem",item=>{
                info.Hostname=Convert.ToString(item["Name"]);
                info.Domain=Convert.ToString(item["Domain"]);
                info.DomainMember=Convert.ToBoolean(item["PartOfDomain"]);
                info.ConsoleUser=Convert.ToString(item["UserName"]);
            });
            One(scope,"SELECT CSName,ProductType,LastBootUpTime,LocalDateTime,TotalVisibleMemorySize,FreePhysicalMemory,SystemDrive FROM Win32_OperatingSystem",item=>{
                if(!String.Equals(info.Hostname,Convert.ToString(item["CSName"]),StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(Ui.T("Имена компьютера в ответах WMI различаются."));
                info.ProductType=Convert.ToUInt32(item["ProductType"]);
                info.Boot=ManagementDateTimeConverter.ToDateTime((string)item["LastBootUpTime"]);
                info.Uptime=ManagementDateTimeConverter.ToDateTime((string)item["LocalDateTime"])-info.Boot;
                info.TotalRam=Convert.ToDouble(item["TotalVisibleMemorySize"])/1048576;
                info.FreeRam=Convert.ToDouble(item["FreePhysicalMemory"])/1048576;
                info.Drive=Convert.ToString(item["SystemDrive"]);
            });
            if(withDisk)try {
                if(info.Drive.Length!=2||!Char.IsLetter(info.Drive[0])||info.Drive[1]!=':')
                    throw new InvalidDataException(Ui.T("Не определён системный диск."));
                One(scope,"SELECT Size,FreeSpace FROM Win32_LogicalDisk WHERE DeviceID='"+info.Drive+"'",item=>{
                    info.DiskSize=Convert.ToDouble(item["Size"])/1073741824;
                    info.DiskFree=Convert.ToDouble(item["FreeSpace"])/1073741824;
                });
            } catch(Exception ex){info.DiskError=ex.Message;}
            return info;
        }
    }

    internal static class RestartService {
        // These APIs use the caller's existing Windows permissions. No helper service or credentials.
        [DllImport("advapi32.dll",EntryPoint="InitiateSystemShutdownExW",ExactSpelling=true,CharSet=CharSet.Unicode,SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool Initiate(string machine,string message,uint seconds,
            [MarshalAs(UnmanagedType.Bool)]bool forceApplicationsClosed,
            [MarshalAs(UnmanagedType.Bool)]bool reboot,uint reason);

        [DllImport("advapi32.dll",EntryPoint="AbortSystemShutdownW",ExactSpelling=true,CharSet=CharSet.Unicode,SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool Abort(string machine);

        internal static string Restriction(Station target) {
            if(target==null||!target.Workstation)return Ui.T("Доступно только для активных рабочих станций из AD.");
            string name=target.Name??"",dns=target.DnsName??"";
            IPAddress numeric;
            if(String.IsNullOrWhiteSpace(name)||String.IsNullOrWhiteSpace(dns)||!dns.Contains(".")||
               !String.Equals(dns.Split('.')[0],name,StringComparison.OrdinalIgnoreCase)||
               IPAddress.TryParse(dns,out numeric)||IPAddress.TryParse(name,out numeric))
                return Ui.T("Не удалось однозначно сопоставить имя компьютера с DNS-именем из AD.");
            try{DirectoryReader.Host(dns);}catch(InvalidDataException){return Ui.T("Некорректное DNS-имя в AD.");}
            if(String.Equals(name,Environment.MachineName,StringComparison.OrdinalIgnoreCase)||
               String.Equals(name,"localhost",StringComparison.OrdinalIgnoreCase))
                return Ui.T("Перезагрузка собственного компьютера отключена.");
            return null;
        }
        internal static WorkstationInfo Verify(Station target) {
            string restriction=Restriction(target);
            if(restriction!=null)throw new InvalidOperationException(restriction);
            var current=WorkstationInfo.Read(target.DnsName,false);
            if(current.ProductType!=1)throw new InvalidOperationException(Ui.T("Это не рабочая станция Windows. Перезагрузка заблокирована."));
            if(!current.DomainMember||!String.Equals(current.Hostname+"."+current.Domain,target.DnsName,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(Ui.T("Имя или домен в ответе WMI не совпадает с записью AD."));
            return current;
        }
        internal static void Schedule(Station target,WorkstationInfo inspected,uint seconds,string reason) {
            if(seconds!=60&&seconds!=300&&seconds!=600)throw new ArgumentOutOfRangeException("seconds");
            var current=Verify(target);
            if(inspected==null||current.Boot!=inspected.Boot||!String.Equals(current.ConsoleUser,inspected.ConsoleUser,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(Ui.T("Изменился пользователь или время запуска компьютера. Проверьте сведения ещё раз."));
            var message=Ui.T("ИТ-служба запланировала перезагрузку компьютера. ")+reason+Ui.T(". Сохраните документы и закройте приложения.");
            const uint plannedMaintenance=0x80000000u|0x00040000u|0x00000001u;
            Desktop.WriteLog(Audit(target,Ui.T("запрос • ")+seconds+Ui.T(" с • ")+reason));
            if(!Initiate(@"\\"+target.DnsName,message,seconds,false,true,plannedMaintenance))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        internal static void Cancel(Station target) {
            string restriction=Restriction(target);
            if(restriction!=null)throw new InvalidOperationException(restriction);
            if(!Abort(@"\\"+target.DnsName))throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        internal static string Audit(Station target,string result) {
            using(var user=WindowsIdentity.GetCurrent())
                return Ui.T("Перезагрузка • ")+target.DnsName+" • "+user.Name+" • "+result;
        }
        internal static string Explain(Exception e) {
            var win=e as Win32Exception;
            if(win!=null) {
                switch(win.NativeErrorCode){
                    case 5: case 1314:return Ui.T("У текущей учётной записи нет права на эту операцию.");
                    case 1115: case 1190:return Ui.T("Windows уже выполняет выключение или перезагрузку. Повторный запрос не отправлен.");
                    case 1116:return Ui.T("Windows не нашла ожидающую перезагрузку.");
                    case 1722:return Ui.T("Служба RPC удалённого компьютера недоступна.");
                }
            }
            return e.Message;
        }
    }
}
