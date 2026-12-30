using System.Runtime.InteropServices.ComTypes;
namespace QiGe;

// Only a missing local target or confirmed uninstall can trigger a prompt.
// Leave unknown protocols, unavailable volumes and access errors to Windows.
internal sealed record MissingShortcut(string PathName,string Target,RecycleBin.Stamp Identity) {
    internal bool Steam=>Target.StartsWith(GameShortcut.SteamPrefix,StringComparison.Ordinal);
    internal string Description=>Steam?"Steam 游戏（AppID "+Target.Substring(GameShortcut.SteamPrefix.Length)+"，本机未安装）":Target;

    [DllImport("msi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern uint MsiGetShortcutTargetW(string link,StringBuilder product,StringBuilder feature,StringBuilder component);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int ParseApplicationUserModelId(string id,ref uint n,StringBuilder family,ref uint m,StringBuilder relative);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetPackagesByPackageFamily(string family,ref uint count,nint packages,ref uint size,nint names);

    internal static bool Local(string path){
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
    static string? ShellTarget(string path,Func<uint,bool> removed){
        var link=ShortcutIcons.NewLink();
        try{
            ((IPersistFile)link).Load(path,0);
            var target=new StringBuilder(32768);
            int hr=link.GetPath(target,target.Capacity,0,4); // SLGP_RAWPATH, never Resolve or Save
            if(hr<0)return null;
            if(hr==0&&target.Length!=0){
                string raw=target.ToString();
                string? missing=MissingFile(raw);
                if(missing==null){
                    string exe=Path.GetFileName(raw);
                    if(!GameShortcut.Launcher(exe)||!Local(Environment.ExpandEnvironmentVariables(raw)))return null;
                    var args=new StringBuilder(32768);
                    if(link.GetArguments(args,args.Capacity)!=0||args.Length==0||args.Length>=args.Capacity-1)return null;
                    missing=GameShortcut.Command(exe,args.ToString(),removed);
                    if(missing==null)return null;
                }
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
    static string? FileUrl(string path,Func<uint,bool> removed){
        if(new FileInfo(path).Length>65536)return null;
        bool section=false;
        string? address=null;
        // An ANSI IconFile line may contain non-UTF-8 bytes. Reject replacement
        // characters in the actual address, not in unrelated icon metadata.
        foreach(var raw in File.ReadLines(path,Encoding.UTF8)){
            var line=raw.Trim();
            if(line.StartsWith("["))section=Profile.Eq(line,"[InternetShortcut]");
            if(!section||!line.StartsWith("URL=",StringComparison.OrdinalIgnoreCase))continue;
            if(address!=null)return null;
            address=line.Substring(4);
        }
        if(address==null||address.Contains('\uFFFD')||address.IndexOf('\0')>=0||!Uri.TryCreate(address,UriKind.Absolute,out var uri))return null;
        if(uri.IsFile&&!uri.IsUnc&&uri.Host==""&&uri.Query==""&&uri.Fragment==""&&!uri.LocalPath.Contains('\uFFFD'))
            return MissingFile(uri.LocalPath);
        return GameShortcut.Address(address,removed);
    }
    internal static MissingShortcut? Inspect(string path)=>Inspect(path,new SteamInstall().Removed);
    internal static MissingShortcut? Inspect(string path,Func<uint,bool> removed){
        bool shell=path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase);
        if(!shell&&!path.EndsWith(".url",StringComparison.OrdinalIgnoreCase))return null;
        try{
            if(!Local(path))return null;
            var attrs=File.GetAttributes(path);
            if(!Ordinary(attrs)||(attrs&FileAttributes.Directory)!=0)return null;
            var stamp=RecycleBin.Identify(path);
            var missing=shell?ShellTarget(path,removed):FileUrl(path,removed);
            return missing!=null&&stamp==RecycleBin.Identify(path)?new(path,missing,stamp):null;
        }catch(Exception e) when(e is IOException or COMException or UnauthorizedAccessException or
            ArgumentException or FormatException or NotSupportedException or System.Security.SecurityException or
            InvalidCastException or EntryPointNotFoundException or DllNotFoundException){return null;}
    }
}
