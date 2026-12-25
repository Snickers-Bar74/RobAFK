namespace RobAFK;

sealed partial class Popup
{
    Point? restoreCorner;
    bool manualPosition;
    Reference[]? protectedAreas;
    bool protectStorage;

    void KeepRoomVisible()
    {
        if(manualPosition||!Busy||protectedAreas==null||game is not RobRun client||
           client.ScreenBounds is not {} gameArea||!gameArea.IntersectsWith(Bounds))return;
        var area=Screen.FromControl(this).WorkingArea;
        var next=ClearPosition(Bounds,area,gameArea,protectedAreas,protectStorage);
        if(next==Location)return;
        restoreCorner??=new Point(Right,Bottom);
        Location=next;
    }

    void RestoreCorner()
    {
        protectedAreas=null;protectStorage=false;
        if(restoreCorner is not {} anchor)return;
        restoreCorner=null;
        var area=Screen.FromControl(this).WorkingArea;
        Location=new Point(Math.Clamp(anchor.X-Width,area.Left,Math.Max(area.Left,area.Right-Width)),
            Math.Clamp(anchor.Y-Height,area.Top,Math.Max(area.Top,area.Bottom-Height)));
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
