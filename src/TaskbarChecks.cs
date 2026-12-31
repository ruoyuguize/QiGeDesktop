#if QIGE_CHECKS
using System.Text.Json;
using System.Windows.Automation;
namespace QiGe;
internal static class TaskbarChecks {
    internal static void Configuration(string work,Action<bool,string> expect){
        var options=new TaskbarOptions();
        expect(!options.Enabled&&options.Scenes[0] is {Effect:"clear",Tint:0,LineTop:true,LineBottom:true,
                LineThickness:2,LineTopGap:2,LineBottomGap:5,LineOpacity:90,IconLift:4}&&!options.Scenes.Skip(1).Any(t=>t.Enabled),
            "内置美化默认关闭，首次开启全透明和两条白线，无动态切换");
        TrayContrast.Checks(expect);
        TaskbarStyle Decode(string json)=>JsonSerializer.Deserialize<TaskbarStyle>(json,Store.Json)!;
        expect(Decode("""{"Line":true,"LineEdge":"bottom","LineOpacity":76}""") is {LineTop:true,LineBottom:true,LineOpacity:76}&&
            Decode("""{"Line":false,"LineEdge":"top"}""") is {LineTop:false,LineBottom:false}&&
            Decode("""{"LineTop":false,"LineBottom":true,"Line":true}""") is {LineTop:false,LineBottom:true,LineEdge:"bottom"},
            "旧版单线升级为双线，保留关闭状态和亮度，新版独立开关优先于旧开关");
        expect(Decode("""{"LineGap":5}""") is {LineTopGap:2,LineBottomGap:5}&&
               Decode("""{"LineGap":7}""") is {LineTopGap:4,LineBottomGap:7}&&
               Decode("""{"LineGap":0}""") is {LineTopGap:0,LineBottomGap:0}&&
               Decode("""{"LineTopGap":0,"LineGap":8}""") is {LineTopGap:0,LineBottomGap:8}&&
               Decode("""{"LineGap":9,"LineBottomGap":0}""") is {LineTopGap:4,LineBottomGap:0},
               "旧版间距分别迁移，独立间距为零时不受写入顺序和旧值影响");
        var offsets=Decode("""{"LineGap":6,"LineTopGap":-1,"LineBottomGap":20}""");
        offsets.Normalize();
        expect(offsets is {LineTopGap:0,LineBottomGap:12},"独立间距分别限制在允许范围内");
        offsets.LineTopGap=13;offsets.LineBottomGap=-1;offsets.Normalize();
        expect(Decode(JsonSerializer.Serialize(offsets,Store.Json)) is {LineTopGap:8,LineBottomGap:0},
            "独立间距的上限与零值经过写入、读取后保留");
        foreach(bool top in new[]{false,true})foreach(bool bottom in new[]{false,true}){
            var pair=new TaskbarStyle{LineTop=top,LineBottom=bottom};
            var restored=Decode(JsonSerializer.Serialize(pair,Store.Json));
            expect(restored.LineTop==top&&restored.LineBottom==bottom&&restored.Line==(top||bottom),
                $"上下白线开关可分别保存和恢复    上={top} 下={bottom}");
        }
        TaskbarPosition.Checks(expect);
        TaskbarHeight.Checks(expect);
        TaskbarBand.Checks(expect);
        options.Enabled=true;
        options.Scenes[1]=new(){Effect="blur",Transparency=50,Blur=15,Color="#12AB34",LineTop=false,LineBottom=true,
            LineOpacity=58,LineThickness=3,LineTopGap=7,LineBottomGap=2,IconLift=16,Enabled=true};
        options.Scenes[2].Enabled=true;
        options.Ignore=@"app.exe；APP.EXE;C:\folder\bad.exe;文档.exe";
        options.Rules.Add(new(){Target="paint.exe",Scene=2,Active=1,Inactive=0});
        options.Rules.Add(new(){Target="编辑器",Kind="window_title",Scene=1,Active=2});
        options.Rules.Add(new(){Target="invalid",Scene=1,Active=90});
        options.Rules.Add(new(){Target="CabinetWClass",Kind="window_class",Scene=1,Active=0});
        string path=Path.Combine(work,"样式测试.json");
        TaskbarOptions.Write(path,"{}");
        expect(options.ProtectBlankClicks&&TaskbarOptions.Read(path).ProtectBlankClicks,
               "新配置和未包含空白防跳开关的旧配置默认启用防跳动");
        TaskbarOptions.Write(path,"""{"ProtectBlankClicks":true}""");
        expect(!options.PreventRedock&&!TaskbarOptions.Read(path).PreventRedock,
               "新配置和已启用普通校正的旧配置默认不在 Explorer 中阻止复位");
        expect(TaskbarOptions.Read(path).TrayBackground=="auto","旧配置使用自动托盘底色");
        TaskbarOptions.Write(path,"""{"TrayBackground":"unsupported"}""");
        expect(TaskbarOptions.Read(path).TrayBackground=="auto","无法识别的托盘模式恢复为自动");
        options.TrayBackground="off";
        options.PreventRedock=true;
        options.ProtectBlankClicks=false;
        TaskbarOptions.Write(path,JsonSerializer.Serialize(options,Store.Json));
        var saved=TaskbarOptions.Read(path);
        expect(!saved.ProtectBlankClicks,"关闭防止空白处跳动后重新读取仍为关闭");
        expect(saved.PreventRedock,"关闭普通校正并重新读取后保留阻止复位的偏好");
        expect(saved.TrayBackground=="off","任务栏底色开关重启后保持");
        var names=saved.IgnoreList();
        expect(names.Count==5&&names.Contains("文档.exe")&&names.Contains("wallpaper64.exe")&&names.Contains("栖格桌面.exe"),
            "排除栖格与壁纸进程，过滤路径、空值和重复进程名");
        var visible=saved.Scenes[1];
        expect(saved.Enabled&&visible is {Enabled:true,Tint:0x8034ab12u,Effect:"blur",Blur:15,LineTop:false,LineBottom:true,
                   LineOpacity:58,LineThickness:3,LineTopGap:7,LineBottomGap:2,IconLift:16},
            "场景持久化，颜色转 Win32 ABGR，保留上移量及白线位置、亮度、粗细与间距");
        expect(saved.Rules.Count==3&&saved.Choice(2,"Paint.exe","","",true)==1&&saved.Choice(2,"paint.exe","","",false)==0&&
            saved.Choice(1,"a.exe","文档编辑器","",true)==2&&saved.Choice(1,"a.exe","","CabinetWClass",true)==0&&
            saved.Choice(3,"","","",true)==0&&saved.Choice(1,"a.exe","","",true)==1,
            "进程、窗口标题、窗口类及激活状态按场景匹配，拒绝越界条目");
        var style=new TaskbarStyle{Effect="opaque",Color="bogus",Blur=-4,Transparency=520,LineOpacity=200,
            LineThickness=0,LineGap=17,IconLift=28};
        style.Normalize();
        expect(style is {Tint:0xff000000u,Blur:0,Transparency:100,LineOpacity:100,LineThickness:1,LineTopGap:4,LineBottomGap:12,IconLift:16},
            "损坏颜色、分隔线和越界数值安全回退");
        style.LineOpacity=-1;style.LineThickness=9;style.LineGap=-2;style.IconLift=-5;style.Normalize();
        expect(style is {LineOpacity:0,LineThickness:4,LineTopGap:0,LineBottomGap:0,IconLift:0},"白线和上移参数的另一端边界");
        expect(TaskbarScene.Special("StartMenuExperienceHost.exe","","")==3&&TaskbarScene.Special("SearchHost.exe","","")==4&&
            TaskbarScene.Special("explorer.exe","","任务视图")==5&&TaskbarScene.Special("explorer.exe","","文件夹")==0,
            "自动识别开始、搜索、任务视图和普通窗口");
        const string dismiss="Shell_InputSwitchDismissOverlay";
        expect(TaskbarSession.InputSwitchSurface(dismiss,7,7)&&
               !TaskbarSession.InputSwitchSurface(dismiss,8,7)&&!TaskbarSession.InputSwitchSurface(dismiss,0,0),
               "仅认可当前资源管理器的输入法切换透明层，拒绝同名外部窗口和失效进程");
        const string panel="Shell_InputSwitchTopLevelWindow";
        expect(TaskbarSession.InputSwitchSurface(panel,7,7)&&!TaskbarSession.InputSwitchSurface(panel,8,7),
               "输入法面板展开动画经过任务栏中心时保留白线");
        expect(!TaskbarSession.InputSwitchSurface("Windows.UI.Input.InputSite.WindowClass",7,7)&&
               !TaskbarSession.InputSwitchSurface("#32768",7,7)&&!TaskbarSession.InputSwitchSurface(dismiss+"Popup",7,7),
               "普通输入窗口、菜单和其他遮挡仍遵循任务栏可见性判断");
        var horizontal=new Native.RectI{L=-1920,T=1032,R=0,B=1080};
        var vertical=new Native.RectI{L=0,T=0,R=48,B=1080};
        expect(TaskbarStrip.Bounds(horizontal,false,1) is {L:-1920,R:0,T:1032,B:1033}&&
               TaskbarStrip.Bounds(horizontal,true,2) is {L:-1920,R:0,T:1078,B:1080}&&
               TaskbarStrip.Bounds(vertical,false,1) is {L:0,R:1,T:0,B:1080}&&
               TaskbarStrip.Bounds(vertical,true,2) is {L:46,R:48,T:0,B:1080},
               "顶部、底部及竖向分隔线完全位于真实任务栏范围内");
        var stops=TaskbarStrip.PreviewBrush(Colors.White,80).GradientStops;
        expect(TaskbarStrip.Alpha(0,100)==0&&TaskbarStrip.Alpha(1,100)==0&&TaskbarStrip.Alpha(.5,100)==255&&
            Enumerable.Range(0,17).All(i=>stops[i].Color.A==TaskbarStrip.Alpha((16-i)/16d,80))&&
            Enumerable.Range(0,8).All(i=>stops[i].Color.A<stops[i+1].Color.A),
            "实际分隔线和设置预览使用相同对称渐隐，端点完全透明");
        // Handles in ascending z-order. A chain of hidden IME windows above
        // the tray must not become the insertion point for either line.
        nint Next(nint h)=>h==14?0:h+1;
        expect(TaskbarStrip.Anchor(1,15,16,Next,h=>h>=11)==11,
            "分隔线跳过九个隐藏窗口，停在第一个可见窗口下方");
        expect(TaskbarStrip.Anchor(1,13,11,Next,h=>h==11||h==13)==13&&
               TaskbarStrip.Anchor(1,11,13,Next,h=>h==11||h==13)==11,
            "两条分隔线间出现隐藏窗口时保持顺序");
        expect(TaskbarStrip.Anchor(1,13,11,Next,h=>h>=11)==11&&
               TaskbarStrip.Anchor(1,11,13,Next,h=>h==12||h==13)==12,
            "菜单插入两条线之间或分隔线重新显示时保留菜单层级");
        expect(TaskbarStrip.Anchor(1,15,0,Next,h=>false)==-1&&
               TaskbarStrip.Anchor(1,15,0,h=>2,h=>false)==0,
            "仅在没有可见前窗时置顶，窗口链异常时有限退出");
        expect(TaskbarStrip.VerifyRendering(),"隐藏原生分隔线绘制双向 32 位透明图，具备点击穿透、免激活与工具窗口样式");
        expect(TaskbarSession.State("clear")==2&&TaskbarSession.State("normal")==0&&
            !TaskbarSession.Valid(0,out _)&&!TaskbarSession.Valid(Native.GetShellWindow(),out _),
            "合成目标排除空句柄、桌面和其他窗口");
    }
    internal static void SettingsPage(Settings window,Manager manager,string output,Action<bool,string> expect){
        T Field<T>(string name) where T:FrameworkElement=>Checks.Children<T>(window).Single(c=>AutomationProperties.GetName(c)==name);
        void Click(CheckBox button,bool value=true){
            button.IsChecked=value;
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }
        var prefs=manager.Taskbar.Options;
        Click(Field<CheckBox>("启用任务栏美化"));
        var contrast=Field<ComboBox>("托盘与时钟底色");
        expect(contrast.SelectedIndex==0&&contrast.Items.Count==4,"托盘与时钟底色可选四种模式，默认自动");
        for(int i=3;i>=0;i--){
            contrast.SelectedIndex=i;
            expect(prefs.TrayBackground==TrayContrast.Modes[i]&&prefs.Scenes[0].Transparency==100,
                "切换托盘底色不改变任务栏透明度 "+TrayContrast.Modes[i]);
        }
        var protect=Field<CheckBox>("防止空白处跳动");
        expect(protect.IsChecked==true&&protect.IsEnabled,"任务栏全局防跳动开关默认开启且可操作");
        var prevent=Field<CheckBox>("阻止任务栏复位");
        expect(prevent.IsEnabled&&prevent.IsChecked==false,"防跳动开启时可单独选择阻止复位，默认不勾选");
        Click(prevent);
        protect.IsChecked=false;
        Field<ComboBox>("编辑场景").SelectedIndex=2;
        window.UpdateLayout();
        expect(!prefs.ProtectBlankClicks&&Field<CheckBox>("防止空白处跳动").IsChecked==false,
               "无障碍开关关闭防跳动后，切换场景保留全局选择");
        expect(!prevent.IsEnabled&&prevent.IsChecked==true&&prefs.PreventRedock,
               "关闭防跳动时阻止复位置灰，切换场景保留勾选状态");
        Click(protect);
        expect(prefs.ProtectBlankClicks&&prefs.Enabled,"重新启用防跳动不改变美化总开关");
        expect(prevent.IsEnabled&&prevent.IsChecked==true&&prefs.PreventRedock,
               "重新开启防跳动后恢复阻止复位偏好");
        Click(prevent,false);
        expect(!prefs.PreventRedock&&prefs.ProtectBlankClicks&&prefs.Enabled,"单独关闭阻止复位后保留普通校正和任务栏美化");
        Click(Field<CheckBox>("启用当前场景"));
        Field<ComboBox>("任务栏效果").SelectedIndex=1;
        Field<Slider>("任务栏透明度").Value=65;
        Field<Slider>("模糊半径").Value=24;
        var upper=Field<Border>("上方白线预览");var lower=Field<Border>("下方白线预览");
        var count=Field<Slider>("模拟图标数量");
        string snapshot=JsonSerializer.Serialize(prefs,Store.Json);
        count.Value=count.Minimum;window.UpdateLayout();
        double shorter=upper.ActualWidth;
        count.Value=count.Maximum;window.UpdateLayout();
        expect(shorter>0&&upper.ActualWidth>shorter&&Math.Abs(upper.ActualWidth-lower.ActualWidth)<1&&
            JsonSerializer.Serialize(prefs,Store.Json)==snapshot,"模拟图标增减时两线同步伸缩，模拟数量不写入外观配置");
        var topGap=Field<Slider>("上白线间距");
        var bottomGap=Field<Slider>("下白线间距");
        Field<CheckBox>("上方白线").IsChecked=false;
        expect(!prefs.Scenes[2].LineTop&&prefs.Scenes[2].LineBottom,"通过无障碍开关修改选中状态时同步更新白线设置");
        expect(upper.Visibility==Visibility.Collapsed&&lower.Visibility==Visibility.Visible&&
               !topGap.IsEnabled&&bottomGap.IsEnabled,"关闭上方白线仅禁用上间距");
        Click(Field<CheckBox>("下方白线"),false);
        expect(!Field<Slider>("白线粗细").IsEnabled&&Field<Slider>("图标上移").IsEnabled&&
            lower.Visibility==Visibility.Collapsed,"两条白线均关闭后仍能调整上移距离");
        Click(Field<CheckBox>("上方白线"));
        expect(upper.Visibility==Visibility.Visible&&lower.Visibility==Visibility.Collapsed&&
               topGap.IsEnabled&&!bottomGap.IsEnabled,"只开启上方白线时可以单独调整上间距");
        Click(Field<CheckBox>("下方白线"));
        var lift=Field<Slider>("图标上移");
        var thickness=Field<Slider>("白线粗细");
        expect(lift.Minimum==0&&lift.Maximum==16&&lift.Value==4&&
               topGap.Maximum==8&&topGap.Value==2&&bottomGap.Maximum==6&&bottomGap.Value==5,
            "标准高度按选中底板和运行指示点分别显示可用间距");
        lift.Value=8;thickness.Value=1;bottomGap.Value=10;
        lift.Value=0;
        expect(bottomGap.Maximum==3&&bottomGap.Value==3&&prefs.Scenes[2].LineBottomGap==10,
            "减少上移量后按底部可用空间收窄滑条，保留下间距偏好");
        thickness.Value=4;
        expect(bottomGap.Maximum==0&&bottomGap.Value==0&&!bottomGap.IsEnabled&&prefs.Scenes[2].LineBottomGap==10,
            "无可用间距时禁用下间距滑条，不反写临时值");
        var art=Field<Grid>("底部任务栏预览");
        var face=Field<Border>("选中按钮预览");
        var tint=Field<Border>("任务栏底色预览");
        var clock=Field<TextBlock>("时钟预览");
        Rect Bounds(FrameworkElement item)=>item.TransformToAncestor(art).TransformBounds(new Rect(item.RenderSize));
        window.UpdateLayout();
        var flat=new[]{Bounds(face),Bounds(tint),Bounds(clock)};
        lift.Value=16;topGap.Value=8;bottomGap.Value=12;
        window.UpdateLayout();
        var raised=new[]{Bounds(face),Bounds(tint),Bounds(clock)};
        expect(bottomGap.IsEnabled&&bottomGap.Maximum==12&&bottomGap.Value==12&&prefs.Scenes[2] is {IconLift:16,LineBottomGap:12}&&
            Enumerable.Range(0,flat.Length).All(i=>Math.Abs(flat[i].Top-raised[i].Top-16)<.1&&flat[i].Size==raised[i].Size),
            "预览底部整排上移 16 px，时钟、底色与选中按钮同步且下间距上限为 12 px");
        // Test rounded-edge samples against the actual clips on the WPF
        // ancestor chain. A translated child of a fixed viewport would fail.
        bool CornersVisible(){
            if(!face.IsVisible||face.CornerRadius!=new CornerRadius(5)||face.ActualHeight<39)return false;
            for(Visual? owner=face;owner!=null;owner=VisualTreeHelper.GetParent(owner) as Visual){
                if(VisualTreeHelper.GetClip(owner) is Geometry clip){
                    var transform=owner==face?Transform.Identity:face.TransformToAncestor(owner);
                    foreach(double x in new[]{5d,face.ActualWidth-5})foreach(double y in new[]{.5,face.ActualHeight-.5})
                        if(!clip.FillContains(transform.Transform(new Point(x,y))))return false;
                }
                if(owner==art)return true;
            }
            return false;
        }
        expect(CornersVisible()&&Bounds(upper).Bottom<=raised[0].Top&&Bounds(lower).Top>=raised[0].Bottom&&
               Bounds(upper).Top>Bounds(count).Bottom&&Bounds(lower).Bottom<=art.ActualHeight+1&&
               Bounds(upper).Right<raised[2].Left,"16 px 极限上移的圆角完整，双线不压住按钮、时钟或模拟滑条");
        SavePicture((FrameworkElement)window.Content,Path.Combine(output,"taskbar-lift16.png"));
        bottomGap.Value=10;
        lift.Value=8;thickness.Value=1;
        expect(bottomGap.Maximum==11&&bottomGap.Value==10&&bottomGap.IsEnabled&&prefs.Scenes[2].LineBottomGap==10,
            "上移量与线宽恢复后自动恢复保存的下间距");
        Field<Slider>("白线亮度").Value=88;
        thickness.Value=3;
        lift.Value=7;
        topGap.Value=0;bottomGap.Value=0;
        double nearTop=((TranslateTransform)upper.RenderTransform).Y;
        double nearBottom=lower.Margin.Top;
        topGap.Value=8;
        double farTop=((TranslateTransform)upper.RenderTransform).Y;
        expect(farTop<nearTop&&lower.Margin.Top==nearBottom&&prefs.Scenes[2] is {LineTopGap:8,LineBottomGap:0},
               "拖动上白线间距时只更新上方位置，预览立即生效");
        bottomGap.Value=5;
        expect(lower.Margin.Top>nearBottom&&((TranslateTransform)upper.RenderTransform).Y==farTop&&
               prefs.Scenes[2] is {LineTopGap:8,LineBottomGap:5},"拖动下白线间距时只更新下方位置，预览立即生效");
        window.UpdateLayout();
        expect(upper.Visibility==Visibility.Visible&&lower.Visibility==Visibility.Visible&&
            upper.Height==3&&lower.Height==3&&farTop+upper.Height<=0&&lower.Margin.Top+lower.Height<=48&&
            upper.Background is LinearGradientBrush brush&&brush.GradientStops[8].Color==Color.FromArgb(
                TaskbarStrip.Alpha(.5,88),255,255,255),"预览跟随上移、线宽、亮度和间距，上白线避开选中背景");
        expect(Field<ComboBox>("任务栏位置").Items.Count==4&&!Field<Button>("应用任务栏位置").IsEnabled,
               "独立预览仅检测位置，不允许向系统写入");
        expect(Field<ComboBox>("任务栏高度").Items.Count==2&&!Field<Button>("应用任务栏高度").IsEnabled,
               "预览显示两档高度并禁止写入系统");
        expect(manager.Preview&&prefs.Enabled&&prefs.Scenes[2] is {Enabled:true,Transparency:65,Blur:24,
                   LineTop:true,LineBottom:true,LineOpacity:88,LineThickness:3,LineTopGap:8,LineBottomGap:5,IconLift:7,Effect:"blur"}&&
               prefs.Scenes[0] is {Transparency:100,IconLift:4,LineOpacity:90,LineTopGap:2,LineBottomGap:5}&&!File.Exists(TaskbarOptions.FileName),
               "设置页切换最大化样式、滑条与开关，预览模式不写本机配置或启动组件");
        SavePicture((FrameworkElement)window.Content,Path.Combine(output,"taskbar-blur.png"));
        var rules=Checks.Children<Button>(window).Single(b=>b.Content as string=="窗口规则…");
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
            var dialog=window.OwnedWindows.Cast<Window>().Single();
            try{
                var target=Checks.Children<TextBox>(dialog).Single();
                target.Text="sample.exe";dialog.UpdateLayout();
                SavePicture((FrameworkElement)dialog.Content,Path.Combine(output,"taskbar-rules.png"));
                Checks.Children<Button>(dialog).Single(b=>b.IsDefault).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            }finally{if(dialog.IsVisible)dialog.DialogResult=false;}
        }));
        rules.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        expect(prefs.Rules.Count==1&&prefs.Rules[0].Target=="sample.exe"&&prefs.Rules[0].Scene==2,"窗口规则编辑器按当前场景保存进程名");
        manager.Taskbar.Reset();
        expect(manager.Taskbar.Options.Enabled&&manager.Taskbar.Options.Rules.Count==0&&!manager.Taskbar.Options.Scenes[2].Enabled,
            "恢复默认样式保留总开关并清除自定义规则");
        manager.Taskbar.Options.Enabled=false;
    }
}
#endif
