namespace QiGe;

// Windows.UI.Composition desktop interop. Use the WinRT ABI on both net48
// and net10, without shipping a second Windows SDK projection with the app.
internal sealed class CompositionGlass:IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct QueueOptions { public int size,thread,apartment; }
    [StructLayout(LayoutKind.Sequential)] struct Pair {
        public float x,y;
        public Pair(float x,float y){this.x=x;this.y=y;}
    }
    [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(QueueOptions options,out nint result);
    [DllImport("combase.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int WindowsCreateString(string value,int length,out nint handle);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(nint handle);
    [DllImport("combase.dll")] static extern int RoActivateInstance(nint name,out nint instance);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint hwnd,int attribute,ref int value,int size);
    delegate int CreateTarget(nint self,nint hwnd,int topmost,out nint result);
    delegate int Create(nint self,out nint result);
    delegate int SetObject(nint self,nint value);
    delegate int SetPair(nint self,Pair value);
    delegate int CreateClip(nint self,float l,float t,float r,float b,Pair tl,Pair tr,Pair br,Pair bl,out nint result);
    static T Method<T>(nint obj,int slot) where T:Delegate=>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj),slot*IntPtr.Size));
    static void Check(int hr){if(hr<0)Marshal.ThrowExceptionForHR(hr);}
    static nint Query(nint obj,string iid){
        var id=new Guid(iid);
        Check(Marshal.QueryInterface(obj,ref id,out var ptr));
        return ptr;
    }
    // All tile windows share the main WPF dispatcher. Keep one compositor
    // and queue for its lifetime, including when the user hides all tiles.
    static nint queue,desktop,sprites,brushes,clips;
    static bool unavailable;
    static void Initialize(){
        if(clips!=0)return;
        nint cls=0,compositor=0;
        try{
            Check(CreateDispatcherQueueController(new QueueOptions{size=12,thread=2,apartment=2},out queue));
            const string name="Windows.UI.Composition.Compositor";
            Check(WindowsCreateString(name,name.Length,out cls));
            Check(RoActivateInstance(cls,out compositor));
            desktop=Query(compositor,"29E691FA-4567-4DCA-B319-D0F207EB6807"); // ICompositorDesktopInterop
            sprites=Query(compositor,"B403CA50-7F8C-4E83-985F-CC45060036D8"); // ICompositor
            brushes=Query(compositor,"C9DD8EF0-6EB1-4E3C-A658-675D9C64D4AB"); // ICompositor3
            clips=Query(compositor,"D3483FAD-9A12-53BA-BFC8-88B7FF7977C6"); // ICompositor7
        }catch{
            unavailable=true;
            Release(ref clips);Release(ref brushes);Release(ref sprites);Release(ref desktop);
            throw;
        }finally{Release(ref compositor);if(cls!=0)WindowsDeleteString(cls);}
    }
    nint target,visual;
    HwndSource? source;
    (int width,int height,double radius) shape;
    Native.RectI bounds;
    bool unsupported,updating;
    internal nint Handle=>source?.Handle??IntPtr.Zero;
    void Attach(Native.RectI r){
        Initialize();
        // HostBackdropBrush is opaque to a layered WPF window's own content.
        // Use a tile-sized, click-through surface immediately below that window.
        var options=new HwndSourceParameters("栖格背景"){
            WindowStyle=unchecked((int)0x80000000), // WS_POPUP, initially hidden
            ExtendedWindowStyle=0x080000A0, // NOACTIVATE | TOOLWINDOW | TRANSPARENT
            UsesPerPixelOpacity=true,PositionX=r.L,PositionY=r.T,Width=r.W,Height=r.H
        };
        source=new HwndSource(options){RootVisual=new Border{Background=Brushes.Transparent}};
        int yes=1;
        Check(DwmSetWindowAttribute(Handle,17,ref yes,4)); // DWMWA_USE_HOSTBACKDROPBRUSH
        nint host=0,sprite=0,backdrop=0,brush=0;
        try{
            Check(Method<CreateTarget>(desktop,3)(desktop,Handle,0,out host));
            target=Query(host,"A1BEA8BA-D726-4663-8129-6B5E7927FFA6"); // ICompositionTarget
            Check(Method<Create>(sprites,22)(sprites,out sprite)); // CreateSpriteVisual
            visual=Query(sprite,"117E202D-A859-4C89-873B-C2AA566788E3"); // IVisual
            Check(Method<Create>(brushes,6)(brushes,out backdrop)); // CreateHostBackdropBrush
            brush=Query(backdrop,"AB0D7608-30C0-40E9-B568-B60A6BD1FB46"); // ICompositionBrush
            Check(Method<SetObject>(sprite,7)(sprite,brush)); // ISpriteVisual.Brush
            Check(Method<SetObject>(target,7)(target,visual)); // ICompositionTarget.Root
        }finally{Release(ref brush);Release(ref backdrop);Release(ref sprite);Release(ref host);}
    }
    void Resize(int width,int height,double radius){
        var corner=new Pair((float)radius,(float)radius);
        nint rect=0,clip=0;
        try{
            Check(Method<CreateClip>(clips,10)(clips,0,0,width,height,corner,corner,corner,corner,out rect));
            clip=Query(rect,"1CCD2A52-CFC7-4ACE-9983-146BB8EB6A3C"); // ICompositionClip
            Check(Method<SetObject>(visual,15)(visual,clip));
            Check(Method<SetPair>(visual,36)(visual,new Pair(width,height)));
        }finally{Release(ref clip);Release(ref rect);}
    }
    internal void Update(nint tile,bool enabled,int radius){
        if(updating||unavailable||unsupported)return;
        updating=true;
        try{
            if(!enabled||tile==0||SystemParameters.HighContrast||Native.IsIconic(tile)||
                !Native.GetWindowRect(tile,out var r)||r.W<=0||r.H<=0){
                Dispose();return;
            }
            if(source==null)Attach(r);
            double px=Math.Min(Math.Min(r.W,r.H)*.5,radius*Native.GetDpiForWindow(tile)/96d);
            if(shape!=(r.W,r.H,px)){
                Resize(r.W,r.H,px);
                shape=(r.W,r.H,px);
            }
            if(bounds.L==r.L&&bounds.T==r.T&&bounds.R==r.R&&bounds.B==r.B&&Native.IsWindowVisible(Handle))return;
            // No activation. Moving across monitors never changes the tile's size.
            if(!Native.SetWindowPos(Handle,tile,r.L,r.T,r.W,r.H,0x0250)){
                unsupported=true;Dispose();return;
            }
            bounds=r;
        }catch(Exception e) when(e is COMException or ExternalException or NotSupportedException or
              InvalidOperationException or ArgumentException or UnauthorizedAccessException or
              InvalidCastException or TypeLoadException or DllNotFoundException or EntryPointNotFoundException){
            // Never use a full-window accent as fallback. On unsupported systems
            // keep the rounded WPF tint, with no rectangle behind its corners.
            unsupported=true;Dispose();
        }finally{updating=false;}
    }
    static void Release(ref nint ptr){if(ptr!=0){Marshal.Release(ptr);ptr=0;}}
    public void Dispose(){
        if(target!=0)Method<SetObject>(target,7)(target,0);
        Release(ref visual);Release(ref target);
        var old=source;source=null;bounds=default;shape=default;
        old?.Dispose();
    }
}
