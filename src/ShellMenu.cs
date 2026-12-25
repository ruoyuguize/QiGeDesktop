namespace QiGe;

// Resolve the original shell item (including .lnk and virtual desktop objects).
// Explorer supplies the verbs and owner-drawn submenus. Never resolve a link to its target.
internal static class ShellMenu {
    [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IContextMenu {
        [PreserveSig] int QueryContextMenu(nint menu,uint index,uint first,uint last,uint flags);
        [PreserveSig] int InvokeCommand(ref Command info);
        void GetCommandString();
    }
    [ComImport,Guid("000214F4-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu2 {
        void Query();void Invoke();void GetString();
        [PreserveSig] int HandleMenuMsg(uint msg,nint w,nint l);
    }
    [ComImport,Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu3 {
        void Query();void Invoke();void GetString();void Handle();
        [PreserveSig] int HandleMenuMsg2(uint msg,nint w,nint l,out nint result);
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Command {
        public int size,mask;
        public nint owner,verb,parameters,directory;
        public int show,hotKey;
        public nint icon,title,verbW,parametersW,directoryW,titleW;
        public Native.Pt point;
    }
    [DllImport("shell32.dll",ExactSpelling=true,CharSet=CharSet.Unicode,PreserveSig=false)]
    static extern void SHCreateItemFromParsingName(string path,nint context,ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)]out DesktopView.IShellItem item);
    [DllImport("user32.dll")] static extern nint CreatePopupMenu();
    [DllImport("user32.dll")] static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] static extern uint TrackPopupMenuEx(nint menu,uint flags,int x,int y,nint owner,nint args);
    static bool showing;
    internal static void Show(Window owner,string path){
        if(showing||!Native.GetCursorPos(out var point))return;
        showing=true;
        try{Build(path,Native.Handle(owner),point);}
        catch(Exception e){Store.Log(e);Warn("无法打开或执行系统菜单，请检查项目是否仍然存在。");}
        finally{showing=false;}
    }
    internal static int Build(string path,nint hwnd,Native.Pt point){
        var iid=typeof(DesktopView.IShellItem).GUID;
        SHCreateItemFromParsingName(path,0,ref iid,out var item);
        IContextMenu? context=null;
        nint menu=0;
        try{
            var handler=new Guid("3981E225-F559-11D3-8E3A-00C04F6837D5");
            iid=typeof(IContextMenu).GUID;
            item.BindToHandler(0,ref handler,ref iid,out context);
            menu=CreatePopupMenu();
            if(menu==0)throw new InvalidOperationException("系统菜单创建失败。");
            var extended=hwnd!=0&&(Keyboard.Modifiers&ModifierKeys.Shift)!=0;
            int hr=context.QueryContextMenu(menu,0,1,0x7fff,extended?0x100u:0);
            Marshal.ThrowExceptionForHR(hr);
            if(hwnd==0)return hr&0xffff; // Read-only diagnostic: no popup, no command.
            var v3=context as IContextMenu3;
            var v2=context as IContextMenu2;
            nint Forward(nint h,int msg,nint w,nint l,ref bool handled){
                if(msg is not (0x117 or 0x2b or 0x2c or 0x120))return 0;
                if((msg==0x2b||msg==0x2c)&&w!=0)return 0;
                nint result=0;
                if(v3!=null)handled=v3.HandleMenuMsg2((uint)msg,w,l,out result)==0;
                else if(v2!=null&&msg!=0x120){
                    handled=v2.HandleMenuMsg((uint)msg,w,l)==0;
                    if(handled&&msg!=0x117)result=1;
                }
                return result;
            }
            var source=HwndSource.FromHwnd(hwnd);
            if(source==null)return 0;
            uint selected;
            Native.SetForegroundWindow(hwnd);
            source.AddHook(Forward);
            try{selected=TrackPopupMenuEx(menu,0x102,point.X,point.Y,hwnd,0);}
            finally{if(!source.IsDisposed)source.RemoveHook(Forward);}
            if(selected!=0&&selected<=(hr&0xffff)){
                var offset=(nint)(selected-1);
                var cmd=new Command{size=Marshal.SizeOf<Command>(),mask=0x20004000,owner=hwnd,
                    show=1,verb=offset,verbW=offset,point=point};
                Marshal.ThrowExceptionForHR(context.InvokeCommand(ref cmd));
            }
            return hr&0xffff;
        }finally{
            if(menu!=0)DestroyMenu(menu);
            if(context!=null)Marshal.ReleaseComObject(context);
            Marshal.ReleaseComObject(item);
        }
    }
}
