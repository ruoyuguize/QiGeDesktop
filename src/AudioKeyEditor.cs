using System.Windows.Automation;
namespace QiGe;

internal sealed partial class Settings {
    // A focused editor handles ordinary keys. Registered QiGe combinations
    // are forwarded from the existing WM_HOTKEY channel while it is active.
    internal Window AudioEditor(int index){
        var audio=m.Audio;
        var item=audio.Options.Presets[index];
        var w=new Window{ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Owner=this};
        Base(w,"设置音频快捷键",482,345);
        w.SizeToContent=SizeToContent.Height;w.WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var name=Txt(item.Name,17,Ink,true);
        var display=Txt("",21,Accent,true);
        display.HorizontalAlignment=HorizontalAlignment.Center;
        var status=Txt("",12.5,Muted);
        status.MinHeight=24;
        var key=AudioShortcut.Parse(item.Key);
        var mainKeys=new uint[]{0}.Concat(AudioShortcut.Names.Keys).ToArray();
        var modifiers=new Dictionary<uint,Button>();
        bool syncing=false;
        Button save=null!;
        ComboBox main=null!;
        main=Choice(mainKeys.Select(AudioShortcut.Label).ToArray(),Array.IndexOf(mainKeys,key.Vk),
            i=>{if(!syncing)ShowKey(key with{Vk=mainKeys[i]});});
        main.Width=156;
        AutomationProperties.SetName(main,"主键");
        Button Modifier(string text,uint mask){
            var b=Btn(text,()=>ShowKey(key with{Mods=key.Mods^mask}));
            b.Width=76;b.Padding=M(8,8,8,8);
            modifiers.Add(mask,b);
            return b;
        }
        var row=Docked(Actions(Modifier("Ctrl",2),Modifier("Alt",1),Modifier("Shift",4)),main);
        save=Btn("保存",()=>{
            var issue=audio.Check(index,key);
            if(issue!=""){ShowKey(key);return;}
            try{
                audio.Configure(audio.Options.Change(index,item with{Key=key.Code}));
                w.Close();RefreshAudio();
            }catch(Exception ex){
                status.Text=ex.Message;status.Foreground=B("#A03C25");
            }
        },true);
        var cancel=Btn("取消",w.Close);cancel.IsCancel=true;
        var clear=Btn("清除快捷键",()=>ShowKey(default));
        void ShowKey(AudioShortcut value){
            key=value;
            syncing=true;
            try{
                main.SelectedIndex=Math.Max(0,Array.IndexOf(mainKeys,value.Vk));
                foreach(var pair in modifiers){
                    bool chosen=(value.Mods&pair.Key)!=0;
                    var b=pair.Value;
                    b.Background=B(chosen?"#D9F4EE":"White");b.Foreground=B(chosen?Accent:Ink);
                    b.BorderBrush=B(chosen?"#54AFA6":"#D4E0E6");
                    AutomationProperties.SetHelpText(b,chosen?"已选中":"未选中");
                }
            }finally{syncing=false;}
            var issue=audio.Check(index,value);
            display.Text=value.Empty?(value.Mods==0?"仅按钮":"请选择主键"):value.Display;
            status.Text=issue!=""?issue:value.Empty?"只通过方案按钮切换，不占用快捷键。":
                !audio.Options.Enabled?"组合可用。打开全局快捷键后生效。":
                !item.Assigned?"组合可用。选好设备后生效。":"快捷键可用";
            status.Foreground=B(issue==""?Accent:"#A03C25");
            save.IsEnabled=issue=="";
        }
        w.Content=new Border{Background=B(BackgroundColor),Child=Stack(name,Txt("直接按下组合键，也可以点选修饰键和主键。",13,Muted).Gap(6),
            Box(display,"#E7F3F2",11,16,"#B8DEDA").Gap(16,14),row,status.Gap(9,13),
            Docked(Row(clear),Row(cancel.Gap(right:9),save))).Gap(21,22,24,24)};
        w.PreviewKeyDown+=(_,e)=>{
            if(main.IsDropDownOpen)return;
            var input=e.Key==Key.System?e.SystemKey:e.Key==Key.ImeProcessed?e.ImeProcessedKey:e.Key;
            if(input is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or
                Key.RightShift or Key.LWin or Key.RWin or Key.Tab or Key.Escape)return;
            if(Keyboard.Modifiers==ModifierKeys.None&&input is Key.Enter or Key.Space)return;
            e.Handled=true;
            if(!e.IsRepeat)ShowKey(new AudioShortcut((uint)Keyboard.Modifiers,(uint)KeyInterop.VirtualKeyFromKey(input)));
        };
        void Detach(){if(audio.Recording==ShowKey)audio.Recording=null;}
        w.Activated+=(_,_)=>{audio.Recording=ShowKey;ShowKey(key);};
        w.Deactivated+=(_,_)=>Detach();w.Closed+=(_,_)=>Detach();
        ShowKey(key);
        return w;
    }
}
