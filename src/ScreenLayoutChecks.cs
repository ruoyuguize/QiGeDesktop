#if QIGE_CHECKS
namespace QiGe;

internal static class ScreenLayoutChecks {
    internal static void Run(Action<bool,string> expect){
        var panel=new LayoutDisplay("A","monitor-a",0,0,1920,1080,96,true);
        var left=new LayoutDisplay("B","monitor-b",-2560,-200,2560,1440,144,false);
        var dual=new[]{left,panel};
        var single=new[]{panel};
        var box=new Tile{Screen="B",X=38,Y=55,Width=318,Height=230,ReferenceWorkHeight=975};
        var second=new Tile{Screen="A",X=1561,Y=24,Width=319,Height=276};
        var both=new[]{box,second};
        var book=new ScreenLayoutBook();
        expect(!book.Restore(dual,both)&&book.Remember(dual,both)&&!book.Remember(dual,both)&&book.Layouts.Count==1,
            "首次使用记录双屏位置，已有布局和重复保存不产生新快照");
        expect(book.Restore(single,both)&&box.Screen=="A"&&box.ReferenceWorkWidth==1707&&second.X==1561,
            "首次断开负坐标副屏时将对应格子移到主屏，保留原双屏快照");
        box.X=303;box.Y=108;box.Width=420;box.Height=305;
        box.Title="已重命名";box.Locked=true;box.Folded=true;box.Paths.Add(@"C:\test\only-in-layout.txt");
        second.X=500;
        book.Remember(single,both);
        var path=Path.Combine(Store.Dir,"screen-fixture","screen-layouts.json");
        book.Save(path);
        book=ScreenLayoutBook.Read(path);
        var reversed=new[]{second,box};
        expect(book.Restore(dual,reversed)&&box is {Screen:"B",X:38,Y:55,Width:318,Height:230,ReferenceWorkHeight:975}
            &&second is {Screen:"A",X:1561,Y:24}&&box.Locked&&box.Folded&&box.Title=="已重命名"&&box.Paths.Count==1
            &&!File.ReadAllText(path).Contains("only-in-layout"),
            "记忆按格子 ID 还原双屏位置和大小，保留锁定、收起和文件，不在快照保存文件路径");
        book.Remember(dual,reversed);
        var renumbered=new[]{left with{Name="A"},panel with{Name="B"}};
        expect(book.Restore(renumbered,reversed)&&box.Screen=="A"&&second.Screen=="B"&&box.X==38&&second.X==1561,
            "显示器设备名称互换后仍按物理面板和坐标识别");
        book.Remember(renumbered,reversed);
        var added=new Tile{Screen="B",X=191,Y=486};
        expect(book.Restore(single,new[]{box,added})&&box is {Screen:"A",X:303,Y:108,Width:420,Height:305}&&
            added is {X:191,Y:486}&&book.Layouts.Count==2,
            "再次切回单屏恢复单屏布局，新增格子保留原坐标，已删除的格子不会重建");
        book.Remember(single,new[]{box,added});
        box.X=712;
        expect(!book.Restore(single,new[]{box,added})&&box.X==712,
            "相同屏幕重启优先采用主布局中的最新修改");
        var otherMode=new[]{panel with{Dpi=144}};
        book.Remember(otherMode,new[]{box});
        book.Remember(new[]{panel with{Width=2560,Height=1440}},new[]{box});
        book.Remember(new[]{panel with{Panel="different-panel"}},new[]{box});
        book.Remember(new[]{panel,left with{X=1920}},new[]{box});
        expect(book.Layouts.Count==6,"缩放、分辨率、物理面板和左右排列分别记忆，任务栏工作区不进入识别条件");
        var row=new[]{new Tile{X=900,Y=24,Width=318},new Tile{X=1229,Y=24,Width=321},new Tile{X=1561,Y=24,Width=327}};
        var narrow=new ScreenLayoutBook();
        narrow.Remember(single,row);
        narrow.Restore(new[]{panel with{Width=1366}},row);
        var projection=new WorkAreaProjection();
        var area=new System.Drawing.Rectangle(0,0,1366,720);
        var placed=row.Select(t=>TileAlignment.Resolve(t,area,1,projection.OffsetFor(t,row,"A",area,1))).ToArray();
        expect(placed[1].Left-placed[0].Right==11&&placed[2].Left-placed[1].Right==11&&placed[2].Right==1334,
            "首次切换窄屏时整行保持原有间距和右边距，不在右边缘相互堆叠");
        var delay=new ScreenLayoutDelay();
        delay.Restart(500);delay.Restart(1800);
        bool unstable=delay.Pending&&!delay.Ready(2100)&&delay.Ready(3300);
        delay.Clear();
        expect(unstable&&!delay.Pending&&!delay.Ready(3400),
            "短时插拔重复计时，屏幕切换期间不采集临时坐标");
        book.Enabled=false;box.X=123;
        expect(!book.Remember(single,both)&&!book.Restore(single,both)&&box.X==123,
            "关闭多屏记忆后保留当前布局及既有快照");
        book.Save(path);
        expect(!ScreenLayoutBook.Read(path).Enabled&&ScreenLayoutBook.Read(path+".bak").Layouts.Count==2,
            "多屏开关单独持久化并保留前一版有效记录");
        book.Enabled=true;
        for(int i=0;i<20;i++)book.Remember(new[]{panel with{Width=2000+i}},both);
        expect(book.Layouts.Count==ScreenLayoutBook.Limit&&book.Layouts[0].Displays[0].Width==2019&&
            !book.Remember(Array.Empty<LayoutDisplay>(),both)&&!book.Remember(new[]{panel with{Dpi=0}},both),
            "最多保留最近十二个有效屏幕组合，不接受零屏或未初始化的 DPI");
    }
}
#endif
