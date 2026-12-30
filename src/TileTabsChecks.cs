#if QIGE_CHECKS
using System.Text.Json;

namespace QiGe;

internal static class TileTabChecks {
    internal static void Run(Action<bool,string> expect){
        var config=new Profile();
        var tile=config.NewGroup("工作");
        var mapped=config.NewGroup("映射",@"X:\QiGeTabTest");
        tile.Inbox=true;tile.Sort=2;
        config.Assign(tile,"a");config.Assign(tile,"b");
        expect(!JsonSerializer.Serialize(config,Store.Json).Contains("\"Tabs\"")&&
            tile.PagePaths.SequenceEqual(tile.Paths)&&!mapped.SetTabName(-1,"映射页"),
            "旧布局不增加标签页字段，映射格保持原有行为");
        expect(tile.SetTabName(-1,"项目")&&tile.ActiveTab==1&&tile.Sort==0&&!tile.PagePaths.Any()&&
            !tile.SetTabName(-1,"项目")&&!tile.SetTabName(0,"  ")&&!tile.SetTabName(1,new string('x',25)),
            "新建标签页不复制原有图标，拦截重名、空名和过长名称");
        config.Assign(tile,"c");config.Assign(tile,"d");
        tile.InsertTail(3,1,2);
        config.Classify(new[]{"e"});
        expect(tile.PagePaths.SequenceEqual(new[]{"d","c"})&&tile.Paths.SequenceEqual(new[]{"a","b","d","c","e"}),
            "手动插入只改变当前页，自动收纳进入首页");
        tile.Sort=3;
        expect(tile.SelectTab(0)&&tile.Sort==2&&tile.PagePaths.SequenceEqual(new[]{"a","b","e"})&&
            tile.MoveToTab(new[]{"e","a"},1)&&tile.Sort==3&&tile.PagePaths.SequenceEqual(new[]{"d","c","e","a"}),
            "跨页多选拖动保留顺序，切换时恢复每页排列方式");
        expect(!tile.MoveToTab(new[]{"d","b"},0)&&config.RenameReference("b","B2")&&
            config.RenameReference("c","C2")&&tile.SetTabName(1,"项目资料"),
            "跨页混合无效选择不写入，改名跟随原引用");
        var saved=JsonSerializer.Serialize(config,Store.Json);
        config=JsonSerializer.Deserialize<Profile>(saved,Store.Json)!;config.Normalize();
        tile=config.Tiles[0];
        expect(tile.ActiveTab==1&&tile.Sort==3&&tile.Tabs?.Pages[1].Title=="项目资料"&&
            tile.PagePaths.SequenceEqual(new[]{"d","C2","e","a"})&&tile.SelectTab(0)&&tile.PagePaths.Single()=="B2",
            "布局往返保留页名、当前页、排序与离线引用");
        tile.SetTabName(-1,"临时");config.Assign(tile,"f");
        config.RemoveRef(tile,"a");
        var other=config.NewGroup("其他");
        config.Assign(other,"e");
        expect(tile.ActiveTab==2&&tile.PagePaths.Single()=="f"&&tile.MergeTab(0)&&tile.ActiveTab==1&&
            tile.PagePaths.Single()=="f"&&tile.Paths.SequenceEqual(new[]{"B2","d","C2","f"})&&other.Paths.Single()=="e",
            "删除、移到其他格子、合并首页后仍指向原标签页");
        expect(tile.MergeTab(1)&&tile.Tabs==null&&tile.Sort==3&&tile.PagePaths.SequenceEqual(new[]{"B2","d","C2","f"}),
            "合并最后一组标签页恢复单页，所有原件引用保留");
        tile.SetTabName(-1,"测试");
        tile.AppendPath("d",1);tile.AppendPath("g",1);tile.AppendPath("h",90);
        config.Normalize();
        expect(tile.Paths.Count==6&&tile.Tabs?.Membership.Count==6&&tile.PagePaths.Single()=="g"&&
            tile.SelectTab(0)&&tile.PagePaths.Last()=="h",
            "清除重复引用和校正越界页码不会错配其余图标");

        // Create only the in-memory WPF tree, using fictitious shell names.
        // No HWND, desktop file, registry change or live icon decode is needed.
        using var manager=new Manager(null,true);
        var preview=manager.Config=new Profile{AutoFold=false,FollowDesktopSize=false};
        var group=preview.NewGroup("标签页");
        string[] paths=Enumerable.Range(0,4).Select(_=>"::"+Guid.NewGuid().ToString("B")).ToArray();
        foreach(var path in paths.Take(2))preview.Assign(group,path);
        group.SetTabName(-1,"其他");
        foreach(var path in paths.Skip(2))preview.Assign(group,path);
        var pane=new TileWindow(group,preview,manager);
        try{pane.CheckTabView(paths,expect);}
        finally{pane.Close();}
    }
}

internal sealed partial class TileWindow {
    internal void CheckTabView(string[] paths,Action<bool,string> expect){
        string[] Shown()=>Cards.Select(c=>c.Path).ToArray();
        expect(head.Height.Value==Bar+TabHeight&&tabButtons?.Children.Count==2&&
            Shown().SequenceEqual(paths.Skip(2))&&TileFiles.Visible(Tile).SequenceEqual(paths),
            "当前标签页只显示所属卡片，桌面过滤仍覆盖全部页面");
        var old=Cards.First();SelectOnly(old);
        MoveTabItems(SelectedPaths(),0);
        expect(Shown().SequenceEqual(paths.Take(3))&&!Cards.Contains(old)&&!SelectedPaths().Any()&&
            iconViews.Select(v=>v.Card).SequenceEqual(Cards),
            "跨页拖动切换到目标页，清除旧选择并重新绑定可见图标");
        Tile.Sort=1;
        expect(Reorder(new[]{paths[2]},new TileSlot(paths[0],false))&&Tile.Sort==0&&
            Shown().SequenceEqual(new[]{paths[2],paths[0],paths[1]})&&iconViews.Select(v=>v.Card).SequenceEqual(Cards),
            "当前页转手动排序时同步卡片顺序与图标视口");
        CycleTab(false);
        expect(Shown().Single()==paths[3]&&Tile.Paths.Count==4,
            "手动排序不改变其他标签页");
        Tile.Folded=true;SyncHeader();
        expect(tabStrip==null&&head.Height.Value==Bar,"收起时隐藏标签行，标题保持原高度");
        Tile.Folded=false;Tile.MergeTab(1);TabChanged();
        expect(tabStrip==null&&head.Height.Value==Bar&&Shown().Length==4,
            "合并至单页后不占用额外空间");
    }
}
#endif
