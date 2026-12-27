using System.Runtime.InteropServices.ComTypes;
using System.Windows.Automation;
using System.Windows.Markup;
namespace QiGe;

internal static class AppShortcuts {
    internal sealed record AppEntry(string Name,string Target){
        public bool DuplicateName {get;init;}
        public string Location {get;init;}=Target;
    }
    [DllImport("shell32.dll",ExactSpelling=true)]
    static extern int SHGetKnownFolderPath(ref Guid folder,uint flags,nint token,out nint result);
    // AppsFolder may use a known-folder GUID as the first part of the path.
    // Expand that prefix for reading and searching, keeping the original ID for launch.
    static string LocationOf(string target){
        if(target.Length<=39||target[0]!='{'||target[38]!='\\'||
            !Guid.TryParseExact(target.Substring(0,38),"B",out var folder))return target;
        const uint dontVerify=0x4000;
        int hr=SHGetKnownFolderPath(ref folder,dontVerify,0,out var ptr);
        try{
            if(hr!=0||ptr==0)return target;
            string? prefix=Marshal.PtrToStringUni(ptr);
            return string.IsNullOrEmpty(prefix)?target:prefix.TrimEnd('\\')+target.Substring(38);
        }finally{Marshal.FreeCoTaskMem(ptr);}
    }

    [DllImport("shell32.dll",ExactSpelling=true,CharSet=CharSet.Unicode,PreserveSig=false)]
    static extern void SHParseDisplayName(string name,nint context,out nint id,uint attrs,nint result);

    // Keep the entire Shell automation session on one STA. Only strings cross
    // the thread boundary, so closing a picker does not retain Shell objects.
    internal static AppEntry[] ListApps(){
        var apps=new Dictionary<string,AppEntry>(StringComparer.OrdinalIgnoreCase);
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application",true)!)!;
        dynamic? folder=null,items=null;
        try{
            folder=shell.NameSpace("shell:AppsFolder");
            if(folder==null)throw new IOException("无法读取 Windows 应用列表。");
            items=folder.Items();
            int count=items.Count;
            for(int i=0;i<count;i++){
                dynamic? item=null;
                try{
                    item=items.Item(i);
                    if(item==null)continue;
                    string name=item.Name,target=item.Path;
                    if(!string.IsNullOrWhiteSpace(name)&&!string.IsNullOrWhiteSpace(target))
                        apps[target]=new AppEntry(name,target){Location=LocationOf(target)};
                }catch(COMException){} // An entry may disappear during an update.
                finally{if(item!=null)Marshal.ReleaseComObject((object)item);}
            }
        }finally{
            if(items!=null)Marshal.ReleaseComObject((object)items);
            if(folder!=null)Marshal.ReleaseComObject((object)folder);
            Marshal.ReleaseComObject((object)shell);
        }
        return DisplayList(apps.Values);
    }

    internal static AppEntry[] DisplayList(IEnumerable<AppEntry> apps){
        var comparer=StringComparer.CurrentCultureIgnoreCase;
        return apps.GroupBy(a=>a.Name,comparer).OrderBy(g=>g.Key,comparer)
            .SelectMany(g=>g.Count()==1?g:g.OrderBy(a=>a.Target,comparer).Select(a=>a with {DuplicateName=true})).ToArray();
    }

    static string CleanName(string name){
        string stem=name.Trim();
        foreach(char c in Path.GetInvalidFileNameChars())stem=stem.Replace(c,'_');
        if(stem.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))stem=stem.Substring(0,stem.Length-4);
        stem=stem.TrimEnd(' ','.');
        if(System.Text.RegularExpressions.Regex.IsMatch(stem,@"^(?i:CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])\s*(?:\.|$)"))stem="_"+stem;
        return stem;
    }

    internal static string Create(AppEntry app,string directory){
        try{return Save(app,directory);}
        catch(PathTooLongException e){throw new IOException("快捷方式路径过长，请缩短名称。",e);}
        catch(Exception e) when(e is UnauthorizedAccessException or System.Security.SecurityException){
            throw new IOException("没有权限读取应用或写入快捷方式。请检查桌面和临时文件夹的访问权限。",e);
        }
        catch(Exception e) when(e is COMException or FileNotFoundException or ArgumentException or NotSupportedException){
            throw new IOException("无法创建快捷方式，请确认应用仍已安装，然后重新打开应用列表。",e);
        }
    }
    static string Save(AppEntry app,string directory){
        if(!Directory.Exists(directory))throw new DirectoryNotFoundException("找不到快捷方式的保存位置。");
        string stem=CleanName(app.Name);
        if(stem.Length==0)throw new IOException("请输入有效的快捷方式名称。");
        if(string.IsNullOrWhiteSpace(app.Target)||app.Target.IndexOf('\0')>=0)
            throw new IOException("应用目标无效，请重新打开应用列表。");
        string file=stem+".lnk",dest=Path.Combine(directory,file);
        if(file.Length>255||dest.Length>=260)throw new PathTooLongException();
        if(File.Exists(dest)||Directory.Exists(dest)||
            Profile.Eq(directory,Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))&&
            Files.Roots().Any(root=>File.Exists(Path.Combine(root,file))))
            throw new IOException("已存在同名快捷方式“"+stem+"”，请换一个名称。");

        // Preserve arguments, custom icons and working directory for .lnk sources.
        if(app.Target.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)&&Platform.Absolute(app.Target)){
            if(!File.Exists(app.Target))throw new IOException("找不到原快捷方式或没有读取权限，请重新打开应用列表。");
            File.Copy(app.Target,dest,false);return dest;
        }

        // Keep the AppsFolder PIDL (including the package's registered app ID)
        // instead of a transient versioned executable or an explorer.exe wrapper.
        string temp=Path.Combine(Path.GetTempPath(),"QiGe-"+Guid.NewGuid().ToString("N")+".lnk");
        var link=ShortcutIcons.NewLink();
        nint id=0;
        try{
            SHParseDisplayName(@"shell:AppsFolder\"+app.Target,0,out id,0,0);
            if(id==0)throw new IOException("找不到此应用，请重新打开应用列表。");
            link.SetIDList(id);
            ((IPersistFile)link).Save(temp,false);
            File.Copy(temp,dest,false);
            return dest;
        }finally{
            Marshal.FreeCoTaskMem(id);
            Marshal.ReleaseComObject(link);
            try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }

    internal static string? Show(Window owner){
        string? result=null;
        var w=Picker(owner,app=>result=Create(app,Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)));
        return w.ShowDialog()==true?result:null;
    }
    internal static Window Picker(Window owner,Action<AppEntry> save){
        var w=new Window{ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize};
        Base(w,"新建应用快捷方式",480,535);
        if(owner.IsVisible)w.Owner=owner;
        Border Input(TextBox box,string label,string icon){
            box.FontSize=14;box.Foreground=B(Ink);box.Background=Brushes.Transparent;
            box.BorderThickness=new(0);box.VerticalContentAlignment=VerticalAlignment.Center;
            AutomationProperties.SetName(box,label);
            var field=Box(Docked(box,Glyph(icon,15,Muted).Gap(left:6)),"White",9,0,"#CADBE2");
            field.Height=38;field.Padding=M(10,0,11,0);
            box.GotKeyboardFocus+=(_,_)=>field.BorderBrush=B(Accent);
            box.LostKeyboardFocus+=(_,_)=>field.BorderBrush=B("#CADBE2");
            return field;
        }
        var search=new TextBox{TabIndex=0};
        var name=new TextBox{IsEnabled=false,TabIndex=2};
        var list=new ListBox{TabIndex=1,Background=Brushes.Transparent,BorderThickness=new(0),Foreground=B(Ink),
            ItemContainerStyle=(Style)XamlReader.Parse("""
            <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                   xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ListBoxItem">
                <Setter Property="ToolTip" Value="{Binding Target}"/>
                <Setter Property="Template"><Setter.Value>
                    <ControlTemplate TargetType="ListBoxItem">
                        <Border x:Name="item" Background="Transparent" Padding="10,7" CornerRadius="6">
                            <StackPanel>
                                <TextBlock Text="{Binding Name}" TextTrimming="CharacterEllipsis"/>
                                <TextBlock x:Name="detail" Text="{Binding Location}" FontSize="12" Foreground="#526D80"
                                           TextWrapping="Wrap" Visibility="Collapsed" Margin="0,3,0,0"/>
                            </StackPanel>
                        </Border>
                        <ControlTemplate.Triggers>
                            <DataTrigger Binding="{Binding DuplicateName}" Value="True"><Setter TargetName="detail" Property="Visibility" Value="Visible"/></DataTrigger>
                            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="item" Property="Background" Value="#EFF6F8"/></Trigger>
                            <Trigger Property="IsSelected" Value="True"><Setter TargetName="item" Property="Background" Value="#D9EFEF"/></Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value></Setter>
            </Style>
            """)};
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        AutomationProperties.SetName(list,"应用列表");
        var note=Txt("正在读取应用列表…",12,Muted);
        var cancel=Btn("取消",()=>w.DialogResult=false);cancel.IsCancel=true;
        var ok=Btn("创建到桌面",()=>{
            if(list.SelectedItem is not AppEntry app)return;
            try{save(app with {Name=name.Text});}
            catch(IOException ex){
                MessageBox.Show(w,ex.Message,"新建应用快捷方式",MessageBoxButton.OK,MessageBoxImage.Information);
                name.Focus();name.SelectAll();return;
            }
            w.DialogResult=true;
        },true);
        ok.IsEnabled=false;ok.IsDefault=true;
        var header=Stack(Txt("搜索应用名称、ID 或路径",15,Ink,true),Input(search,"搜索应用名称","\uE721").Gap(10));
        var footer=Stack(Txt("快捷方式名称（可修改）",13,Ink,true),
            Input(name,"快捷方式名称","\uE70F").Gap(6),Docked(note,Row(cancel.Gap(right:10),ok)).Gap(12)).Gap(12);
        var content=new DockPanel().Gap(18,18,20,20);
        DockPanel.SetDock(header,Dock.Top);DockPanel.SetDock(footer,Dock.Bottom);
        content.Children.Add(header);content.Children.Add(footer);
        content.Children.Add(Box(list,"White",10,6,"#DCE8EB").Gap(10));
        w.Content=new Border{Child=content,Background=w.Background};
        AppEntry[]? apps=null;
        string summary="";
        void UpdateButton(){
            bool selected=list.SelectedItem is AppEntry;
            string stem=CleanName(name.Text);
            string? error=!selected?null:stem.Length==0?"请输入有效名称":stem.Length>251?"快捷方式名称过长":null;
            note.Text=error??summary;
            ok.IsEnabled=selected&&error==null;
        }
        void Filter(){
            if(apps==null)return;
            string text=search.Text.Trim();
            var matches=apps.Where(a=>a.Name.IndexOf(text,StringComparison.CurrentCultureIgnoreCase)>=0||
                                      a.Target.IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0||
                                      a.Location.IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
            summary=matches.Length==0?"未找到匹配的应用":$"共 {matches.Length} 个应用";
            list.ItemsSource=matches;
            list.SelectedIndex=matches.Length==1?0:-1;
            UpdateButton();
        }
        list.SelectionChanged+=(_,_)=>{
            var app=list.SelectedItem as AppEntry;
            name.IsEnabled=app!=null;
            name.Text=app==null?"":CleanName(app.Name);
            UpdateButton();
        };
        name.TextChanged+=(_,_)=>UpdateButton();
        search.TextChanged+=(_,_)=>Filter();
        w.Loaded+=async (_,_)=>{
            search.Focus();
            var ready=new TaskCompletionSource<AppEntry[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread=new Thread(()=>{
                try{ready.SetResult(ListApps());}catch(Exception e){ready.SetException(e);}
            }){IsBackground=true,Name="栖格应用列表"};
            thread.SetApartmentState(ApartmentState.STA);thread.Start();
            try{apps=await ready.Task;if(w.IsVisible)Filter();}
            catch(Exception){if(w.IsVisible)note.Text="应用列表读取失败，请重试";}
        };
        return w;
    }
}

internal sealed partial class Manager {
    internal void NewShortcut(Window owner){
        if(Preview||quitting)return;
        var file=AppShortcuts.Show(owner);
        if(file==null)return;
        Files.InvalidateIcon(file);
        if(Config.SortNewDesktop)incoming.Add(file);
        CancelWarmup();QueueSync();
    }
}
