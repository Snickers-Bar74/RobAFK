using System.Runtime.InteropServices;

namespace RobAFK;

sealed partial class Popup
{
    Point? restoreCorner;
    bool manualPosition;
    Reference[]? protectedAreas;
    bool protectStorage;

    // Keep WebView2's viewport fixed. Only the visible bottom of the host
    // participates in desktop hit testing and game-area avoidance.
    int panelHeight=1,cssHeight=1;
    internal Rectangle PanelBounds=>new(Left,Bottom-panelHeight,Width,panelHeight);
    readonly System.Windows.Forms.Timer dismissTimer=new(){Interval=145};
    Point? dragOffset;

    [StructLayout(LayoutKind.Sequential)]
    struct BlurBehind { public uint Flags; public int Enable; public nint Region; public int Transition; }
    [DllImport("dwmapi.dll")]static extern int DwmEnableBlurBehindWindow(nint hwnd,ref BlurBehind blur);
    [DllImport("gdi32.dll")]static extern nint CreateRectRgn(int left,int top,int right,int bottom);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(nint obj);
    bool transparent;
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var blur=new BlurBehind{Flags=3,Enable=1,Region=CreateRectRgn(0,0,-1,-1)};
        try { transparent=DwmEnableBlurBehindWindow(Handle,ref blur)==0; }
        finally { DeleteObject(blur.Region); }
    }

    void SetupPanel()
    {
        dismissTimer.Tick+=(_,_)=>{dismissTimer.Stop();Hide();};
        Disposed+=(_,_)=>dismissTimer.Dispose();
        // Drag the visible panel directly. Native caption dragging clamps the
        // invisible top of the work-area-sized form to the monitor.
        MouseMove+=(_,_)=>{
            if(dragOffset is not {} offset)return;
            var p=Cursor.Position;
            Location=new(p.X-offset.X,p.Y-offset.Y);
        };
        MouseUp+=(_,_)=>Capture=false;
        MouseCaptureChanged+=(_,_)=>{
            if(Capture||dragOffset==null)return;
            dragOffset=null;
            RefreshPanel();
        };
    }
    void BeginDrag()
    {
        if(!Control.MouseButtons.HasFlag(MouseButtons.Left))return;
        if(Busy){manualPosition=true;restoreCorner=null;}
        var p=Cursor.Position;
        dragOffset=new(p.X-Left,p.Y-Top);
        Capture=true;
    }
    void Reveal()
    {
        bool interrupted=dismissTimer.Enabled;
        dismissTimer.Stop();
        Show();
        if(interrupted)Post(new{type="visibility",visible=true});
        if(!Busy&&!checking&&game is RobRun)Activate();
    }
    void Dismiss()
    {
        if(!ready){Hide();return;}
        Post(new{type="dismissing"});
        dismissTimer.Start();
    }
    void Toggle(){if(Visible&&!dismissTimer.Enabled)Dismiss();else Reveal();}
    void RefreshPanel(){if(!IsDisposed)SizeTo(cssHeight,cssHeight);}
    void SizeTo(int height,int reach)
    {
        var area=Screen.FromRectangle(PanelBounds).WorkingArea;
        double scale=DeviceDpi/96d;
        int Pixels(int n)=>Math.Clamp((int)Math.Ceiling(n*scale),1,area.Height);
        cssHeight=height;
        panelHeight=Pixels(height);
        int w=Math.Min(area.Width,(int)Math.Ceiling(408*scale));
        int h=transparent?Math.Max(panelHeight,Pixels(reach)):panelHeight;
        int bottom=Math.Clamp(Bottom,area.Top+panelHeight,area.Bottom);
        Bounds=new(Math.Clamp(Right-w,area.Left,area.Right-w),bottom-area.Height,w,area.Height);
        KeepRoomVisible();
        // Leave room for the antialiased edge. Trim again after the spring.
        int top=Height-h,d=Math.Min(Math.Min(h,w),(int)(40*scale));
        if(d<2||h!=panelHeight){Region=new Region(new Rectangle(0,top,w,h));return;}
        using var path=new System.Drawing.Drawing2D.GraphicsPath();
        path.AddArc(0,top,d,d,180,90);path.AddArc(w-d,top,d,d,270,90);
        path.AddArc(w-d,Height-d,d,d,0,90);path.AddArc(0,Height-d,d,d,90,90);
        path.CloseFigure();
        Region=new Region(path);
    }

    void KeepRoomVisible()
    {
        if(manualPosition||!Busy||protectedAreas==null||game is not RobRun client||
           client.ScreenBounds is not {} gameArea||!gameArea.IntersectsWith(PanelBounds))return;
        var area=Screen.FromRectangle(PanelBounds).WorkingArea;
        var next=ClearPosition(PanelBounds,area,gameArea,protectedAreas,protectStorage);
        if(next==PanelBounds.Location)return;
        restoreCorner??=new Point(Right,Bottom);
        Location=new(next.X,next.Y+panelHeight-Height);
    }

    void RestoreCorner()
    {
        protectedAreas=null;protectStorage=false;
        if(restoreCorner is not {} anchor)return;
        restoreCorner=null;
        var area=Screen.FromRectangle(PanelBounds).WorkingArea;
        Location=new Point(Math.Clamp(anchor.X-Width,area.Left,Math.Max(area.Left,area.Right-Width)),
            Math.Clamp(anchor.Y,area.Top+panelHeight,area.Bottom)-Height);
    }

    internal static Point ClearPosition(Rectangle popup,Rectangle work,Rectangle game,
        Reference[] references,bool deposit)
    {
        var zones=new List<Rectangle>();
        foreach(var r in references)
        {
            if(r.Key is not ("hud" or "harvest" or "progress" or "growMenu")&&
               !(deposit&&r.Key is "grid" or "inventory" or "bagTitle" or "container" or "furniture"))continue;
            foreach(var view in Viewport.Options(game.Size,new(r.Width,r.Height)))
            {
                var zone=view.Project(r);
                zone.Offset(game.Location);
                zone.Inflate(12,12);
                zones.Add(zone);
                if(r.Key=="grid")
                {
                    // The personal Bag can shift towards the middle when opened alone.
                    zone.X=game.Left+(game.Width-zone.Width)/2;
                    zones.Add(zone);
                }
            }
        }
        long Covered(Rectangle box)
        {
            long score=0;
            foreach(var area in zones)
            {
                var overlap=Rectangle.Intersect(box,area);
                if(overlap.Width>0&&overlap.Height>0)score+=10000L+(long)overlap.Width*overlap.Height;
            }
            return score;
        }
        long best=Covered(popup);
        if(best==0||popup.Width>work.Width||popup.Height>work.Height)return popup.Location;
        var chosen=popup.Location;
        int gap=Math.Min(12,Math.Min(work.Width-popup.Width,work.Height-popup.Height)/2);
        int left=work.Left+gap,right=work.Right-popup.Width-gap;
        int top=work.Top+gap,bottom=work.Bottom-popup.Height-gap;
        foreach(var point in new[]{new Point(left,bottom),new Point(right,bottom),new Point(left,top),new Point(right,top),
            new Point(work.Left,work.Bottom-popup.Height),new Point(work.Left,work.Top)})
        {
            long score=Covered(new Rectangle(point,popup.Size));
            if(score>=best)continue;
            best=score;chosen=point;
            if(best==0)break;
        }
        return chosen;
    }
}
