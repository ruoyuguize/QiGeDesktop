#if QIGE_CHECKS
using Drawing=System.Drawing;
namespace QiGe;

// The WPF visual and GetWindowRgn alone cannot tell whether DWM drew a
// rectangle behind a rounded tile. Put a known surface under a test tile.
internal static class BackdropChecks {
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    internal static int Start(Application app,string output){
        Directory.CreateDirectory(output);
        var log=Path.Combine(output,"composite.txt");
        File.WriteAllText(log,"");
        void Note(string line)=>File.AppendAllText(log,line+Environment.NewLine);
        app.Startup+=async (_,_)=>{
            Store.Dir=Path.Combine(output,"scratch");
            using var manager=new Manager(null,true);
            var sheet=new Canvas{Background=B("#B4B4B4")};
            var panel=new Window{Title="栖格圆角验证",WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                ShowActivated=false,ShowInTaskbar=false,Left=105,Top=105,Width=440,Height=250,Content=sheet};
            var tile=new Tile{Title="折叠测试",Width=323,Height=160,Auto=false,Folded=true,Locked=true,
                ColorHex="#192F49",Frosted=true,Opacity=26,Radius=5};
            var w=new TileWindow(tile,manager.Config,manager);
            var area=Forms.Screen.PrimaryScreen!.WorkingArea;
            var x=area.Left+100;var y=area.Top+150;
            try{
                panel.Show();var board=Native.Handle(panel);
                Native.ShowWindow(board,4);
                var scale=Native.GetDpiForWindow(board)/96d;
                for(int i=0;i<12;i++){
                    var stripe=new Border{Background=i%2==0?Brushes.White:Brushes.Black,Width=5,Height=250};
                    Canvas.SetLeft(stripe,32/scale+65+i*5);
                    sheet.Children.Add(stripe);
                }
                Native.SetWindowPos(board,-1,x-32,y-32,0,0,0x51);
                w.Show();Native.SetWindowPos(w.Hwnd,-1,x,y,0,0,0x51);
                await Task.Delay(250);
                async Task Measure(string name){
                    Native.SetWindowPos(board,-1,x-32,y-32,0,0,0x11);
                    Native.SetWindowPos(w.Hwnd,-1,0,0,0,0,0x13);
                    if(w.BackdropHwnd!=0)Native.SetWindowPos(w.BackdropHwnd,w.Hwnd,0,0,0,0,0x13);
                    await Task.Delay(190);DwmFlush();
                    Native.GetWindowRect(w.Hwnd,out var r);
                    var left=r.L;var top=r.T;
                    int width=r.W,height=r.H;
                    foreach(var point in new[]{new Native.Pt(left-4,top-4),new Native.Pt(r.R+4,r.B+4),new Native.Pt(left+width/2,top+height/2)}){
                        var target=Native.WindowFromPoint(point);
                        if(target!=w.Hwnd&&target!=board){
                            Native.GetWindowRect(board,out var b);
                            throw new InvalidOperationException($"测试表面被遮挡。panel={b.L},{b.T} {b.W}x{b.H} tile={r.L},{r.T} {r.W}x{r.H} point={point.X},{point.Y}");
                        }
                    }
                    using var img=new Drawing.Bitmap(width+16,height+16);
                    using(var g=Drawing.Graphics.FromImage(img))g.CopyFromScreen(left-8,top-8,0,0,img.Size);
                    int Value(int a,int b)=>img.GetPixel(a+8,b+8).R;
                    var bars=Enumerable.Range((int)(scale*68),(int)(scale*52)).Select(px=>Value(px,(int)(22*scale))).ToArray();
                    var corners=new[]{Value(0,0),Value(width-1,0),Value(0,height-1),Value(width-1,height-1)};
                    Note($"{name} {width}x{height} reference={Value(-4,-4)} corners={string.Join("/",corners)} edge={Value(width/2,0)} inside={Value(width/2,6)} contrast={bars.Max()-bars.Min()}");
                    if(w.BackdropHwnd!=0){
                        if(!Native.GetWindowRect(w.BackdropHwnd,out var b)||b.L!=r.L||b.T!=r.T||b.W!=width||b.H!=height)
                            throw new InvalidOperationException("背景位置或尺寸错误");
                    }
                    if(tile.Radius>0&&(corners.Any(c=>Math.Abs(c-Value(-4,-4))>2)||
                       Native.WindowFromPoint(new Native.Pt(left,top))!=board))throw new InvalidOperationException("圆角外出现方框或遮挡");
                    if((tile.Frosted==true&&(bars.Max()-bars.Min()>50||w.BackdropHwnd==0))||
                        (tile.Frosted==false&&bars.Max()-bars.Min()<150))throw new InvalidOperationException("背景模糊异常");
                    img.Save(Path.Combine(output,name+".png"),Drawing.Imaging.ImageFormat.Png);
                }
                await Measure("light-5");
                tile.Radius=32;w.StyleChanged();await Measure("light-32");
                sheet.Background=B("#080808");await Measure("dark-32");
                tile.Radius=5;w.StyleChanged();await Measure("dark-5");
                tile.Radius=0;w.StyleChanged();await Measure("square");
                tile.Radius=32;w.StyleChanged();
                w.Fold(false);w.MoveRaw(x+14,y+9);await Measure("expanded");
                w.Fold(true);w.MoveRaw(x,y);await Measure("folded");
                tile.Frosted=false;w.StyleChanged();await Measure("disabled");
                w.Close();panel.Close();app.Shutdown(0);
            }catch(Exception ex){Note(ex.ToString());app.Shutdown(1);}
        };
        return app.Run();
    }
}
#endif
