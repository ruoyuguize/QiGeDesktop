using System.Reflection;
using System.Security.Cryptography;

namespace QiGe;

// Runs on the same UI thread for creation, refresh, and release. The ticket is
// invisible and expires independently if the controller cannot refresh it.
internal sealed class TaskbarLayoutGuard {
    const string Library="QiGeTrayPosition.dll";
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern nint LoadLibraryEx(string file,nint reserved,uint flags);
    [DllImport(Library,ExactSpelling=true)] static extern nint QiGeBeginTrayLayout(nint bar,int lift,out nint subscription);
    [DllImport(Library,ExactSpelling=true)] static extern int QiGeTrayLayoutStatus(nint bar,nint ticket,int lift);
    [DllImport(Library,ExactSpelling=true)] static extern void QiGeEndTrayLayout(nint bar,nint ticket,nint subscription);

    static readonly Lazy<nint> module=new(()=>{
        var expected=typeof(TaskbarLayoutGuard).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a=>a.Key=="QiGeLayoutHash")?.Value;
        if(expected?.Length!=64)throw new InvalidDataException("此构建不含任务栏位置保护。");
        var file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Library);
        using var stream=File.OpenRead(file);
        using var sha=SHA256.Create();
        if(!String.Equals(expected,BitConverter.ToString(sha.ComputeHash(stream)).Replace("-",""),StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("位置保护组件哈希不匹配。");
        var handle=LoadLibraryEx(file,0,0x900);
        if(handle==0)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return handle;
    });

    nint bar,ticket,subscription;
    bool failed;
    internal bool Active{get;private set;}
    internal bool Waiting=>ticket!=0&&!Active;
    internal bool Failed=>failed;
    internal void Prepare(nint tray,int lift){
        if(failed)return;
        try{
            if(ticket==0){
                _=module.Value;
                bar=tray;
                ticket=QiGeBeginTrayLayout(bar,lift,out subscription);
            }
            var status=ticket==0?-1:QiGeTrayLayoutStatus(bar,ticket,lift);
            if(status<0){Disable();return;}
            Active=status==1;
        }catch(Exception ex){
            Disable();Store.Log(ex);
        }
    }
    void Disable(){Stop();failed=true;}
    internal void Stop(){
        Active=false;
        failed=false;
        if(ticket==0)return;
        try{QiGeEndTrayLayout(bar,ticket,subscription);}
        catch(Exception ex){Store.Log(ex);}
        finally{bar=ticket=subscription=0;}
    }
}
