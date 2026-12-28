#if QIGE_CHECKS
namespace QiGe;

internal sealed partial class TileWindow {
    internal static async Task CheckItemEditor(string work,string output,Action<bool,string> expect){
        string root=Directory.CreateDirectory(Path.Combine(work,"格内编辑")).FullName;
        string FileAt(string name)=>Path.Combine(root,name);
        var first=FileAt("演示快捷方式.url");
        var second=FileAt("已有名称.url");
        const string contents="[InternetShortcut]\r\nURL=about:blank\r\n";
        File.WriteAllText(first,contents);File.WriteAllText(second,contents);
        var dir=Directory.CreateDirectory(FileAt("文件夹.测试")).FullName;
        using var manager=new Manager(null,true);
        var config=manager.Config=new Profile{FollowDesktopSize=false,AutoFold=false,IconSize=38};
        var tile=config.NewGroup("常用工具");
        tile.Width=340;tile.Height=196;tile.Locked=true;
        tile.Paths.AddRange(new[]{first,second,dir});
        var pane=new TileWindow(tile,config,manager);
        KeyEventArgs Press(FrameworkElement item,Key key){
            var args=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(item),Environment.TickCount,key){
                RoutedEvent=Keyboard.PreviewKeyDownEvent};
            item.RaiseEvent(args);return args;
        }
        try{
            pane.Show();pane.Place();pane.Activate();pane.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var card=pane.Cards.First();
            pane.SelectOnly(card);card.Focus();
            var press=Press(card,Key.F2);
            pane.UpdateLayout();
            var edit=pane.itemEdit??throw new InvalidOperationException("未进入格内编辑");
            var input=edit.Input;
            expect(press.Handled&&pane.IsBusy&&input.IsKeyboardFocused&&input.SelectedText=="演示快捷方式"&&
                input.ActualWidth>60&&input.ActualHeight>10&&IconLabel.CaptionOf(card)!.Opacity==0&&
                pane.nameOwner==null,"锁定格子位置时 F2 仍能在快捷方式名称处编辑，默认只选中主名");
            SavePicture((FrameworkElement)pane.Content,Path.Combine(output,"rename-inline.png"));
            bool deleted=false;manager.CheckDeleteRequest=_=>deleted=true;
            var key=Press(input,Key.Delete);
            manager.CheckDeleteRequest=null;
            expect(!deleted&&!key.Handled&&File.Exists(first),"改名编辑框中的 Delete 只编辑文字");
            input.Text="尚未提交";
            pane.Refresh();
            expect(pane.itemEdit==edit&&input.Text=="尚未提交","目录刷新不会打断正在输入的名称");
            Press(input,Key.Escape);pane.UpdateLayout();
            expect(pane.itemEdit==null&&File.Exists(first)&&!File.Exists(FileAt("尚未提交.url"))&&
                pane.SelectedPaths().Single()==first&&!pane.IsBusy,"Esc 取消改名，恢复图标、焦点与原名称");
            card=pane.Cards.First();card.Focus();
            Press(card,Key.F2);
            edit=pane.itemEdit!;
            edit.Input.Text="已有名称";Press(edit.Input,Key.Enter);
            pane.UpdateLayout();
            expect(pane.itemEdit==edit&&edit.Error.IsVisible&&File.Exists(second)&&File.Exists(first)&&
                edit.Input.IsKeyboardFocused,"重名时原位提示，保留输入焦点和两个文件");
            SavePicture((FrameworkElement)pane.Content,Path.Combine(output,"rename-conflict.png"));
            edit.Input.Text="新名称";Press(edit.Input,Key.Enter);pane.UpdateLayout();
            string renamed=FileAt("新名称.url");
            expect(!File.Exists(first)&&File.ReadAllText(renamed)==contents&&tile.Paths[0]==renamed&&
                pane.SelectedPaths().Single()==renamed&&pane.itemEdit==null&&pane.Cards.First().IsKeyboardFocused,
                "Enter 提交重命名，保留原件内容、后缀、选择和位置");
            var focused=pane.Cards.First();
            Press(focused,Key.Right);
            expect(pane.SelectedPaths().Single()==second,"改名后键盘方向键切换到下一项");
            Press(pane.Cards.ElementAt(1),Key.End);
            expect(pane.SelectedPaths().Single()==dir,"End 选中末项");
            var folder=pane.Cards.Last();
            await ShellMenu.CheckRenameSelection(pane,folder);
            expect(pane.itemEdit?.Input.SelectedText=="文件夹.测试","真实右键菜单的 rename 命令进入原位编辑，带点目录名全部选中");
            pane.itemEdit!.Input.Text="新文件夹";
            Press(pane.itemEdit.Input,Key.Enter);pane.UpdateLayout();
            expect(Directory.Exists(FileAt("新文件夹"))&&pane.SelectedPaths().Single()==FileAt("新文件夹"),
                "目录原位改名后仍选中，并可继续操作");
            pane.PressIcon(pane.Cards.First(),ModifierKeys.Control);
            Press(pane.Cards.Last(),Key.F2);
            expect(pane.itemEdit==null&&pane.SelectedPaths().Length==2,"多选时 F2 不会错误地改动某一个文件");
            pane.ClearIcons();
            var chosen=pane.Cards.First();pane.SelectOnly(chosen);chosen.Focus();
            pane.ScheduleItemRename(chosen);pane.CancelSlowRename();
            expect(pane.slowRename==null&&pane.itemEdit==null,"双击或拖动可取消慢单击编辑定时器");
        }finally{pane.Close();}
    }
}
#endif
