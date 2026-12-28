using Pixels=System.Drawing.Rectangle;

namespace QiGe;

internal sealed partial class TileWindow {
    // One hollow Thumb inside the existing HWND. Only its 5 DIP outline and
    // bottom-right grip participate in hit testing, even on a transparent tile.
    sealed class ResizeRing:Thumb {
        static readonly Pen edge=new(Brushes.Transparent,5);
        static readonly Pen grip=new(B("#90E1EFF5"),1.4);
        internal double Radius;
        internal ResizeRing(){OverridesDefaultStyle=true;Focusable=false;}
        protected override void OnRender(DrawingContext dc){
            double w=ActualWidth,h=ActualHeight;
            if(w<24||h<24)return;
            double r=Math.Max(0,Radius-2.5);
            dc.DrawRoundedRectangle(null,edge,new Rect(2.5,2.5,w-5,h-5),r,r);
            double inset=1+Math.Max(1,Radius*.27),x=w-inset,y=h-inset;
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(x-16,y-16,16,16));
            dc.DrawLine(grip,new(x-13,y-4),new(x-4,y-13));
            dc.DrawLine(grip,new(x-8,y-4),new(x-4,y-8));
        }
        internal (int X,int Y) Direction(Point p){
            double corner=Math.Max(24,Radius);
            int Axis(double value,double size)=>value<=corner?-1:value>=size-corner?1:0;
            return (Axis(p.X,ActualWidth),Axis(p.Y,ActualHeight));
        }
    }
    readonly ResizeRing resize=new();
    (int X,int Y) resizeSide;
    Pixels resizeStart,resizeArea;
    double resizeScale;

    internal static Pixels ResizeBounds(Pixels start,Pixels area,double scale,int horizontal,int vertical,int dx,int dy){
        int Length(int side,int current,int delta,int room,int min,int max){
            if(side==0)return current;
            int limit=Math.Min(room,(int)Math.Round(max*scale));
            return Platform.Clamp(current+side*delta,Math.Min(limit,(int)Math.Round(min*scale)),limit);
        }
        int w=Length(horizontal,start.Width,dx,horizontal<0?start.Right-area.Left:area.Right-start.Left,206,3000);
        int h=Length(vertical,start.Height,dy,vertical<0?start.Bottom-area.Top:area.Bottom-start.Top,130,2200);
        return new(horizontal<0?start.Right-w:start.Left,vertical<0?start.Bottom-h:start.Top,w,h);
    }
    void BindResize(){
        Grid.SetRowSpan(resize,2);frame.Children.Add(resize);
        resize.QueryCursor+=(_,e)=>{
            var (x,y)=resizeSide==default?resize.Direction(Mouse.GetPosition(resize)):resizeSide;
            e.Cursor=x==0?Cursors.SizeNS:y==0?Cursors.SizeWE:x==y?Cursors.SizeNWSE:Cursors.SizeNESW;
            e.Handled=true;
        };
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape&&resize.IsDragging){resize.CancelDrag();e.Handled=true;}
        };
        resize.PreviewMouseLeftButtonDown+=(_,_)=>Activate();
        resize.DragStarted+=(_,e)=>{
            if(Tile.Locked||Tile.Folded||closed||!Native.GetWindowRect(Hwnd,out var rect))return;
            resizeSide=resize.Direction(new(e.HorizontalOffset,e.VerticalOffset));
            resizeStart=new(rect.L,rect.T,rect.W,rect.H);
            resizeArea=Forms.Screen.FromHandle(Hwnd).WorkingArea;
            resizeScale=WindowScale();
            pending.Stop();
        };
        resize.DragDelta+=(_,e)=>{
            if(resizeSide==default||Tile.Locked||Tile.Folded||!Native.GetWindowRect(Hwnd,out var rect))return;
            // Thumb reports displacement relative to its current origin. Moving
            // the left or top edge also moves that origin under the pointer.
            int dx=rect.L-resizeStart.Left+(int)Math.Round(e.HorizontalChange*resizeScale);
            int dy=rect.T-resizeStart.Top+(int)Math.Round(e.VerticalChange*resizeScale);
            var next=ResizeBounds(resizeStart,resizeArea,resizeScale,resizeSide.X,resizeSide.Y,dx,dy);
            if(SnapEnabled&&resizeSide.Y!=0)
                next=TileAlignment.MatchHeight(next,resizeArea,resizeScale,resizeSide.Y,
                    Neighbours(resizeArea,resizeScale).Select(p=>p.Open).ToArray());
            if(next.Width==rect.W&&next.Height==rect.H)return;
            Native.SetWindowPos(Hwnd,0,next.X,next.Y,next.Width,next.Height,0x14);
        };
        resize.DragCompleted+=(_,e)=>{
            if(resizeSide==default)return;
            resizeSide=default;
            if(!e.Canceled&&!Tile.Locked&&!Tile.Folded&&Native.GetWindowRect(Hwnd,out var rect)&&
               (rect.W!=resizeStart.Width||rect.H!=resizeStart.Height)){
                // Persist only the axes the user changed. The other axis may be
                // temporarily projected into a smaller work area during unfold.
                int Dip(int px)=>(int)Math.Round(px/resizeScale);
                if(rect.W!=resizeStart.Width){
                    Tile.Width=Platform.Clamp(Dip(rect.W),206,3000);
                    Tile.X=Dip(rect.L-resizeArea.Left);
                }
                if(rect.H!=resizeStart.Height){
                    Tile.Height=Platform.Clamp(Dip(rect.H),130,2200);
                    Tile.Y=Dip(rect.T-resizeArea.Top);
                }
                Tile.Screen=Forms.Screen.FromHandle(Hwnd).DeviceName;
                Place();Manager.LayoutMoved();
            }else Place();
            Schedule();
        };
    }
}
