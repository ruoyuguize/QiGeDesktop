#if QIGE_CHECKS
namespace QiGe;

internal static class IconResourceChecks {
    internal static void Run(Action<bool,string> expect){
        int probes=0;
        double Top(int i){probes++;return (i/4)*100;}
        var first=TileWindow.IconRange(500,0,200,100,Top);
        expect(first==(0,12)&&probes<=20,
            "500 项四列格子首屏显示两行时只请求 12 张图标，定位无需逐项扫描");
        expect(TileWindow.IconRange(500,400,200,100,Top)==(12,28)&&
            TileWindow.IconRange(500,451.5,200,100,Top)==(12,32)&&
            TileWindow.IconRange(500,12300,200,100,Top)==(488,500)&&
            TileWindow.IconRange(500,400,0,100,Top)==(0,0),
            "滚动按实际视口预取上下各一行，覆盖半行、末页和零高度");

        // Never show an HWND, read a live desktop layout or modify a file.
        using var manager=new Manager(null,true);
        var config=manager.Config=new Profile{FollowDesktopSize=false,AutoFold=false};
        var tile=config.NewGroup("折叠与展开");
        tile.Folded=true;
        tile.Paths.Add(Native.Exe);
        var pane=new TileWindow(tile,config,manager);
        try{pane.CheckIconLifetime(expect);}
        finally{pane.Close();}
    }
}

internal sealed partial class TileWindow {
    internal void CheckIconLifetime(Action<bool,string> expect){
        expect(cardsDormant&&!Cards.Any(),"初始收起的格子延迟创建图标控件");
        Fold(false);
        var (card,image)=iconViews.Single();
        expect(card.Path==Native.Exe&&image.Source==null&&image.Tag==null,
            "展开时恢复分组，未显示窗口不触发图标解码");
        image.Source=new DrawingImage();
        image.Tag=Task.FromResult(image.Source);
        loadedIcons=(0,1);
        Fold(true);
        expect(Cards.Single()==card,"短暂折叠保留已构建的控件");
        ReleaseIdleCards();
        expect(image.Source==null&&image.Tag==null&&cardsDormant&&!Cards.Any()&&
            iconViews.Count==0&&captions.Count==0&&Tile.Paths.Single()==Native.Exe,
            "长时间收起解除图像与异步请求，清理控件但保留原路径");
        Fold(false);
        var restored=Cards.Single();
        restored.Mark(true);
        Fold(true);
        ReleaseIdleCards();
        Fold(false);
        expect(restored!=card&&restored.Marked&&Cards.Single()==restored,
            "展开重建后再次收起，保留当前选择和图标顺序");
    }
}
#endif
