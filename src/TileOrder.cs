namespace QiGe;

// Use the adjacent path instead of a raw index. A tile can retain references
// that are temporarily offline and have no corresponding card on screen.
internal readonly record struct TileSlot(string Anchor,bool After) {
    internal int Index(List<string> paths){
        string anchor=Anchor;
        int i=paths.FindIndex(p=>Profile.Eq(p,anchor));
        return i<0?-1:i+(After?1:0);
    }
}

internal sealed partial class TileWindow {
    readonly Border insertion=new(){
        Width=5,CornerRadius=new(2.5),Background=B("#7CFFE7"),BorderBrush=B("#D0084242"),
        BorderThickness=new(1),SnapsToDevicePixels=true,IsHitTestVisible=false,Visibility=Visibility.Collapsed
    };
    (Point Position,bool SameTile)? insertPoint;
    DispatcherTimer? scrollDrag;
    double scrollStep;

    internal static IEnumerable<string> DisplayOrder(IEnumerable<string> files,int sort,string[]? order){
        if(sort!=0||order is not {Length:>0} names)return Files.Sorted(files,sort);
        var rank=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i<names.Length;i++)rank[names[i]]=i;
        return files.OrderBy(p=>rank.TryGetValue(Path.GetFileName(p),out var i)?i:int.MaxValue);
    }
    void BindInsertion(Canvas overlay){
        overlay.Children.Add(insertion);
        scroll.ScrollChanged+=(_,_)=>{if(insertPoint is {} p)InsertAt(p.Position,p.SameTile);};
    }
    void ClearInsertion(){
        MarkDropTab(-1);
        insertPoint=null;
        scrollDrag?.Stop();
        insertion.Visibility=Visibility.Collapsed;
    }
    void AutoScroll(double step){
        scrollStep=step;
        if(step==0){scrollDrag?.Stop();return;}
        if(scrollDrag==null){
            scrollDrag=new DispatcherTimer(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(40)};
            scrollDrag.Tick+=(_,_)=>{
                if(!busy||!IsVisible||Tile.Folded){ClearInsertion();return;}
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset+scrollStep);
            };
        }
        if(!scrollDrag.IsEnabled)scrollDrag.Start();
    }
    internal TileSlot? InsertAt(Native.Pt screen,bool sameTile=false)=>
        InsertAt(surface.PointFromScreen(new Point(screen.X,screen.Y)),sameTile);
    internal TileSlot? InsertAt(Point p,bool sameTile=false){
        int tab=TabAt(p);
        if(tab>=0){
            ClearInsertion();
            MarkDropTab(tab);
            return null;
        }
        MarkDropTab(-1);
        // An incoming item follows the destination's automatic order. Only
        // dragging within this tile can override that order on a real move.
        if((!sameTile&&Tile.Sort!=0)||Tile.Folded||!surface.IsVisible||
           scroll.Template.FindName("PART_ScrollContentPresenter",scroll) is not FrameworkElement view||
           view.ActualHeight<1){ClearInsertion();return null;}
        insertPoint=(p,sameTile);
        var bounds=new Rect(view.TranslatePoint(new Point(),surface),view.RenderSize);
        double zone=Math.Min(22,bounds.Height/4);
        AutoScroll(p.Y>=0&&p.Y<bounds.Top+zone&&scroll.VerticalOffset>0?-12:
            p.Y>bounds.Bottom-zone&&scroll.VerticalOffset<scroll.ScrollableHeight?12:0);
        double y=Platform.Clamp(p.Y,bounds.Top,bounds.Bottom-.1);
        int count=items.Children.Count;
        if(count>0&&items.Children[count-1] is not IconCard)count--; // empty/overflow caption
        if(count==0){
            ShowCaret(bounds.Left,bounds.Top,Math.Min(52,bounds.Height));
            return null;
        }
        // WrapPanel lays the cards out in reading order. Search their actual
        // bounds so DPI, margins, scrolling and a short last row all agree.
        Rect BoxAt(int i){
            var item=(IconCard)items.Children[i];
            var origin=item.TranslatePoint(new Point(),surface);
            var margin=item.Margin;
            return new(origin.X-margin.Left,origin.Y-margin.Top,
                item.ActualWidth+margin.Left+margin.Right,item.ActualHeight+margin.Top+margin.Bottom);
        }
        int lo=0,hi=count;
        while(lo<hi){
            int mid=(lo+hi)/2;
            var r=BoxAt(mid);
            if(y>=r.Bottom||y>=r.Top&&p.X>=r.Left+r.Width/2)lo=mid+1;
            else hi=mid;
        }
        // The end of one row and the start of the next are the same slot.
        // Draw the caret on the row under the pointer.
        bool after=lo==count||lo>0&&BoxAt(lo).Top>y;
        int index=after?lo-1:lo;
        var box=BoxAt(index);
        var x=Platform.Clamp(after?box.Right:box.Left,bounds.Left,bounds.Right);
        double top=Math.Max(bounds.Top,box.Top),bottom=Math.Min(bounds.Bottom,box.Bottom);
        ShowCaret(x,top,Math.Max(0,bottom-top));
        return new TileSlot(((IconCard)items.Children[index]).Path,after);
    }
    void ShowCaret(double x,double top,double height){
        double h=Math.Max(4,height-12);
        Canvas.SetLeft(insertion,x-insertion.Width/2);
        Canvas.SetTop(insertion,top+(height-h)/2);
        insertion.Height=h;
        insertion.Visibility=Visibility.Visible;
    }
    internal bool Reorder(string[] paths,TileSlot? slot){
        if(slot==null||paths.Length==0)return false;
        var cards=Cards.ToList();
        var visible=cards.Select(c=>c.Path).ToList();
        int at=slot.Value.Index(visible);
        if(at<0)return false;
        var selected=new HashSet<string>(paths,StringComparer.OrdinalIgnoreCase);
        var moving=cards.Where(c=>selected.Contains(c.Path)).ToList();
        if(moving.Count!=selected.Count)return false;
        // Remove the selection before inserting. This also handles dropping
        // between two selected items and dragging a noncontiguous selection.
        at-=visible.Take(at).Count(selected.Contains);
        var order=visible.Where(p=>!selected.Contains(p)).ToList();
        order.InsertRange(at,moving.Select(c=>c.Path));
        if(order.SequenceEqual(visible))return false;
        if(Tile.Mapped){
            Tile.MappedOrder=order.Select(p=>Path.GetFileName(p)!).ToArray();
        }else{
            var shown=new HashSet<string>(visible,StringComparer.OrdinalIgnoreCase);
            var stored=Tile.Paths.Where(shown.Contains).ToArray();
            if(stored.Length!=visible.Count||!shown.SetEquals(stored))return false;
            if(Tile.Sort==0&&!stored.SequenceEqual(visible,StringComparer.OrdinalIgnoreCase))return false;
            if(Tile.Sort!=0&&visible.Count==500&&Tile.PagePaths.Skip(500).Any()){
                // The first 500 sorted items may be scattered throughout an
                // imported layout. Keep them visible when switching to manual.
                order.AddRange(Tile.PagePaths.Where(path=>!shown.Contains(path)));
                for(int i=0,j=0;i<Tile.Paths.Count;i++)
                    if(Tile.Tabs==null||Tile.Tabs.PageAt(i)==Tile.ActiveTab)Tile.Paths[i]=order[j++];
            }else{
                // Leave offline references in their existing slots.
                for(int i=0,j=0;i<Tile.Paths.Count;i++)
                    if(shown.Contains(Tile.Paths[i]))Tile.Paths[i]=order[j++];
            }
        }
        Tile.Sort=0;
        // Keep image sources, selection, scroll offset and all other windows intact.
        var movedViews=iconViews.Where(v=>selected.Contains(v.Card.Path)).ToArray();
        iconViews.RemoveAll(v=>selected.Contains(v.Card.Path));
        iconViews.InsertRange(at,movedViews);
        foreach(var card in moving)items.Children.Remove(card);
        foreach(var card in moving)items.Children.Insert(at++,card);
        // A drag across the viewport boundary can change which images are
        // needed even though the scroll offset and number of items are unchanged.
        if(loadedIcons.End-loadedIcons.Start<iconViews.Count){
            for(int i=0;i<iconViews.Count;i++)
                if(i<loadedIcons.Start||i>=loadedIcons.End)Files.ReleaseIcon(iconViews[i].Image);
            loadedIcons=default;
            QueueIconUpdate();
        }
        Manager.Changed();
        return true;
    }
}
