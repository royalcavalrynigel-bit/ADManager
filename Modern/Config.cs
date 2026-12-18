using System.Runtime.InteropServices;
using System.Text;

namespace Modern {
    internal static class Config {
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
        private static extern uint GetPrivateProfileString(string section,string key,string fallback,
            StringBuilder result,int capacity,string path);

        internal static string ReadOption(string path,string key) {
            var value=new StringBuilder(1024);
            GetPrivateProfileString("optiones",key,"",value,value.Capacity,path);
            return value.ToString().Trim();
        }
    }
}
