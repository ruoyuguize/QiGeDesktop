#if QIGE_CHECKS
using Pixels=System.Drawing.Rectangle;

namespace QiGe;

internal static class WorkAreaChecks {
    internal static void Run(Action<bool,string> expect){
        Pixels screen=new(0,0,1920,1080),
            bottom=new(0,0,1920,1032),top=new(0,48,1920,1032),
            left=new(60,0,1860,1080),right=new(0,0,1860,1080);
        expect(WorkArea.Exclude(screen,screen,new(0,1032,1920,48))==bottom&&
               WorkArea.Exclude(screen,screen,new(0,0,1920,48))==top&&
               WorkArea.Exclude(screen,screen,new(0,0,60,1080))==left&&
               WorkArea.Exclude(screen,screen,new(1860,0,60,1080))==right,
               "任务栏四边按实际可见尺寸避让");
        var taller=new Pixels(0,992,1920,88);
        expect(WorkArea.Exclude(screen,bottom,new(0,1020,1920,48))==new Pixels(0,0,1920,1020)&&
               WorkArea.Exclude(screen,bottom,new(0,1016,1920,48))==new Pixels(0,0,1920,1016)&&
               WorkArea.Exclude(screen,screen,new(0,1032,1920,32))==bottom,
               "底部任务栏整排上移时按新顶边避让，不能重复扣除原高度");
        expect(WorkArea.Exclude(screen,bottom,taller)==new Pixels(0,0,1920,992)&&
               WorkArea.Exclude(screen,bottom,new(0,1032,1920,48))==bottom&&
               WorkArea.Exclude(screen,bottom,new(-1920,1032,1920,48))==bottom&&
               WorkArea.Exclude(screen,bottom,new(0,480,1920,48))==bottom&&
               WorkArea.Exclude(screen,bottom,new(0,1078,1920,2))==bottom,
               "任务栏增高只扣一次，其他屏幕、浮动窗口和隐藏边缘不扣空间");

        var tiles=new[]{
            new Tile{Screen="A",X=900,Y=38,Width=318,Height=300},
            new Tile{Screen="A",X=1229,Y=38,Width=321,Height=300,Locked=true},
            new Tile{Screen="A",X=1561,Y=38,Width=327,Height=300},
            new Tile{Screen="A",X=20,Y=800,Width=310,Height=200}
        };
        var projection=new WorkAreaProjection();
        Pixels At(int i,Pixels area){
            var t=tiles[i];
            return TileAlignment.Resolve(t,area,1,projection.OffsetFor(t,tiles,"A",area,1));
        }
        var saved=Enumerable.Range(0,4).Select(i=>At(i,bottom)).ToArray();
        expect(At(0,right).Left==840&&At(1,right).Left-At(0,right).Right==11&&
               At(2,right).Left-At(1,right).Right==11&&right.Right-At(2,right).Right==32&&
               At(0,left)==saved[0]&&At(3,left).Left==80&&At(0,top).Top==86,
               "任务栏换边后保持邻接格子的间距、近端边距和锁定状态");
        var low=new Pixels(0,0,1920,992);
        var expanded=At(3,low);
        tiles[3].Folded=true;
        var folded=At(3,low);
        tiles[3].Folded=false;
        expect(expanded.Top==760&&folded.Top==expanded.Top&&folded.Height==TileWindow.Bar&&
               expanded.Bottom<=low.Bottom&&At(3,low)==expanded&&tiles[3].Y==800,
               "任务栏增高后展开、收起共用定位，临时上移不修改原坐标");
        var small=new Pixels(-600,-300,300,160);
        bool inside=true;
        foreach(var area in new[]{right,small,top,left,low,small,bottom})
            for(int i=0;i<tiles.Length;i++)
                inside&=area.Contains(At(i,area));
        expect(inside&&Enumerable.Range(0,4).All(i=>At(i,bottom)==saved[i])&&tiles[1].Locked,
               "缩小、切屏及反复换边后恢复原布局，尺寸与间距无漂移");

        var lower=new Tile{Screen="A",X=20,Y=988,Width=310,Height=220,Folded=true};
        Pixels LowerAt(Pixels area)=>TileAlignment.Resolve(lower,area,1,projection.OffsetFor(lower,new[]{lower},"A",area,1));
        var original=LowerAt(bottom);
        var header=LowerAt(low);
        lower.Folded=false;
        var body=LowerAt(low);
        lower.Folded=true;
        expect(header.Bottom==low.Bottom&&body.Bottom==low.Bottom&&LowerAt(low)==header&&LowerAt(bottom)==original&&lower.Y==988,
               "底边收起栏随任务栏移动，展开临时上移，收回后仍贴底");

        var moved=Enumerable.Range(0,4).Select(i=>At(i,right)).ToArray();
        tiles=System.Text.Json.JsonSerializer.Deserialize<Tile[]>(System.Text.Json.JsonSerializer.Serialize(tiles))!;
        projection=new WorkAreaProjection();
        expect(Enumerable.Range(0,4).All(i=>At(i,right)==moved[i])&&
               Enumerable.Range(0,4).All(i=>At(i,bottom)==saved[i]&&tiles[i].ReferenceWorkWidth==0&&tiles[i].ReferenceWorkHeight==0),
               "任务栏换边后保存、重启再还原，格子原坐标和间距不变");
        var previousX=At(2,right).Left;
        tiles[2].Height+=10;
        expect(At(2,right).Left==previousX&&At(2,right).Height==310,
               "手动纵向缩放时保留任务栏引起的横向偏移");
        var shifted=At(0,right);
        var shift=projection.OffsetFor(tiles[0],tiles,"A",right,1);
        expect(!projection.Capture(tiles[0],"A",right,1,shifted,false,shift)&&tiles[0].X==900&&At(0,right)==shifted,
               "退出自动保存时不把任务栏临时偏移写回格子位置");
        expect(projection.Capture(tiles[0],"A",right,1,saved[0],true,shift)&&At(0,right)==saved[0],
               "可手动拖回原坐标，实际落点不会再次附加任务栏偏移");

        Tile other=new(){Screen="B",X=1561,Y=38,Width=327,Height=300};
        Pixels wide=new(-2880,-90,2880,1548),narrow=new(-2880,-90,2760,1548);
        projection.OffsetFor(other,tiles,"B",wide,1.5);
        var delta=projection.OffsetFor(other,tiles,"B",narrow,1.5);
        expect(delta.X==-80&&delta.Y==0&&narrow.Right-TileAlignment.Resolve(other,narrow,1.5,delta).Right==48,
               "负坐标副屏按 150% 缩放计算工作区，主屏格子不参与定位");
        tiles[1].X=201;tiles[1].Y=98;
        expect(At(1,right).Left==201&&At(1,right).Top==98,
               "用户主动调整布局后改以新位置为准");
    }
}
#endif
