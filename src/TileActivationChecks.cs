#if QIGE_CHECKS
namespace QiGe;

internal sealed partial class Manager {
    internal static async Task CheckTileActivation(string work,Action<bool,string> expect){
        // Use our own two boundary HWNDs instead of Progman or a foreground app.
        // No desktop hooks, input injection, cursor moves or real file actions.
        using var manager=new Manager(null,true);
        var config=manager.Config=new Profile{FollowDesktopSize=false,IconSize=34,AutoFold=false};
        var folder=Directory.CreateDirectory(Path.Combine(work,"单击层级")).FullName;
        static Window Boundary()=>new(){
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            ShowActivated=false,ShowInTaskbar=false,IsHitTestVisible=false,
            Left=20,Top=20,Width=20,Height=20,AllowsTransparency=true,Background=Brushes.Transparent
        };
        var floor=Boundary();
        var guard=Boundary();
        try{
            floor.Show();
            manager.host=Native.Handle(floor);
            for(int i=0;i<2;i++){
                var file=Path.Combine(folder,$"{i}.txt");
                File.WriteAllText(file,"test");
                var tile=new Tile{Title="单击测试 "+i,Auto=false,Locked=true,Frosted=true,Opacity=40,
                    X=60+i*280,Y=90,Width=260,Height=180,Paths=new(){file}};
                config.Tiles.Add(tile);
                var pane=new TileWindow(tile,config,manager);
                manager.Windows.Add(pane);
                pane.Show();pane.Place();pane.UpdateLayout();
            }
            guard.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var panes=manager.Windows.ToArray();
            var cards=panes.Select(w=>w.Cards.Single()).ToArray();
            var glass=panes.Select(w=>w.BackdropHwnd).ToArray();
            var order=new List<nint>{Native.Handle(guard)};
            for(int i=0;i<panes.Length;i++){
                order.Add(panes[i].Hwnd);
                if(glass[i]!=0)order.Add(glass[i]);
            }
            order.Add(manager.host);
            // Independently sample visible windows. Do not use the production
            // ordering filter here: a visible obstruction must always fail.
            static nint NextVisible(nint h){
                for(int n=0;n<128;n++){
                    h=Native.GetWindow(h,2);
                    if(h==0||Native.IsWindowVisible(h))return h;
                }
                return 0;
            }
            bool Ordered(){
                for(int i=1;i<order.Count;i++)
                    if(NextVisible(order[i-1])!=order[i])return false;
                return true;
            }
            bool Adjacent(){
                for(int i=0;i<panes.Length;i++)
                    if(panes[i].BackdropHwnd!=glass[i]||glass[i]!=0&&
                        (!Native.IsWindowVisible(glass[i])||NextVisible(panes[i].Hwnd)!=glass[i]))return false;
                return true;
            }
            // NOSIZE | NOMOVE | NOACTIVATE | NOOWNERZORDER. Only arrange the fixture.
            bool placed=true;
            for(int i=1;i<order.Count;i++)
                placed&=Native.SetWindowPos(order[i],order[i-1],0,0,0,0,0x213);
            bool ready=placed&&Ordered()&&Adjacent()&&cards.All(c=>c.IsVisible);
            expect(ready,$"单击测试的两个格子和测试宿主已就位，毛玻璃窗 {glass.Count(h=>h!=0)} 个");
            if(!ready)return;

            static void ClickPart(IconCard card,RoutedEvent routed)=>card.RaiseEvent(
                new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=routed});
            string? brokenOrder=null,brokenGlass=null;
            void Sample(int round,string phase){
                if(!Ordered())brokenOrder??=$"第 {round+1} 次{phase}";
                if(!Adjacent())brokenGlass??=$"第 {round+1} 次{phase}";
            }
            int captured=0,released=0,selected=0,focused=0,raised=0;
            nint RecordMove(nint hwnd,int message,nint wp,nint lp,ref bool handled){
                if((message==0x0047||message==0x0006)&&!Adjacent())raised++;
                return 0;
            }
            foreach(var pane in panes)HwndSource.FromHwnd(pane.Hwnd)?.AddHook(RecordMove);
            const int rounds=16;
            for(int k=0;k<rounds;k++){
                // Start next to the host, then repeat on the active pane before switching.
                int index=1-(k/2)%2;
                var card=cards[index];
                var pane=panes[index];
                try{
                    ClickPart(card,UIElement.MouseLeftButtonDownEvent);
                    if(card.IsMouseCaptured&&pane.IsBusy)captured++;
                    Sample(k,"按下");
                    // Force the 750 ms poll collision before mouse-up. Yielding here
                    // would let a physical mouse move cancel the synthetic press.
                    manager.Layer();
                    Sample(k,"捕获期间轮询");
                    ClickPart(card,UIElement.MouseLeftButtonUpEvent);
                    if(!card.IsMouseCaptured&&!pane.IsBusy)released++;
                    Sample(k,"松开");
                }finally{if(card.IsMouseCaptured)card.ReleaseMouseCapture();}
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Sample(k,"绘制后");
                if(manager.selectedPane==pane&&card.Marked&&!cards[1-index].Marked&&
                    pane.SelectedPaths().SequenceEqual(new[]{card.Path}))selected++;
                if(pane.IsActive&&card.IsKeyboardFocused)focused++;
            }
            foreach(var pane in panes)HwndSource.FromHwnd(pane.Hwnd)?.RemoveHook(RecordMove);
            if(glass.Any(h=>h!=0))expect(raised==0,$"单击期间窗口位置通知未拆开毛玻璃背景，拆开次数 {raised}");
            expect(captured==rounds&&released==rounds,$"单击捕获与释放完整，按下 {captured} 次，松开 {released} 次");
            expect(brokenOrder==null,$"重复及跨格单击前后和捕获期间，整组窗口层级保持稳定 {brokenOrder}");
            if(glass.Any(h=>h!=0))
                expect(brokenGlass==null,$"单击期间毛玻璃背景保持原句柄并紧邻对应格子 {brokenGlass}");
            expect(selected==rounds,$"每次单击只保留目标图标的选择，符合 {selected}/{rounds}");
            expect(focused==rounds,$"每次单击保留格子激活和图标键盘焦点，符合 {focused}/{rounds}");
        }finally{
            manager.host=0;
            foreach(var pane in manager.Windows.ToArray()){
                foreach(var card in pane.Cards)if(card.IsMouseCaptured)card.ReleaseMouseCapture();
                pane.Close();
            }
            manager.Windows.Clear();
            guard.Close();floor.Close();
        }
    }
}
#endif
