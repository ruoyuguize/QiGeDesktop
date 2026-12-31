namespace QiGe;

internal static partial class Files {
    // One job per path/physical size/overlay. Only a queued job can be
    // withdrawn. Never abort a native Shell call or another view's request.
    sealed class IconRequest {
        internal readonly string Path;
        internal readonly IconEntry Entry;
        internal readonly TaskCompletionSource<ImageSource?> Done=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal LinkedListNode<IconRequest>? Waiting;
        internal int Views;
        internal bool Required;
        internal volatile bool Withdrawn;
        internal IconRequest(string path,IconEntry entry){Path=path;Entry=entry;}
    }
    const int IconWorkers=3;
    static int working;
    static readonly LinkedList<IconRequest> waiting=new();

    internal static void InvalidateDirectory(string directory){
        lock(Pictures){
            foreach(var path in Icons.Keys.Where(p=>Platform.Absolute(p)&&
                Profile.Eq(Path.GetDirectoryName(p)??"",directory)).ToArray())InvalidateIcon(path);
        }
    }

    // All cache and queue mutations use the same lock. No image is decoded
    // under that lock, and the worker never waits on the WPF dispatcher.
    static IconEntry LookupIcon(string path,int pixels,bool linkOverlay){
        pixels=Platform.Clamp(pixels,16,256);
        var key=(Pixels:pixels,Overlay:linkOverlay&&Shortcut(path));
        if(Icons.TryGetValue(path,out var sizes)&&sizes.TryGetValue(key,out var found))return found;
        if(variants>=1024){
            var oldest=Icons.First();
            variants-=oldest.Value.Count;Icons.Remove(oldest.Key);
        }
        if(!Icons.TryGetValue(path,out sizes))Icons[path]=sizes=new();
        variants++;
        return sizes[key]=new(pixels,key.Overlay);
    }
    static IconRequest Request(string path,IconEntry entry){
        if(entry.Pending!=null)return entry.Pending;
        var job=entry.Pending=new IconRequest(path,entry);
        job.Waiting=waiting.AddLast(job);
        if(working<IconWorkers){
            working++;
            _=Task.Run(ReadWaiting);
        }
        return job;
    }
    static void RemoveWaiting(IconRequest job){
        if(job.Waiting==null)return;
        waiting.Remove(job.Waiting);
        job.Waiting=null;
        job.Withdrawn=true;
        job.Entry.Pending=null;
        job.Done.TrySetResult(null);
    }
    static async Task ReadWaiting(){
        while(true){
            IconRequest job;
            lock(Pictures){
                if(waiting.First==null){working--;return;}
                job=waiting.First.Value;
                waiting.RemoveFirst();job.Waiting=null;
            }
            var entry=job.Entry;
            ImageSource? result=null;
            try{
                if(!entry.Invalid){
                    result=Shortcut(job.Path)?
                        await ShellWorkers.Read(job.Path,entry).ConfigureAwait(false):ReadIcon(job.Path,entry);
                }
            }catch(Exception){ /* Shell extensions can fail independently for any one item. */ }
            lock(Pictures){
                entry.Pending=null;
                job.Done.TrySetResult(entry.Invalid?null:result);
            }
        }
    }

    internal static Task<ImageSource?> IconAsync(string path)=>IconAsync(path,48);
    internal static Task<ImageSource?> IconAsync(string path,int pixels,bool linkOverlay=false){
        lock(Pictures){
            var entry=LookupIcon(path,pixels,linkOverlay);
            if(entry.Pending==null&&entry.Source?.Bitmap is {} cached&&cached.TryGetTarget(out var bitmap))
                return Task.FromResult<ImageSource?>(bitmap);
            var job=Request(path,entry);
            job.Required=true;
            return job.Done.Task;
        }
    }

    internal static bool ReleasePending(Image image){
        if(image.Tag is not IconRequest job)return false;
        image.Tag=null;
        lock(Pictures){
            if(--job.Views==0&&!job.Required)RemoveWaiting(job);
        }
        return true;
    }
    internal static void ReleaseIcon(Image image){
        if(!ReleasePending(image)&&image.Tag!=null)image.Tag=null;
        if(image.Source!=null)image.Source=null;
    }
    internal static void FillIcon(Image image,string path,UIElement fallback)=>FillIcon(image,path,fallback,48);
    internal static void FillIcon(Image image,string path,UIElement? fallback,int pixels,bool linkOverlay=false){
        var binding=image.Tag;
        IconEntry entry;
        ImageSource? bitmap=null;
        IconRequest? pending=null;
        lock(Pictures){
            entry=LookupIcon(path,pixels,linkOverlay);
            if(binding==entry||binding is IconRequest job&&job==entry.Pending)return;
            if(entry.Pending!=null||entry.Source?.Bitmap==null||!entry.Source.Bitmap.TryGetTarget(out bitmap)){
                pending=Request(path,entry);
                pending.Views++;
            }
        }
        ReleaseIcon(image);
        if(bitmap!=null){
            image.Tag=entry;image.Source=bitmap;
            if(fallback!=null)fallback.Visibility=Visibility.Hidden;
        }else if(pending!=null){
            image.Tag=pending;
            FillLater(pending,image.Dispatcher,new(image),fallback==null?null:new WeakReference<UIElement>(fallback));
        }
    }
    static async void FillLater(IconRequest job,Dispatcher ui,WeakReference<Image> target,WeakReference<UIElement>? placeholder){
        var bitmap=await job.Done.Task.ConfigureAwait(false);
        if(job.Withdrawn||ui.HasShutdownStarted||!target.TryGetTarget(out _))return;
        // A released scroll row should neither retain its tile during a slow
        // read nor receive an old result after a rename, rebind or tab switch.
        _=ui.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
            if(!target.TryGetTarget(out var image)||image.Tag!=job)return;
            image.Tag=null;
            if(bitmap==null||job.Entry.Invalid)return;
            image.Tag=job.Entry;image.Source=bitmap;
            if(placeholder!=null&&placeholder.TryGetTarget(out var fallback))fallback.Visibility=Visibility.Hidden;
        }));
    }
}
