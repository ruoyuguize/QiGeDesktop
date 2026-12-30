using Microsoft.Win32;
using System.Globalization;
namespace QiGe;

// A missing ACF alone can mean a disconnected library. Require Steam's explicit
// per-user uninstall state AND a complete, accessible local library inventory.
internal sealed class SteamInstall {
    // One instance per scan. Never share this inventory with the final recheck.
    Libraries? inventory;
    const string Steam=@"HKEY_CURRENT_USER\Software\Valve\Steam";
    internal bool Removed(uint appId){
        if(appId==0)return false;
        string id=appId.ToString(CultureInfo.InvariantCulture);
        try{
            using var app=Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\Apps\"+id);
            if(app==null||!Idle(app.GetValue("Installed"),app.GetValue("Running"),app.GetValue("Updating")))return false;
            if(inventory!=null)return inventory.Absent(id);
            var root=Registry.GetValue(Steam,"SteamPath",null)??
                Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam","InstallPath",null);
            return root is string path&&Absent(path,id);
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Security.SecurityException){return false;}
    }

    internal static bool Idle(object? installed,object? running,object? updating)=>
        installed is 0&&running is null or 0&&updating is null or 0;

    const FileAttributes Unsafe=FileAttributes.Offline|FileAttributes.ReparsePoint;
    static string AppsFolder(string path){
        path=path.Replace('/','\\');
        if(path.Length>3)path=path.TrimEnd('\\');
        if(path.Length<3||path[1]!=':'||path[2]!='\\'||path.IndexOf(':',2)>=0||
           !string.Equals(Path.GetFullPath(path),path,StringComparison.OrdinalIgnoreCase))throw new FormatException();
        var drive=new DriveInfo(path.Substring(0,3));
        if(drive.DriveType!=DriveType.Fixed||!drive.IsReady)throw new FormatException();
        string dir=drive.Name;
        foreach(string name in Path.Combine(path.Substring(3),"steamapps").Split('\\')){
            dir=Path.Combine(dir,name);
            if((File.GetAttributes(dir)&(Unsafe|FileAttributes.Directory))!=FileAttributes.Directory)throw new FormatException();
        }
        return dir;
    }

    static bool Empty(string apps,string id){
        // Enumeration distinguishes an empty result from an inaccessible path.
        if(Directory.EnumerateFileSystemEntries(apps,"appmanifest_"+id+".acf*").Any())return false;
        foreach(string name in new[]{"downloading","temp"}){
            if(!Directory.EnumerateFileSystemEntries(apps,name).Any())continue;
            string folder=Path.Combine(apps,name);
            if((File.GetAttributes(folder)&Unsafe)!=0||Directory.EnumerateFileSystemEntries(folder,id).Any())return false;
        }
        return true;
    }

    internal bool Absent(string root,string id){
        try{
            string apps=AppsFolder(root);
            var file=new FileInfo(Path.Combine(apps,"libraryfolders.vdf"));
            if((file.Attributes&Unsafe)!=0||file.Length is <=0 or >4194304)return false;
            var vdf=new Libraries(File.ReadAllText(file.FullName,new UTF8Encoding(false,true)));
            if(!vdf.Parse(apps))return false;
            inventory=vdf;
            return vdf.Absent(id);
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Security.SecurityException or
            FormatException or ArgumentException or NotSupportedException){return false;}
    }

    // Only accept the modern KeyValues schema. Unknown structures, truncated
    // writes and ambiguous strings must never turn into a deletion suggestion.
    sealed class Libraries {
        readonly string text;
        int at;
        internal Libraries(string text){this.text=text;}
        bool Take(char c){
            while(at<text.Length&&char.IsWhiteSpace(text[at]))at++;
            if(at==text.Length||text[at]!=c)return false;
            at++;
            return true;
        }
        string Read(){
            if(!Take('"'))throw new FormatException();
            var value=new StringBuilder();
            while(at<text.Length){
                char c=text[at++];
                if(c=='"')return value.ToString();
                if(c=='\\'){
                    if(at==text.Length||text[at] is not ('\\' or '"'))throw new FormatException();
                    c=text[at++];
                }
                if(char.IsControl(c))throw new FormatException();
                value.Append(c);
            }
            throw new FormatException();
        }
        static bool Number(string value)=>value.Length!=0&&value.All(c=>c>='0'&&c<='9');
        readonly HashSet<string> folders=new(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> installed=new(StringComparer.Ordinal);
        internal bool Absent(string id)=>!installed.Contains(id)&&folders.All(f=>Empty(f,id));
        internal bool Parse(string main){
            if(Read()!="libraryfolders"||!Take('{'))return false;
            while(!Take('}')){
                if(Read()!=folders.Count.ToString(CultureInfo.InvariantCulture)||!Take('{'))return false;
                string? path=null;
                bool hasApps=false;
                while(!Take('}')){
                    string field=Read();
                    if(field=="apps"){
                        if(hasApps||!Take('{'))return false;
                        hasApps=true;
                        while(!Take('}')){
                            string key=Read();
                            if(!Number(key)||!Number(Read()))return false;
                            installed.Add(key.TrimStart('0'));
                        }
                    }else{
                        string value=Read();
                        if(field=="path"){
                            if(path!=null)return false;
                            path=value;
                        }
                    }
                }
                if(!hasApps||path==null||!folders.Add(AppsFolder(path)))return false;
            }
            return string.IsNullOrWhiteSpace(text.Substring(at))&&folders.Contains(main);
        }
    }
}
