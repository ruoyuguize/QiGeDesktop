namespace QiGe;

internal static class DesktopOrder {
    internal const string Computer="::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
    internal static string Normalize(string? mode)=>mode is "name" or "size" or "modified"?mode:"system";
    [DllImport("shlwapi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int StrCmpLogicalW(string a,string b);
    static readonly IComparer<string> Names=Comparer<string>.Create(StrCmpLogicalW);

    // Explorer merges the user's and the public desktop. Comparing their PIDLs
    // directly can sort by parent instead of the requested column. Use the
    // Shell display name and the actual desktop file, never the target of a link.
    internal static DesktopGlyph[] Sort(DesktopGlyph[] items,string mode,bool descending){
        if(mode=="system"||items.Length<2)return items;
        var groups=items.Select(icon=>(icon,key:Key(icon.Path,mode))).OrderBy(p=>p.key.kind);
        var ordered=mode=="name"
            ?(descending?groups.ThenByDescending(p=>p.icon.Name,Names):groups.ThenBy(p=>p.icon.Name,Names))
            :(descending?groups.ThenByDescending(p=>p.key.value):groups.ThenBy(p=>p.key.value))
                .ThenBy(p=>p.icon.Name,Names);
        return ordered.ThenBy(p=>p.icon.Path,StringComparer.OrdinalIgnoreCase).Select(p=>p.icon).ToArray();
    }

    // Read metadata just once per item, on the snapshot thread. The system
    // identifier survives renaming "This PC" or changing the display language.
    static (int kind,long value) Key(string path,string mode){
        if(Profile.Eq(path,Computer))return (0,0);
        if(path.StartsWith("::",StringComparison.Ordinal))return (1,0);
        try{
            var info=new FileInfo(path);
            var attributes=info.Attributes;
            if(attributes==(FileAttributes)(-1))return (4,0);
            bool folder=(attributes&FileAttributes.Directory)!=0;
            return (folder?2:3,mode=="modified"?info.LastWriteTimeUtc.Ticks:
                mode=="size"&&!folder?info.Length:0);
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
        return (4,0);
    }
}
