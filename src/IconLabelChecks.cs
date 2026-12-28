#if QIGE_CHECKS
namespace QiGe;

internal static class IconLabelChecks {
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]
    static extern nint GetStyle(nint hwnd,int index);
    internal static bool PassesInput(nint hwnd){
        const int required=0x08000020; // WS_EX_NOACTIVATE | WS_EX_TRANSPARENT
        return Native.IsDesktopTool(hwnd)&&(GetStyle(hwnd,-20)&required)==required;
    }
    // Render just the label, independently of the grid background and the icon.
    static bool HasSecondLine(TextBlock text){
        int width=(int)Math.Ceiling(text.ActualWidth),height=(int)Math.Ceiling(text.ActualHeight);
        if(width<1||height<1)return false;
        var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())dc.DrawDrawing(VisualTreeHelper.GetDrawing(text));
        bitmap.Render(visual);
        var pixels=new byte[width*height*4];
        bitmap.CopyPixels(pixels,width*4,0);
        for(int i=(int)Math.Ceiling(text.LineHeight*1.2)*width*4+3;i<pixels.Length;i+=4)
            if(pixels[i]>100)return true;
        return false;
    }
    internal static async Task Run(string work,string output,Action<bool,string> expect){
        using var manager=new Manager(null,true);
        var config=manager.Config=new Profile{FollowDesktopSize=false,IconSize=38,AutoFold=false};
        var tile=config.NewGroup("两行名称");
        tile.Width=350;tile.Height=190;
        var dir=Directory.CreateDirectory(Path.Combine(work,"两行名称")).FullName;
        foreach(string name in new[]{"短.txt","项目进度.txt","长文件名超过两行应当省略.txt"}){
            var path=Path.Combine(dir,name);
            File.WriteAllText(path,name);tile.Paths.Add(path);
        }
        string link=Path.Combine(dir,"栖格桌面测试快捷方式.lnk");
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true)!)!;
        dynamic shortcut=shell.CreateShortcut(link);
        shortcut.TargetPath=tile.Paths[0];shortcut.IconLocation=Native.Exe+",0";shortcut.Save();
        tile.Paths.Add(link);
        var w=new TileWindow(tile,config,manager);
        try{
            w.Show();w.Place();w.UpdateLayout();
            var cards=w.Cards.ToArray();
            var labels=cards.Select(c=>Checks.Children<TextBlock>(c).Single()).ToArray();
            var images=cards.Select(c=>Checks.Children<Image>(c).Single()).ToArray();
            for(int i=0;i<50&&images.Any(img=>img.Source==null);i++)await Task.Delay(40);
            w.UpdateLayout();
            expect(!HasSecondLine(labels[0])&&HasSecondLine(labels[1])&&HasSecondLine(labels[2])&&
                labels[2].TextTrimming==TextTrimming.CharacterEllipsis&&labels[2].Text==Path.GetFileName(tile.Paths[2]),
                "短名称保持单行，较长名称渲染第二行，超长名称保留原名并使用省略号");
            expect(cards.All(c=>c.ActualHeight==cards[0].ActualHeight)&&
                labels.All(t=>t.ActualHeight>=t.LineHeight*2&&t.ActualHeight<t.LineHeight*3),
                "格内长短标题都保留两行空间，插入光标与各行对齐");
            var icon=await Files.IconAsync(link,48);
            var arrow=await Files.IconAsync(link,48,true);
            expect(images.All(i=>i.Source is BitmapSource {IsFrozen:true})&&
                icon is BitmapSource {PixelWidth:48}&&arrow is BitmapSource {PixelWidth:48}&&
                !ReferenceEquals(arrow,icon)&&ReferenceEquals(arrow,await Files.IconAsync(link,48,true))&&
                ReferenceEquals(icon,await Files.IconAsync(link,48))&&await Files.IconAsync(DesktopOrder.Computer,48)!=null,
                "格内文件、带自定义资源的快捷方式与系统项目读取原生图标，显示与隐藏小箭头各自缓存");
            SavePicture((FrameworkElement)w.Content,Path.Combine(output,"two-line-icons.png"));
            w.CheckExpandedName(cards,labels,output,expect);
        }finally{w.Close();}
    }
}

internal sealed partial class TileWindow {
    internal void CheckExpandedName(IconCard[] cards,TextBlock[] labels,string output,Action<bool,string> expect){
        void Click(IconCard card){
            foreach(var ev in new[]{MouseLeftButtonDownEvent,MouseLeftButtonUpEvent}){
                var e=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=ev};
                card.RaiseEvent(e);
            }
            UpdateLayout();
        }
        Click(cards[0]);
        expect(cards[0].Marked&&namePlate==null,"短名称单击只显示选择高亮");
        IconLabel.PrepareTip(cards[0]);IconLabel.PrepareTip(cards[2]);
        expect(cards[0].ToolTip as string==cards[0].Path&&
            cards[2].ToolTip is ToolTip{Content:StackPanel info,IsHitTestVisible:false,Focusable:false}&&
            info.Children[0] is TextBlock title&&title.Text==labels[2].Text&&
            info.Children[1] is TextBlock path&&path.Text==cards[2].Path,
            "悬停时为截断名称显示全名和路径，短名称保留原路径提示");
        var before=cards.Select(c=>c.TranslatePoint(new Point(),surface)).ToArray();
        var origin=labels[2].TranslatePoint(new Point(),surface);
        double extent=scroll.ExtentHeight;
        Click(cards[2]);
        expect(namePlate is {IsVisible:true,IsHitTestVisible:false,Child:TextBlock full}&&namePopup==null&&
            full.Text==labels[2].Text&&full.TextTrimming==TextTrimming.None&&full.ActualHeight>=3*full.LineHeight-1&&
            Math.Abs(full.ActualWidth-labels[2].ActualWidth)<1.1&&
            (full.TranslatePoint(new Point(),surface)-origin).Length<1.5&&
            full.Foreground==labels[2].Foreground&&scroll.ExtentHeight==extent&&
            before.SequenceEqual(cards.Select(c=>c.TranslatePoint(new Point(),surface)))&&
            !cards[2].IsMouseCaptured&&labels[2].Opacity==0,"单击选中的长名称沿原列向下展开，图标、滚动范围与插入位置不变");
        SavePicture((FrameworkElement)Content,Path.Combine(output,"selected-icon-name.png"));
        SelectionFor(cards[2]);
        expect(namePlate==null&&cards[2].Marked&&labels[2].Opacity==1,"右键或拖动还原两行名称，保留选中项");
        cards[1].Mark(true);
        RevealIconName(cards[2]);
        expect(namePlate==null&&labels[2].Opacity==1,"多选时保留两行名称，避免各项相互遮挡");
        cards[1].Mark(false);
        var name=labels[2].Text;
        labels[2].Text=new string('名',251)+".txt";UpdateLayout();
        RevealIconName(cards[2]);
        expect(namePopup is {IsOpen:true,IsHitTestVisible:false,Focusable:false}&&
            namePlate?.Child is TextBlock longText&&longText.Text.Length==255&&longText.TextTrimming==TextTrimming.None&&
            namePopup.PlacementTarget==labels[2]&&namePopup.Placement==PlacementMode.Relative&&
            PresentationSource.FromVisual(namePlate) is HwndSource source&&IconLabelChecks.PassesInput(source.Handle),
            "小格子中的 255 字符名称完整换行，临时标签不激活且鼠标穿透");
        ClearIcons();
        expect(namePopup==null&&namePlate==null&&SelectedPaths().Length==0&&labels[2].Opacity==1,
            "取消选择时释放名称窗口并恢复被替换的原始文本");
        labels[2].Text=name;
    }
}
#endif
