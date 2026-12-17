using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml;
using System.Runtime.InteropServices;

namespace bh_backup
{
    public class xf_InI
    {
        //----kernel32-----
        private string path;
        [DllImport("kernel32")]
        private static extern long WritePrivateProfileString(string section, string key, string val, string filePath);
        [DllImport("kernel32")]
        private static extern int GetPrivateProfileString(string section, string key, string def, StringBuilder retVal, int size, string filePath);

        public xf_InI(string InIPath)
        {
            path = InIPath;
        }
        //write
        public void Write(string Section,string Key, string Value)
        {
            WritePrivateProfileString(Section,Key,Value,this.path);
        }
        //read
        public string Read(string Section, string Key)
        {
                StringBuilder temp = new StringBuilder(255);
                int i = GetPrivateProfileString(Section, Key, "", temp, 255, this.path);
                return temp.ToString();
        }
        public void DeleteKey(string key,string selection=null)
        {
            Write(key,null,selection);
        }
        public void DeleteSection(string section = null)
        {
            Write(null, null, section);
        }
        public bool KeyExist(string key, string section = null)
        {
            return Read(section, key).Length > 0;
        }
        //
        public string Crypt(string text)
        {
            string rtnStr = string.Empty;
            foreach(char c in text){
                rtnStr += (char)((int)c ^ 8);
            }
            return rtnStr;
        }
        public string[] ReadDomain(string dom, char tag)
        {
            string tmp = "";
            int cn = 0;
            for (int i = 0; i < dom.Length; i++)
            {
                if (dom[i] == tag)
                {
                    cn++;
                }
            }
            cn++;
            string[] mas = new string[cn];
            cn = 0;
            for (int i = 0; i < dom.Length; i++)
            {
                if (dom[i] == tag)
                {
                    mas[cn] = tmp;
                    cn++;
                    tmp = "";
                }
                else
                {
                    tmp += dom[i];
                    if (i == dom.Length)
                    {
                        
                    }
                }
            }
            mas[cn] = tmp;
            return mas;
        }
    }


    public class xf_config
    {
        public string data_folder = "";
        public string config_folder = "";
        public string img_folder = "";
        public string utils_folder = "";
        public string appDir = "";
        
        

        public void LoadConfigs()
        {
            appDir = Environment.CurrentDirectory;
            var doc = new XmlDocument();
            doc.Load("path.xml");
            string TAG = "ADM_config";
            XmlNodeList adds = doc.GetElementsByTagName(TAG);
            foreach (XmlNode add in adds)
            {
                if (add.Attributes["id"].Value == "data")
                {
                    data_folder = add.Attributes["value"].Value;
                }
                if (add.Attributes["id"].Value == "config")
                {
                    config_folder = add.Attributes["value"].Value;
                }
                if (add.Attributes["id"].Value == "img")
                {
                    img_folder = add.Attributes["value"].Value;
                }
                if (add.Attributes["id"].Value == "utils")
                {
                    utils_folder = add.Attributes["value"].Value;
                }
            } 
        }
    }
}
