#if QIGE_CHECKS
using ScreenBounds=System.Drawing.Rectangle;
namespace QiGe;

internal static partial class TaskbarPosition {
    internal static void Checks(Action<bool,string> expect){
        var screen=new ScreenBounds(-1920,-300,1920,1080);
        expect(Labels.SequenceEqual(new[]{"底部","顶部","左侧","右侧"})&&
            Detect(screen,new(){L=-1920,T=732,R=0,B=780})==0&&
            Detect(screen,new(){L=-1920,T=-300,R=0,B=-252})==1&&
            Detect(screen,new(){L=-1920,T=-300,R=-1856,B=780})==2&&
            Detect(screen,new(){L=-64,T=-300,R=0,B=780})==3,
            "任务栏四个位置按真实屏幕边缘识别，支持副屏与负坐标");
        expect(Detect(screen,default)==-1&&Detect(screen,new(){L=-1400,T=200,R=-250,B=244})==-1&&
            Detect(screen,new(){L=-1920,T=778,R=0,B=826})==0,
            "任务栏探测排除空窗口和桌面中部窗口，识别自动隐藏的屏幕边缘");
        expect(WindowsTaskbarLocation.Access(out var invalid,-1).Length>0&&invalid==-1&&
            WindowsTaskbarLocation.Access(out _,4).Length>0,
            "无效任务栏位置在调用系统接口前被拒绝");
        var message=WindowsTaskbarLocation.Access(out var selected);
        expect((message.Length!=0||selected is >=0 and <=3)&&Current() is >=-1 and <=3,
            "只读任务栏位置检测    "+Describe());
    }
}
#endif
