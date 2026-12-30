using OpenCvSharp;

namespace RobAFK;

// Desktop capture can include our own layered window. Remember the clean
// inventory under that window, at native pixel size, before resizing for OCR.
// Managed arrays let an in-flight scan finish safely after Hide or a resize.
internal sealed class OverlayBackground
{
    readonly Rectangle capture;
    readonly Rect region;
    readonly Rect[] slots;
    readonly byte[] clean,painted,ink;

    public OverlayBackground(Mat frame,Rectangle capture,Rectangle bounds,StackTag[] tags,byte[] bgra)
    {
        this.capture=capture;
        region=new Rect(bounds.X-capture.X,bounds.Y-capture.Y,bounds.Width,bounds.Height);
        slots=tags.Select(t=>new Rect(t.Slot.X-bounds.X,t.Slot.Y-bounds.Y,t.Slot.Width,t.Slot.Height)).ToArray();
        clean=new byte[region.Width*region.Height*3];
        painted=new byte[region.Width*region.Height];
        ink=bgra;
        using var pixels=Mat.FromPixelData(region.Height,region.Width,MatType.CV_8UC3,clean);
        using var source=new Mat(frame,region);
        source.CopyTo(pixels);
        using var layer=Mat.FromPixelData(region.Height,region.Width,MatType.CV_8UC4,bgra);
        using var mask=Mat.FromPixelData(region.Height,region.Width,MatType.CV_8UC1,painted);
        Cv2.ExtractChannel(layer,mask,3);
        Cv2.Threshold(mask,mask,0,255,ThresholdTypes.Binary);
    }

    public void Restore(Mat frame,Rectangle area)
    {
        if(capture!=area)return;
        using var current=new Mat(frame,region);
        using var pixels=Mat.FromPixelData(region.Height,region.Width,MatType.CV_8UC3,clean);
        using var mask=Mat.FromPixelData(region.Height,region.Width,MatType.CV_8UC1,painted);
        using var visible=new Mat();
        Cv2.BitwiseNot(mask,visible);
        foreach(var slot in slots)
        {
            using var before=new Mat(pixels,slot);
            using var now=new Mat(current,slot);
            using var test=new Mat(visible,slot);
            // An icon, quantity, hover or scroll change invalidates this slot
            // immediately. Never carry forward a price or a previous grid.
            if(Cv2.Norm(before,now,NormTypes.INF,test)>2)
            {
                if(Labelled(current,slot))Smooth(current,slot);
                continue;
            }
            using var labels=new Mat(mask,slot);
            before.CopyTo(now,labels);
        }
    }

    // The capture may have left out our window, or caught it before an update.
    bool Labelled(Mat current,Rect slot)
    {
        int solid=0,same=0;
        for(int y=slot.Top;y<slot.Bottom;y++)
        {
            var row=current.RowSpan<Vec3b>(y);
            for(int x=slot.Left;x<slot.Right;x++)
            {
                int at=4*(y*region.Width+x);
                if(ink[at+3]!=255)continue;
                solid++;
                var p=row[x];
                if(Math.Abs(p.Item0-ink[at])<=6&&Math.Abs(p.Item1-ink[at+1])<=6&&Math.Abs(p.Item2-ink[at+2])<=6)same++;
            }
        }
        return solid>0&&same>=.9*solid;
    }

    // The stacks moved under a label that has not caught up. What it covers is
    // unknown, so blend it from the pixels above and below. Without this the
    // label would hide its own item and blink for as long as the Bag scrolls.
    void Smooth(Mat current,Rect slot)
    {
        for(int x=slot.Left;x<slot.Right;x++)
        for(int y=slot.Top;y<slot.Bottom;y++)
        {
            if(painted[y*region.Width+x]==0)continue;
            int end=y;
            while(end<slot.Bottom&&painted[end*region.Width+x]!=0)end++;
            if(y==0&&end==region.Height)break;
            var above=current.At<Vec3b>(y>0?y-1:end,x);
            var below=current.At<Vec3b>(end<region.Height?end:y-1,x);
            for(int n=y;n<end;n++)
            {
                int k=n-y+1,all=end-y+1;
                byte Mix(byte a,byte b)=>(byte)((a*(all-k)+b*k)/all);
                current.Set(n,x,new Vec3b(Mix(above.Item0,below.Item0),Mix(above.Item1,below.Item1),Mix(above.Item2,below.Item2)));
            }
            y=end;
        }
    }
}
