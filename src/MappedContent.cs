namespace QiGe;

// Immutable inputs only. A mapped directory may live on a removable disk or a
// disconnected share. The worker never reads or mutates a live Tile or HWND.
internal sealed record MappedContent(string Folder,int Sort,string[]? Order) {
    internal static MappedContent Capture(Tile t)=>new(t.Folder,t.Sort,t.MappedOrder?.ToArray());
    internal bool Matches(Tile t)=>Profile.Eq(Folder,t.Folder)&&Sort==t.Sort&&
        (Order==null?t.MappedOrder==null:t.MappedOrder!=null&&Order.SequenceEqual(t.MappedOrder));
    internal string[] Read(CancellationToken token){
        // DirectoryInfo enumeration already supplies the last-write times.
        // Sorting must precede the 500-card limit; the extra item signals overflow.
        var entries=Platform.Entries(new DirectoryInfo(Folder),false,token)
            .Where(f=>!Profile.Eq(f.Name,"desktop.ini"));
        IEnumerable<string> files;
        if(Sort==3){
            files=entries.OrderByDescending(f=>f.LastWriteTimeUtc).Select(f=>f.FullName);
        }else{
            files=TileWindow.DisplayOrder(entries.Select(f=>f.FullName),Sort,Order);
        }
        return files.Take(501).ToArray();
    }
}

internal sealed partial class TileWindow {
    static readonly SemaphoreSlim folderSlots=new(4);
    CancellationTokenSource? folderRequest;
    MappedContent? pendingFolder;
    bool folderAgain,folderStale;

    void CancelFolder(){
        folderRequest?.Cancel();
        folderRequest=null;pendingFolder=null;folderAgain=false;
    }
    void SuspendFolderRead(){
        if(folderRequest==null)return;
        CancelFolder();
        // Leave existing cards eligible for idle release. A stale listing
        // and an already-released viewport are two independent states.
        folderStale=true;
    }
    void ShowMappedRename(string previous,string next){
        // The file operation already succeeded. Rebind its current card
        // immediately so selection and keyboard navigation have a target.
        // Recheck the complete folder and its sort order off the UI thread.
        CancelFolder();folderStale=false;
        var visible=Cards.Select(c=>Profile.Eq(c.Path,previous)?next:c.Path).ToArray();
        RenderContents(visible);
        Manager.QueueTileRefresh(Tile);
    }
    void BeginFolderRead(){
        // Allow a slow read to finish even under sustained writes. At most
        // one follow-up scan is required for events that arrive in the meantime.
        if(pendingFolder?.Matches(Tile)==true){folderAgain=true;return;}
        CancelFolder();
        var request=folderRequest=new CancellationTokenSource();
        var snapshot=pendingFolder=MappedContent.Capture(Tile);
        cardsDormant=folderStale=false;
        Sync();
        if(items.Children.Count==0){
            var hint=Caption("正在读取文件夹…",12.5);
            items.Children.Add(hint.Gap(22,12));
        }
        _=ReadFolder(new(this),snapshot,request);
    }
    static async Task ReadFolder(WeakReference<TileWindow> target,MappedContent snapshot,CancellationTokenSource request){
        var token=request.Token;
        string[] files=Array.Empty<string>();
        string? error=null;
        try{
            await folderSlots.WaitAsync(token);
            try{files=await Task.Run(()=>snapshot.Read(token),token);}
            finally{folderSlots.Release();}
        }catch(OperationCanceledException)when(token.IsCancellationRequested){}
        catch(Exception e){
            error="目录不可用，请检查路径或磁盘。\n"+e.Message;
        }finally{request.Dispose();}
        if(token.IsCancellationRequested||!target.TryGetTarget(out var pane)||pane.closed||pane.folderRequest!=request)return;
        bool again=pane.folderAgain;
        pane.folderRequest=null;pane.pendingFolder=null;pane.folderAgain=false;
        if(!snapshot.Matches(pane.Tile)||pane.IsBusy||pane.Manager.Deleting||ShellMenu.Showing){
            // Don't replace controls under an active pointer, menu or editor.
            pane.Manager.QueueTileRefresh(pane.Tile);
            return;
        }
        try{pane.RenderContents(files,error);}
        catch(Exception e){Store.Log(e);return;}
        if(again)pane.Manager.QueueTileRefresh(pane.Tile);
    }
}
