using System.Windows.Automation;

namespace QiGe;

internal sealed partial class Settings {
    void EditTaskbarRules(){
        var options=m.Taskbar.Options;
        // Edit a private copy so Esc, Cancel and closing the dialog all discard
        // the entire session, including deletions and changes to other rows.
        var draft=options.Rules.Select(r=>new TaskbarRule{
            Scene=r.Scene,Kind=r.Kind,Target=r.Target,Active=r.Active,Inactive=r.Inactive
        }).ToList();
        var scenes=new[]{"桌面默认","有可见窗口","窗口最大化","开始菜单打开","搜索打开","任务视图打开","节能模式"};
        var kinds=new[]{"process_name","window_title","window_class"};
        var kindsText=new[]{"进程名","窗口标题","窗口类"};
        var ignored=new HashSet<string>(options.Ignore.Split(';','；',',','，','\n','\r').Select(x=>x.Trim()),StringComparer.OrdinalIgnoreCase);
        var area=SystemParameters.WorkArea;
        var dialog=new Window{ShowInTaskbar=false,MinWidth=590,MinHeight=365};
        Base(dialog,"栖格桌面  /  窗口规则",Math.Min(694,area.Width),Math.Min(512,area.Height));
        if(IsVisible){dialog.Owner=this;dialog.WindowStartupLocation=WindowStartupLocation.CenterOwner;}

        var list=new ListBox{Background=Brushes.Transparent,BorderThickness=new(0),HorizontalContentAlignment=HorizontalAlignment.Stretch};
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        AutomationProperties.SetName(list,"窗口规则列表");
        var editor=new Border();
        var summary=Txt("",12,Muted);
        Button remove=null!;
        remove=Btn("删除当前规则",Remove);
        remove.Foreground=B("#B63443");
        var add=Btn("新增规则",NewRule);
        var save=Btn("保存",Save,true);save.IsDefault=true;
        var cancel=Btn("取消",()=>dialog.DialogResult=false);cancel.IsCancel=true;
        var root=new DockPanel{Margin=M(20,16,20,17)};
        var header=Docked(Info("窗口规则","规则随对应场景启用。引用的样式会随场景外观同步更新。"),add).Gap(bottom:15);
        DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
        var footer=Docked(Row(remove,summary.Gap(left:12)),Row(cancel.Gap(right:9),save)).Gap(15);
        DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        var left=Box(list,"#BCFFFFFF",12,6,"#DCE7ED").Gap(right:12);
        left.Width=182;DockPanel.SetDock(left,Dock.Left);root.Children.Add(left);
        root.Children.Add(Scroller(editor));
        var panel=new Grid();panel.Children.Add(root);Glass.Apply(dialog,panel);dialog.Content=panel;

        string? Error(TaskbarRule r){
            if(string.IsNullOrWhiteSpace(r.Target))return "请输入匹配目标。";
            if(!r.Valid)return r.Kind=="process_name"?"请输入完整的 .exe 文件名，不含路径。":"请使用 1 至 260 个字符，不含控制字符。";
            var comparison=r.Kind=="process_name"?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
            int duplicate=draft.FindIndex(x=>x!=r&&x.Scene==r.Scene&&x.Kind==r.Kind&&string.Equals(x.Target,r.Target,comparison));
            return duplicate<0?null:$"与第 {duplicate+1} 条规则重复，请修改或删除其中一条。";
        }
        string? IgnoreWarning(TaskbarRule r){
            if(r.Kind!="process_name")return null;
            if(new[]{"栖格桌面.exe","wallpaper32.exe","wallpaper64.exe"}.Contains(r.Target,StringComparer.OrdinalIgnoreCase))
                return "栖格和壁纸进程会自动忽略，此规则不会触发。";
            return ignored.Contains(r.Target)?"该程序在忽略列表中。请先从“忽略程序”中移除，规则才能生效。":null;
        }
        static void Caption(ListBoxItem item,TaskbarRule r,string sub){
            var name=string.IsNullOrWhiteSpace(r.Target)?"新规则":r.Target;
            var title=Txt(name,13,Ink,true);title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;
            item.Content=Stack(title,Txt(sub,11.5,Muted).Gap(4)).Gap(6,6,4,4);
            item.ToolTip=name;AutomationProperties.SetName(item,name+" "+sub);
        }
        void UpdateRow(int i){
            var rule=draft[i];
            Caption((ListBoxItem)list.Items[i],rule,scenes[rule.Scene]+" · "+kindsText[Array.IndexOf(kinds,rule.Kind)]);
        }
        void ShowEditor(){
            int i=list.SelectedIndex;
            remove.IsEnabled=i>=0;
            summary.Text=$"共 {draft.Count} 条规则";
            if(i<0){
                editor.Child=Card(Info("暂无规则","点击“新增规则”，为特定窗口选择任务栏样式。"));
                return;
            }
            var r=draft[i];
            var state=Txt("",12,Muted);var hint=Txt("",12,Muted);var warning=Txt("",12,"#985421");
            void Refresh(){
                UpdateRow(i);
                state.Text=options.Scenes[r.Scene].Enabled?"此场景已启用。":$"当前场景未启用。保存后请在“任务栏美化”中启用“{scenes[r.Scene]}”。";
                state.Foreground=B(options.Scenes[r.Scene].Enabled?Accent:Muted);
                hint.Text=r.Kind switch{
                    "process_name"=>"填写进程文件名，例如 notepad.exe。",
                    "window_title"=>"填写窗口标题中包含的文字，区分大小写。",
                    _=>"填写窗口类名，例如 CabinetWClass。"
                };
                warning.Text=Error(r)??IgnoreWarning(r)??"";
            }
            ComboBox Field(string name,string[] labels,int selected,Action<int> set){
                var combo=Choice(labels,selected,j=>{set(j);Refresh();});
                AutomationProperties.SetName(combo,name);
                return combo;
            }
            var scene=Field("规则场景",new[]{scenes[1],scenes[2]},r.Scene-1,j=>r.Scene=j+1);
            var kind=Field("匹配方式",kindsText,Array.IndexOf(kinds,r.Kind),j=>r.Kind=kinds[j]);
            var active=Field("激活时样式",scenes,r.Active,j=>r.Active=j);
            var inactive=Field("未激活时样式",new[]{"沿用激活样式"}.Concat(scenes).ToArray(),r.Inactive+1,j=>r.Inactive=j-1);
            var target=new TextBox{Text=r.Target,MaxLength=260,Background=Brushes.Transparent,BorderThickness=new(0),VerticalContentAlignment=VerticalAlignment.Center};
            AutomationProperties.SetName(target,"匹配目标");
            var field=Box(target,"#FAFFFFFF",9,0,"#CADBE2");field.MinHeight=36;field.Padding=M(10,5,10,5);
            target.GotKeyboardFocus+=(_,_)=>field.BorderBrush=B(Accent);
            target.LostKeyboardFocus+=(_,_)=>field.BorderBrush=B("#CADBE2");
            target.TextChanged+=(_,_)=>{r.Target=r.Kind=="process_name"?target.Text.Trim():target.Text;Refresh();};
            editor.Child=Card(Stack(
                Docked(Txt("规则场景",14,Ink,true),scene),state.Gap(6,13),
                Docked(Txt("匹配方式",14,Ink,true),kind),hint.Gap(6,6),field,
                Docked(Txt("激活时样式",14,Ink,true),active).Gap(15),
                Docked(Txt("未激活时样式",14,Ink,true),inactive).Gap(10),warning.Gap(10)));
            Refresh();
            if(r.Target.Length==0)target.Focus();
        }
        void Select(int i){
            list.SelectedIndex=i;
            if(i<0)ShowEditor();
            else list.ScrollIntoView(list.Items[i]);
        }
        void NewRule(){
            var scene=taskbarScene is 1 or 2?taskbarScene:options.Scenes[1].Enabled?1:2;
            draft.Add(new TaskbarRule{Scene=scene});
            list.Items.Add(new ListBoxItem());Select(draft.Count-1);
        }
        void Remove(){
            int index=list.SelectedIndex;
            if(index<0)return;
            list.SelectedIndex=-1;
            draft.RemoveAt(index);list.Items.RemoveAt(index);
            Select(Math.Min(index,draft.Count-1));
        }
        void Save(){
            int bad=draft.FindIndex(r=>Error(r)!=null);
            if(bad>=0){Select(bad);return;}
            dialog.DialogResult=true;
        }
        for(int i=0;i<draft.Count;i++){list.Items.Add(new ListBoxItem());UpdateRow(i);}
        list.SelectionChanged+=(_,_)=>ShowEditor();
        if(draft.Count==0)NewRule();else Select(0);
        if(dialog.ShowDialog()!=true)return;
        m.Taskbar.Options.Rules=draft;
        m.Taskbar.Apply();
    }
}
