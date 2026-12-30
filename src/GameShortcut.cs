using System.Globalization;
namespace QiGe;

// Inspect only explicit launch commands. Store, download and account links,
// custom launch options and opaque IDs must remain usable.
internal static class GameShortcut {
    internal const string SteamPrefix="steam://rungameid/";
    static string? Steam(string value,Func<uint,bool> removed){
        if(value.Length>10||value.Any(c=>c<'0'||c>'9')||value.StartsWith("0",StringComparison.Ordinal)||
           !uint.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out uint id)||!removed(id))return null;
        return SteamPrefix+value;
    }
    static string? GamePath(string launcher,string raw){
        string path=raw.Replace('/','\\').TrimEnd('\\');
        if(path.Length<4||path[1]!=':'||path[2]!='\\'||path.IndexOfAny(Path.GetInvalidPathChars())>=0||
           path.Contains('%')||path.Contains('\uFFFD')||path.IndexOfAny(new[]{'*','?'})>=0)return null;
        string? missing=MissingShortcut.MissingFile(path);
        return missing==null?null:launcher+"　"+missing;
    }
    internal static string? Address(string address,Func<uint,bool> removed){
        foreach(string prefix in new[]{SteamPrefix,"steam://run/","steam://launch/"}){
            if(!address.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))continue;
            var id=address.Substring(prefix.Length);
            if(id.EndsWith("/",StringComparison.Ordinal))id=id.Substring(0,id.Length-1);
            return Steam(id,removed);
        }
        const string epic="com.epicgames.launcher://apps/";
        if(!address.StartsWith(epic,StringComparison.OrdinalIgnoreCase))return null;
        int query=address.IndexOf('?');
        if(query<=epic.Length||address.Contains('#'))return null;
        var fields=address.Substring(query+1).Split('&');
        if(fields.Count(f=>Profile.Eq(f,"action=launch"))!=1||
           fields.Any(f=>!Profile.Eq(f,"action=launch")&&!Profile.Eq(f,"silent=true")&&!Profile.Eq(f,"silent=false")))return null;
        return GamePath("Epic Games",Uri.UnescapeDataString(address.Substring(epic.Length,query-epic.Length)));
    }

    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CommandLineToArgvW(string command,out int count);
    [DllImport("kernel32.dll")] static extern nint LocalFree(nint memory);
    static string[] Arguments(string text){
        if(text.Count(c=>c=='"')%2!=0)return Array.Empty<string>();
        var ptr=CommandLineToArgvW("app "+text,out int count);
        if(ptr==0)return Array.Empty<string>();
        try{
            if(count<2||count>4)return Array.Empty<string>();
            var args=new string[count-1];
            for(int i=1;i<count;i++)args[i-1]=Marshal.PtrToStringUni(Marshal.ReadIntPtr(ptr,i*IntPtr.Size))??"";
            return args;
        }finally{LocalFree(ptr);}
    }
    internal static bool Launcher(string exe)=>Profile.Eq(exe,"steam.exe")||Profile.Eq(exe,"GalaxyClient.exe")||
        Profile.Eq(exe,"EpicGamesLauncher.exe")||Profile.Eq(exe,"explorer.exe");
    internal static string? Command(string exe,string text,Func<uint,bool> removed){
        var args=Arguments(text);
        if(Profile.Eq(exe,"steam.exe")&&args.Length==2&&Profile.Eq(args[0],"-applaunch"))
            return Steam(args[1],removed);
        if(Profile.Eq(exe,"GalaxyClient.exe")&&args.Length==3&&Profile.Eq(args[0],"/command=runGame")&&
           args[1].StartsWith("/gameId=",StringComparison.OrdinalIgnoreCase)&&args[1].Length>8&&
           args[1].Substring(8).All(c=>c>='0'&&c<='9')&&args[2].StartsWith("/path=",StringComparison.OrdinalIgnoreCase))
            return GamePath("GOG Galaxy",args[2].Substring(6));
        if(args.Length!=1&&(args.Length!=2||args[0]!="--"))return null;
        var address=args[args.Length-1];
        if(Profile.Eq(exe,"explorer.exe")){
            const string apps=@"shell:AppsFolder\";
            if(address.StartsWith(apps,StringComparison.OrdinalIgnoreCase))
                return MissingShortcut.MissingPackage(@"::{4234D49B-0245-4DF3-B780-3893943456E1}\"+address.Substring(apps.Length));
        }else if(!(Profile.Eq(exe,"steam.exe")&&address.StartsWith("steam://",StringComparison.OrdinalIgnoreCase))&&
                 !(Profile.Eq(exe,"EpicGamesLauncher.exe")&&address.StartsWith("com.epicgames.launcher://",StringComparison.OrdinalIgnoreCase)))return null;
        return Address(address,removed);
    }
}
