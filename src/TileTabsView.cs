namespace QiGe;

internal sealed partial class TileWindow {
    const int TabHeight=32;
    Border? tabStrip;
    UniformGrid? tabButtons;
    Button? tabDrop;
    (int Current,int Count,int Capacity,string Ink,bool Shadow) lastTabs;

    void SyncTabs(){
        var tabs=Tile.Tabs;
        bool show=tabs!=null&&!Tile.Folded;
        head.Height=new GridLength(Bar+(show?TabHeight:0));
        if(tabs==null||!show){
            if(tabStrip!=null)frame.Children.Remove(tabStrip);
            tabStrip=null;tabButtons=null;tabDrop=null;
            return;
        }
        int count=tabs.Pages.Count;
        int capacity=Platform.Clamp((int)(((frame.ActualWidth>0?frame.ActualWidth:Width)-48)/68),2,count);
        bool overflow=capacity<count;
        var state=(tabs.Current,count,capacity,ink,label.Effect!=null);
        if(tabStrip!=null&&lastTabs==state)return;
        lastTabs=state;
        var row=new DockPanel();
        if(tabStrip==null){
            tabStrip=Box(row,"Transparent",0,0);
            tabStrip.Height=TabHeight;tabStrip.VerticalAlignment=VerticalAlignment.Bottom;
            tabStrip.Padding=M(7,0,7,4);
            tabStrip.MouseRightButtonUp+=(_,e)=>{e.Handled=true;OpenMenu();};
            tabStrip.PreviewMouseWheel+=(_,e)=>{
                if(IsBusy||Mouse.Captured!=null)return;
                e.Handled=true;
                CycleTab(e.Delta>0);
            };
            frame.Children.Insert(1,tabStrip);
        }else tabStrip.Child=row;
        tabButtons=new UniformGrid{Rows=1};
        tabDrop=null;
        if(overflow||count<TileTabs.Limit){
            string glyph=overflow?"\uE712":"\uE710";
            var more=IconBtn(glyph,overflow?"所有标签页":"新建标签页",()=>{
                if(overflow){
                    var list=MenuOf();
                    AddTabChoices(list);
                    list.Items.Add(Divider());list.Items.Add(NewTabAction());
                    Popup(list);
                }else EditTab(-1);
            });
            more.Width=26;more.Height=26;more.Content=Glyph(glyph,13,ink);
            DockPanel.SetDock(more,Dock.Right);row.Children.Add(more);
        }
        row.Children.Add(tabButtons);
        int start=Platform.Clamp(tabs.Current-capacity/2,0,count-capacity);
        bool light=ink=="#FFFFFF";
        for(int i=start;i<start+capacity;i++){
            int page=i;
            bool active=page==tabs.Current;
            string title=tabs.Pages[page].Title;
            var text=Txt(title,12.5,ink,active);
            text.TextTrimming=TextTrimming.CharacterEllipsis;text.TextWrapping=TextWrapping.NoWrap;
            text.TextAlignment=TextAlignment.Center;text.Effect=label.Effect;
            var button=Btn("",()=>SwitchTab(page));
            button.Tag=page;button.Height=26;button.Padding=M(4,0,4,0);button.Margin=M(2,0,2,0);
            button.Focusable=false;button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.Content=text;button.ToolTip=title+" · 右键管理，可将图标拖到这里";
            System.Windows.Automation.AutomationProperties.SetName(button,title);
            button.Background=B(active?(light?"#39FFFFFF":"#21132B3C"):(light?"#0EFFFFFF":"#0A132B3C"));
            button.BorderBrush=Brushes.Transparent;
            button.MouseRightButtonUp+=(_,e)=>{
                e.Handled=true;
                var menu=MenuOf(NewTabAction());
                AddTabActions(menu,page);
                Popup(menu);
            };
            tabButtons.Children.Add(button);
        }
    }
    internal int TabAt(Native.Pt p)=>tabButtons==null?-1:TabAt(surface.PointFromScreen(new Point(p.X,p.Y)));
    int TabAt(Point point){
        if(tabButtons==null||point.Y>=0)return -1;
        foreach(Button button in tabButtons.Children){
            if(button.IsVisible&&new Rect(button.RenderSize).Contains(surface.TranslatePoint(point,button)))
                return (int)button.Tag;
        }
        return -1;
    }
    void MarkDropTab(int page){
        if(tabDrop!=null&&(int)tabDrop.Tag==page)return;
        if(tabDrop!=null){tabDrop.BorderBrush=Brushes.Transparent;tabDrop=null;}
        if(page<0||tabButtons==null)return;
        foreach(Button button in tabButtons.Children){
            if((int)button.Tag!=page)continue;
            tabDrop=button;
            button.BorderBrush=B(ink=="#FFFFFF"?"#7CFFE7":"#087B76");
            break;
        }
    }
    void TabChanged(){
        ClearIcons();ResetIconScroll();
        if(IsKeyboardFocusWithin)surface.Focus();
        // A moved path may also occur on the destination page. Never carry
        // the old page's drag state, focus or outstanding reads across tabs.
        ClearCards(false);
        Refresh();Manager.Changed();
    }
    void CycleTab(bool backwards){
        if(Tile.Tabs is not {} tabs)return;
        int n=tabs.Pages.Count;
        SwitchTab((tabs.Current+(backwards?-1:1)+n)%n);
    }
    internal void SwitchTab(int page){
        if(!closed&&itemEdit==null&&Tile.SelectTab(page))TabChanged();
    }
    internal void MoveTabItems(string[] paths,int destination){
        if(!closed&&itemEdit==null&&Tile.MoveToTab(paths,destination))TabChanged();
    }
    void EditTab(int page){
        Dispatcher.BeginInvoke(()=>WithMenu(()=>{
            if(closed||itemEdit!=null)return;
            var list=Tile.Tabs?.Pages;
            string initial="";
            if(page<0){
                if(list?.Count>=TileTabs.Limit)return;
                int n=(list?.Count??1)+1;
                do{initial="标签 "+n++;}while(list?.Any(p=>p.Title==initial)==true);
            }else if(list!=null&&page<list.Count)initial=list[page].Title;
            else return;
            var name=InputName(this,page<0?"新建标签页":"重命名标签页",initial,
                "最多 "+TileTabs.TitleLimit+" 个字符。标签页只用于分组，原文件位置保持不变。");
            if(name==null||closed)return;
            if(!Tile.SetTabName(page,name)){
                Warn("请使用未重复的名称，长度为 1 至 "+TileTabs.TitleLimit+" 个字符。");return;
            }
            if(page<0){
                if(Tile.Folded)Fold(false);
                TabChanged();
            }else{
                lastTabs=default;SyncTabs();Manager.Changed();
            }
        }));
    }
    void CloseTab(int page){
        Dispatcher.BeginInvoke(()=>WithMenu(()=>{
            if(closed||itemEdit!=null||Tile.Tabs is not {} tabs||page<0||page>=tabs.Pages.Count)return;
            var neighbor=tabs.Pages[page==0?1:page-1];
            if(Ask("删除标签页“"+tabs.Pages[page].Title+"”？其中所有项目将并入“"+neighbor.Title+"”，原文件保留。")&&
               !closed&&Tile.MergeTab(page))TabChanged();
        }));
    }
    MenuItem NewTabAction(){
        var item=MI("\uE710","新建标签页…",()=>EditTab(-1));
        item.IsEnabled=(Tile.Tabs?.Pages.Count??0)<TileTabs.Limit;
        return item;
    }
    void AddTabActions(ItemsControl menu,int page){
        menu.Items.Add(MI("\uE8AC","重命名标签页…",()=>EditTab(page)));
        menu.Items.Add(MI("\uE738","合并并删除标签页…",()=>CloseTab(page)));
        var paths=SelectedPaths();
        if(paths.Length==0)return;
        if(page!=Tile.ActiveTab){
            menu.Items.Add(MI("\uE8DE","将选中项移到这里",()=>MoveTabItems(paths,page)));
        }else{
            var move=MI("\uE8DE","将选中项移到…",()=>{});
            AddTabChoices(move,paths);
            menu.Items.Add(move);
        }
    }
    void AddTabChoices(ItemsControl menu,string[]? move=null){
        if(Tile.Tabs is not {} tabs)return;
        for(int i=0;i<tabs.Pages.Count;i++){
            int page=i;
            if(move!=null&&page==tabs.Current)continue;
            menu.Items.Add(MI("\uE8F1",tabs.Pages[page].Title,()=>{
                if(move==null)SwitchTab(page);else MoveTabItems(move,page);
            },page==tabs.Current));
        }
    }
    MenuItem TabMenu(){
        var menu=MI("\uE8F1","标签页",()=>{});
        menu.Items.Add(NewTabAction());
        if(Tile.Tabs!=null){
            AddTabActions(menu,Tile.ActiveTab);
            menu.Items.Add(Divider());
            AddTabChoices(menu);
        }
        return menu;
    }
}
