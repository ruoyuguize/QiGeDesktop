namespace QiGe;

// Hover and persistent selection share a single fill, including when both apply.
internal sealed class IconCard:Border {
    internal readonly string Path;
    internal readonly string DisplayName;
    internal readonly Image Image=new(){Stretch=Stretch.Uniform,SnapsToDevicePixels=true};
    internal TextBlock? Caption;
    internal bool Marked {get;private set;}
    static readonly Brush Fill=B("#28FFFFFF");
    internal IconCard(string path,string name){
        Path=path;DisplayName=name;
        Padding=new(5);Margin=new(1,3,1,3);CornerRadius=new(7);
        Background=Brushes.Transparent;Focusable=true;FocusVisualStyle=null;
        MouseEnter+=(_,_)=>Background=Fill;
        MouseLeave+=(_,_)=>Paint();
    }
    internal void Mark(bool value){
        if(Marked==value)return;
        Marked=value;Paint();
    }
    void Paint()=>Background=Marked||IsMouseOver?Fill:Brushes.Transparent;
    internal static Border SelectionBox()=>new(){
        Background=Fill,BorderBrush=B("#9AFFFFFF"),BorderThickness=new(1),CornerRadius=new(5),
        IsHitTestVisible=false
    };
}

internal sealed partial class Manager {
    TileWindow? selectedPane;
    internal void SelectPane(TileWindow? pane){
        if(pane==selectedPane)return;
        selectedPane?.ClearIcons();
        selectedPane=pane;
    }
    internal void ForgetPane(TileWindow pane){
        if(selectedPane==pane)SelectPane(null);
    }
}

internal sealed partial class TileWindow {
    internal IEnumerable<IconCard> Cards=>items.Children.OfType<IconCard>();
    string? pivot;
    readonly Border band=IconCard.SelectionBox();
    Point bandStart;
    ModifierKeys bandKeys;
    HashSet<string>? bandBefore;
    internal string[] SelectedPaths()=>Cards.Where(c=>c.Marked).Select(c=>c.Path).ToArray();
    internal void ClearIcons(){
        CancelSlowRename();
        HideIconName();
        EndBand(false);
        pivot=null;
        foreach(var card in Cards)card.Mark(false);
    }
    internal void SelectOnly(IconCard item){
        HideIconName();
        Manager.SelectPane(this);
        foreach(var card in Cards)card.Mark(card==item);
        pivot=item.Path;
    }
    internal bool PressIcon(IconCard item,ModifierKeys keys){
        HideIconName();
        Manager.SelectPane(this);
        bool control=(keys&ModifierKeys.Control)!=0;
        if((keys&ModifierKeys.Shift)!=0){
            var cards=Cards.ToArray();
            int a=Array.FindIndex(cards,c=>c.Path==pivot),b=Array.IndexOf(cards,item);
            if(a<0){a=b;pivot=item.Path;}
            for(int i=0;i<cards.Length;i++)
                cards[i].Mark((control&&cards[i].Marked)||(i>=Math.Min(a,b)&&i<=Math.Max(a,b)));
        }else if(control){
            item.Mark(!item.Marked);pivot=item.Path;
        }else if(!item.Marked)SelectOnly(item);
        else return Cards.Any(c=>c!=item&&c.Marked);
        return false;
    }
    internal string[] SelectionFor(IconCard item){
        HideIconName();
        if(!item.Marked)SelectOnly(item);
        return SelectedPaths();
    }
    void BindSelection(){
        var overlay=selectionOverlay;
        band.Visibility=Visibility.Collapsed;
        overlay.Children.Add(band);Grid.SetRow(overlay,1);frame.Children.Add(overlay);
        BindInsertion(overlay);
        BindIconName();
        // The ScrollViewer can handle bubbling mouse events on its own.
        // Only take blank space. Leave icons and scrollbar gestures alone.
        surface.Focusable=true;surface.FocusVisualStyle=null;
        surface.PreviewMouseLeftButtonDown+=(_,e)=>{
            for(var v=e.OriginalSource as DependencyObject;v is Visual&&v!=surface;v=VisualTreeHelper.GetParent(v))
                if(v is IconCard or ScrollBar)return;
            if(Mouse.Captured!=null)return;
            Activate();surface.Focus();
            if(!surface.CaptureMouse())return;
            BeginBand(e.GetPosition(surface),Keyboard.Modifiers);
            e.Handled=true;
        };
        surface.MouseMove+=(_,e)=>{
            if(bandBefore==null)return;
            if(e.LeftButton!=MouseButtonState.Pressed){EndBand(true);return;}
            UpdateBand(e.GetPosition(surface));
        };
        surface.MouseLeftButtonUp+=(_,e)=>{
            if(bandBefore==null)return;
            UpdateBand(e.GetPosition(surface));EndBand(false);e.Handled=true;
        };
        surface.LostMouseCapture+=(_,_)=>EndBand(true);
        surface.IsVisibleChanged+=(_,_)=>{if(!surface.IsVisible)EndBand(true);};
        PreviewKeyDown+=(_,e)=>{
            if(itemEdit!=null||editing||Keyboard.FocusedElement is TextBoxBase)return;
            var mods=Keyboard.Modifiers;
            if(!e.Handled&&e.Key==Key.Tab&&Tile.Tabs!=null&&!Tile.Folded&&!IsBusy&&Mouse.Captured==null&&
               (mods==ModifierKeys.Control||mods==(ModifierKeys.Control|ModifierKeys.Shift))){
                e.Handled=true;CycleTab(mods.HasFlag(ModifierKeys.Shift));return;
            }
            if(HandleItemKey(e))return;
            if(e.Key==Key.Delete){Manager.OnIconKey(this,e);return;}
            if(e.Key!=Key.Escape||editing||menu)return;
            if(bandBefore!=null)EndBand(true);
            else if(Mouse.Captured==null)ClearIcons();
            else return; // The icon drag has its own Escape handler.
            e.Handled=true;
        };
    }
    void BeginBand(Point start,ModifierKeys keys){
        Manager.SelectPane(this);
        pending.Stop();
        bandStart=start;bandKeys=keys;
        bandBefore=new HashSet<string>(SelectedPaths(),StringComparer.OrdinalIgnoreCase);
        if((keys&(ModifierKeys.Control|ModifierKeys.Shift))==0)
            foreach(var card in Cards)card.Mark(false);
    }
    void UpdateBand(Point point){
        if(bandBefore==null)return;
        var rect=new Rect(bandStart,point);
        if(band.Visibility!=Visibility.Visible&&rect.Width<4&&rect.Height<4)return;
        rect.Intersect(new Rect(surface.RenderSize));
        if(rect.IsEmpty)return;
        Canvas.SetLeft(band,rect.Left);Canvas.SetTop(band,rect.Top);
        band.Width=Math.Max(1,rect.Width);band.Height=Math.Max(1,rect.Height);
        band.Visibility=Visibility.Visible;
        // Rows scrolled out of view can extend behind the viewport padding.
        if(scroll.Template.FindName("PART_ScrollContentPresenter",scroll) is FrameworkElement view)
            rect.Intersect(new Rect(view.TranslatePoint(new Point(),surface),view.RenderSize));
        foreach(var card in Cards){
            var bounds=new Rect(card.TranslatePoint(new Point(),surface),card.RenderSize);
            bool hit=!rect.IsEmpty&&bounds.Right>rect.Left&&bounds.Left<rect.Right&&
                bounds.Bottom>rect.Top&&bounds.Top<rect.Bottom;
            card.Mark(QiGe.Manager.InSelection(bandBefore.Contains(card.Path),hit,bandKeys));
        }
    }
    void EndBand(bool cancel){
        if(bandBefore==null)return;
        if(cancel){
            foreach(var card in Cards)card.Mark(bandBefore.Contains(card.Path));
        }else pivot=Cards.FirstOrDefault(c=>c.Marked)?.Path;
        bandBefore=null;band.Visibility=Visibility.Collapsed;
        if(surface.IsMouseCaptured)surface.ReleaseMouseCapture();
        Schedule();
    }
}
