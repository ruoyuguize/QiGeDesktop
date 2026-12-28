using System.Windows.Automation;
namespace QiGe;

internal sealed partial class Settings {
    internal void RefreshAudio(){
        if(page!=AudioPage||!IsLoaded)return;
        double offset=pane.VerticalOffset;
        body.Children.Clear();
        AudioPageContent();
        pane.ScrollToVerticalOffset(offset);
    }
    void AudioPageContent(){
        var audio=m.Audio;
        var state=audio.State;
        var options=audio.Options;
        void Update(Func<AudioOptions,AudioOptions> change){
            try{audio.Configure(change(audio.Options));}
            finally{Dispatcher.BeginInvoke(new Action(RefreshAudio));}
        }
        FrameworkElement DeviceLine(string glyph,string caption,string value){
            var grid=new DockPanel();
            grid.Children.Add(Row(Glyph(glyph,15,Accent),Txt(caption,13,Muted,true).Gap(left:9)).Gap(right:15));
            grid.Children.Add(Txt(value,13,Ink));
            return grid;
        }
        string Current(bool capture)=>state==AudioState.Empty&&audio.Busy?"正在读取…":state.Current(capture);
        var refreshButton=Btn("刷新设备",()=>audio.Refresh(true));
        var current=Stack(DeviceLine("\uE767","输出",Current(false)),
            DeviceLine("\uE720","输入",Current(true)).Gap(9));
        Add(Card(Docked(current.Gap(right:12),refreshButton)),14);
        var enabled=TaskbarSwitch("启用音频快捷键",options.Enabled,on=>Update(o=>o with{Enabled=on}));
        Add(Docked(Info("启用全局快捷键","点击方案中的快捷键即可修改。未选择设备的方案不会占用快捷键。"),enabled).Gap(left:5,right:5),13);
        if(audio.Message!="")Add(Txt(audio.Message,13,"#993C24",true));
        for(int i=0;i<options.Presets.Length;i++)Add(AudioCard(i),10);
        var add=Btn("添加方案",()=>{
            audio.Configure(audio.Options.Add());
            RefreshAudio();
            pane.ScrollToEnd();
        });
        add.Content=Row(Glyph("\uE710",14,Accent),Txt("添加方案",14,Accent,true).Gap(left:8));
        add.HorizontalContentAlignment=HorizontalAlignment.Center;
        add.Background=B("#D4FFFFFF");add.BorderBrush=B("#8EC8C3");
        AutomationProperties.SetName(add,"添加方案");
        Add(add);
        Add(Txt("选项自动保存。重新插拔设备后可点“刷新设备”。应用如果单独指定了扬声器或麦克风，请先在应用中选择系统默认设备。",12,Muted).Gap(left:5,right:5));
        FrameworkElement AudioCard(int index){
            var preset=options.Presets[index];
            void Set(AudioPreset next)=>Update(o=>o.Change(index,next));
            var title=Txt(preset.Name,15,Ink,true);
            title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;
            title.ToolTip=preset.Name;
            var rename=Btn("",()=>{
                var name=InputName(this,"重命名音频方案",preset.Name,"输入最多 32 个字符的名称，切换时会显示该名称。");
                if(!string.IsNullOrWhiteSpace(name))Set(preset with{Name=name!});
            });
            rename.Content=Glyph("\uE70F",13,Muted);
            rename.Background=Brushes.Transparent;rename.BorderThickness=new(0);rename.Padding=new(7);
            AutomationProperties.SetName(rename,"重命名 · "+preset.Name);rename.ToolTip="重命名方案";
            var remove=Btn("",()=>{
                if(Ask($"删除音频方案“{preset.Name}”？\n将解除它的快捷键，当前播放和录音设备保持不变。"))
                    Update(o=>o.Remove(index));
            });
            remove.Content=Glyph("\uE74D",13,"#A24D45");
            remove.Background=Brushes.Transparent;remove.BorderThickness=new(0);remove.Padding=new(7);
            remove.ToolTip="删除方案";AutomationProperties.SetName(remove,"删除方案 · "+preset.Name);
            var shortcut=AudioShortcut.Parse(preset.Key);
            var key=Btn("",()=>AudioEditor(index).ShowDialog());
            var caption=Txt(shortcut.Empty?"设置快捷键":shortcut.Display,13,shortcut.Empty?Muted:Ink);
            caption.TextWrapping=TextWrapping.NoWrap;caption.TextTrimming=TextTrimming.CharacterEllipsis;
            key.Content=Docked(caption,Glyph("\uE765",14,Muted).Gap(left:6));
            key.Padding=M(10,8,10,8);key.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            key.Width=186;key.ToolTip=shortcut.Display+" · 点击修改";
            AutomationProperties.SetName(key,preset.Name+"快捷键");
            bool active=state.Active(preset);
            var apply=Btn(active?"使用中":"切换",()=>audio.Switch(index),!active&&preset.Assigned);
            apply.Width=82;apply.IsEnabled=preset.Assigned&&!m.Preview;
            AutomationProperties.SetName(apply,"切换到"+preset.Name);
            if(active){apply.Foreground=B(Accent);apply.Background=B("#DCF4EE");apply.BorderBrush=B("#9BDAD1");}
            var heading=Docked(Docked(title,Row(rename,remove).Gap(right:7)),Row(key,apply.Gap(left:10)));
            var card=Stack(heading);
            void AddPicker(bool capture){
                var chosen=capture?preset.Input:preset.Output;
                var devices=(capture?state.Inputs:state.Outputs).ToList();
                int selected=chosen==null?-1:devices.FindIndex(d=>AudioState.Same(d.Id,chosen.Id));
                var items=new List<string>{"保持不变"};
                foreach(var device in devices){
                    bool duplicate=devices.Count(d=>d.Name==device.Name)>1;
                    items.Add(duplicate?device.Name+" · "+device.Id.Substring(Math.Max(0,device.Id.Length-7)).TrimEnd('}'):device.Name);
                }
                if(chosen!=null&&selected<0){
                    selected=devices.Count;devices.Add(chosen);items.Add("未连接 · "+chosen.Name);
                }
                var combo=Choice(items.ToArray(),selected+1,n=>{
                    var device=n==0?null:devices[n-1];
                    Set(capture?preset with{Input=device}:preset with{Output=device});
                });
                combo.Width=double.NaN;combo.HorizontalAlignment=HorizontalAlignment.Stretch;
                combo.ToolTip=combo.SelectedItem;
                var tooltips=new Style(typeof(ComboBoxItem),combo.ItemContainerStyle);
                tooltips.Setters.Add(new Setter(ToolTipProperty,new System.Windows.Data.Binding()));
                combo.ItemContainerStyle=tooltips;
                var caption=capture?"麦克风":"扬声器";
                AutomationProperties.SetName(combo,preset.Name+" · "+caption);
                var label=Txt(caption,13,Muted);label.Width=58;
                var row=new DockPanel();row.Children.Add(label);row.Children.Add(combo);
                card.Children.Add(row.Gap(top:8));
            }
            AddPicker(false);AddPicker(true);
            string message=audio.Conflict(index);
            if(message!="")card.Children.Add(Txt(message,12,"#993C24").Gap(top:7));
            var border=Card(card);
            border.Padding=M(16,12,16,14);
            if(active)border.BorderBrush=B("#68BAB0");
            return border;
        }
    }
}
