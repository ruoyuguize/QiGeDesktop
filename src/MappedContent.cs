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
        return OrderPage(entries);
    }
    internal string[] OrderPage(IEnumerable<FileSystemInfo> entries){
        if(Sort==1)return FirstPage(entries,f=>Files.Title(f.FullName),StringComparer.CurrentCultureIgnoreCase);
        if(Sort==2)return FirstPage(entries,f=>(Path.GetExtension(f.FullName),Files.Title(f.FullName)));
        if(Sort==3)return FirstPage(entries,f=>-f.LastWriteTimeUtc.Ticks);
        if(Sort!=0||Order is not {Length:>0} names)
            return entries.Take(Page).Select(f=>f.FullName).ToArray();
        var rank=TileWindow.ManualRanks(names);
        return FirstPage(entries,f=>rank.TryGetValue(f.Name,out var i)?i:int.MaxValue);
    }

    const int Page=501;
    // Stable top-k. Keep at most one page of paths and keys, even for a
    // directory with hundreds of thousands of entries. Enumeration order
    // breaks ties just like OrderBy (e.g. equal timestamps / unranked names).
    static string[] FirstPage<T>(IEnumerable<FileSystemInfo> entries,Func<FileSystemInfo,T> key,IComparer<T>? comparer=null){
        var compare=comparer??Comparer<T>.Default;
        var order=Comparer<(T Key,long Sequence,string Path)>.Create((a,b)=>{
            int result=compare.Compare(a.Key,b.Key);
            return result!=0?result:a.Sequence.CompareTo(b.Sequence);
        });
        var best=new List<(T Key,long Sequence,string Path)>();
        long index=0;
        foreach(var file in entries){
            var next=(key(file),index++,file.FullName);
            if(best.Count<Page){best.Add(next);continue;}
            if(index==Page+1){
                // Descending order is a valid max heap. Small folders skip
                // this step and only run the final stable sort below.
                best.Sort(order);best.Reverse();
            }
            if(order.Compare(next,best[0])>=0)continue;
            int at=0;
            while(2*at+1<Page){
                int child=2*at+1;
                if(child+1<Page&&order.Compare(best[child],best[child+1])<0)child++;
                if(order.Compare(next,best[child])>=0)break;
                best[at]=best[child];at=child;
            }
            best[at]=next;
        }
        best.Sort(order);
        return best.Select(item=>item.Path).ToArray();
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
            var hint=notice=Caption("正在读取文件夹…",12.5);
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
