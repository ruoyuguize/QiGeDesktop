using System.Runtime.InteropServices.ComTypes;
namespace QiGe;

// Only a positive "not found" for a local target is evidence. Leave shell
// objects, protocol handlers, unavailable volumes and access errors to Windows.
internal sealed record MissingShortcut(string PathName,string Target,RecycleBin.Stamp Identity) {
    [DllImport("msi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern uint MsiGetShortcutTargetW(string link,StringBuilder product,StringBuilder feature,StringBuilder component);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int ParseApplicationUserModelId(string id,ref uint n,StringBuilder family,ref uint m,StringBuilder relative);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetPackagesByPackageFamily(string family,ref uint count,nint packages,ref uint size,nint names);

    static bool Local(string path){
        if(path.Length<4||path[1]!=':'||path[2]!='\\'||path.IndexOf(':',2)>=0||
           !Profile.Eq(Path.GetFullPath(path),path))return false;
        var disk=new DriveInfo(path.Substring(0,3));
        return disk.DriveType==DriveType.Fixed&&disk.IsReady;
    }
    static bool Ordinary(FileAttributes attrs)=>
        (attrs&(FileAttributes.ReparsePoint|FileAttributes.Offline))==0;
    internal static string? MissingFile(string raw){
        string path=Environment.ExpandEnvironmentVariables(raw.Trim().Trim('"'));
        if(path.Contains('%')||!Local(path))return null;
        try{File.GetAttributes(path);return null;}
        catch(FileNotFoundException){}
        catch(DirectoryNotFoundException){}
        // Walk up through the missing tail. A disconnected mount or cloud
        // placeholder must not be interpreted as an uninstalled application.
        for(var parent=Path.GetDirectoryName(path);parent!=null;parent=Path.GetDirectoryName(parent)){
            try{if(!Ordinary(File.GetAttributes(parent)))return null;}
            catch(DirectoryNotFoundException){}
            catch(FileNotFoundException){}
        }
        return path;
    }
    internal static string? MissingPackage(string? parsing){
        const string apps=@"::{4234D49B-0245-4DF3-B780-3893943456E1}\";
        if(parsing==null||!parsing.StartsWith(apps,StringComparison.OrdinalIgnoreCase))return null;
        string id=parsing.Substring(apps.Length);
        uint n=256,m=256,count=0,size=0;
        var family=new StringBuilder((int)n);var relative=new StringBuilder((int)m);
        if(ParseApplicationUserModelId(id,ref n,family,ref m,relative)!=0)return null;
        return GetPackagesByPackageFamily(family.ToString(),ref count,0,ref size,0)==0&&count==0?id:null;
    }
    static string? ShellTarget(string path){
        var link=ShortcutIcons.NewLink();
        try{
            ((IPersistFile)link).Load(path,0);
            var target=new StringBuilder(32768);
            int hr=link.GetPath(target,target.Capacity,0,4); // SLGP_RAWPATH, never Resolve or Save
            if(hr<0)return null;
            if(hr==0&&target.Length!=0){
                string? missing=MissingFile(target.ToString());
                if(missing==null)return null;
                // An advertised MSI shortcut may install its target on first use.
                uint status=MsiGetShortcutTargetW(path,new StringBuilder(39),new StringBuilder(39),new StringBuilder(39));
                return status==0?null:missing;
            }
            link.GetIDList(out var pidl);
            if(pidl==0)return null;
            try{return MissingPackage(DesktopSnapshot.ParsingName(pidl));}
            finally{Marshal.FreeCoTaskMem(pidl);}
        }finally{Marshal.ReleaseComObject(link);}
    }
    static string? FileUrl(string path){
        if(new FileInfo(path).Length>65536)return null;
        bool section=false;
        foreach(var raw in File.ReadLines(path,new UTF8Encoding(false,true))){
            var line=raw.Trim();
            if(line.StartsWith("["))section=Profile.Eq(line,"[InternetShortcut]");
            if(!section||!line.StartsWith("URL=",StringComparison.OrdinalIgnoreCase))continue;
            if(Uri.TryCreate(line.Substring(4),UriKind.Absolute,out var uri)&&uri.IsFile&&!uri.IsUnc&&
                uri.Host==""&&uri.Query==""&&uri.Fragment==""&&!uri.LocalPath.Contains('\uFFFD'))return MissingFile(uri.LocalPath);
            return null;
        }
        return null;
    }
    internal static MissingShortcut? Inspect(string path){
        bool shell=path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase);
        if(!shell&&!path.EndsWith(".url",StringComparison.OrdinalIgnoreCase))return null;
        try{
            if(!Local(path))return null;
            var attrs=File.GetAttributes(path);
            if(!Ordinary(attrs)||(attrs&FileAttributes.Directory)!=0)return null;
            var stamp=RecycleBin.Identify(path);
            var missing=shell?ShellTarget(path):FileUrl(path);
            return missing!=null&&stamp==RecycleBin.Identify(path)?new(path,missing,stamp):null;
        }catch(Exception e) when(e is IOException or COMException or UnauthorizedAccessException or
            ArgumentException or NotSupportedException or System.Security.SecurityException or
            InvalidCastException or EntryPointNotFoundException or DllNotFoundException){return null;}
    }
}
