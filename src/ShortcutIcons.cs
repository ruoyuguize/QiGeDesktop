namespace QiGe;

// Some launchers and internet shortcuts share a generic system image list index.
// Read their local icon resource first, without opening the target or resolving a URL.
internal static class ShortcutIcons {
    [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IShellLink {
        [PreserveSig] int GetPath([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int size,nint data,uint flags);
        void GetIDList(out nint id);void SetIDList(nint id);void GetDescription();void SetDescription();
        void GetWorkingDirectory();void SetWorkingDirectory();
        [PreserveSig] int GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder args,int size);
        void SetArguments();
        void GetHotkey();void SetHotkey();void GetShowCmd();void SetShowCmd();
        [PreserveSig] int GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int size,out int index);
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int SHDefExtractIconW(string file,int index,uint flags,out nint large,nint small,uint pixels);
    static BitmapSource? Extract(string resource,int index,string shortcut,int pixels){
        if(string.IsNullOrWhiteSpace(resource))return null;
        var file=Environment.ExpandEnvironmentVariables(resource.Trim().Trim('"'));
        if(!Path.IsPathRooted(file))file=Path.Combine(Path.GetDirectoryName(shortcut)!,file);
        if(!Platform.Absolute(file)||file.StartsWith(@"\\")||!File.Exists(file))return null;
        var ext=Path.GetExtension(file).ToLowerInvariant();
        if(ext is not (".ico" or ".exe" or ".dll" or ".icl" or ".cpl" or ".mun"))return null;
        if(SHDefExtractIconW(file,index,0,out var icon,0,(uint)pixels)!=0||icon==0)return null;
        return Decode(icon,pixels);
    }
    internal static BitmapSource? Decode(nint icon,int pixels,bool jumbo=false){
        try{
            var bitmap=Imaging.CreateBitmapSourceFromHIcon(icon,Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(pixels,pixels));
            bitmap.Freeze();
            if(bitmap.Format==PixelFormats.Bgra32||bitmap.Format==PixelFormats.Pbgra32){
                int width=bitmap.PixelWidth,height=bitmap.PixelHeight;
                var bytes=new byte[width*height*4];
                bitmap.CopyPixels(bytes,width*4,0);
                // The jumbo list can contain a small icon on an otherwise empty
                // 256px canvas. Fall back to a smaller list instead of cropping
                // the artwork or shrinking those transparent margins again.
                int left=width,top=height,right=-1,bottom=-1;
                for(int y=0;y<height;y++)for(int x=0;x<width;x++){
                    var alpha=bytes[(y*width+x)*4+3];
                    if(alpha==0)continue;
                    if(!jumbo)return bitmap;
                    if(alpha<8)continue;
                    left=Math.Min(left,x);right=Math.Max(right,x);
                    top=Math.Min(top,y);bottom=Math.Max(bottom,y);
                    if(right-left+1>width/2||bottom-top+1>height/2)return bitmap;
                }
                return null;
            }
            return bitmap;
        }catch(Exception e) when(e is COMException or ArgumentException or NotSupportedException or IOException){
            return null;
        }finally{Native.DestroyIcon(icon);}
    }
    internal static IShellLink NewLink(){
        var type=Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"),true)!;
        return (IShellLink)Activator.CreateInstance(type)!;
    }
    internal static BitmapSource? Read(string path,int pixels){
        try{
            if(path.EndsWith(".url",StringComparison.OrdinalIgnoreCase)){
                if(new FileInfo(path).Length>65536)return null;
                string file="";int index=0;
                foreach(var line in File.ReadLines(path)){
                    if(line.StartsWith("IconFile=",StringComparison.OrdinalIgnoreCase))file=line.Substring(9);
                    if(line.StartsWith("IconIndex=",StringComparison.OrdinalIgnoreCase))int.TryParse(line.Substring(10),out index);
                }
                return Extract(file,index,path,pixels);
            }
            if(!path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))return null;
            var link=NewLink();
            try{
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Load(path,0);
                var file=new StringBuilder(32768);
                string? resource=link.GetIconLocation(file,file.Capacity,out int index)==0?file.ToString():null;
                if(resource!=null&&Extract(resource,index,path,pixels) is {} custom)return custom;
                file.Clear();
                if(link.GetPath(file,file.Capacity,0,4)==0){
                    string target=file.ToString();
                    if(index!=0||!string.Equals(resource,target,StringComparison.OrdinalIgnoreCase))
                        return Extract(target,0,path,pixels);
                }
            }finally{Marshal.ReleaseComObject(link);}
        }catch(Exception e) when(e is COMException or IOException or ArgumentException or UnauthorizedAccessException or NotSupportedException){}
        return null;
    }
}
