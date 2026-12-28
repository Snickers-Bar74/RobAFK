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
    readonly byte[] clean,painted;

    public OverlayBackground(Mat frame,Rectangle capture,Rectangle bounds,StackTag[] tags,byte[] bgra)
    {
        this.capture=capture;
        region=new Rect(bounds.X-capture.X,bounds.Y-capture.Y,bounds.Width,bounds.Height);
        slots=tags.Select(t=>new Rect(t.Slot.X-bounds.X,t.Slot.Y-bounds.Y,t.Slot.Width,t.Slot.Height)).ToArray();
        clean=new byte[region.Width*region.Height*3];
        painted=new byte[region.Width*region.Height];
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
            if(Cv2.Norm(before,now,NormTypes.INF,test)>2)continue;
            using var labels=new Mat(mask,slot);
            before.CopyTo(now,labels);
        }
    }
}
