namespace QiGe;

internal sealed partial class TileWindow {
    // Keep card geometry intact for hit testing, range selection, keyboard
    // navigation and insertion. Decode pixels only for the viewport and one
    // extra row on either side. WrapPanel arranges cards in row order.
    readonly List<(IconCard Card,Image Image)> iconViews=new();
    (int Start,int End) loadedIcons;
    bool iconUpdateQueued,cardsDormant;
    double deferredOffset;
    DispatcherTimer? idleCards;

    internal static (int Start,int End) IconRange(int count,double offset,double height,
                                                  double row,Func<int,double> top){
        if(count<=0||height<=0||row<=0)return (0,0);
        int Bound(double y,bool after=false){
            int lo=0,hi=count;
            while(lo<hi){
                int mid=lo+(hi-lo)/2;
                double position=top(mid);
                if(position<y||(after&&position==y))lo=mid+1;else hi=mid;
            }
            return lo;
        }
        // Include partially visible rows, even at fractional DPI offsets.
        return (Bound(offset-2*row,after:true),Bound(offset+height+row));
    }
    void BindIconViewport(){
        items.Loaded+=(_,_)=>{
            // The first construction can precede the HWND and its actual DPI.
            // One handler on the panel replaces a Loaded handler on every card.
            if(Profile.FollowDesktopSize&&iconViews.Count!=0){
                double size=Manager.DesktopIconPixels/VisualTreeHelper.GetDpi(this).DpiScaleX;
                if(iconViews[0].Image.Width!=size){
                    foreach(var (card,image) in iconViews){
                        if(image.Parent is Grid icon){icon.Width=size+4;icon.Height=size+2;}
                        image.Width=image.Height=size;
                        card.Width=Math.Max(74,size+20);
                    }
                }
            }
            QueueIconUpdate();
        };
        scroll.ScrollChanged+=(_,_)=>QueueIconUpdate();
        items.SizeChanged+=(_,_)=>QueueIconUpdate();
        surface.IsVisibleChanged+=(_,_)=>{
            if(surface.IsVisible){
                idleCards?.Stop();
                QueueIconUpdate();
            }else if(!closed&&iconViews.Count!=0){
                // Do not rebuild a tile repeatedly as the pointer crosses it.
                idleCards??=Timer(8000,ReleaseIdleCards);
                idleCards.Start();
            }
        };
        Closed+=(_,_)=>{idleCards?.Stop();ResetIconViews();};
    }
    void ResetIconScroll(){
        deferredOffset=0;
        scroll.ScrollToTop();
    }
    void ReleaseIdleCards(){
        idleCards?.Stop();
        if(closed||surface.IsVisible||IsBusy||cardsDormant)return;
        ReleaseIconRange(0,0);
        // A retained selection belongs to the active pane. Preserve its
        // cards and pivot, but release their bitmaps until it opens again.
        if(Cards.Any(card=>card.Marked))return;
        if(FocusManager.GetFocusedElement(this) is IconCard)
            FocusManager.SetFocusedElement(this,null);
        ResetIconViews(idle:true);
        items.Children.Clear();
        captions.Clear();
    }
    void ResetIconViews(bool idle=false){
        // A refresh during a fold must rebind the current selection to
        // surviving paths. Defer only panes without a selection.
        bool dormant=idle||((Tile.Folded||(!IsVisible&&IsLoaded))&&!Cards.Any(c=>c.Marked));
        if(!cardsDormant&&dormant)deferredOffset=scroll.VerticalOffset;
        ReleaseIconRange(0,0);
        iconViews.Clear();
        cardsDormant=dormant;
    }
    void ReleaseIconRange(int start,int end){
        for(int i=loadedIcons.Start;i<loadedIcons.End;i++)
            if(i<start||i>=end)Files.ReleaseIcon(iconViews[i].Image);
        if(start==end)loadedIcons=default;
    }
    void QueueIconUpdate(){
        if(closed||iconUpdateQueued||!surface.IsVisible)return;
        iconUpdateQueued=true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
            iconUpdateQueued=false;
            if(closed||!surface.IsVisible||Tile.Folded)return;
            if(cardsDormant||folderStale){
                Refresh();
                return;
            }
            if(iconViews.Count==0||scroll.ViewportHeight<=0)return;
            double row=LayoutInformation.GetLayoutSlot(iconViews[0].Card).Height;
            if(row<=0)return;
            var next=IconRange(iconViews.Count,scroll.VerticalOffset,scroll.ViewportHeight,row,
                i=>LayoutInformation.GetLayoutSlot(iconViews[i].Card).Y);
            if(next==loadedIcons)return;
            var previous=loadedIcons;
            ReleaseIconRange(next.Start,next.End);
            loadedIcons=next;
            int pixels=Profile.FollowDesktopSize?Manager.DesktopIconPixels:
                (int)Math.Round(Profile.IconSize*VisualTreeHelper.GetDpi(this).DpiScaleX);
            for(int i=next.Start;i<next.End;i++){
                if(i>=previous.Start&&i<previous.End)continue;
                var (card,image)=iconViews[i];
                Files.FillIcon(image,card.Path,null,pixels,!Profile.ArrowsOff);
            }
        }));
    }
}
