using System.Windows.Markup;
using System.Windows.Shapes;
namespace QiGe;
internal static class UI {
    public const string Ink="#142F45", Muted="#526D80", Accent="#087B76", Faint="#E1EBEF", BackgroundColor="#F3F7F9";
    public static readonly FontFamily Cn=new("Microsoft YaHei UI");
    public static readonly FontFamily Symbols=new("Segoe Fluent Icons, Segoe MDL2 Assets");
    public static readonly string[] Tones={"#192F49","#104541","#373755","#4D3441","#235F96","#0E776D","#81522D","#484D57"};
    public static readonly string[] ToneNames={"深海蓝","松柏绿","暮光紫","玫瑰棕","湖蓝","碧绿","栗色","石墨灰"};
    static readonly Dictionary<string,SolidColorBrush> BrushesCache=new();
    public static SolidColorBrush B(string c){
        if(!BrushesCache.TryGetValue(c,out var v)){
            v=new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));v.Freeze();BrushesCache[c]=v;
        }
        return v;
    }
    public static Brush Tinted(string hex,int opacity){
        // A zero-alpha layered window cannot receive a drop on a blank area.
        var c=B(hex).Color;c.A=(byte)Math.Max(1,Math.Round(255*opacity/100.0));
        var brush=new SolidColorBrush(c);brush.Freeze();return brush;
    }
    public static string OnColor(string hex,int opacity=100){
        var c=B(hex).Color;
        return opacity>=48&&(c.R*299+c.G*587+c.B*114)>150000?"#132B3C":"#FFFFFF";
    }
    static readonly Lazy<BitmapFrame> WindowIcon=new(()=>{
        var frame=BitmapFrame.Create(new Uri("pack://application:,,,/qige.ico"),BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        if(!frame.IsFrozen)frame.Freeze();
        return frame;
    });
    public static void Base(Window w,string title,double width,double height){
        w.Title=title;w.Width=width;w.Height=height;
        w.Background=B(BackgroundColor);w.FontFamily=Cn;w.FontSize=14;
        w.Foreground=B(Ink);w.UseLayoutRounding=true;
        w.Icon=WindowIcon.Value;
        w.WindowStartupLocation=WindowStartupLocation.CenterScreen;
        TextOptions.SetTextFormattingMode(w,TextFormattingMode.Display);
    }
    public static Thickness M(double l=0,double t=0,double r=0,double b=0)=>new(l,t,r,b);
    public static TextBlock Txt(string t,double size=14,string color=Ink,bool bold=false) =>
        new(){Text=t,Foreground=B(color),FontFamily=Cn,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
              TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    public static TextBlock Glyph(string glyph,double size=16,string color=Ink) {
        var t=Txt(glyph,size,color);t.FontFamily=Symbols;t.TextWrapping=TextWrapping.NoWrap;t.HorizontalAlignment=HorizontalAlignment.Center;return t;
    }
    public static Border Box(UIElement child,string bg="White",int corner=12,double pad=14,string? line=null){
        return new(){Child=child,Background=B(bg),CornerRadius=new(corner),Padding=new(pad),BorderBrush=line==null?null:B(line),BorderThickness=new(line==null?0:1)};
    }
    public static StackPanel Stack(params UIElement[] list){var p=new StackPanel();foreach(var el in list)p.Children.Add(el);return p;}
    public static StackPanel Row(params UIElement[] list){var p=Stack(list);p.Orientation=Orientation.Horizontal;return p;}
    public static DockPanel Docked(UIElement left,UIElement right){
        var p=new DockPanel();DockPanel.SetDock(right,Dock.Right);p.Children.Add(right);p.Children.Add(left);return p;
    }
    public static T Gap<T>(this T c,double top=0,double bottom=0,double left=0,double right=0) where T:FrameworkElement{
        c.Margin=M(left,top,right,bottom);return c;
    }
    static readonly ControlTemplate ButtonTemplate=(ControlTemplate)XamlReader.Parse("""
      <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                       xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
        <Border x:Name="frame" Background="{TemplateBinding Background}" CornerRadius="7"
                BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" Padding="{TemplateBinding Padding}">
          <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center" RecognizesAccessKey="False" />
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="frame" Property="Opacity" Value="0.79"/></Trigger>
          <Trigger Property="IsPressed" Value="True"><Setter TargetName="frame" Property="Opacity" Value="0.55"/></Trigger>
          <Trigger Property="IsEnabled" Value="False"><Setter TargetName="frame" Property="Opacity" Value="0.5"/></Trigger>
          <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="frame" Property="BorderBrush" Value="#16B3A7"/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    """);
    public static Button Btn(string text,Action onClick,bool primary=false){
        var b=new Button{Content=text,Template=ButtonTemplate,FontFamily=Cn,FontSize=13.5,Cursor=Cursors.Hand,Background=B(primary?Accent:"White"),Foreground=B(primary?"White":Ink),BorderBrush=B(primary?Accent:"#D4E0E6"),BorderThickness=new(1), Padding=M(14,8,14,8),VerticalAlignment=VerticalAlignment.Center};
        b.Click+=(_,_)=>Run(onClick);return b;
    }
    public static Button IconBtn(string glyph,string tip,Action click){
        var b=Btn("",click);b.Content=Glyph(glyph,14,"White");b.Width=30;b.Height=29;b.Padding=new(0);
        b.ToolTip=tip;b.Background=B("#0AFFFFFF");b.BorderThickness=new(0);b.Focusable=false;
        b.MouseEnter+=(_,_)=>b.Background=B("#38FFFFFF");b.MouseLeave+=(_,_)=>b.Background=B("#0AFFFFFF");
        System.Windows.Automation.AutomationProperties.SetName(b,tip);return b;
    }
    // Leave the tile resize grip free. Settings panels can use the full track.
    internal static readonly ControlTemplate TileScrollTemplate=VerticalScroll("0,3,2,22","格子滚动条");
    internal static readonly ControlTemplate SettingsScrollTemplate=VerticalScroll("0,3,2,3","设置滚动条");
    static ControlTemplate VerticalScroll(string margin,string name)=>(ControlTemplate)XamlReader.Parse($$$"""
      <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                       xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollViewer">
        <Grid Background="Transparent" SnapsToDevicePixels="True">
          <Grid.ColumnDefinitions>
            <ColumnDefinition Width="*"/>
            <ColumnDefinition Width="Auto"/>
          </Grid.ColumnDefinitions>
          <ScrollContentPresenter x:Name="PART_ScrollContentPresenter"
              Margin="{TemplateBinding Padding}" Content="{TemplateBinding Content}"
              CanContentScroll="{TemplateBinding CanContentScroll}"/>
          <ScrollBar x:Name="PART_VerticalScrollBar" Grid.Column="1" Width="12" MinWidth="0" MinHeight="0"
              OverridesDefaultStyle="True" Margin="{{{margin}}}"
              Orientation="Vertical" Focusable="False" Background="Transparent"
              Foreground="{TemplateBinding Foreground}" AutomationProperties.Name="{{{name}}}"
              Minimum="0" Maximum="{TemplateBinding ScrollableHeight}"
              ViewportSize="{TemplateBinding ViewportHeight}" Value="{TemplateBinding VerticalOffset}"
              Visibility="{TemplateBinding ComputedVerticalScrollBarVisibility}">
            <ScrollBar.Template>
              <ControlTemplate TargetType="ScrollBar">
                <ControlTemplate.Resources>
                  <ControlTemplate x:Key="PageArea" TargetType="RepeatButton">
                    <Border Background="Transparent"/>
                  </ControlTemplate>
                </ControlTemplate.Resources>
                <Grid x:Name="Rail" Background="Transparent">
                  <Track x:Name="PART_Track" Orientation="Vertical" IsDirectionReversed="True">
                    <Track.DecreaseRepeatButton>
                      <RepeatButton Focusable="False" Template="{StaticResource PageArea}"
                                    Command="{x:Static ScrollBar.PageUpCommand}" CommandTarget="{Binding RelativeSource={RelativeSource TemplatedParent}}"/>
                    </Track.DecreaseRepeatButton>
                    <Track.Thumb>
                      <Thumb Focusable="False" Foreground="{TemplateBinding Foreground}">
                        <Thumb.Template>
                          <ControlTemplate TargetType="Thumb">
                            <Grid Background="Transparent">
                              <Border x:Name="Grip" Width="4" CornerRadius="3" HorizontalAlignment="Center"
                                      Background="{TemplateBinding Foreground}" Opacity="0.38">
                                <Border.Effect>
                                  <DropShadowEffect BlurRadius="2" ShadowDepth="0" Opacity="0.42"/>
                                </Border.Effect>
                              </Border>
                            </Grid>
                            <ControlTemplate.Triggers>
                              <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="Grip" Property="Width" Value="6"/>
                                <Setter TargetName="Grip" Property="Opacity" Value="0.68"/>
                              </Trigger>
                              <Trigger Property="IsDragging" Value="True">
                                <Setter TargetName="Grip" Property="Width" Value="6"/>
                                <Setter TargetName="Grip" Property="Opacity" Value="0.86"/>
                              </Trigger>
                            </ControlTemplate.Triggers>
                          </ControlTemplate>
                        </Thumb.Template>
                      </Thumb>
                    </Track.Thumb>
                    <Track.IncreaseRepeatButton>
                      <RepeatButton Focusable="False" Template="{StaticResource PageArea}"
                                    Command="{x:Static ScrollBar.PageDownCommand}" CommandTarget="{Binding RelativeSource={RelativeSource TemplatedParent}}"/>
                    </Track.IncreaseRepeatButton>
                  </Track>
                </Grid>
              </ControlTemplate>
            </ScrollBar.Template>
          </ScrollBar>
        </Grid>
      </ControlTemplate>
    """);
    static readonly ControlTemplate RangeTemplate=(ControlTemplate)XamlReader.Parse("""
      <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                       xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Slider">
        <Grid Background="Transparent">
          <Border Height="5" Background="#DFEAEE" CornerRadius="2.5" VerticalAlignment="Center" Margin="7,0"/>
          <Track x:Name="PART_Track" VerticalAlignment="Center" Height="24">
            <Track.DecreaseRepeatButton>
              <RepeatButton Focusable="False" Command="Slider.DecreaseLarge">
                <RepeatButton.Template><ControlTemplate TargetType="RepeatButton">
                  <Border Height="5" Background="#10877F" CornerRadius="2.5" Margin="7,0,-10,0"/>
                </ControlTemplate></RepeatButton.Template>
              </RepeatButton>
            </Track.DecreaseRepeatButton>
            <Track.Thumb>
              <Thumb Width="20" Height="20" Cursor="Hand" Focusable="False" FocusVisualStyle="{x:Null}">
                <Thumb.Template><ControlTemplate TargetType="Thumb">
                  <Grid><Ellipse x:Name="rim" Fill="White" Stroke="#B7CECE" StrokeThickness="1"/>
                    <Ellipse x:Name="core" Margin="4" Fill="#087B76"/></Grid>
                  <ControlTemplate.Triggers>
                    <DataTrigger Binding="{Binding IsKeyboardFocusWithin, RelativeSource={RelativeSource AncestorType={x:Type Slider}}}" Value="True">
                      <Setter TargetName="rim" Property="Stroke" Value="#087B76"/>
                      <Setter TargetName="rim" Property="StrokeThickness" Value="2"/>
                    </DataTrigger>
                    <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="core" Property="Margin" Value="3"/></Trigger>
                    <Trigger Property="IsDragging" Value="True"><Setter TargetName="rim" Property="Stroke" Value="#087B76"/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate></Thumb.Template>
              </Thumb>
            </Track.Thumb>
            <Track.IncreaseRepeatButton>
              <RepeatButton Focusable="False" Command="Slider.IncreaseLarge">
                <RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template>
              </RepeatButton>
            </Track.IncreaseRepeatButton>
          </Track>
        </Grid>
      </ControlTemplate>
    """);
    public static Slider RangeSlider(int from,int to,int initial)=>new(){
        Template=RangeTemplate,FocusVisualStyle=null,Minimum=from,Maximum=to,Value=initial,TickFrequency=1,IsSnapToTickEnabled=true,
        SmallChange=1,LargeChange=5,VerticalAlignment=VerticalAlignment.Center,Height=24,IsMoveToPointEnabled=true
    };
    static readonly ControlTemplate SwitchTemplate=(ControlTemplate)XamlReader.Parse("""
       <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="CheckBox">
         <Border x:Name="track" Width="43" Height="24" CornerRadius="12" Background="#92A5B3" Padding="3">
           <Ellipse x:Name="thumb" Width="18" Height="18" Fill="White" HorizontalAlignment="Left"/>
         </Border>
         <ControlTemplate.Triggers>
           <Trigger Property="IsChecked" Value="True">
             <Setter TargetName="track" Property="Background" Value="#087B76"/>
             <Setter TargetName="thumb" Property="HorizontalAlignment" Value="Right"/>
           </Trigger>
           <Trigger Property="IsEnabled" Value="False"><Setter TargetName="track" Property="Opacity" Value="0.42"/></Trigger>
         </ControlTemplate.Triggers>
       </ControlTemplate>
    """);
    static CheckBox SwitchControl(string label,bool state){
        var c=new CheckBox{IsChecked=state,Template=SwitchTemplate,Cursor=Cursors.Hand,VerticalAlignment=VerticalAlignment.Center};
        System.Windows.Automation.AutomationProperties.SetName(c,label);
        return c;
    }
    public static CheckBox Switch(string label,bool state,Action<bool> changed){
        var c=SwitchControl(label,state);
        c.Click+=(_,_)=>{try{changed(c.IsChecked==true);}catch(Exception e){c.IsChecked=c.IsChecked!=true;Warn(e.Message);}};
        return c;
    }
    // TogglePattern changes IsChecked directly. Observe both state transitions
    // for taskbar preferences without changing the click semantics of tile UI.
    public static CheckBox TaskbarSwitch(string label,bool state,Action<bool> changed){
        var c=SwitchControl(label,state);
        bool reverting=false;
        void Update(object sender,RoutedEventArgs args){
            if(reverting)return;
            try{changed(c.IsChecked==true);}
            catch(Exception e){
                reverting=true;
                try{c.IsChecked=c.IsChecked!=true;}finally{reverting=false;}
                Warn(e.Message);
            }
        }
        c.Checked+=Update;c.Unchecked+=Update;
        return c;
    }
    // Tile menus only. File items retain their native Shell menus.
    static readonly ControlTemplate ContextTemplate=(ControlTemplate)XamlReader.Parse("""
      <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                       xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ContextMenu">
        <Border Background="#FBF6FAFC" CornerRadius="13" Padding="6" BorderThickness="1" BorderBrush="#A9C4CE">
          <ScrollViewer VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled" CanContentScroll="True">
            <ItemsPresenter KeyboardNavigation.DirectionalNavigation="Cycle"/>
          </ScrollViewer>
        </Border>
      </ControlTemplate>
    """);
    static readonly ControlTemplate ActionTemplate=(ControlTemplate)XamlReader.Parse("""
      <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                       xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="MenuItem">
        <Grid>
          <Border x:Name="row" Background="Transparent" CornerRadius="7" Padding="10,6">
            <Grid MinHeight="21">
              <Grid.ColumnDefinitions>
                <ColumnDefinition Width="21"/><ColumnDefinition Width="*"/><ColumnDefinition Width="23"/>
              </Grid.ColumnDefinitions>
              <ContentPresenter ContentSource="Icon" VerticalAlignment="Center" HorizontalAlignment="Center"/>
              <ContentPresenter Grid.Column="1" ContentSource="Header" Margin="9,0,12,0" VerticalAlignment="Center"/>
              <Path x:Name="tick" Grid.Column="2" Stroke="#047C70" StrokeThickness="1.8" Data="M 0,5 L 4,9 L 12,0"
                    Visibility="Collapsed" VerticalAlignment="Center" HorizontalAlignment="Center"/>
              <Path x:Name="more" Grid.Column="2" Stroke="#4A697A" StrokeThickness="1.5" Data="M 0,0 L 5,5 L 0,10"
                    Visibility="Collapsed" VerticalAlignment="Center" HorizontalAlignment="Center"/>
            </Grid>
          </Border>
          <Popup x:Name="PART_Popup" IsOpen="{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}"
                 Placement="Right" PlacementTarget="{Binding ElementName=row}" AllowsTransparency="True" Focusable="False">
            <Border MinWidth="166" Background="#FBF6FAFC" BorderBrush="#A9C4CE" BorderThickness="1" CornerRadius="12" Padding="5">
              <ItemsPresenter KeyboardNavigation.DirectionalNavigation="Cycle"/>
            </Border>
          </Popup>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property="HasItems" Value="True"><Setter TargetName="more" Property="Visibility" Value="Visible"/></Trigger>
          <Trigger Property="IsChecked" Value="True"><Setter TargetName="tick" Property="Visibility" Value="Visible"/></Trigger>
          <Trigger Property="IsHighlighted" Value="True"><Setter TargetName="row" Property="Background" Value="#D9EFEF"/></Trigger>
          <Trigger Property="IsEnabled" Value="False"><Setter TargetName="row" Property="Opacity" Value=".48"/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    """);
    public static MenuItem MI(string glyph,string label,Action click,bool? check=null,bool danger=false){
        var item=new MenuItem{Header=label,Template=ActionTemplate,FontFamily=Cn,FontSize=13.5,
            Foreground=B(danger?"#B63443":Ink),Icon=Glyph(glyph,15,danger?"#B63443":Accent)};
        if(check.HasValue)item.IsChecked=check.Value;
        item.Click+=(sender,e)=>{if(e.OriginalSource==sender)Run(click);};
        return item;
    }
    public static Separator Divider()=>new(){Margin=M(9,4,9,4),Height=1,Background=B("#D5E2E9")};
    public static ContextMenu MenuOf(params object[] items){
        var m=new ContextMenu{FontFamily=Cn,MinWidth=218,Background=Brushes.Transparent,
            Template=ContextTemplate,UseLayoutRounding=true,SnapsToDevicePixels=true};
        foreach(var o in items)m.Items.Add(o);
        return m;
    }
    public static void Warn(string s)=>MessageBox.Show(s,"栖格桌面",MessageBoxButton.OK,MessageBoxImage.Information);
    public static void Run(Action a){try{a();}catch(Exception e){Store.Log(e);Warn(e.Message);}}
    public static bool Ask(string s)=>MessageBox.Show(s,"栖格桌面",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    public static string? InputName(Window? owner,string title,string initial,string help){
        var w=new Window{ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false};
        Base(w,title,438,243);
        if(owner is {IsVisible:true}){w.Owner=owner;w.WindowStartupLocation=WindowStartupLocation.CenterOwner;}
        var box=new TextBox{Text=initial,Padding=new Thickness(8),MaxLength=256,FontSize=15,BorderBrush=B("#C9D7E1")};
        var ok=Btn("确定",()=>w.DialogResult=true,true);ok.IsDefault=true;
        var cancel=Btn("取消",()=>w.DialogResult=false);cancel.IsCancel=true;
        var actions=Row(cancel.Gap(right:10),ok);actions.HorizontalAlignment=HorizontalAlignment.Right;
        w.Content=Stack(Txt(help,13,Muted).Gap(bottom:12),box,actions.Gap(20)).Gap(20,16,22,22);
        w.Loaded+=(_,_)=>{box.Focus();box.SelectAll();};
        return w.ShowDialog()==true?box.Text.Trim():null;
    }
    public static DispatcherTimer Timer(int ms,Action tick){
        var t=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(ms)};
        t.Tick+=(_,_)=>tick();return t;
    }
    public static void SavePicture(FrameworkElement control,string path){
        control.UpdateLayout();
        var bmp=new RenderTargetBitmap((int)Math.Ceiling(control.ActualWidth),(int)Math.Ceiling(control.ActualHeight),96,96,PixelFormats.Pbgra32);
        bmp.Render(control);
        using var f=File.Create(path);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));enc.Save(f);
    }
}
