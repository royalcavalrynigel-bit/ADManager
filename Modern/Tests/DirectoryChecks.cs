using System;
using System.Collections.Generic;
using System.DirectoryServices;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Modern {
internal partial class Smoke {
    internal static void CapturePicker(UnitPicker picker){
        Render(picker,"QuickOU",590,600);
    }
    internal static void Capture(Shell shell,string name){
        var root=(FrameworkElement)shell.Content;
        Render(shell,name,1120,680);
        ((Border)root.Parent).Child=null;
        shell.Content=root;
    }
}
public partial class Shell {
    // Replace only LDAP transport. Use the actual search root, depth, filters, mapping and UI.
    sealed class SampleTree : DirectoryScope {
        const string Office="OU=IFNS6152,OU=UFNS61,DC=office,DC=example";
        const string Stations="OU=Workstations,"+Office;
        const string Storage="OU=Disable accounts,"+Stations;
        readonly string[][] data={
            new[]{"PC-01",Stations,"computer","4096","Анна"},
            new[]{"PC-02",Stations,"computer","4096","На складе"},
            new[]{"OLD-01",Storage,"computer","4098","На складе"},
            new[]{"OLD-02",Storage,"computer","4096","Анна"},
            new[]{"SRV-01","OU=Servers,"+Office,"computer","4096",""},
            new[]{"Анна","OU=Users,"+Office,"user","512",""},
            new[]{"Иван","OU=Team,OU=Users,"+Office,"user","512",""},
            new[]{"Архив","OU=Disable accounts,OU=Users,"+Office,"user","514",""},
            new[]{"ИТ","OU=Groups,"+Office,"group","",""},
            new[]{"Вне отдела","OU=Users,OU=IFNS6153,OU=UFNS61,DC=office,DC=example","user","512",""},
            new[]{"OTHER","OU=Workstations,OU=IFNS6153,OU=UFNS61,DC=office,DC=example","computer","4096",""}
        };
        internal override IEnumerable<Func<string,string>> Read(DirectorySearcher query){
            const string prefix="LDAP://office.example/";
            string path=query.SearchRoot.Path;
            if(!path.StartsWith(prefix))throw new Exception("Unexpected LDAP root "+path);
            string dn=path.Substring(prefix.Length);
            string filter=query.Filter;
            const string bit="(userAccountControl:1.2.840.113556.1.4.803:=2)";
            foreach(var item in data){
                if(item[1]!=dn&&!(query.SearchScope==SearchScope.Subtree&&item[1].EndsWith(","+dn)))continue;
                string type=item[2];
                if(!filter.Contains(type=="user"?"(objectClass=user)":"(objectCategory="+type+")"))continue;
                if(type!="group"&&filter.Contains(bit)&&((Int32.Parse(item[3])&2)!=0)==filter.Contains("(!"+bit+")"))continue;
                yield return key=>{
                    switch(key){
                        case "name":case "cn":case "displayName":case "sAMAccountName":return item[0];
                        case "distinguishedName":return "CN="+item[0]+","+item[1];
                        case "objectClass":return type;
                        case "description":return item[4];
                        case "userAccountControl":return item[3];
                        case "operatingSystem":return item[0]=="SRV-01"?"Windows Server 2022":"Windows 11";
                        default:return "";
                    }
                };
            }
        }
    }
    internal async Task TestDirectoryTree(){
        const string office="UFNS61/IFNS6152";
        var workstation=new Station{Users=new DirectoryScope{Domain="office.example",Unit=office+"/Workstations"}.LdapPath,UserDepth=SearchScope.OneLevel};
        int attempts=0;
        Func<string,SearchScope,string> lookup=(path,depth)=>{
            attempts++;
            return depth==SearchScope.Subtree && path=="office.example/OU=UFNS61,DC=office,DC=example"?"IFNS6194":null;
        };
        Smoke.Check(DirectoryReader.LookupAccount(workstation,true,lookup)=="IFNS6194" && attempts==2,"6152 card finds 6194 in UFNS61");
        Smoke.Check(DirectoryReader.LookupAccount(workstation,false,lookup)=="" && attempts==3,"No regional bulk queries");
        Smoke.Check(DirectoryReader.LookupAccount(workstation,true,(path,depth)=>{attempts++;return "local";})=="local" && attempts==4,"Local match wins");
        workstation.Users="office.example/OU=Workstations,DC=office,DC=example";
        DirectoryReader.LookupAccount(workstation,true,lookup);
        Smoke.Check(attempts==5,"No domain-wide fallback");
        string previous=Desktop.Get("Domain");
        var oldProfile=DirectoryScope.Profile("office.example");
        var probes=new List<string>();
        ProbeStation probe=(pc,ais,token)=>{probes.Add(pc.Name);pc.Online="В сети";return Task.FromResult(true);};
        Action<string,bool,AdObjects> choose=(unit,direct,types)=>{
            var tree=new SampleTree{Domain="office.example",Unit=unit,Direct=direct,Objects=types};
            Desktop.Save("Domain",tree.Domain);
            tree.Remember();
            OnPreferences();
            Smoke.Check(scope.Unit==unit&&scope.Direct==direct&&SelectedTypes==types,"Apply "+unit+" "+tree.Depth+" "+types);
            scope=tree;
        };
        Func<Task> read=()=>RunScan(computers,false,false,probe);
        Func<string[]> names=()=>Records.Items.Cast<DirectoryRow>().Select(x=>x.Name).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        try{
            Identity.Text=@"DEMO\operator";
            choose(office+"/Workstations",true,AdObjects.Computers);
            await read();
            Smoke.Check(loaded&&Table.Items.Cast<Station>().Select(x=>x.Name).SequenceEqual(new[]{"PC-01","PC-02"})&&probes.Count==2,
                "Workstations one level excludes both enabled and disabled children, keeps direct PC with warehouse description");
            Smoke.Check(!String.Join(" ",CsvSnapshot()).Contains("OLD-"),"Warehouse descendants absent from CSV");
            Smoke.Capture(this,"CheckedWorkstations");
            var picker=new UnitPicker(scope);
            var browser=picker.Browser;
            var visits=new List<string>();
            browser.ChildrenOf=(host,path)=>{
                visits.Add(path);
                if(path=="")return new List<string>{"UFNS60","UFNS61","UFNS62"};
                if(path=="UFNS61")return new List<string>{office,"UFNS61/IFNS6153"};
                if(path==office)return new List<string>{office+"/Servers",office+"/Users",office+"/Workstations"};
                return new List<string>();
            };
            await browser.Browse(scope.Domain);
            Smoke.Check(visits.SequenceEqual(new[]{"","UFNS61",office})&&browser.DirectOnly.IsChecked==true&&
                ((TreeViewItem)browser.Catalog.SelectedItem).Tag.ToString()==scope.Unit,"Quick OU opens current path without enumerating sibling branches");
            Smoke.CapturePicker(picker);
            var parent=(TreeViewItem)((TreeViewItem)browser.Catalog.Items[1]).Items[0];
            parent.IsSelected=true;
            browser.DirectOnly.IsChecked=false;
            Smoke.Check(browser.UnitPath.Text==office&&DirectoryScope.Current().Unit==office+"/Workstations","Quick OU draft does not change settings");
            SelectTypes(AdObjects.Computers|AdObjects.Users);
            AccountState.SelectedIndex=1;
            picker.SaveChoice(scope);
            Configure(true);
            Smoke.Check(scope.Unit==office&&!scope.Direct&&scope.Objects==AdObjects.Computers&&SelectedTypes==(AdObjects.Users|AdObjects.Computers)&&StateFilter==AccountFilter.Active,"Quick OU remembers path and depth with temporary filters intact");
            choose(office+"/Workstations",true,AdObjects.Computers);
            SelectTypes(AdObjects.Users);
            await read();
            Smoke.Check(SelectedTypes==AdObjects.Users,"F5 keeps temporary object type");
            OnPreferences();
            Smoke.Check(SelectedTypes==AdObjects.Computers,"Saving settings reapplies defaults after temporary selection");
            Search.Text="PC-01";
            choose(office,true,AdObjects.Computers);
            await read();
            Smoke.Check(loaded&&Table.Items.Count==0&&Search.Text=="","IFNS6152 direct has no PCs or previous search");
            choose(office,true,AdObjects.Computers|AdObjects.Users);
            await read();
            Smoke.Check(loaded&&Records.Items.Count==0,"Direct IFNS6152 includes neither nested PCs nor users");
            choose(office,false,AdObjects.Computers);
            probes.Clear();await read();
            Smoke.Check(Table.Items.Count==5&&probes.Count==4&&!probes.Contains("OLD-01")&&rows.Single(x=>x.Disabled).Workstation==false,"Subtree includes disabled computers without automatic probes");
            choose(office,false,AdObjects.Computers|AdObjects.Users);
            await read();
            Smoke.Check(loaded&&names().SequenceEqual(new[]{"OLD-01","OLD-02","PC-01","PC-02","SRV-01","Анна","Архив","Иван"}),
                "IFNS6152 subtree all five PCs and three users, no unrelated units");
            Smoke.Check(records.Count(x=>x.Disabled)==2&&records.Single(x=>x.Name=="SRV-01").TypeLabel=="Сервер"&&CsvSnapshot().Count==9,"Mixed status, server and CSV");
            Smoke.Capture(this,"CheckedOffice");
            AccountState.SelectedIndex=1;await read();
            Smoke.Check(Records.Items.Count==6&&records.All(x=>!x.Disabled),"Enabled-only filter");
            AccountState.SelectedIndex=2;await read();
            Smoke.Check(names().SequenceEqual(new[]{"OLD-01","Архив"}),"Disabled-only filter");
            choose(office+"/Workstations",true,AdObjects.Computers|AdObjects.Users);
            await read();
            Smoke.Check(names().SequenceEqual(new[]{"PC-01","PC-02"})&&StateFilter==AccountFilter.All,"Switch back to direct Workstations drops previous users and disabled filter");
            AccountState.SelectedIndex=2;await read();
            Smoke.Check(loaded&&Records.Items.Count==0,"Disabled-only cannot bypass OneLevel");
            choose(office,false,AdObjects.Groups);await read();
            Smoke.Check(names().SequenceEqual(new[]{"ИТ"})&&!AccountState.IsEnabled,"Only groups after disabled filter");
            choose(office,false,AdObjects.Users);await read();
            Smoke.Check(Records.Items.Count==3&&records.All(x=>x.Type=="user"),"User-only results exclude PCs");
            choose("UFNS61",false,AdObjects.Users|AdObjects.Computers|AdObjects.Groups);await read();
            Smoke.Check(Records.Items.Count==11,"Region includes sibling unit and groups");
        }finally{
            oldProfile.Remember();Desktop.Save("Domain",previous);
        }
    }
}
}
