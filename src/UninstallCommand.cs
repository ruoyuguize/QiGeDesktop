#if QIGE_INSTALLED
namespace QiGe;

// The uninstaller runs this step while the program and all recovery data are
// still available. Ordinary exit, Windows logoff and in-place updates skip it.
internal static class UninstallCommand {
    const string Session=@"Local\QiGe.Desktop";
    const string TestSession=Session+".InstallerTest";
    const string Gate=".Uninstalling";
    internal static bool InProgress(){
        if(!Mutex.TryOpenExisting(Session+Gate,out var signal))return false;
        signal.Dispose();return true;
    }
    internal static int Run(bool test){
        try{
            string session=test?TestSession:Session;
            if(!Mutex.TryOpenExisting(session+Gate,out var gate))return 3;
            using var owner=gate;
            using var instance=new Mutex(true,session+".V1",out var first);
            if(!first)return 3;
            DesktopStorage storage;
            if(test){
                // Never accept user-supplied source or destination paths.
                var root=Platform.TrimEnd(AppDomain.CurrentDomain.BaseDirectory);
                using var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Uninstall\QiGeDesktop.InstallerTest_is1");
                if(key?.GetValue("InstallLocation") is not string path||!Profile.Eq(root,Platform.TrimEnd(path)))return 3;
                string user=Path.Combine(root,"测试用户");
                Store.Dir=Path.Combine(user,".QiGeDesktop");
                storage=new DesktopStorage(Path.Combine(root,"测试桌面"),Path.Combine(root,"公共桌面"),Path.Combine(user,"栖格收纳"));
            }else{
                storage=DesktopStorage.Current;
                if(!VirtualIcons.WaitForRelease())return 4;
                if(!TaskbarLift.Recover(null)||!TaskbarSession.Restore(null))return 5;
            }
            if(File.Exists(Store.Recovery))return 4;
            UninstallRestore.Restore(storage,Store.Dir);
            return 0;
        }catch(Exception ex){
            if(!test)Store.Log(ex);
            return 2;
        }
    }
}
#endif
