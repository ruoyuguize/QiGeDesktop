namespace QiGe;

internal sealed partial class TileWindow {
    double CardSize=>Profile.FollowDesktopSize?
        Manager.DesktopIconPixels/VisualTreeHelper.GetDpi(this).DpiScaleX:Profile.IconSize;
    double CardWidth(double size)=>Math.Max(74,size+(Profile.FollowDesktopSize?20:30));

    // A DPI, desktop icon size or overlay change does not change membership.
    // In particular, do not block a visible tile on a fresh network scan.
    internal void IconOptionsChanged(){
        if(closed||CardCount==0)return;
        if(itemEdit!=null){refreshAfterEdit=true;return;}
        SizeCards(CardSize);
        checkVisibleIcons=true;
        QueueIconUpdate();
    }

    void SizeCard(IconCard card,double size){
        var image=card.Image;
        if(image.Parent is Grid icon){icon.Width=size+4;icon.Height=size+2;}
        image.Width=image.Height=size;
        card.Width=CardWidth(size);
        // Reserve icon, gap, two lines and padding even outside the viewport.
        card.Height=size+2+2+IconLabel.TwoLines+card.Padding.Top+card.Padding.Bottom;
    }
    void SizeCards(double size){
        if(CardCount==0)return;
        var first=CardAt(0);
        if(first.Image.Width==size&&first.Width==CardWidth(size))return;
        CancelSlowRename();HideIconName();
        foreach(var card in Cards)SizeCard(card,size);
        checkVisibleIcons=true;
    }

    // Preserve the untouched prefix and suffix in the live WrapPanel. Even in
    // a complete resort, reuse the controls bound to the same exact paths.
    // Event handlers capture their path, so never retarget a card on rename.
    void UpdateCards(string[] files,bool overflow){
        int count=Math.Min(files.Length,500),old=CardCount;
        double size=CardSize;
        SizeCards(size);
        bool Same(IconCard card,string path)=>card.Path==path&&
            (!path.StartsWith("::",StringComparison.Ordinal)||card.DisplayName==Files.Title(path));
        int first=0,tail=0;
        while(first<old&&first<count&&Same(CardAt(first),files[first]))first++;
        while(tail<old-first&&tail<count-first&&Same(CardAt(old-tail-1),files[count-tail-1]))tail++;
        int removed=old-first-tail,added=count-first-tail;

        if(notice!=null&&(old==0||!overflow)){
            items.Children.Remove(notice);notice=null;
        }
        if(removed!=0||added!=0){
            CancelSlowRename();HideIconName();ClearInsertion();EndBand(true);
            Dictionary<string,IconCard>? reuse=null;
            HashSet<string>? selected=null;
            if(removed!=0){
                reuse=new(removed,StringComparer.Ordinal);
                for(int i=first;i<first+removed;i++){
                    var card=CardAt(i);
                    reuse[card.Path]=card;
                    if(card.Marked)(selected??=new(StringComparer.OrdinalIgnoreCase)).Add(card.Path);
                }
                items.Children.RemoveRange(first,removed);
            }
            for(int i=first;i<first+added;i++){
                var path=files[i];
                IconCard card;
                if(reuse!=null&&reuse.TryGetValue(path,out var existing)&&Same(existing,path)){
                    card=existing;
                    reuse.Remove(path);
                }else{
                    card=Entry(path,Files.Title(path),size);
                    if(selected?.Contains(path)==true)card.Mark(true);
                }
                items.Children.Insert(i,card);
            }
            if(reuse!=null){
                foreach(var card in reuse.Values){
                    Files.ReleaseIcon(card.Image);
                    if(FocusManager.GetFocusedElement(this)==card)FocusManager.SetFocusedElement(this,null);
                }
            }
            if(pivot!=null)pivot=Cards.FirstOrDefault(c=>Profile.Eq(c.Path,pivot))?.Path;
            CardsMoved();
        }else{
            // A shortcut can change its target or overlay without changing its name.
            checkVisibleIcons=true;
            QueueIconUpdate();
        }
        if(overflow&&notice==null){
            notice=Caption("当前显示前 500 项，请通过设置中心查找。",12);
            items.Children.Add(notice);
        }
    }

    void CardsMoved(){
        int count=CardCount;
        // Prepare a small initial screen before layout. Other rows are built
        // on demand from actual viewport geometry, not guessed column counts.
        for(int i=0;i<Math.Min(24,count);i++)PrepareCard(CardAt(i));
        if(loadedIcons.End>0){
            int end=Math.Min(loadedIcons.End,count);
            loadedIcons=(Math.Min(loadedIcons.Start,end),end);
            for(int i=0;i<count;i++)
                if(i<loadedIcons.Start||i>=end)Files.ReleaseIcon(CardAt(i).Image);
        }
        checkVisibleIcons=true;
        QueueIconUpdate();
    }
}
