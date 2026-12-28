#if QIGE_CHECKS
namespace QiGe;
internal static partial class TaskbarHeight {
    internal static void Checks(Action<bool,string> expect){
        expect(Labels.Length==2&&Measure(new(){L=-1920,T=-140,R=0,B=-92})==48&&
            Measure(new(){L=0,T=1010,R=1920,B=1080})==70,
            "任务栏高度从实际窗口读取，保留 DPI 缩放后的物理像素");
        expect(Measure(default)==0&&Measure(new(){L=0,T=0,R=48,B=1080})==0&&
            Measure(new(){L=0,T=0,R=1920,B=1})==0,
            "竖向、仅余隐藏边缘和无效窗口均不报告为横向高度");
        expect(Confirmed(1,48,36,1)&&Confirmed(0,36,48,0)&&
            !Confirmed(1,48,48,1)&&!Confirmed(0,36,48,1)&&
            !Confirmed(1,48,0,1)&&!Confirmed(0,48,36,0),
            "只有系统档位和实际高度变化一致才确认生效");
        expect(WindowsTaskbarLocation.AccessSize(out var unknown,-1).Length>0&&unknown==-1&&
            WindowsTaskbarLocation.AccessSize(out _,2).Length>0,
            "非法高度档位在访问 Windows 设置前被拒绝");
        var issue=Access(out int mode);
        expect((issue.Length!=0||mode is 0 or 1)&&Current()>=0,"只读任务栏高度检测    "+Describe());
    }
}
#endif
