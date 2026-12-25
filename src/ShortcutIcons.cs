namespace QiGe;

// Some launchers and internet shortcuts share a generic system image list index.
// Read their local icon resource first, without opening the target or resolving a URL.
internal static class ShortcutIcons {
    [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLink {
        [PreserveSig] int GetPath([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int size,nint data,uint flags);
        void GetIDList();void SetIDList();void GetDescription();void SetDescription();
        void GetWorkingDirectory();void SetWorkingDirectory();void GetArguments();void SetArguments();
        void GetHotkey();void SetHotkey();void GetShowCmd();void SetShowCmd();
        [PreserveSig] int GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int size,out int index);
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int SHDefExtractIconW(string file,int index,uint flags,out nint large,nint small,uint pixels);
    static BitmapSource? Extract(string resource,int index,string shortcut){
        if(string.IsNullOrWhiteSpace(resource))return null;
        var file=Environment.ExpandEnvironmentVariables(resource.Trim().Trim('"'));
        if(!Path.IsPathRooted(file))file=Path.Combine(Path.GetDirectoryName(shortcut)!,file);
        if(!Platform.Absolute(file)||file.StartsWith(@"\\")||!File.Exists(file))return null;
        var ext=Path.GetExtension(file).ToLowerInvariant();
        if(ext is not (".ico" or ".exe" or ".dll" or ".icl" or ".cpl" or ".mun"))return null;
        if(SHDefExtractIconW(file,index,0,out var icon,0,48)!=0||icon==0)return null;
        return Decode(icon);
    }
    internal static BitmapSource? Decode(nint icon){
        try{
            var pixels=Imaging.CreateBitmapSourceFromHIcon(icon,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
            pixels.Freeze();
            if(pixels.Format==PixelFormats.Bgra32||pixels.Format==PixelFormats.Pbgra32){
                int stride=pixels.PixelWidth*4;
                var bytes=new byte[stride*pixels.PixelHeight];
                pixels.CopyPixels(bytes,stride,0);
                for(int i=3;i<bytes.Length;i+=4)if(bytes[i]!=0)return pixels;
                return null;
            }
            return pixels;
        }finally{Native.DestroyIcon(icon);}
    }
    internal static BitmapSource? Read(string path){
        try{
            if(path.EndsWith(".url",StringComparison.OrdinalIgnoreCase)){
                if(new FileInfo(path).Length>65536)return null;
                string file="";int index=0;
                foreach(var line in File.ReadLines(path)){
                    if(line.StartsWith("IconFile=",StringComparison.OrdinalIgnoreCase))file=line.Substring(9);
                    if(line.StartsWith("IconIndex=",StringComparison.OrdinalIgnoreCase))int.TryParse(line.Substring(10),out index);
                }
                return Extract(file,index,path);
            }
            if(!path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))return null;
            var type=Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"),true)!;
            var link=(IShellLink)Activator.CreateInstance(type)!;
            try{
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Load(path,0);
                var file=new StringBuilder(32768);
                if(link.GetIconLocation(file,file.Capacity,out int index)==0&&
                    Extract(file.ToString(),index,path) is {} custom)return custom;
                file.Clear();
                if(link.GetPath(file,file.Capacity,0,4)==0)return Extract(file.ToString(),0,path);
            }finally{Marshal.ReleaseComObject(link);}
        }catch(Exception e) when(e is COMException or IOException or ArgumentException or UnauthorizedAccessException or NotSupportedException){}
        return null;
    }
}
