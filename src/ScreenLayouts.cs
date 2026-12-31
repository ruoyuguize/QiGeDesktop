using System.Security.Cryptography;
using System.Text.Json;

namespace QiGe;

// Keep display topology separate from the taskbar's changing work area.
// Only a fingerprint of the monitor interface is stored. DISPLAY1/2 can
// swap between sessions even when the two panels haven't moved.
internal sealed record LayoutDisplay(string Name,string Panel,int X,int Y,int Width,int Height,int Dpi,bool Primary) {
    internal int DipWidth=>(int)Math.Round(Width*96.0/Dpi);
    internal int DipHeight=>(int)Math.Round(Height*96.0/Dpi);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct DisplayDevice {
        internal int Size;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] internal string Name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] internal string Description;
        internal uint State;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] internal string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] internal string DeviceKey;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string name,uint index,ref DisplayDevice info,uint flags);
    [DllImport("user32.dll")] static extern nint MonitorFromPoint(Native.Pt point,uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint monitor,int kind,out uint x,out uint y);

    static int EffectiveDpi(Forms.Screen display){
        var b=display.Bounds;
        var monitor=MonitorFromPoint(new Native.Pt(b.X+b.Width/2,b.Y+b.Height/2),0);
        return monitor!=0&&GetDpiForMonitor(monitor,0,out var dpi,out _)==0&&dpi is >=48 and <=768?(int)dpi:0;
    }
    static string Fingerprint(string display){
        var device=new DisplayDevice{Size=Marshal.SizeOf<DisplayDevice>()};
        const int InterfaceName=1,Active=1;
        for(uint i=0;EnumDisplayDevices(display,i,ref device,InterfaceName);i++){
            if((device.State&Active)==0||string.IsNullOrWhiteSpace(device.DeviceId))continue;
            using var sha=SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(Encoding.Unicode.GetBytes(device.DeviceId.ToUpperInvariant())));
        }
        return "";
    }
    internal static LayoutDisplay[] Read(Forms.Screen[] list){
        var screens=list.Select(s=>new LayoutDisplay(s.DeviceName,Fingerprint(s.DeviceName),
            s.Bounds.X,s.Bounds.Y,s.Bounds.Width,s.Bounds.Height,EffectiveDpi(s),s.Primary))
            .OrderBy(s=>s.X).ThenBy(s=>s.Y).ThenBy(s=>s.Name,StringComparer.OrdinalIgnoreCase).ToArray();
        return Valid(screens)?screens:Array.Empty<LayoutDisplay>();
    }
    internal static bool Valid(LayoutDisplay[]? screens)=>screens is {Length:>0 and <=64}&&
        screens.All(s=>s!=null&&!string.IsNullOrWhiteSpace(s.Name)&&s.Panel!=null&&s.Width>0&&s.Height>0&&
            s.Dpi is >=48 and <=768)&&screens.Count(s=>s.Primary)==1&&
        screens.Select(s=>s.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()==screens.Length;
    // The frequent path avoids monitor interface queries, sorting and hashing.
    internal static bool Matches(LayoutDisplay[] screens,Forms.Screen[] live,bool checkDpi){
        if(screens.Length!=live.Length||screens.Length==0)return false;
        foreach(var display in live){
            var b=display.Bounds;
            bool found=false;
            foreach(var s in screens){
                if(!Profile.Eq(s.Name,display.DeviceName))continue;
                if(s.Primary!=display.Primary||s.X!=b.X||s.Y!=b.Y||s.Width!=b.Width||s.Height!=b.Height||
                   (checkDpi&&s.Dpi!=EffectiveDpi(display)))return false;
                found=true;break;
            }
            if(!found)return false;
        }
        return true;
    }
    internal bool SameSlot(LayoutDisplay other)=>X==other.X&&Y==other.Y&&Width==other.Width&&
        Height==other.Height&&Dpi==other.Dpi&&Primary==other.Primary&&Panel==other.Panel;
}

// Layout records never carry paths, groups, page selection, fold state or locks.
internal sealed record SavedTilePosition(string Id,int Slot,int X,int Y,int Width,int Height,int BasisWidth,int BasisHeight) {
    internal static SavedTilePosition Capture(Tile tile,LayoutDisplay[] screens){
        int slot=Array.FindIndex(screens,s=>Profile.Eq(s.Name,tile.Screen));
        if(slot<0)slot=Array.FindIndex(screens,s=>s.Primary);
        return new(tile.Id,slot,tile.X,tile.Y,tile.Width,tile.Height,tile.ReferenceWorkWidth,tile.ReferenceWorkHeight);
    }
    internal bool Apply(Tile tile,LayoutDisplay[] screens){
        var name=screens[Slot].Name;
        bool changed=tile.Screen!=name||this!=Capture(tile,screens);
        if(changed){
            tile.Screen=name;tile.X=X;tile.Y=Y;tile.Width=Width;tile.Height=Height;
            tile.ReferenceWorkWidth=BasisWidth;tile.ReferenceWorkHeight=BasisHeight;
        }
        return changed;
    }
}

internal sealed record ScreenArrangement(LayoutDisplay[] Displays,SavedTilePosition[] Positions) {
    internal bool Matches(LayoutDisplay[] screens){
        if(Displays.Length!=screens.Length)return false;
        for(int i=0;i<screens.Length;i++)if(!Displays[i].SameSlot(screens[i]))return false;
        return true;
    }
    internal bool Valid()=>LayoutDisplay.Valid(Displays)&&Positions is {Length:<=200}&&
        Positions.All(p=>p!=null&&Guid.TryParseExact(p.Id,"N",out _)&&p.Slot>=0&&p.Slot<Displays.Length&&
            p.Width is >=206 and <=3000&&p.Height is >=130 and <=2200&&
            p.BasisWidth is >=0 and <=131072&&p.BasisHeight is >=0 and <=131072&&
            p.X is >=-131072 and <=131072&&p.Y is >=-131072 and <=131072)&&
        Positions.Select(p=>p.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()==Positions.Length;
}

internal sealed class ScreenLayoutBook {
    internal const int Limit=12;
    public bool Enabled {get;set;}=true;
    public List<ScreenArrangement> Layouts {get;set;}=new();
    internal bool Remember(LayoutDisplay[] displays,IEnumerable<Tile> tiles){
        if(!Enabled||!LayoutDisplay.Valid(displays))return false;
        var current=new ScreenArrangement(displays,tiles.Select(t=>SavedTilePosition.Capture(t,displays)).ToArray());
        if(!current.Valid())return false;
        if(Layouts.Count>0&&Layouts[0].Displays.SequenceEqual(displays)&&Layouts[0].Positions.SequenceEqual(current.Positions))return false;
        Layouts.RemoveAll(previous=>previous.Matches(displays));
        Layouts.Insert(0,current);
        if(Layouts.Count>Limit)Layouts.RemoveRange(Limit,Layouts.Count-Limit);
        return true;
    }
    internal bool Restore(LayoutDisplay[] displays,IEnumerable<Tile> tiles){
        if(!Enabled||!LayoutDisplay.Valid(displays))return false;
        var target=Layouts.FirstOrDefault(previous=>previous.Matches(displays));
        // After a normal restart the main layout is authoritative. This also
        // respects an imported layout or an edit made by an older version.
        if(target!=null&&target==Layouts[0]&&target.Displays.SequenceEqual(displays))return false;
        var positions=target?.Positions.ToDictionary(p=>p.Id,StringComparer.OrdinalIgnoreCase);
        bool changed=false;
        foreach(var tile in tiles){
            if(positions!=null&&positions.TryGetValue(tile.Id,out var position)){
                changed|=position.Apply(tile,displays);
            }else if(Layouts.Count>0){
                // First visit to a new arrangement. Prefer the same physical
                // panel, then an existing device, then the current primary.
                var old=Layouts[0].Displays.FirstOrDefault(s=>string.IsNullOrEmpty(tile.Screen)?s.Primary:Profile.Eq(s.Name,tile.Screen));
                var next=old!=null&&old.Panel.Length!=0?displays.FirstOrDefault(s=>s.Panel==old.Panel):null;
                next??=displays.FirstOrDefault(s=>Profile.Eq(s.Name,tile.Screen))??displays.First(s=>s.Primary);
                var before=(tile.Screen,tile.ReferenceWorkWidth,tile.ReferenceWorkHeight);
                tile.Screen=next.Name;
                if(old==null)tile.ReferenceWorkWidth=tile.ReferenceWorkHeight=0;
                else{
                    // Give WorkAreaProjection the old coordinate space. Without
                    // that basis a right-aligned row could all clamp to the
                    // same edge when first switching to a narrower display.
                    if(old.DipWidth!=next.DipWidth&&tile.ReferenceWorkWidth==0)tile.ReferenceWorkWidth=old.DipWidth;
                    if(old.DipHeight!=next.DipHeight&&tile.ReferenceWorkHeight==0)tile.ReferenceWorkHeight=old.DipHeight;
                }
                changed|=before!=(tile.Screen,tile.ReferenceWorkWidth,tile.ReferenceWorkHeight);
            }
        }
        return changed;
    }
    internal static ScreenLayoutBook Read(string path){
        using var json=JsonDocument.Parse(File.ReadAllText(path));
        if(json.RootElement.ValueKind!=JsonValueKind.Object||
           !json.RootElement.TryGetProperty(nameof(Layouts),out var records)||records.ValueKind!=JsonValueKind.Array)
            throw new InvalidDataException("缺少多屏布局列表。");
        var book=json.Deserialize<ScreenLayoutBook>(Store.Json);
        if(book==null||book.Layouts==null||book.Layouts.Count>Limit||book.Layouts.Any(item=>item==null||!item.Valid()))
            throw new InvalidDataException("多屏布局记录不完整。");
        return book;
    }
    internal static ScreenLayoutBook Load(string path){
        foreach(var source in new[]{path,path+".bak"}){
            if(!File.Exists(source))continue;
            try{return Read(source);}
            catch(Exception ex)when(ex is JsonException or InvalidDataException){Store.Log(ex);}
        }
        return new();
    }
    internal void Save(string path){
        var json=JsonSerializer.Serialize(this,Store.Json);
        if(File.Exists(path)){
            try{Read(path);File.Copy(path,path+".bak",true);}
            catch(Exception ex)when(ex is InvalidDataException or JsonException){/* Do not replace a healthy backup with damaged data. */}
        }
        Store.WriteText(path,json);
    }
}

// Do not record transient display modes while Windows is reconfiguring
// a dock, resuming from sleep, or applying a new scaling factor.
internal sealed class ScreenLayoutDelay {
    internal const int SettleMs=1500;
    long until;
    internal bool Pending=>until!=0;
    internal void Restart(long now)=>until=now+SettleMs;
    internal bool Ready(long now)=>Pending&&now>=until;
    internal void Clear()=>until=0;
}

internal sealed partial class Manager {
    static string LayoutBookPath=>Path.Combine(Store.Dir,"screen-layouts.json");
    readonly ScreenLayoutDelay screenDelay=new();
    ScreenLayoutBook? layoutBook;
    LayoutDisplay[] activeScreens=Array.Empty<LayoutDisplay>();
    long checkDpiAfter;
    bool layoutBookDirty;
    RetryDelay bookRetry;
    internal bool ScreenLayoutEnabled=>layoutBook?.Enabled??true;
    internal bool WaitingForLayoutBook=>layoutBook==null&&bookRetry.Pending;
    internal bool ScreenLayoutPending=>WaitingForLayoutBook||layoutBook?.Enabled==true&&screenDelay.Pending;
    internal string ScreenLayoutStatus=>ScreenLayoutPending?"正在等待显示器连接稳定。":
        $"按屏幕组合、位置、分辨率和缩放记忆格子位置与大小。已保存 {layoutBook?.Layouts.Count??0} 组，最多 {ScreenLayoutBook.Limit} 组。";
    internal bool CanCaptureScreenLayout=>!WaitingForLayoutBook&&(layoutBook?.Enabled!=true||
        (!screenDelay.Pending&&LayoutDisplay.Matches(activeScreens,Forms.Screen.AllScreens,true)));
    internal void InitializeScreenLayouts(){
        if(Preview)return;
        // A locked file can contain a newer monitor arrangement than .bak.
        // Wait for it without replacing the user's choices with defaults.
        bool waiting=WaitingForLayoutBook;
        try{layoutBook=ScreenLayoutBook.Load(LayoutBookPath);}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){
            if(!waiting)Store.Log(e);
            bookRetry.Fail(Platform.GetTickCount64());
            return;
        }
        bookRetry.Reset();
        if(waiting){
            ScreenLayoutChanged();
            Settings?.RefreshStatus();Settings?.RefreshCounts();
        }else if(layoutBook.Enabled)ApplyScreenLayout(Forms.Screen.AllScreens);
    }
    internal void SetScreenLayoutEnabled(bool enabled){
        if(Preview||layoutBook==null||enabled==layoutBook.Enabled)return;
        layoutBook.Enabled=enabled;layoutBookDirty=true;
        screenDelay.Clear();
        if(enabled){
            // Re-enabling must not roll back an edit made while disabled.
            activeScreens=LayoutDisplay.Read(Forms.Screen.AllScreens);
            if(activeScreens.Length==0)ScreenLayoutChanged();
        }
        RecordScreenLayout();
        Settings?.Reload();
    }
    internal void ScreenLayoutChanged(){
        if(layoutBook?.Enabled==true)screenDelay.Restart(Platform.GetTickCount64());
    }
    void SyncScreenLayouts(Forms.Screen[] live){
        if(layoutBook?.Enabled!=true)return;
        var now=Platform.GetTickCount64();
        if(!screenDelay.Pending){
            bool check=now>=checkDpiAfter;
            if(check)checkDpiAfter=now+3000;
            if(!LayoutDisplay.Matches(activeScreens,live,check))screenDelay.Restart(now);
            return;
        }
        if(screenDelay.Ready(now)&&!DesktopBusy)ApplyScreenLayout(live);
    }
    void ApplyScreenLayout(Forms.Screen[] live){
        if(layoutBook==null)return;
        var screens=LayoutDisplay.Read(live);
        if(screens.Length==0){ScreenLayoutChanged();return;}
        screenDelay.Clear();
        bool changed=layoutBook.Restore(screens,Config.Tiles);
        activeScreens=screens;
        Projection=new WorkAreaProjection();
        monitorAreas.Clear();
        // Commit the active layout before advancing the last used setup. If
        // the app exits between the two writes, the switch can safely replay.
        if(changed)Changed();
        else RecordScreenLayout();
    }
    internal void RecordScreenLayout(){
        if(Preview||layoutBook==null)return;
        if(!dirty&&CanCaptureScreenLayout)layoutBookDirty|=layoutBook.Remember(activeScreens,Config.Tiles);
        if(!layoutBookDirty)return;
        if(!quitting&&!bookRetry.Ready(Platform.GetTickCount64()))return;
        try{layoutBook.Save(LayoutBookPath);layoutBookDirty=false;bookRetry.Reset();}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){
            if(!bookRetry.Pending)Store.Log(ex);
            bookRetry.Fail(Platform.GetTickCount64());
        }
        Settings?.RefreshStatus();
    }
}
