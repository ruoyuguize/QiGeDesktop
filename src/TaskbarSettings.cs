using System.Windows.Automation;
using System.Windows.Media.Effects;

namespace QiGe;

internal sealed partial class Settings {
    Action? taskbarStatus;
    int taskbarScene;
    internal void RefreshTaskbarStatus()=>taskbarStatus?.Invoke();

    void TaskbarAppearance(){
        var controller=m.Taskbar;
        var options=controller.Options;
        var state=Txt("",12,Accent,true);
        var retry=Btn("重试",()=>{if(controller.Failed)controller.Apply();else controller.RefreshNow();});
        var master=TaskbarSwitch("启用任务栏美化",options.Enabled,on=>{options.Enabled=on;controller.Apply();});
        var trayBackground=Choice(new[]{"自动","浅色","深色","关闭"},
            Array.IndexOf(TrayContrast.Modes,options.TrayBackground),i=>{
                options.TrayBackground=TrayContrast.Modes[i];controller.Apply();
            });
        AutomationProperties.SetName(trayBackground,"托盘与时钟底色");
        var prevent=TaskbarSwitch("阻止任务栏复位",options.PreventRedock,on=>{
            options.PreventRedock=on;controller.Apply();
        });
        var preventHint=Txt("",12,Muted).Gap(5);
        void RefreshPrevention(){
            prevent.IsEnabled=options.ProtectBlankClicks;
            preventHint.Text=prevent.IsEnabled?
                "仅对已上移的底部任务栏生效。由 Explorer 在移动前保护位置，关闭或不支持时使用普通校正。":
                "先开启“防止空白处跳动”。已保留此项偏好。";
            AutomationProperties.SetHelpText(prevent,preventHint.Text);
        }
        RefreshPrevention();
        var protect=TaskbarSwitch("防止空白处跳动",options.ProtectBlankClicks,on=>{
            options.ProtectBlankClicks=on;RefreshPrevention();controller.Apply();
        });
        taskbarStatus=()=>{
            state.Text=m.Preview?"独立预览，未改动系统任务栏。":controller.Status;
            state.Foreground=B(controller.Failed?"#9D5723":Accent);
            retry.Content=controller.Failed?"重试":"重新应用";
            retry.Visibility=!m.Preview&&(controller.Failed||options.Enabled)?Visibility.Visible:Visibility.Collapsed;
            master.IsChecked=options.Enabled;
        };
        RefreshTaskbarStatus();
        Add(Card(Stack(
            Docked(Stack(Txt("启用任务栏美化",15,Ink,true),state.Gap(4)).Gap(right:12),Row(retry.Gap(right:14),master)),
            Txt("栖格内置 TranslucentTB 外观组件。退出时还原外观，Windows 保留位置和高度。",12,Muted).Gap(7),
            new Border{Height=1,Background=B("#D9E5EB")}.Gap(15,14),
            Docked(Info("托盘与时钟底色","透明、模糊和亚克力模式下生效。自动模式跟随 Windows 明暗主题。"),trayBackground).Gap(bottom:14),
            Docked(Info("防止空白处跳动","点击空白处或关闭右键菜单时立即校正上移位置。关闭后仅定时校正。"),protect),
            Docked(Stack(Txt("阻止任务栏复位",14.5,Ink,true),preventHint).Gap(right:12),prevent).Gap(14))));
        var scenes=new[]{"桌面默认","有可见窗口","窗口最大化","开始菜单打开","搜索打开","任务视图打开","节能模式"};
        var effects=new[]{"clear","blur","acrylic","opaque","normal"};
        var labels=new[]{"透明","模糊","亚克力","纯色","系统默认"};
        var preview=TaskbarPreview(out var paint);
        var editor=new Border();
        var scene=Choice(scenes,taskbarScene,i=>{taskbarScene=i;EditScene();});
        AutomationProperties.SetName(scene,"编辑场景");
        Add(Docked(Txt("编辑场景",15,Ink,true),scene),9);
        Add(preview);
        Add(editor);

        void EditScene(){
            int index=taskbarScene;
            var style=options.Scenes[index];
            Action? repaint=null,repaintLines=null;
            void Change(){repaint?.Invoke();controller.Apply();}
            void ChangeLines(){repaintLines?.Invoke();controller.PreviewLines();}
            var enabled=TaskbarSwitch("启用当前场景",style.Enabled,on=>{style.Enabled=on;Change();});
            var label=Txt("",12,Muted);
            var effect=Choice(labels,Array.IndexOf(effects,style.Effect),i=>{style.Effect=effects[i];Change();});
            AutomationProperties.SetName(effect,"任务栏效果");
            var upper=TaskbarSwitch("上方白线",style.LineTop,on=>{style.LineTop=on;ChangeLines();});
            var lower=TaskbarSwitch("下方白线",style.LineBottom,on=>{style.LineBottom=on;ChangeLines();});
            var code=Txt("",12,Muted);code.FontFamily=new FontFamily("Consolas");
            var palette=Row();
            foreach(var color in new[]{"#000000","#FFFFFF","#235F96","#0E776D","#624985","#A44C64","#BE743B"}){
                var swatch=Btn("",()=>{style.Color=color;Change();});
                swatch.Width=swatch.Height=28;swatch.Padding=new(0);swatch.Background=B(color);
                swatch.BorderBrush=B("#20000000");swatch.ToolTip=color;
                AutomationProperties.SetName(swatch,"任务栏颜色 "+color);
                palette.Children.Add(swatch.Gap(left:5));
            }
            var pick=Btn("自定义",()=>{
                using var dlg=new Forms.ColorDialog{FullOpen=true,Color=System.Drawing.ColorTranslator.FromHtml(style.Color)};
                if(dlg.ShowDialog()!=Forms.DialogResult.OK)return;
                style.Color=$"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";Change();
            });
            var colorRow=Docked(Stack(Txt("背景颜色",14,Ink,true),code.Gap(2)),Row(palette,pick.Gap(left:10)));
            Action? refreshBottom=null;
            int BottomLimit()=>Platform.Clamp(4+style.IconLift-style.LineThickness,0,12);
            FrameworkElement Adjust(string name,int max,int initial,string unit,Action<int> set,Action changed,int min=0,bool fitBottom=false){
                var caption=Txt(name,14,Ink,true);caption.Width=108;
                var value=Txt(initial+unit,14,Accent,true);value.Width=64;value.TextAlignment=TextAlignment.Right;
                var slider=RangeSlider(min,max,initial);
                if(max-min<10||fitBottom)slider.LargeChange=1;
                AutomationProperties.SetName(slider,name);
                // Reflow on the standard 48 px preview. WPF coerces Value
                // synchronously on Maximum changes. Never write that transient
                // value back to the user's preferred gap.
                bool reflow=false;
                if(fitBottom)refreshBottom=()=>{
                    int limit=BottomLimit(),visible=Math.Min(style.LineBottomGap,limit);
                    reflow=true;
                    try{
                        slider.Maximum=limit;
                        slider.Value=visible;
                        value.Text=visible+unit;
                        slider.ToolTip=visible<style.LineBottomGap?
                            $"可用空间为 {visible} px。空间恢复后将使用保存的 {style.LineBottomGap} px。":null;
                    }finally{reflow=false;}
                };
                slider.ValueChanged+=(_,e)=>{
                    if(reflow)return;
                    int n=(int)Math.Round(e.NewValue);
                    value.Text=n+unit;set(n);changed();
                };
                var row=new DockPanel();DockPanel.SetDock(caption,Dock.Left);DockPanel.SetDock(value,Dock.Right);
                row.Children.Add(caption);row.Children.Add(value);row.Children.Add(slider);
                return row;
            }
            var transparency=Adjust("任务栏透明度",100,style.Transparency,"%",n=>style.Transparency=n,Change);
            var material=Adjust("模糊半径",50,style.Blur," px",n=>style.Blur=n,Change);
            var lift=Adjust("图标上移",16,style.IconLift," px",n=>style.IconLift=n,ChangeLines);
            var thickness=Adjust("白线粗细",4,style.LineThickness," px",n=>style.LineThickness=n,ChangeLines,1);
            var intensity=Adjust("白线亮度",100,style.LineOpacity,"%",n=>style.LineOpacity=n,ChangeLines);
            var topGap=Adjust("上白线间距",8,style.LineTopGap," px",n=>style.LineTopGap=n,ChangeLines);
            var bottomGap=Adjust("下白线间距",12,style.LineBottomGap," px",n=>style.LineBottomGap=n,ChangeLines,fitBottom:true);
            var common=Stack(thickness,intensity.Gap(10));
            var lines=Stack(common,topGap.Gap(10),bottomGap.Gap(10));
            var title=Docked(Stack(Txt("启用当前场景",14,Ink,true),label.Gap(3)),enabled);
            title.Visibility=index==0?Visibility.Collapsed:Visibility.Visible;
            editor.Child=Stack(
                Card(Stack(title.Gap(bottom:16),
                    Docked(Txt("渐变白线",15,Ink,true),
                        Row(Txt("上方白线",13).Gap(right:9),upper,Txt("下方白线",13).Gap(left:26,right:9),lower)),
                    Txt("白线随图标组伸缩。上方避开选中底板，下方留出运行指示点。竖向时对应左右两侧。",12,Muted).Gap(7),
                    lines.Gap(14),
                    new Border{Height=1,Background=B("#D9E5EB")}.Gap(15,14),
                    lift,
                    Txt("底部任务栏整排上移。窗口最大化或全高贴靠时，该屏任务栏暂时贴底。全屏播放时隐藏白线。还原后自动恢复上移。自动隐藏或停靠在其他边时不上移。",12,Muted).Gap(7))),
                Card(Stack(Docked(Txt("任务栏效果",14,Ink,true),effect),
                    colorRow.Gap(16),transparency.Gap(16),material.Gap(9))).Gap(12));
            repaintLines=()=>{
                void Active(FrameworkElement row,bool on){
                    row.IsEnabled=on;row.Opacity=on?1:.48;
                }
                refreshBottom?.Invoke();
                Active(common,style.Line);Active(topGap,style.LineTop);Active(bottomGap,style.LineBottom&&BottomLimit()>0);
                paint(style,scenes[index]+"   ·   "+effect.SelectedItem);
            };
            repaint=()=>{
                bool normal=style.Effect=="normal";
                colorRow.Visibility=normal?Visibility.Collapsed:Visibility.Visible;
                transparency.Visibility=normal||style.Effect=="opaque"?Visibility.Collapsed:Visibility.Visible;
                material.Visibility=style.Effect=="blur"?Visibility.Visible:Visibility.Collapsed;
                code.Text=style.Color;
                foreach(Button b in palette.Children)
                    b.Content=Profile.Eq(style.Color,(string)b.ToolTip)?Glyph("\uE73E",14,OnColor(style.Color)):null;
                label.Text=style.Enabled?"进入该场景时自动切换样式。":"可先调整样式，启用后参与自动切换。";
                repaintLines();
            };
            repaint();
        }
        EditScene();

        var ignore=new TextBox{Text=options.Ignore,BorderThickness=new(0),Background=Brushes.Transparent,
            VerticalContentAlignment=VerticalAlignment.Center,MaxLength=2048};
        AutomationProperties.SetName(ignore,"忽略程序");
        var field=Box(ignore,"#FAFFFFFF",9,0,"#CADBE2");field.MinHeight=36;field.Padding=M(11,5,11,5);
        ignore.GotKeyboardFocus+=(_,_)=>field.BorderBrush=B(Accent);
        ignore.LostKeyboardFocus+=(_,_)=>field.BorderBrush=B("#CADBE2");
        ignore.TextChanged+=(_,_)=>{options.Ignore=ignore.Text;controller.Apply();};
        ActionRow("窗口规则","按程序名、窗口标题或窗口类单独设置外观。",Btn("窗口规则…",EditTaskbarRules));
        Add(Card(Stack(Info("忽略程序","这些程序不触发场景切换。多个进程名用分号隔开，例如 game.exe;player.exe。"),field.Gap(9))));
        Section("系统任务栏");
        TaskbarPositionRows();
        TaskbarHeightRows();
        var restore=Btn("还原系统任务栏",()=>{options.Enabled=false;controller.Apply();RefreshTaskbarStatus();});
        var reset=Btn("恢复推荐样式",()=>{controller.Reset();Reload();});
        Add(Docked(reset,restore));
        Add(Txt("预览为效果示意。透明和模糊的实际表现取决于 Windows 版本、主题与系统透明效果设置。",12,Muted));
    }

    // This sample is a child of the settings page. It draws its own scenery,
    // so previewing a style never needs a desktop capture or an overlay HWND.
    static Grid TaskbarPreview(out Action<TaskbarStyle,string> paint){
        const int h=148,bar=48,pitch=38;
        var art=new Grid{Height=h};
        AutomationProperties.SetName(art,"底部任务栏预览");
        art.SizeChanged+=(_,_)=>art.Clip=new RectangleGeometry(new Rect(art.RenderSize),13,13);
        var sky=new Grid{Background=new LinearGradientBrush(B("#123C5E").Color,B("#74CCB8").Color,18)};
        art.Children.Add(sky);
        sky.Children.Add(new System.Windows.Shapes.Ellipse{Fill=B("#FFDEA0"),Width=48,Height=48,
            VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Right,Margin=M(0,15,71,0)});
        foreach(var (data,fill) in new[]{
            ("M0 82 Q80 8 205 60 T415 70 T660 46 V123 H0Z","#4F9EA8"),
            ("M0 65 Q112 36 212 95 T431 74 T660 73 V123 H0Z","#287089"),
            ("M0 91 Q89 69 222 104 T474 91 T660 94 V123 H0Z","#17465F")}){
            var path=new System.Windows.Shapes.Path{Data=Geometry.Parse(data),Fill=B(fill),Stretch=Stretch.Fill,VerticalAlignment=VerticalAlignment.Bottom};
            path.Height=h-path.Data.Bounds.Top;sky.Children.Add(path);
        }
        var caption=Txt("",13,"White",true).Gap(14,left:18);caption.VerticalAlignment=VerticalAlignment.Top;
        art.Children.Add(caption);
        var fuzz=new BlurEffect();
        var backdrop=new VisualBrush(sky){ViewboxUnits=BrushMappingMode.RelativeToBoundingBox};
        var blurred=new Border{Background=backdrop,Effect=fuzz};
        // Move the full band, not its clipped contents. Only the blur effect
        // is masked, so selected buttons keep both of their rounded edges.
        var shift=new TranslateTransform();
        var band=new Grid{Height=bar,VerticalAlignment=VerticalAlignment.Bottom,RenderTransform=shift};
        band.Children.Add(new Border{Child=blurred,ClipToBounds=true});
        var tint=new Border();AutomationProperties.SetName(tint,"任务栏底色预览");
        band.Children.Add(tint);
        var group=new Grid{HorizontalAlignment=HorizontalAlignment.Center,Height=bar,VerticalAlignment=VerticalAlignment.Bottom};
        var icons=Row();icons.HorizontalAlignment=HorizontalAlignment.Center;
        band.Children.Add(icons);
        void Icon(FrameworkElement image,bool running=false){
            var slot=new Grid{Width=pitch,Height=bar};
            if(icons.Children.Count==3){
                var highlight=new Border{
                    Width=34,Height=40,CornerRadius=new CornerRadius(5),Background=B("#48FFFFFF")
                };
                AutomationProperties.SetName(highlight,"选中按钮预览");
                slot.Children.Add(highlight);
            }
            slot.Children.Add(image);
            if(running)slot.Children.Add(new System.Windows.Shapes.Ellipse{
                Width=4,Height=4,Fill=Brushes.White,VerticalAlignment=VerticalAlignment.Top,Margin=M(0,40)
            });
            icons.Children.Add(slot);
        }
        Icon(new System.Windows.Shapes.Path{
            Data=Geometry.Parse("M0 0 H8 V8 H0Z M10 0 H18 V8 H10Z M0 10 H8 V18 H0Z M10 10 H18 V18 H10Z"),
            Fill=B("#55BCFF"),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center
        });
        var search=Glyph("\uE721",20,"White");
        var gear=Glyph("\uE713",20,"White");
        Icon(search);Icon(Glyph("\uE8B7",21,"#FFD580"),true);Icon(Glyph("\uE774",21,"#61D5CA"),true);
        Icon(gear);Icon(Glyph("\uE715",20,"#7AC6FF"));Icon(Glyph("\uE8D6",20,"#FFD19C"),true);Icon(Glyph("\uE8D4",20,"#FFABA7"));
        var number=RangeSlider(4,icons.Children.Count,6);
        number.Width=105;number.LargeChange=1;
        AutomationProperties.SetName(number,"模拟图标数量");
        var tag=Txt("",12,"#E9FAFF");tag.Width=110;
        var simulate=Row(tag,number).Gap(38,left:18);
        simulate.HorizontalAlignment=HorizontalAlignment.Left;simulate.VerticalAlignment=VerticalAlignment.Top;
        art.Children.Add(simulate);
        TaskbarStyle? current=null;
        void Simulate(){
            int n=(int)number.Value;
            tag.Text="模拟图标数量   "+n;
            for(int i=0;i<icons.Children.Count;i++)
                icons.Children[i].Visibility=i<n?Visibility.Visible:Visibility.Collapsed;
            if(current!=null)Position(current);
        }
        Border Line(string name){
            var border=new Border{SnapsToDevicePixels=true,VerticalAlignment=VerticalAlignment.Top};
            AutomationProperties.SetName(border,name);
            group.Children.Add(border);return border;
        }
        var upper=Line("上方白线预览");
        var lower=Line("下方白线预览");
        var clock=Txt("09:41",12,"White",true).Gap(right:16);clock.HorizontalAlignment=HorizontalAlignment.Right;
        AutomationProperties.SetName(clock,"时钟预览");
        band.Children.Add(clock);
        art.Children.Add(band);
        art.Children.Add(group);
        void Position(TaskbarStyle style){
            // The lines are in the original screen coordinate system. The
            // moving bar contributes its lift once, in TaskbarBand.Layout.
            var tray=new Native.RectI{R=660,B=bar};
            int lift=style.IconLift;
            int half=pitch*(int)number.Value/2;
            var buttons=new Native.RectI{L=tray.R/2-half,R=tray.R/2+half,B=bar};
            var pair=TaskbarBand.Layout(tray,buttons,style,lift,1,true);
            group.Width=pair.Top.W;
            shift.Y=-lift;
            backdrop.Viewbox=new Rect(0,(h-bar-lift)/(double)h,1,bar/(double)h);
            upper.Height=pair.Top.H;lower.Height=pair.Bottom.H;
            upper.RenderTransform=new TranslateTransform(0,pair.Top.T);lower.Margin=M(0,pair.Bottom.T);
        }
        number.ValueChanged+=(_,_)=>Simulate();Simulate();
        paint=(style,name)=>{
            current=style;
            Position(style);
            caption.Text=name;
            string color=style.Effect=="normal"?"#1E2B39":style.Color;
            int opacity=style.Effect switch{"opaque"=>100,"normal"=>88,_=>100-style.Transparency};
            fuzz.Radius=style.Effect switch{"blur"=>style.Blur,"acrylic"=>18,_=>0};
            blurred.Visibility=fuzz.Radius>0?Visibility.Visible:Visibility.Collapsed;
            tint.Background=opacity==0?Brushes.Transparent:Tinted(color,opacity);
            upper.Visibility=style.LineTop?Visibility.Visible:Visibility.Collapsed;
            lower.Visibility=style.LineBottom?Visibility.Visible:Visibility.Collapsed;
            upper.Background=lower.Background=TaskbarStrip.PreviewBrush(Colors.White,style.LineOpacity);
            string ink=OnColor(color,opacity);
            clock.Foreground=search.Foreground=gear.Foreground=B(ink);
        };
        return art;
    }
}
