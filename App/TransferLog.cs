using OpenCvSharp;
using Point=System.Drawing.Point;

namespace RobAFK;

// Each bit represents one occupied harvest slot in the learned 6 x 9 player grid.
// Target is zero between actions. An empty receipt survives until the menu closes.
internal sealed record TransferReceipt(ulong Before,ulong Target)
{
    public bool Empty=>Before==0&&Target==0;
    public bool Matches(ulong observed)=>observed==Before||
        Target!=0&&(Before&Target)==Target&&observed==(Before&~Target);
}

internal sealed record BagLayout(ulong Mask,Point[] Centers,ulong Empty=0)
{
    public static bool Standard(Reference grid)=>
        Math.Abs(grid.X-1116*grid.Width/1920)<=5&&Math.Abs(grid.Y-192*grid.Height/1080)<=5&&
        Math.Abs(grid.W-454*grid.Width/1920)<=5&&Math.Abs(grid.H-682*grid.Height/1080)<=5;
    public static Rect Cell(Reference grid,int slot)
    {
        int col=slot%6,row=slot/6;
        int x=col*grid.W/6,y=row*grid.H/9;
        return new(grid.X+x,grid.Y+y,(col+1)*grid.W/6-x,(row+1)*grid.H/9-y);
    }
    public static ulong EmptySlots(Mat frame,Reference grid)
    {
        ulong empty=0;
        for(int i=0;i<54;i++)
        {
            var cell=Cell(grid,i);
            using var center=new Mat(frame,new Rect(cell.X+cell.Width/6,cell.Y+cell.Height/6,
                cell.Width*2/3,cell.Height*2/3));
            Cv2.MeanStdDev(center,out _,out var sd);
            // Locked slots contain a faint X (deviation about 3 at 1080p).
            // Truly free cells have a nearly flat background.
            if(sd.Val0<2)empty|=1UL<<i;
        }
        return empty;
    }
    public bool Cleared(ulong slot)=>slot!=0&&(Empty&slot)==slot&&(Mask&slot)==0;
    public static BagLayout Read(Reference grid,IEnumerable<Point> icons,ulong empty=0)
    {
        var centers=new Point[54];
        ulong mask=0;
        foreach(var icon in icons)
        {
            int x=icon.X-grid.X,y=icon.Y-grid.Y;
            if(x<0||x>=grid.W||y<0||y>=grid.H)
                throw new InvalidDataException("Bag icon outside the player grid.");
            int slot=(y*9/grid.H)*6+x*6/grid.W;
            ulong bit=1UL<<slot;
            var cell=Cell(grid,slot);
            if(Math.Abs(icon.X-cell.X-cell.Width/2)>cell.Width/4||
               Math.Abs(icon.Y-cell.Y-cell.Height/2)>cell.Height/4||(empty&bit)!=0)
                throw new InvalidOperationException("Bag icon is obscured or between slots.");
            if((mask&bit)!=0)throw new InvalidDataException("Two icons matched the same bag slot.");
            centers[slot]=icon;
            mask|=bit;
        }
        return new(mask,centers,empty);
    }
}

// All state changes happen on the input thread. Persist the proposed click
// before emitting it. On interruption either side of that click can be valid.
internal sealed class TransferLog(TransferReceipt? previous,Action<TransferReceipt> save)
{
    public TransferReceipt? Receipt{get;private set;}=previous;
    public bool Resuming{get;private set;}=previous!=null;
    ulong last;
    int stable;
    long first;

    public void ResetView()=>stable=0;

    public bool Ready(BagLayout view,long now)
    {
        if(Receipt!=null&&(!Receipt.Matches(view.Mask)||
            view.Mask!=Receipt.Before&&!view.Cleared(Receipt.Target)))
        {
            stable=0;
            return false;
        }
        if(stable==0||last!=view.Mask)
        {
            stable=1;last=view.Mask;first=now;return false;
        }
        if(++stable<3||now-first<(Resuming?750:260))return false;
        if(Resuming)
        {
            if(Receipt!.Target!=0&&view.Mask!=Receipt.Before)Confirm(view.Mask);
            Resuming=false;
        }
        return true;
    }

    public void Prepare(ulong mask,int index)
    {
        ulong target=1UL<<index;
        if(index<0||index>=54||(mask&target)==0||Resuming||Receipt!=null&&mask!=Receipt.Before)
            throw new InvalidOperationException("Bag changed before the transfer. Check the container.");
        Record(new(mask,target));
    }
    public void Confirm(ulong remaining)
    {
        if(Receipt is not {Target:>0} step||remaining!=(step.Before&~step.Target))
            throw new InvalidOperationException("Couldn't verify the selected bag slot.");
        Record(new(remaining,0));
    }
    void Record(TransferReceipt receipt)
    {
        save(receipt);Receipt=receipt;stable=0;
    }
}
