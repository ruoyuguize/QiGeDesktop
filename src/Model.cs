using System.Text.Json;
namespace QiGe;

internal sealed partial class Tile {
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Title {get;set;}="新格子";
    public string Screen {get;set;}="";
    // Optional baseline for projecting this user's saved offsets after taskbar changes.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int ReferenceWorkWidth {get;set;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int ReferenceWorkHeight {get;set;}
    public int X {get;set;}=50;
    public int Y {get;set;}=50;
    public int Width {get;set;}=340;
    public int Height {get;set;}=248;
    public bool Folded {get;set;}
    public bool Locked {get;set;}
    public bool? Auto {get;set;}
    public bool? Frosted {get;set;}
    public string Folder {get;set;}="";
    public string Rules {get;set;}="";
    public int Tone {get;set;}
    public string? ColorHex {get;set;}
    public int? Opacity {get;set;}
    public int? Radius {get;set;}
    public int? TitleSize {get;set;}
    public int? EdgeOpacity {get;set;}
    public bool Inbox {get;set;}
    public int Sort {get;set;}
    public List<string> Paths {get;set;}=new();
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public TileTabs? Tabs {get;set;}
    // Mapped folders never own references. Only remember the displayed file names.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string[]? MappedOrder {get;set;}
    public bool Mapped=>Folder.Length>0;
    public bool Accepts(string path) {
        if(Mapped||path.StartsWith("::"))return false;
        bool dir=Directory.Exists(path);
        foreach(var raw in Rules.Split(new[]{',','，',';','；',' '},StringSplitOptions.RemoveEmptyEntries).Select(s=>s.Trim()).Where(s=>s.Length>0)){
            if(raw=="文件夹"&&dir)return true;
            if(!dir&&Platform.Matches(raw[0]=='.'?"*"+raw:raw,Path.GetFileName(path)))return true;
        }
        return false;
    }
}

internal sealed class Profile {
    public List<Tile> Tiles {get;set;}=new();
    public bool AutoFold {get;set;}=true;
    public bool Frosted {get;set;}
    public bool FrostedOf(Tile tile)=>tile.Frosted??Frosted;
    public bool ArrowsOff {get;set;}=true;
    public bool RestoreChineseFocus {get;set;}=true;
    public bool AutoSort {get;set;}=true;
    public bool SnapTiles {get;set;}=true;
    public int OpenMs {get;set;}=60;
    public int CloseMs {get;set;}=800;
    public int Opacity {get;set;}=90;
    public string? ColorHex {get;set;}
    public int Radius {get;set;}=12;
    public int TitleSize {get;set;}=15;
    public int EdgeOpacity {get;set;}=100;
    public bool FadeOnOpen {get;set;}=true;
    public bool WindowsSorted {get;set;}
    public string DesktopSort {get;set;}="system";
    public bool DesktopSortDescending {get;set;}
    internal bool SortsDesktop=>DesktopSort!="system";
    public bool SortNewDesktop {get;set;}
    public bool LegacyChecked {get;set;}
    public bool FollowDesktopSize {get;set;}=true;
    public int IconSize {get;set;}=34;
    public string HotKey {get;set;}="G";
    public List<string> Excluded {get;set;}=new();
    public string ColorOf(Tile t)=>t.ColorHex??ColorHex??Tones[t.Tone];
    public int OpacityOf(Tile t)=>t.Opacity??Opacity;
    public int RadiusOf(Tile t)=>t.Radius??Radius;
    public int TitleSizeOf(Tile t)=>t.TitleSize??TitleSize;
    public int EdgeOpacityOf(Tile t)=>t.EdgeOpacity??EdgeOpacity;
    public void Style(Tile? target,string? color=null,int? opacity=null,int? radius=null,bool reset=false,bool? frosted=null,
        int? titleSize=null,int? edgeOpacity=null){
        if(target==null){
            if(color!=null||reset)ColorHex=reset?null:color;
            if(opacity.HasValue||reset)Opacity=reset?90:opacity!.Value;
            if(frosted.HasValue||reset)Frosted=!reset&&frosted!.Value;
            if(radius.HasValue||reset)Radius=reset?12:radius!.Value;
            if(titleSize.HasValue||reset)TitleSize=reset?15:titleSize!.Value;
            if(edgeOpacity.HasValue||reset)EdgeOpacity=reset?100:edgeOpacity!.Value;
        }
        foreach(var t in Tiles.Where(t=>target==null||target==t)){
            if(color!=null||reset)t.ColorHex=target==null||reset?null:color;
            if(opacity.HasValue||reset)t.Opacity=target==null||reset?null:opacity;
            if(frosted.HasValue||reset)t.Frosted=target==null||reset?null:frosted;
            if(radius.HasValue||reset)t.Radius=target==null||reset?null:radius;
            if(titleSize.HasValue||reset)t.TitleSize=target==null||reset?null:titleSize;
            if(edgeOpacity.HasValue||reset)t.EdgeOpacity=target==null||reset?null:edgeOpacity;
        }
    }
    public static Profile New() => new() {Tiles=new(){
        new(){Title="常用工具",X=28,Y=38,Rules="*.lnk,*.url,*.exe,*.appref-ms"},
        new(){Title="项目资料",X=28,Y=310,Tone=1,Rules="文件夹,*.pdf,*.doc*,*.xls*,*.ppt*,*.txt,*.md"}
    }};
    public Tile NewGroup(string title,string dir=""){
        var n=Tiles.Count;
        if(n>=200)throw new InvalidOperationException("格子数量已达上限。");
        var item=new Tile {Title=title,Folder=dir,X=28+(n/2%4)*360+(n/8)*32,Y=38+(n%2)*272+(n/8)*28,Tone=n%4};
        Tiles.Add(item);return item;
    }
    public bool Assign(Tile target,string path) {
        if(target.Mapped||!Tiles.Contains(target))return false;
        Forget(path);
        Excluded.RemoveAll(p=>Eq(p,path));
        target.AppendPath(path,target.ActiveTab);return true;
    }
    // A shell shortcut rewrite may rename the old file to <name>.lnk~RFxxxxxx.TMP
    // and then delete that backup. The reference belongs to the stable name.
    internal static string? ReplacementSource(string path){
        int at=path.Length-13;
        if(at<=0||!path.EndsWith(".TMP",StringComparison.OrdinalIgnoreCase)||
            !path.Substring(at,3).Equals("~RF",StringComparison.OrdinalIgnoreCase))return null;
        for(int i=at+3;i<at+9;i++)if(!Uri.IsHexDigit(path[i]))return null;
        string source=path.Substring(0,at);
        return Files.Shortcut(source)?source:null;
    }
    public bool RenameReference(string previous,string current) {
        if(ReplacementSource(current) is string original&&Eq(previous,original))return false;
        var target=Tiles.FirstOrDefault(t=>!t.Mapped&&t.Paths.Any(p=>Eq(p,previous)));
        if(target==null)return false;
        if(!Eq(previous,current))Forget(current);
        target.Paths[target.Paths.FindIndex(p=>Eq(p,previous))]=current;
        Excluded.RemoveAll(p=>Eq(p,current));
        return true;
    }
    internal bool RepairShortcutReferences(){
        var used=Tiles.SelectMany(t=>t.Paths).Concat(Excluded).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool changed=false;
        foreach(var tile in Tiles.Where(t=>!t.Mapped)){
            for(int i=0;i<tile.Paths.Count;i++){
                string path=tile.Paths[i];
                if(ReplacementSource(path) is not string source||used.Contains(source)||
                    File.Exists(path)||Directory.Exists(path)||!File.Exists(source))continue;
                tile.Paths[i]=source;used.Add(source);changed=true;
            }
        }
        return changed;
    }
    public bool Forget(string path){
        bool changed=false;
        foreach(var g in Tiles)changed|=g.Unlink(path);
        return changed;
    }
    public void RemoveRef(Tile tile,string path) {
        tile.Unlink(path);
        if(!Excluded.Contains(path,StringComparer.OrdinalIgnoreCase))Excluded.Add(path);
    }
    public int Classify(IEnumerable<string> paths,bool reset=false,bool force=false){
        var known=new HashSet<string>(Tiles.SelectMany(t=>t.Paths),StringComparer.OrdinalIgnoreCase);
        if(!reset && !force)known.UnionWith(Excluded);
        var count=0;
        foreach(var p in paths){
            if(!known.Add(p)) continue;
            Tile? t=null;
            if(AutoSort||reset)t=Tiles.FirstOrDefault(g=>g.Accepts(p));
            if(t==null){
                t=Tiles.FirstOrDefault(g=>!g.Mapped&&g.Inbox)??Tiles.FirstOrDefault(g=>!g.Mapped&&g.Title=="待整理")??NewGroup("待整理");
                t.Inbox=true;
            }
            // Automatic rules have a stable destination even while browsing another tab.
            t.AppendPath(p,0);count++;
        }
        if(reset||force)Excluded.Clear();
        return count;
    }
    public void Normalize(){
        DesktopSort=DesktopOrder.Normalize(DesktopSort);
        if(!SortsDesktop)DesktopSortDescending=false;else WindowsSorted=false;
        if(Tiles==null||Excluded==null||Tiles.Count>200||Tiles.Any(t=>t==null||string.IsNullOrWhiteSpace(t.Title)||t.Folder==null||t.Rules==null||t.Paths==null||!Guid.TryParseExact(t.Id,"N",out _))||Tiles.Select(t=>t.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=Tiles.Count)
            throw new InvalidDataException("布局文件内容不完整");
        OpenMs=Platform.Clamp(OpenMs,0,3000);CloseMs=Platform.Clamp(CloseMs,150,10000);
        static string? Hex(string? value)=>value is {Length:7}&&value[0]=='#'&&value.Skip(1).All(Uri.IsHexDigit)?value.ToUpperInvariant():null;
        IconSize=Platform.Clamp(IconSize,16,256);Opacity=Platform.Clamp(Opacity,0,100);
        ColorHex=Hex(ColorHex);Radius=Platform.Clamp(Radius,0,32);
        TitleSize=Platform.Clamp(TitleSize,12,20);EdgeOpacity=Platform.Clamp(EdgeOpacity,0,100);
        if(HotKey==null||HotKey.Length!=1||HotKey[0] is <'A' or >'Z')HotKey="G";
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var t in Tiles){
            t.Id=t.Id.ToLowerInvariant();t.ColorHex=Hex(t.ColorHex);
            t.Screen??="";
            // An invalid imported offset must never become Win32 geometry or
            // make all future multi-monitor snapshots fail validation.
            t.X=Platform.Clamp(t.X,-131072,131072);
            t.Y=Platform.Clamp(t.Y,-131072,131072);
            if(t.ReferenceWorkWidth is <0 or >131072)t.ReferenceWorkWidth=0;
            if(t.ReferenceWorkHeight is <0 or >131072)t.ReferenceWorkHeight=0;
            if(t.Opacity is int opacity)t.Opacity=Platform.Clamp(opacity,0,100);
            if(t.Radius is int r)t.Radius=Platform.Clamp(r,0,32);
            if(t.TitleSize is int size)t.TitleSize=Platform.Clamp(size,12,20);
            if(t.EdgeOpacity is int edge)t.EdgeOpacity=Platform.Clamp(edge,0,100);
            t.Width=Platform.Clamp(t.Width,206,3000); t.Height=Platform.Clamp(t.Height,130,2200);
            t.Tone=Platform.Clamp(t.Tone,0,3);t.Sort=Platform.Clamp(t.Sort,0,3);
            t.NormalizePaths(seen);
            t.MappedOrder=t.Mapped?t.MappedOrder?.Where(s=>!string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(500).ToArray():null;
        }
    }
    internal static bool Eq(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
}

internal static class Store {
    // A packaged launcher and Explorer can have different virtualized LocalAppData.
    // Use the same per-user directory for both launch paths.
    internal static readonly string LegacyDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QiGeDesktop");
    internal static string Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".QiGeDesktop");
    internal static string Config=>Path.Combine(Dir,"layout.json");
    internal static string Last=>Path.Combine(Dir,"before-sort.json");
    internal static string Recovery=>Path.Combine(Dir,"restore-icons.pending");
    internal static string DesktopReturn=>Path.Combine(Dir,"desktop-return.json");
    internal static readonly JsonSerializerOptions Json=new(){WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
    public static Profile Read(string path){
        using var json=JsonDocument.Parse(File.ReadAllText(path));
        if(json.RootElement.ValueKind!=JsonValueKind.Object||
           !json.RootElement.TryGetProperty(nameof(Profile.Tiles),out var tiles)||tiles.ValueKind!=JsonValueKind.Array)
            throw new InvalidDataException("缺少格子列表，无法载入布局。");
        var p=json.Deserialize<Profile>(Json)??throw new InvalidDataException();
        if(p.OpenMs==300&&!json.RootElement.TryGetProperty(nameof(Profile.SnapTiles),out _))p.OpenMs=60;
        p.Normalize();return p;
    }
    internal static void Migrate(){
        if(File.Exists(Config)||File.Exists(Config+".bak"))return;
        var source=Path.Combine(LegacyDir,"layout.json");
        if(!File.Exists(source)&&!File.Exists(source+".bak"))return;
        Profile old;
        try{old=Read(source);}catch when(File.Exists(source+".bak")){old=Read(source+".bak");}
        Save(old);
        var undo=Path.Combine(LegacyDir,"before-sort.json");
        if(File.Exists(undo)&&!File.Exists(Last))try{File.Copy(undo,Last);}catch(IOException e){Log(e);}
    }
    public static void Save(Profile p,string? file=null){
        var path=file??Config;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllText(temp,JsonSerializer.Serialize(p,Json));
            if(File.Exists(path))File.Replace(temp,path,path+".bak",true);
            else File.Move(temp,path);
        } finally {if(File.Exists(temp))File.Delete(temp);}
    }
    internal static void WriteText(string path,string data){
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(temp,data,new UTF8Encoding(false));
            if(File.Exists(path))File.Replace(temp,path,null,true);
            else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static Profile Load(){
        var path=Config;
        var backup=path+".bak";
        if(File.Exists(path)){
            try{return Read(path);}
            // A sharing violation or disconnection is not evidence of corrupt
            // data. Never replace a locked (possibly newer) profile with .bak.
            catch(Exception e)when(e is JsonException or InvalidDataException){
                // Keep the exact timestamp format recognized by the uninstaller.
                var stamp=DateTime.Now;
                string copy;
                do{
                    copy=path+".damaged-"+stamp.ToString("yyyyMMdd-HHmmssfff",System.Globalization.CultureInfo.InvariantCulture);
                    stamp=stamp.AddMilliseconds(1);
                }while(File.Exists(copy));
                File.Copy(path,copy);
                if(!File.Exists(backup))
                    throw new InvalidDataException("布局读取失败，请保留损坏文件并从备份恢复。",e);
            }
        }else if(!File.Exists(backup))return Profile.New();
        // Repair the primary atomically without rotating bad data into .bak
        // when the next edit, auto-fold or normal shutdown saves the profile.
        var recovered=Read(backup);
        WriteText(path,JsonSerializer.Serialize(recovered,Json));
        return recovered;
    }
    public static void Log(Exception ex){
        try{Directory.CreateDirectory(Dir);File.AppendAllText(Path.Combine(Dir,"error.log"),DateTime.Now+" "+ex+"\n");}catch{}
    }
}

internal static class Files {
    public static readonly System.Collections.Concurrent.ConcurrentDictionary<string,string> ShellNames=new(StringComparer.OrdinalIgnoreCase);
    internal static string[] Roots()=>new[]{Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)}
        .Where(s=>Directory.Exists(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    internal static string[] Visible(string dir){
        return Platform.Entries(new DirectoryInfo(dir),false).Select(e=>e.FullName).Where(s=>!Profile.Eq(Path.GetFileName(s),"desktop.ini")).ToArray();
    }
    // Desktop virtual objects are kept alongside filesystem entries, never moved.
    internal static string[] Desktop(bool requireShell){
        var roots=Roots();
        if(roots.Length==0)throw new IOException("未找到可读取的桌面目录。");
        var paths=roots.SelectMany(Visible).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(requireShell)foreach(var item in DesktopSnapshot.Read()){
            if(item.Path.StartsWith("::"))ShellNames[item.Path]=item.Name;
            paths.Add(item.Path);
        }
        return paths.OrderBy(Title,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    internal static bool Shortcut(string p)=>Path.GetExtension(p).ToLowerInvariant() is ".lnk" or ".url" or ".appref-ms";
    internal static string Title(string p){
        if(ShellNames.TryGetValue(p,out var s))return s;
        if(p.StartsWith("::"))return "系统项目";
        return Shortcut(p)?Path.GetFileNameWithoutExtension(p):Path.GetFileName(p.TrimEnd('\\','/'));
    }
    internal static IEnumerable<string> Sorted(IEnumerable<string> list,int sort)=> sort switch{
        1=>list.OrderBy(Title,StringComparer.CurrentCultureIgnoreCase),
        2=>list.OrderBy(x=>Path.GetExtension(x)).ThenBy(Title),
        3=>list.OrderByDescending(p=>p.StartsWith("::")?DateTime.MinValue:File.GetLastWriteTimeUtc(p)),_=>list
    };
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct FileInfoW {
        public nint icon;public int index; public uint attr;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string display;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]public string typeName;
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern nint SHGetFileInfo(string path,uint attrs,out FileInfoW info,uint size,uint flags);
    [DllImport("shell32.dll",EntryPoint="SHGetFileInfoW",ExactSpelling=true)]static extern nint FileInfoFromPidl(nint pidl,uint attrs,out FileInfoW info,uint size,uint flags);
    [DllImport("shell32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]static extern int SHParseDisplayName(string name,nint context,out nint pidl,uint attrs,nint result);
    const uint ShIcon=0x100,ShListIndex=0x4000,ShPidl=8,ShLinkOverlay=0x8000,ShOverlayIndex=0x40;
    static nint SystemIcon(string path,out FileInfoW info,uint flags=ShListIndex){
        uint size=(uint)Marshal.SizeOf<FileInfoW>();
        if(!path.StartsWith("::"))return SHGetFileInfo(path,0,out info,size,flags);
        info=default;
        if(SHParseDisplayName(path,0,out var pidl,0,0)<0||pidl==0)return 0;
        try{return FileInfoFromPidl(pidl,0,out info,size,flags|ShPidl);}
        finally{Marshal.FreeCoTaskMem(pidl);}
    }
    [DllImport("shell32.dll",ExactSpelling=true)]static extern int SHGetImageList(int size,ref Guid iid,out nint images);
    [DllImport("comctl32.dll")]static extern nint ImageList_GetIcon(nint images,int index,uint flags);
    [DllImport("comctl32.dll")]static extern bool ImageList_GetIconSize(nint images,out int width,out int height);
    // Keep in-flight work, not every decoded native bitmap the user has ever seen.
    sealed class IconEntry {
        internal readonly int Pixels;
        internal readonly bool Overlay;
        internal IconEntry(int pixels,bool overlay){Pixels=pixels;Overlay=overlay;}
        internal Task<ImageSource?>? Pending;
        internal Picture? Source;
        internal bool Invalid;
    }
    sealed class Picture {
        internal (nint List,int Index,int Pixels) Key;
        internal Lazy<BitmapSource?>? Decode;
        internal WeakReference<ImageSource>? Bitmap;
    }
    static readonly Dictionary<string,Dictionary<(int Pixels,bool Overlay),IconEntry>> Icons=new(StringComparer.OrdinalIgnoreCase);
    static int variants;
    static readonly Dictionary<(nint List,int Index,int Pixels),Picture> Pictures=new();
    static readonly SemaphoreSlim Slots=new(3);
    internal static void ReleaseIcon(Image image){
        // A queued shell result must not repopulate an off-screen image.
        image.Tag=null;
        image.Source=null;
    }
    internal static void FillIcon(Image image,string path,UIElement fallback)=>FillIcon(image,path,fallback,48);
    internal static void FillIcon(Image image,string path,UIElement? fallback,int pixels,bool linkOverlay=false){
        var task=IconAsync(path,pixels,linkOverlay);
        image.Tag=null;
        if(task.Status!=TaskStatus.RanToCompletion){
            // A slow shell extension must not pin an entire discarded tile through its visual tree.
            image.Tag=task;
            FillLater(task,new(image),fallback==null?null:new WeakReference<UIElement>(fallback));return;
        }
        if(task.Result is {} bitmap){image.Source=bitmap;if(fallback!=null)fallback.Visibility=Visibility.Hidden;}
    }
    static async void FillLater(Task<ImageSource?> task,WeakReference<Image> target,WeakReference<UIElement>? placeholder){
        var bitmap=await task;
        if(target.TryGetTarget(out var image)&&ReferenceEquals(image.Tag,task)){
            image.Tag=null;
            if(bitmap==null)return;
            image.Source=bitmap;
            if(placeholder!=null&&placeholder.TryGetTarget(out var fallback))fallback.Visibility=Visibility.Hidden;
        }
    }
    // Share the same request for a path and physical pixel size. Once the last
    // visual releases a bitmap both cache levels allow its pixels to be collected.
    internal static Task<ImageSource?> IconAsync(string path)=>IconAsync(path,48);
    internal static Task<ImageSource?> IconAsync(string path,int pixels,bool linkOverlay=false){
        pixels=Platform.Clamp(pixels,16,256);
        var key=(Pixels:pixels,Overlay:linkOverlay&&Shortcut(path));
        lock(Pictures){
            if(Icons.TryGetValue(path,out var sizes)&&sizes.TryGetValue(key,out var entry)){
                if(entry.Pending!=null)return entry.Pending;
                if(entry.Source?.Bitmap is {} cached&&cached.TryGetTarget(out var bitmap))
                    return Task.FromResult<ImageSource?>(bitmap);
            }else{
                if(variants>=1024){
                    var oldest=Icons.First();
                    variants-=oldest.Value.Count;Icons.Remove(oldest.Key);
                }
                if(!Icons.TryGetValue(path,out sizes))Icons[path]=sizes=new();
                sizes[key]=entry=new(pixels,key.Overlay);variants++;
            }
            var task=LoadIcon(path,entry);
            if(!task.IsCompleted)entry.Pending=task;
            return task;
        }
    }
    internal static void InvalidateIcon(string path){
        lock(Pictures){
            if(!Icons.Remove(path,out var sizes))return;
            variants-=sizes.Count;
            foreach(var entry in sizes.Values){
                entry.Invalid=true;
                if(entry.Source is not {} source)continue;
                source.Bitmap=null;source.Decode=null;
                if(Pictures.TryGetValue(source.Key,out var cached)&&cached==source)Pictures.Remove(source.Key);
            }
        }
    }
    // Reuse a bounded number of STA threads even when a user opens a large tile.
    static class ShellWorkers {
        static readonly System.Collections.Concurrent.BlockingCollection<Action> queue=new();
        static ShellWorkers(){
            for(int i=0;i<3;i++){
                var worker=new Thread(()=>{foreach(var job in queue.GetConsumingEnumerable())job();})
                    {IsBackground=true,Name="栖格快捷方式图标"};
                worker.SetApartmentState(ApartmentState.STA);
                worker.Start();
            }
        }
        internal static Task<ImageSource?> Read(string path,IconEntry entry){
            var source=new TaskCompletionSource<ImageSource?>(TaskCreationOptions.RunContinuationsAsynchronously);
            queue.Add(()=>{
                try{source.TrySetResult(ReadIcon(path,entry));}
                catch(Exception){source.TrySetResult(null);}
            });
            return source.Task;
        }
    }
    static async Task<ImageSource?> LoadIcon(string path,IconEntry entry){
        // Only FillLater needs the UI dispatcher. Releasing a work slot must
        // never wait for a busy resize or drag operation on the desktop.
        await Slots.WaitAsync().ConfigureAwait(false);
        try{
            lock(Pictures)if(entry.Invalid)return null;
            if(!Shortcut(path))return await Task.Run(()=>ReadIcon(path,entry)).ConfigureAwait(false);
            return await ShellWorkers.Read(path,entry).ConfigureAwait(false);
        }
        catch(Exception){return null;}
        finally{lock(Pictures)entry.Pending=null;Slots.Release();}
    }
    static BitmapSource? DirectIcon(string path,int pixels){
        SystemIcon(path,out var info,ShIcon);
        if(info.icon!=0&&ShortcutIcons.Decode(info.icon,pixels) is {} icon)return icon;
        // If an item-specific handler supplies no usable pixels, ask the Shell
        // for the file association without invoking that handler again.
        const uint useFileAttributes=0x10,normalFile=0x80;
        string name=path.StartsWith("::")?"item":Path.GetFileName(path);
        SHGetFileInfo(name,normalFile,out info,(uint)Marshal.SizeOf<FileInfoW>(),ShIcon|useFileAttributes);
        return info.icon==0?null:ShortcutIcons.Decode(info.icon,pixels);
    }
    // Request the Shell's own link overlay, including the user's system style.
    // Use the larger image list when available and keep the returned HICON as
    // the fallback. This variant must not replace the bare icon in Pictures.
    static BitmapSource? LinkIcon(string path,int pixels){
        var list=SystemIcon(path,out var info,ShListIndex|ShIcon|ShOverlayIndex|ShLinkOverlay);
        uint overlay=(uint)info.index>>24;
        try{
            if(list!=0&&overlay is >0 and <=15&&
               ListIcon(list,info.index&0x00ffffff,pixels,overlay<<8) is {} result)return result;
            if(info.icon==0)return null;
            nint handle=info.icon;info.icon=0;
            return ShortcutIcons.Decode(handle,pixels);
        }finally{if(info.icon!=0)Native.DestroyIcon(info.icon);}
    }
    static BitmapSource? ListIcon(nint systemList,int index,int pixels,uint drawFlags=0){
        BitmapSource? FromList(nint images,bool jumbo=false){
            var icon=ImageList_GetIcon(images,index,1|drawFlags);
            return icon==0?null:ShortcutIcons.Decode(icon,pixels,jumbo);
        }
        // List dimensions vary with Windows scaling. Prefer the smallest
        // sufficient source, and ask for jumbo only beyond the extra-large list.
        bool standard=ImageList_GetIconSize(systemList,out int width,out _)&&pixels<=width;
        if(standard&&FromList(systemList) is {} normal)return normal;
        var iid=new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
        if(SHGetImageList(2,ref iid,out var extra)>=0&&extra!=0){
            try{
                int limit=ImageList_GetIconSize(extra,out width,out _)?width:48;
                if(pixels>limit&&SHGetImageList(4,ref iid,out var jumbo)>=0&&jumbo!=0){
                    try{if(FromList(jumbo,true) is {} large)return large;}
                    finally{Marshal.Release(jumbo);}
                }
                if(FromList(extra) is {} medium)return medium;
            }finally{Marshal.Release(extra);}
        }
        return standard?null:FromList(systemList);
    }
    static ImageSource? ReadIcon(string path,IconEntry entry){
        int pixels=entry.Pixels;
        ImageSource? Keep(BitmapSource? icon){
            lock(Pictures){
                if(entry.Invalid||icon==null)return null;
                entry.Source=new(){Bitmap=new(icon)};
                return icon;
            }
        }
        if(entry.Overlay&&LinkIcon(path,pixels) is {} overlay)return Keep(overlay);
        if(Shortcut(path)&&ShortcutIcons.Read(path,pixels) is {} custom)return Keep(custom);
        var list=SystemIcon(path,out var info);
        if(list==0)return Keep(DirectIcon(path,pixels));
        int index=info.index;
        var key=(list,index,pixels);
        Picture source;
        Lazy<BitmapSource?> decode;
        lock(Pictures){
            if(entry.Invalid)return null;
            if(!Pictures.TryGetValue(key,out var match)){
                if(Pictures.Count>=512)Pictures.Remove(Pictures.Keys.First());
                Pictures[key]=match=new(){Key=key};
            }
            entry.Source=source=match;
            if(source.Bitmap!=null&&source.Bitmap.TryGetTarget(out var existing))return existing;
            decode=source.Decode??=new(()=>ListIcon(list,index,pixels));
        }
        // Different paths can share the same image list slot. Decode it once,
        // outside the cache lock, and release the strong reference on completion.
        BitmapSource? bitmap=null;
        try{bitmap=decode.Value;}
        finally{
            lock(Pictures){
                if(source.Decode==decode){
                    source.Decode=null;
                    if(bitmap!=null)source.Bitmap=new(bitmap);
                }
            }
        }
        lock(Pictures)if(entry.Invalid)return null;
        return bitmap??Keep(DirectIcon(path,pixels));
    }
}
