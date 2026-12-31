namespace QiGe;

internal sealed partial class TileWindow {
    // Keep card geometry intact for hit testing, range selection, keyboard
    // navigation and insertion. Decode pixels only for the viewport and one
    // extra row on either side. WrapPanel arranges cards in row order.
    // One ordered collection for rendering, drag slots and keyboard navigation.
    // The optional empty/error/overflow message is always the last child.
    int CardCount=>items.Children.Count-(notice==null?0:1);
    IconCard CardAt(int index)=>(IconCard)items.Children[index];
    (int Start,int End) loadedIcons;
    bool iconUpdateQueued,cardsDormant,checkVisibleIcons;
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
            if(Profile.FollowDesktopSize)SizeCards(CardSize);
            QueueIconUpdate();
        };
        scroll.ScrollChanged+=(_,_)=>QueueIconUpdate();
        items.SizeChanged+=(_,_)=>QueueIconUpdate();
        surface.IsVisibleChanged+=(_,_)=>{
            if(surface.IsVisible){
                idleCards?.Stop();
                QueueIconUpdate();
            }else if(!closed&&CardCount!=0){
                // Keep decoded pixels on a brief fold, drop work that has not started.
                for(int i=loadedIcons.Start;i<loadedIcons.End;i++)
                    if(Files.ReleasePending(CardAt(i).Image))checkVisibleIcons=true;
                // Do not rebuild a tile repeatedly as the pointer crosses it.
                idleCards??=Timer(8000,ReleaseIdleCards);
                idleCards.Start();
            }
        };
        Closed+=(_,_)=>{idleCards?.Stop();ReleaseIconRange(0,0);};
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
        ClearCards(true);
    }
    bool DeferCards(){
        // A refresh during a fold must rebind the current selection to
        // surviving paths. Defer only panes without a selection.
        return (Tile.Folded||(!IsVisible&&IsLoaded))&&!Cards.Any(c=>c.Marked);
    }
    void ClearCards(bool dormant){
        CancelSlowRename();HideIconName();ClearInsertion();EndBand(true);
        if(!cardsDormant&&dormant)deferredOffset=scroll.VerticalOffset;
        ReleaseIconRange(0,0);
        if(FocusManager.GetFocusedElement(this) is IconCard)
            FocusManager.SetFocusedElement(this,null);
        items.Children.Clear();notice=null;
        cardsDormant=dormant;
        checkVisibleIcons=false;
    }
    void ReleaseIconRange(int start,int end){
        for(int i=loadedIcons.Start;i<loadedIcons.End;i++)
            if(i<start||i>=end)Files.ReleaseIcon(CardAt(i).Image);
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
            if(CardCount==0||scroll.ViewportHeight<=0)return;
            double row=LayoutInformation.GetLayoutSlot(CardAt(0)).Height;
            if(row<=0)return;
            var next=IconRange(CardCount,scroll.VerticalOffset,scroll.ViewportHeight,row,
                i=>LayoutInformation.GetLayoutSlot(CardAt(i)).Y);
            if(next==loadedIcons&&!checkVisibleIcons)return;
            var previous=loadedIcons;
            ReleaseIconRange(next.Start,next.End);
            loadedIcons=next;
            int pixels=Profile.FollowDesktopSize?Manager.DesktopIconPixels:
                (int)Math.Round(Profile.IconSize*VisualTreeHelper.GetDpi(this).DpiScaleX);
            for(int i=next.Start;i<next.End;i++){
                if(!checkVisibleIcons&&i>=previous.Start&&i<previous.End)continue;
                var card=CardAt(i);
                PrepareCard(card);
                Files.FillIcon(card.Image,card.Path,null,pixels,!Profile.ArrowsOff);
            }
            checkVisibleIcons=false;
        }));
    }
}
