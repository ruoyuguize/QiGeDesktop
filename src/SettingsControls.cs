using System.Windows.Automation;
using System.Windows.Markup;

namespace QiGe;

internal sealed partial class Settings {
    // Retain ComboBox's keyboard, accessibility and selection behavior. Only the visuals change.
    static readonly ControlTemplate ChoiceTemplate=(ControlTemplate)XamlReader.Parse("""
      <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                       xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ComboBox">
        <Grid SnapsToDevicePixels="True">
          <Border x:Name="Field" Background="#F9FFFFFF" CornerRadius="9" BorderThickness="1" BorderBrush="#CADBE2">
            <Grid Margin="13,0,13,0">
              <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width="20"/></Grid.ColumnDefinitions>
              <TextBlock Text="{Binding SelectionBoxItem, RelativeSource={RelativeSource TemplatedParent}}"
                         TextTrimming="CharacterEllipsis" TextWrapping="NoWrap" VerticalAlignment="Center"/>
              <Path x:Name="Arrow" Grid.Column="1" HorizontalAlignment="Right" VerticalAlignment="Center"
                    Stroke="#426176" StrokeThickness="1.6" StrokeLineJoin="Round" StrokeStartLineCap="Round"
                    StrokeEndLineCap="Round" Data="M 0,0 L 4,4 L 8,0"/>
            </Grid>
          </Border>
          <ToggleButton Focusable="False" ClickMode="Press"
              IsChecked="{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}">
            <ToggleButton.Template><ControlTemplate TargetType="ToggleButton">
              <Border Background="Transparent"/>
            </ControlTemplate></ToggleButton.Template>
          </ToggleButton>
          <Popup x:Name="PART_Popup" Placement="Bottom" AllowsTransparency="True" Focusable="False"
                 VerticalOffset="4" IsOpen="{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}}">
            <Border Width="{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}"
                    MaxHeight="{TemplateBinding MaxDropDownHeight}" Padding="4" CornerRadius="10"
                    Background="#FCFEFF" BorderBrush="#B6CFD4" BorderThickness="1">
              <ScrollViewer x:Name="Options" HorizontalScrollBarVisibility="Disabled"
                            VerticalScrollBarVisibility="Auto" CanContentScroll="True">
                <ItemsPresenter KeyboardNavigation.DirectionalNavigation="Contained"/>
              </ScrollViewer>
            </Border>
          </Popup>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property="IsMouseOver" Value="True">
            <Setter TargetName="Field" Property="Background" Value="#F1FAFA"/>
            <Setter TargetName="Field" Property="BorderBrush" Value="#65AFA8"/>
          </Trigger>
          <Trigger Property="IsKeyboardFocusWithin" Value="True">
            <Setter TargetName="Field" Property="BorderBrush" Value="#087B76"/>
          </Trigger>
          <Trigger Property="IsDropDownOpen" Value="True">
            <Setter TargetName="Field" Property="BorderBrush" Value="#087B76"/>
            <Setter TargetName="Arrow" Property="Data" Value="M 0,4 L 4,0 L 8,4"/>
            <Setter TargetName="Arrow" Property="Stroke" Value="#087B76"/>
          </Trigger>
          <Trigger Property="IsEnabled" Value="False"><Setter TargetName="Field" Property="Opacity" Value="0.55"/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    """);

    static readonly Style ChoiceItemStyle=(Style)XamlReader.Parse("""
      <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ComboBoxItem">
        <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
        <Setter Property="Template">
          <Setter.Value>
            <ControlTemplate TargetType="ComboBoxItem">
              <Border x:Name="Option" CornerRadius="6" Padding="9,0" Height="34" Background="Transparent">
                <Grid>
                  <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width="18"/></Grid.ColumnDefinitions>
                  <TextBlock x:Name="Label" Text="{Binding Content, RelativeSource={RelativeSource TemplatedParent}}" VerticalAlignment="Center"
                      TextTrimming="CharacterEllipsis" TextWrapping="NoWrap"/>
                  <Path x:Name="Tick" Grid.Column="1" Visibility="Hidden" Stroke="#087B76" StrokeThickness="1.7"
                      Data="M 0,4 L 4,8 L 11,0" VerticalAlignment="Center" HorizontalAlignment="Right"/>
                </Grid>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsSelected" Value="True">
                  <Setter TargetName="Option" Property="Background" Value="#E2F3F1"/>
                  <Setter TargetName="Label" Property="Foreground" Value="#036B66"/>
                  <Setter TargetName="Label" Property="FontWeight" Value="SemiBold"/>
                  <Setter TargetName="Tick" Property="Visibility" Value="Visible"/>
                </Trigger>
                <Trigger Property="IsHighlighted" Value="True">
                  <Setter TargetName="Option" Property="Background" Value="#D2EDEB"/>
                </Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
      </Style>
    """);

    static ComboBox Choice(string[] labels,int index,Action<int> change){
        var combo=new ComboBox{
            ItemsSource=labels,SelectedIndex=index,Width=164,MinHeight=36,MaxDropDownHeight=282,
            VerticalAlignment=VerticalAlignment.Center,FontFamily=Cn,FontSize=13.5,Foreground=B(Ink)
        };
        if(!SystemParameters.HighContrast){
            combo.Template=ChoiceTemplate;combo.ItemContainerStyle=ChoiceItemStyle;
            combo.FocusVisualStyle=null;combo.Cursor=Cursors.Hand;
        }
        // Scrolling a settings page should never change the option under the pointer.
        combo.PreviewMouseWheel+=(_,e)=>{
            if(combo.IsDropDownOpen)return;
            e.Handled=true;
            if(VisualTreeHelper.GetParent(combo) is UIElement parent)
                parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice,e.Timestamp,e.Delta){RoutedEvent=Mouse.MouseWheelEvent});
        };
        combo.SelectionChanged+=(_,_)=>{if(combo.SelectedIndex>=0)Run(()=>change(combo.SelectedIndex));};
        return combo.Gap(left:8);
    }

    static ComboBox Delay(int current,int[] presets,Action<int> change){
        // Include imported values instead of displaying an unrelated preset.
        var values=presets.Concat(new[]{current}).Distinct().OrderBy(v=>v).ToArray();
        string Label(int ms)=>ms==0?"立即":ms>=1000&&ms%100==0?(ms/1000d).ToString("0.#")+" 秒":ms+" 毫秒";
        return Choice(values.Select(Label).ToArray(),Array.IndexOf(values,current),i=>change(values[i]));
    }

    internal static ScrollViewer Scroller(UIElement child){
        var viewer=new ScrollViewer{Content=child,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Foreground=B(Muted),Focusable=false};
        if(!SystemParameters.HighContrast)viewer.Template=SettingsScrollTemplate;
        return viewer;
    }
}
