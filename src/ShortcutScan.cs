namespace QiGe;

// Only ordinary tiles and the top level of the two desktop folders. Take a
// snapshot before starting the worker, so the STA never reads live UI state.
internal sealed class ShortcutScan : Window {
    internal MissingShortcut[] Selection {get;private set;}=Array.Empty<MissingShortcut>();
    internal static string[] Grouped(Profile profile)=>profile.Tiles.Where(t=>!t.Mapped)
        .SelectMany(t=>t.Paths).ToArray();
    internal static string[] Desktops()=>new[]{Environment.SpecialFolder.DesktopDirectory,
        Environment.SpecialFolder.CommonDesktopDirectory}
        .Select(d=>Environment.GetFolderPath(d,Environment.SpecialFolderOption.DoNotVerify)).ToArray();

    internal static MissingShortcut[] Find(string[] grouped,string[] desktops,CancellationToken token){
        var paths=new HashSet<string>(grouped,StringComparer.OrdinalIgnoreCase);
        foreach(string folder in desktops){
            token.ThrowIfCancellationRequested();
            try{
                if(MissingShortcut.Local(folder)&&
                   (File.GetAttributes(folder)&(FileAttributes.ReparsePoint|FileAttributes.Offline))==0)
                    paths.UnionWith(Files.Visible(folder));
            }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or
                ArgumentException or NotSupportedException or System.Security.SecurityException){}
        }
        var found=new List<MissingShortcut>();
        var steam=new SteamInstall();
        foreach(var path in paths){
            token.ThrowIfCancellationRequested();
            if(MissingShortcut.Inspect(path,steam.Removed) is MissingShortcut item)found.Add(item);
        }
        return found.OrderBy(i=>Files.Title(i.PathName),StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    internal ShortcutScan(Window owner,string[] grouped,string[] desktops){
        Base(this,"栖格桌面  /  失效快捷方式",620,478);
        MinWidth=460;MinHeight=340;ShowInTaskbar=false;Owner=owner;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var status=Txt("正在检查快捷方式…",18,Ink,true);
        var note=Txt("仅检查桌面和普通格子。无法确认目标状态的快捷方式会保留。",13,Muted);
        var body=new DockPanel{Margin=new(22)};
        var list=new StackPanel();
        var choices=new Dictionary<CheckBox,MissingShortcut>();
        var close=Btn("关闭",()=>DialogResult=false);close.IsCancel=true;close.IsDefault=true;
        var next=Btn("下一步",()=>{
            Selection=choices.Where(p=>p.Key.IsChecked==true).Select(p=>p.Value).ToArray();
            if(Selection.Length>0)DialogResult=true;
        },true);
        var all=Btn("全选",()=>{
            bool check=choices.Keys.Any(c=>c.IsChecked!=true);
            foreach(var choice in choices.Keys)choice.IsChecked=check;
        });
        all.HorizontalAlignment=HorizontalAlignment.Left;
        int selected=0;
        void Update(){
            next.IsEnabled=selected>0;
            next.Content=selected==0?"下一步":$"下一步（{selected}）";
            all.IsEnabled=choices.Count>0;
            all.Content=selected>0&&selected==choices.Count?"取消全选":"全选";
        }
        Update();
        var header=Stack(status,note.Gap(6)).Gap(bottom:16);
        var actions=Docked(all,Row(close.Gap(right:10),next)).Gap(16);
        DockPanel.SetDock(header,Dock.Top);body.Children.Add(header);
        DockPanel.SetDock(actions,Dock.Bottom);body.Children.Add(actions);
        body.Children.Add(Box(Settings.Scroller(list),"#F5FFFFFF",12,12,"#D9E5EB"));
        Content=new Border{Child=body,Background=Background};
        var cancel=new CancellationTokenSource();
        var token=cancel.Token;
        Closed+=(_,_)=>{cancel.Cancel();cancel.Dispose();};
        Loaded+=async (_,_)=>{
            close.Focus();
            var result=new TaskCompletionSource<MissingShortcut[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            var worker=new Thread(()=>{
                try{result.SetResult(Find(grouped,desktops,token));}
                catch(OperationCanceledException){result.SetCanceled();}
                catch(Exception e){result.SetException(e);}
            }){IsBackground=true,Name="栖格快捷方式检查"};
            try{
                worker.SetApartmentState(ApartmentState.STA);worker.Start();
                var items=await result.Task;
                if(!IsVisible)return;
                status.Text=items.Length==0?"未发现可确认失效的快捷方式":$"发现 {items.Length} 个失效快捷方式";
                if(items.Length==0){
                    list.Children.Add(Txt("没有需要处理的项目。",14,Muted).Gap(8));
                    return;
                }
                note.Text="勾选要移到回收站的快捷方式，下一步确认。不会删除游戏或存档。";
                foreach(var item in items){
                    var detail=Stack(Txt(Files.Title(item.PathName),14,Ink,true),Txt(item.Description,12,Accent).Gap(4),
                        Txt(item.PathName,12,Muted).Gap(3)).Gap(left:7);
                    var choice=new CheckBox{Content=detail,VerticalContentAlignment=VerticalAlignment.Center,
                        HorizontalContentAlignment=HorizontalAlignment.Stretch,Cursor=Cursors.Hand};
                    System.Windows.Automation.AutomationProperties.SetName(choice,Files.Title(item.PathName));
                    choice.Checked+=(_,_)=>{selected++;Update();};
                    choice.Unchecked+=(_,_)=>{selected--;Update();};
                    choices.Add(choice,item);
                    list.Children.Add(Box(choice,"#F2F7F9",8,12).Gap(bottom:8));
                }
                Update();
            }catch(OperationCanceledException){}
            catch(Exception){if(IsVisible)status.Text="扫描未完成，请关闭后重试";}
        };
    }
}

internal sealed partial class Manager {
    internal void ScanShortcuts(Window owner){
        if(Deleting||Paused||quitting||!owner.IsVisible)return;
        var scan=new ShortcutScan(owner,ShortcutScan.Grouped(Config),Preview?Array.Empty<string>():ShortcutScan.Desktops());
        if(scan.ShowDialog()!=true||quitting||Paused||!owner.IsVisible||scan.Selection.Length==0)return;
        ConfirmRecycle(owner,scan.Selection.Select(m=>m.PathName).ToArray(),scan.Selection);
    }
}
