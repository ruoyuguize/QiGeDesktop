using System.Security.Cryptography;

namespace QiGe;

// The XAML service and its proxy live on one STA. Never wait for the shell
// on the tile input thread, even during initial connection or Explorer restart.
internal sealed class TaskbarEngine:IDisposable {
    internal readonly record struct Frame(nint Tray,int Mode,uint Color,int Blur,bool Border);
    readonly TaskCompletionSource<Dispatcher> ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly Thread worker;
    bool connected;
    volatile bool stopping;

    [DllImport("ole32.dll")] static extern int OleInitialize(nint reserved);
    [DllImport("ole32.dll")] static extern void OleUninitialize();
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern nint LoadLibraryEx(string path,nint file,uint flags);
    const string Library="QiGeAppearance.dll";
    [DllImport(Library,ExactSpelling=true)] static extern int QiGeOpenTaskbar();
    [DllImport(Library,ExactSpelling=true)] static extern int QiGeTaskbarStyle(nint bar,int mode,uint color,float blur,bool border);
    [DllImport(Library,ExactSpelling=true)] static extern int QiGeCloseTaskbar();
    const string TapHash="EE4051D9E1805DC9B940CAA77816423F9CBA31A9F9B5EA51DB840405D365D19C";
    static readonly Lazy<nint> module=new(()=>{
        string root=AppDomain.CurrentDomain.BaseDirectory;
        using var file=File.OpenRead(Path.Combine(root,"ExplorerTAP.dll"));
        using var digest=SHA256.Create();
        if(BitConverter.ToString(digest.ComputeHash(file)).Replace("-","")!=TapHash)
            throw new InvalidDataException("任务栏组件校验失败，请重新解压完整程序包。");
        // DLL_LOAD_DIR | SYSTEM32. The proxy must remain loaded for COM.
        var handle=LoadLibraryEx(Path.Combine(root,Library),0,0x900);
        if(handle==0)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return handle;
    });

    internal TaskbarEngine(){
        worker=new Thread(Run){Name="QiGe.Taskbar",IsBackground=true};
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }
    void Run(){
        int hr=OleInitialize(0);
        if(hr<0){ready.TrySetException(new COMException("任务栏服务初始化失败",hr));return;}
        try{
            ready.TrySetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }catch(Exception ex){ready.TrySetException(ex);Store.Log(ex);}
        finally{
            try{Release();}catch(Exception e){Store.Log(e);}
            OleUninitialize();
        }
    }
    void Release(){
        if(!connected)return;
        connected=false;
        Verify(QiGeCloseTaskbar(),"还原");
    }
    static void Verify(int hr,string operation){
        if(hr<0)throw new COMException($"{operation}任务栏失败（0x{hr:X8}）",hr);
    }
    void Paint(Frame[] requests){
        if(stopping)return;
        if(requests.Length==0){Release();return;}
        if(!connected){
            _=module.Value;
            Verify(QiGeOpenTaskbar(),"连接");
            connected=true;
        }
        try{
            foreach(var frame in requests){
                if(stopping)break;
                Verify(QiGeTaskbarStyle(frame.Tray,frame.Mode,frame.Color,frame.Blur,frame.Border),"设置");
            }
        }catch{
            try{Release();}catch(Exception e){Store.Log(e);}
            throw;
        }
    }
    internal async Task ApplyAsync(Frame[] frames){
        var dispatcher=await ready.Task.ConfigureAwait(false);
        if(!stopping)await dispatcher.InvokeAsync(()=>Paint(frames)).Task.ConfigureAwait(false);
    }
    public void Dispose(){
        stopping=true;
        if(ready.Task.Status==TaskStatus.RanToCompletion)ready.Task.Result.BeginInvokeShutdown(DispatcherPriority.Send);
        else _=ready.Task.ContinueWith(t=>t.Result.BeginInvokeShutdown(DispatcherPriority.Send),TaskContinuationOptions.OnlyOnRanToCompletion);
        // The official service also restores when the client process exits.
        worker.Join(1600);
    }
}
