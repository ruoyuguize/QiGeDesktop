using System.Windows.Automation;
namespace QiGe;

internal sealed partial class TileWindow {
    // The editor only exists inside the current tile. Never use an input
    // window over the desktop, even for the last row or an extremely long name.
    sealed class EditSession {
        internal readonly IconCard Card;
        internal readonly ItemRename.Draft Draft;
        internal readonly TextBox Input;
        internal readonly TextBlock Error;
        internal readonly Border Panel;
        internal bool Committing;
        internal EditSession(IconCard card,ItemRename.Draft draft){
            Card=card;Draft=draft;
            Input=new TextBox{
                Text=draft.Text,FontSize=12.5,Foreground=B(Ink),Background=Brushes.White,
                TextWrapping=TextWrapping.Wrap,AcceptsReturn=false,TextAlignment=TextAlignment.Center,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,BorderThickness=new(0),
                Padding=new(2,3,2,3),MinHeight=24,MaxLength=255,AllowDrop=false
            };
            AutomationProperties.SetName(Input,"重命名格内项目");
            Error=Txt("",12,"#A02D23");Error.Visibility=Visibility.Collapsed;
            Error.Margin=M(6,2,6,4);
            Error.TextWrapping=TextWrapping.Wrap;
            Panel=Box(Stack(Input,Error),"#FFFFFF",3,1,"#138581");
            Panel.HorizontalAlignment=HorizontalAlignment.Left;
            Panel.VerticalAlignment=VerticalAlignment.Top;
            Grid.SetRow(Panel,1);
        }
    }

    EditSession? itemEdit;
    bool refreshAfterEdit;
    DispatcherTimer? slowRename;
    void CancelSlowRename(){
        slowRename?.Stop();slowRename=null;
    }
    internal void ScheduleItemRename(IconCard card){
        CancelSlowRename();
        if(!Platform.Absolute(card.Path))return;
        // Wait out the double-click interval before starting a slow rename.
        slowRename=Timer(Forms.SystemInformation.DoubleClickTime,()=>{
            CancelSlowRename();
            if(IsActive&&card.IsKeyboardFocused&&Mouse.LeftButton==MouseButtonState.Released)
                BeginItemRename(card);
        });
        slowRename.Start();
    }
    void BindItemEditing(){
        PreviewMouseDown+=(_,e)=>{
            CancelSlowRename();
            if(itemEdit is {} session&&!session.Panel.IsMouseOver&&!FinishItemRename(true,false))
                e.Handled=true;
        };
        PreviewMouseWheel+=(_,e)=>{
            CancelSlowRename();
            if(itemEdit is {} session&&!session.Panel.IsMouseOver)e.Handled=true;
        };
        PreviewDragEnter+=(_,e)=>{
            CancelSlowRename();
            if(itemEdit!=null){e.Effects=DragDropEffects.None;e.Handled=true;}
        };
        Deactivated+=(_,_)=>{
            CancelSlowRename();
            if(itemEdit is not {} session||session.Committing)return;
            if(session.Input.ContextMenu?.IsOpen==true)return;
            if(FinishItemRename(true,false))Manager.ForgetPane(this);
        };
        IsVisibleChanged+=(_,_)=>{
            if(!IsVisible){CancelSlowRename();FinishItemRename(false,false);}
        };
        Closing+=(_,_)=>{CancelSlowRename();FinishItemRename(false,false);};
        scroll.ScrollChanged+=(_,_)=>{
            CancelSlowRename();
            if(itemEdit is {} session)PositionEditor(session);
        };
    }
    void PositionEditor(EditSession edit){
        if(IconLabel.CaptionOf(edit.Card) is not {} label||!label.IsVisible)return;
        double w=surface.ActualWidth,h=surface.ActualHeight;
        if(w<50||h<34)return;
        var anchor=label.TranslatePoint(new Point(label.ActualWidth/2,0),surface);
        bool invalid=edit.Error.Visibility==Visibility.Visible;
        var box=edit.Panel;
        box.Width=Math.Min(w-16,invalid?300:Math.Max(70,edit.Card.ActualWidth));
        box.MaxHeight=h-10;
        edit.Error.MaxHeight=Math.Max(16,Math.Min(50,h-40));
        edit.Input.MaxHeight=Math.Max(24,h-16-(invalid?edit.Error.MaxHeight+6:0));
        box.Margin=new(0);
        box.Measure(new Size(w,h));
        double left=Platform.Clamp(anchor.X-box.Width/2,8,w-box.Width-8);
        double top=Platform.Clamp(anchor.Y-5,4,Math.Max(4,h-box.DesiredSize.Height-6));
        box.Margin=M(left,top,0,0);
    }
    internal void BeginItemRename(IconCard card){
        CancelSlowRename();
        if(closed||Staged||IsBusy||!IsVisible||Tile.Folded||Manager.Hidden||Manager.Paused||
           Manager.Deleting||ShellMenu.Showing||Mouse.Captured!=null||!card.Marked||!card.IsVisible||
           !items.Children.Contains(card)||SelectedPaths().Length!=1||!Platform.Absolute(card.Path))return;
        HideIconName();pending.Stop();
        ItemRename.Draft draft;
        try{draft=ItemRename.Edit(card.Path);}
        catch(Exception ex){WithMenu(()=>Warn(ex.Message));return;}
        var session=itemEdit=new EditSession(card,draft);
        var input=session.Input;
        PrepareCard(card);card.BringIntoView();UpdateLayout();
        if(IconLabel.CaptionOf(card) is {} caption)caption.Opacity=0;
        ToolTipService.SetIsEnabled(card,false);
        frame.Children.Add(session.Panel);
        PositionEditor(session);
        input.PreviewKeyDown+=(_,e)=>{
            if(e.Key is not (Key.Enter or Key.Escape or Key.Tab))return;
            e.Handled=true;
            FinishItemRename(e.Key!=Key.Escape);
        };
        input.TextChanged+=(_,_)=>{
            if(itemEdit!=session)return;
            session.Error.Visibility=Visibility.Collapsed;
            session.Panel.BorderBrush=B("#138581");PositionEditor(session);
        };
        Activate();input.Focus();Keyboard.Focus(input);
        input.Select(0,draft.SelectionLength);
    }
    bool FinishItemRename(bool save,bool refocus=true){
        var edit=itemEdit;
        if(edit==null)return true;
        if(edit.Committing)return false;
        edit.Committing=true;
        string next=edit.Card.Path;
        if(save&&edit.Input.Text!=edit.Draft.Text){
            try{
                if(ItemRename.ChangesExtension(edit.Draft,edit.Input.Text)&&
                    !Ask("更改扩展名后，文件可能无法正常打开。确定更改扩展名吗？")){
                    edit.Committing=false;
                    edit.Input.Focus();return false;
                }
                next=Manager.RenameItem(Tile,edit.Draft,edit.Input.Text);
            }catch(Exception ex){
                edit.Committing=false;
                edit.Error.Text=ex.Message;edit.Error.ToolTip=ex.Message;
                edit.Error.Visibility=Visibility.Visible;
                edit.Panel.BorderBrush=B("#C54D3B");
                PositionEditor(edit);
                if(IsActive)edit.Input.Focus();
                return false;
            }
        }
        itemEdit=null;
        frame.Children.Remove(edit.Panel);
        ToolTipService.SetIsEnabled(edit.Card,true);
        IconLabel.CaptionOf(edit.Card)?.ClearValue(OpacityProperty);
        bool rebuild=refreshAfterEdit||next!=edit.Card.Path;
        refreshAfterEdit=false;
        if(rebuild){
            if(Tile.Mapped&&next!=edit.Card.Path)ShowMappedRename(edit.Card.Path,next);
            else Refresh();
        }
        if(IsVisible&&Cards.FirstOrDefault(c=>Profile.Eq(c.Path,next)) is {} result){
            SelectOnly(result);
            if(refocus&&IsActive){
                FocusItem(result);
            }
        }
        Schedule();
        return true;
    }

    void FocusItem(IconCard card){
        // Home / End can jump beyond every previously displayed row.
        PrepareCard(card);
        card.Focus();card.BringIntoView();UpdateLayout();RevealIconName(card);
    }

    bool HandleItemKey(KeyEventArgs e){
        CancelSlowRename();
        if(e.Handled||menu||Tile.Folded||IsBusy||Manager.Hidden||Manager.Paused||Manager.Deleting||
            ShellMenu.Showing||Mouse.Captured!=null||Keyboard.FocusedElement is Button or TextBoxBase)return false;
        var mods=Keyboard.Modifiers;
        if(mods==ModifierKeys.Control&&e.Key==Key.A){
            Manager.SelectPane(this);HideIconName();
            foreach(var c in Cards)c.Mark(true);
            pivot=Cards.FirstOrDefault()?.Path;
            return e.Handled=true;
        }
        if(mods is not (ModifierKeys.None or ModifierKeys.Shift))return false;
        if(e.Key is Key.F2 or Key.Enter){
            if(mods!=ModifierKeys.None)return false;
            var single=Cards.Where(c=>c.Marked).Take(2).ToArray();
            if(single.Length!=1)return false;
            if(!e.IsRepeat){
                if(e.Key==Key.F2)BeginItemRename(single[0]);else Manager.OpenItem(this,single[0].Path);
            }
            return e.Handled=true;
        }
        if(e.Key is not (Key.Home or Key.End or Key.Left or Key.Right or Key.Up or Key.Down))return false;
        var cards=Cards.ToArray();
        if(cards.Length==0)return false;
        int index=Array.FindIndex(cards,c=>c.IsKeyboardFocused);
        int columns=Math.Max(1,cards.TakeWhile(c=>Math.Abs(c.TranslatePoint(new Point(),items).Y-
            cards[0].TranslatePoint(new Point(),items).Y)<1).Count());
        int target=e.Key switch {
            Key.Home=>0,Key.End=>cards.Length-1,Key.Left=>index-1,Key.Right=>index+1,
            Key.Up=>index-columns,_=>index+columns
        };
        var next=cards[Platform.Clamp(target,0,cards.Length-1)];
        if(mods==ModifierKeys.Shift)PressIcon(next,mods);else SelectOnly(next);
        FocusItem(next);
        return e.Handled=true;
    }
}
