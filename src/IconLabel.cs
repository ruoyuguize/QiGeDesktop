namespace QiGe;

internal static class IconLabel {
    // A tile's WrapPanel reserves the same space for short and long names.
    internal static void Format(TextBlock label){
        label.TextWrapping=TextWrapping.Wrap;
        label.TextTrimming=TextTrimming.CharacterEllipsis;
        label.TextAlignment=TextAlignment.Center;
        label.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
        label.FontSize=12;
        label.LineHeight=16;
        label.Height=label.MaxHeight=33;
    }
    internal static TextBlock? Expanded(TextBlock caption){
        if(caption.ActualWidth<=0||caption.ActualHeight<=0)return null;
        var text=new TextBlock{
            Text=caption.Text,FontFamily=caption.FontFamily,FontSize=caption.FontSize,
            FontWeight=caption.FontWeight,Foreground=caption.Foreground,
            TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,
            LineHeight=caption.LineHeight,LineStackingStrategy=caption.LineStackingStrategy,
            Language=caption.Language,FlowDirection=caption.FlowDirection
        };
        TextOptions.SetTextFormattingMode(text,TextOptions.GetTextFormattingMode(caption));
        text.Measure(new Size(caption.ActualWidth,double.PositiveInfinity));
        return text.DesiredSize.Height>caption.ActualHeight+.5?text:null;
    }
    internal static void BindToolTip(IconCard item,TextBlock caption){
        item.ToolTip=item.Path;
        System.Windows.Automation.AutomationProperties.SetName(item,caption.Text);
        item.ToolTipOpening+=(sender,_)=>PrepareTip((IconCard)sender);
    }
    internal static TextBlock? CaptionOf(IconCard item)=>
        (item.Child as Panel)?.Children.OfType<TextBlock>().FirstOrDefault();
    // Build rich tips only for items the user actually hovers over.
    internal static void PrepareTip(IconCard item){
        if(item.ToolTip is ToolTip||
            CaptionOf(item) is not {} caption||Expanded(caption)==null)return;
        var name=Txt(caption.Text,12,Ink,true);
        var body=Stack(name);
        if(!item.Path.StartsWith("::",StringComparison.Ordinal))
            body.Children.Add(Txt(item.Path,12,Muted).Gap(3));
        body.MaxWidth=360;
        item.ToolTip=new ToolTip{Content=body,Background=Brushes.White,Padding=M(9,6,9,6),
            IsHitTestVisible=false,Focusable=false};
    }
}

internal sealed partial class TileWindow {
    readonly Canvas selectionOverlay=new(){IsHitTestVisible=false,ClipToBounds=true};
    IconCard? nameOwner;
    TextBlock? replacedCaption;
    Border? namePlate;
    Popup? namePopup;
    void BindIconName(){
        PreviewMouseDown+=(_,_)=>HideIconName();
        PreviewDragEnter+=(_,_)=>HideIconName();
        scroll.ScrollChanged+=(_,_)=>HideIconName();
        surface.IsVisibleChanged+=(_,_)=>{if(!surface.IsVisible)HideIconName();};
        IsVisibleChanged+=(_,_)=>{if(!IsVisible)HideIconName();};
        Deactivated+=(_,_)=>HideIconName();
        LocationChanged+=(_,_)=>HideIconName();
        SizeChanged+=(_,_)=>HideIconName();
        Closed+=(_,_)=>HideIconName();
    }
    static void SuppressPath(object sender,ToolTipEventArgs e)=>e.Handled=true;
    void NameUnloaded(object sender,RoutedEventArgs e)=>HideIconName();
    void NameLostFocus(object sender,KeyboardFocusChangedEventArgs e)=>HideIconName();
    void HideIconName(){
        if(nameOwner==null)return;
        nameOwner.Unloaded-=NameUnloaded;
        nameOwner.LostKeyboardFocus-=NameLostFocus;
        nameOwner.ToolTipOpening-=SuppressPath;
        nameOwner=null;
        replacedCaption?.ClearValue(OpacityProperty);
        replacedCaption=null;
        if(namePopup!=null){
            namePopup.IsOpen=false;namePopup.Child=null;namePopup.PlacementTarget=null;
            namePopup=null;
        }else if(namePlate!=null)selectionOverlay.Children.Remove(namePlate);
        namePlate=null;
    }
    // Reveal only on a completed click. Keep the fixed card dimensions and
    // do not shift the wrap panel, its scroll extent, or the insertion slots.
    internal void RevealIconName(IconCard item){
        HideIconName();
        if(closed||menu||busy||editing||itemEdit!=null||Tile.Folded||!item.IsVisible||!item.Marked||
           Cards.Any(c=>c!=item&&c.Marked)||IconLabel.CaptionOf(item) is not {} caption||
           IconLabel.Expanded(caption) is not {} full)return;
        nameOwner=item;
        item.Unloaded+=NameUnloaded;item.LostKeyboardFocus+=NameLostFocus;
        item.ToolTipOpening+=SuppressPath;
        // Keep the first two lines at the exact same position, wrapping at
        // the card width. Only extremely long names need a wider column.
        double textWidth=caption.ActualWidth;
        while(full.DesiredSize.Height>8*full.LineHeight&&textWidth<360){
            textWidth=Math.Min(360,textWidth*1.5);
            full.Measure(new Size(textWidth,double.PositiveInfinity));
        }
        full.Width=textWidth;
        var plate=namePlate=new Border{
            Child=full,Padding=M(item.Padding.Left,2,item.Padding.Right,4),
            CornerRadius=new CornerRadius(4),IsHitTestVisible=false,
            Background=NameBackground()
        };
        plate.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        var size=plate.DesiredSize;
        var origin=caption.TranslatePoint(new Point(caption.ActualWidth/2,0),selectionOverlay);
        double x=origin.X-size.Width/2,y=origin.Y-plate.Padding.Top;
        var bounds=new Rect(selectionOverlay.RenderSize);
        if(scroll.Template.FindName("PART_ScrollContentPresenter",scroll) is FrameworkElement view)
            bounds.Intersect(new Rect(view.TranslatePoint(new Point(),selectionOverlay),view.RenderSize));
        replacedCaption=caption;caption.Opacity=0;
        if(!bounds.IsEmpty&&bounds.Width>=size.Width&&y>=bounds.Top&&y+size.Height<=bounds.Bottom){
            Canvas.SetLeft(plate,Platform.Clamp(x,bounds.Left,bounds.Right-size.Width));
            Canvas.SetTop(plate,y);
            selectionOverlay.Children.Add(plate);
            return;
        }
        // At a clipped edge, use the same caption anchor without moving the
        // row between clicks. WPF keeps the fallback within the screen.
        var popup=namePopup=new Popup{
            PlacementTarget=caption,Placement=PlacementMode.Relative,Child=plate,
            HorizontalOffset=(caption.ActualWidth-size.Width)/2,VerticalOffset=-plate.Padding.Top,
            AllowsTransparency=true,StaysOpen=true,Focusable=false,IsHitTestVisible=false
        };
        popup.Opened+=(_,_)=>{
            if(PresentationSource.FromVisual(plate) is HwndSource source)
                Native.DesktopWindow(source.Handle,passThrough:true);
        };
        popup.IsOpen=true;
    }
    Brush NameBackground(){
        // Match the selected card's white wash, but obscure any icon in the
        // row below. A pale, low-opacity tile can still be using white text.
        var c=B(Profile.ColorOf(Tile)).Color;
        if(ink=="#FFFFFF"&&OnColor(Profile.ColorOf(Tile))!="#FFFFFF")c=B(Ink).Color;
        byte Selected(byte channel)=>(byte)(40+channel*215/255);
        var brush=new SolidColorBrush(Color.FromRgb(Selected(c.R),Selected(c.G),Selected(c.B)));
        brush.Freeze();return brush;
    }
}
