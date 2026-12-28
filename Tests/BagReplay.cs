using RobAFK;
using OpenCvSharp;
using System.Drawing.Imaging;

internal static class BagReplay
{
    static readonly Colour Competitive=new(40,8,3,-4);
    static readonly Colour[] Looks=[Colour.Original,Competitive,new(65,3,0,0),new(12,-12,6,0),new(-5,-5,-2,22),new(-32,2,0,0)];

    internal static Mat Filter(Mat frame,Colour look)
    {
        var m=look.Matrix();
        using var bgr=new Mat(3,4,MatType.CV_32FC1);
        for(int i=0;i<3;i++)
        {
            for(int j=0;j<3;j++)bgr.Set(i,j,m[(2-j)*5+2-i]);
            bgr.Set(i,3,m[20+2-i]*255f);
        }
        var filtered=new Mat();
        Cv2.Transform(frame,filtered,bgr);
        return filtered;
    }

    public static void Colors(Action<bool,string> check)
    {
        using var grid=new Mat(682,454,MatType.CV_8UC3,Scalar.All(44));
        using var slot=new Mat(grid,new Rect(0,0,74,74));
        slot.SetTo(new Scalar(109,57,98));
        Cv2.Rectangle(slot,new Rect(0,18,74,12),new Scalar(68,45,63),-1);
        foreach(var look in Looks)
        foreach(bool tinted in new[]{false,true})
        {
            using var image=tinted?Filter(grid,look):grid.Clone();
            using var gray=image.CvtColor(ColorConversionCodes.BGR2GRAY);
            using var cell=new Mat(gray,new Rect(0,0,74,74));
            if(tinted&&look==Competitive)check(StackReader.Tier(cell,image)==null,
                "Competitive reproduces the missed purple rarity before correction");
            InventoryColours.Normalize(image,gray,[new(0,0)],look);
            if(StackReader.Tier(cell,image)!="Epic")throw new Exception($"Epic lost under {look}");
        }
        check(true,"all six color presets keep Epic slots readable with and without a captured display effect");
    }

    // Replay the 807x641 Bag crop with the visible grid at (165,98).
    // Do not embed the user's screenshot in the app or test executable.
    public static void Run(string path)
    {
        using var shot=Cv2.ImRead(path);
        if(shot.Size()!=new OpenCvSharp.Size(807,641))throw new InvalidDataException("Expected the 807x641 inventory crop.");
        using var frame=new Mat(1080,1920,MatType.CV_8UC3,Scalar.All(45));
        using var dst=new Mat(frame,new Rect(951,94,shot.Width,shot.Height));
        shot.CopyTo(dst);
        var book=PriceBook.Default;
        var baseline=StackReader.Read(frame,book)!.Tags;
        string[] expected=["necklace_4","headphones_3","car_parts_5","car_device_3","car_trinket_3","car_trinket_4"];
        var marked=baseline.Where(book.Overlay.Mark).ToArray();
        if(baseline.Length!=23||baseline.Sum(t=>t.Value)!=129368||
            !marked.Select(t=>t.Rate.Key).SequenceEqual(expected))
            throw new Exception("The Bag should contain 23 stacks and six collection items worth $129,368 in total.");
        Console.WriteLine("Marked "+string.Join(", ",marked.Select(t=>t.Rate.Name)));
        using var preview=new Bitmap(shot.Width,shot.Height,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(preview))
        using(var original=new Bitmap(path))
        {
            g.DrawImageUnscaled(original,0,0);
            g.TranslateTransform(-951,-94);
            PriceOverlay.Draw(g,baseline);
        }
        var result=Path.Combine(Path.GetTempPath(),"RobAFK-collection-replay-"+Guid.NewGuid()+".png");
        preview.Save(result,ImageFormat.Png);
        Console.WriteLine(result);
        using var painted=Cv2.ImRead(result);
        foreach(var tag in marked)
        {
            int x=tag.Slot.Left-951,y=tag.Slot.Bottom-94;
            var bookmark=painted.At<Vec3b>(y-13,x+16);
            var outline=painted.At<Vec3b>(y-28,x+1);
            if(bookmark.Item0-bookmark.Item2<90||outline.Item0-outline.Item2<45)
                throw new Exception("Missing cyan marker on "+tag.Rate.Name);
        }
        using var updated=frame.Clone();
        using var dest=new Mat(updated,new Rect(951,94,shot.Width,shot.Height));
        painted.CopyTo(dest);
        int failures=0;
        foreach(var look in Looks)
        foreach(bool labels in new[]{false,true})
        foreach(bool apply in new[]{false,true})
        {
            using var input=apply?Filter(labels?updated:frame,look):(labels?updated:frame).Clone();
            var view=StackReader.Read(input,book,look);
            if(view!=null&&view.Tags.SequenceEqual(baseline))continue;
            Console.WriteLine($"Mismatch {look.Saturation} labels={labels} apply={apply}: missing "+string.Join(", ",baseline.Except(view?.Tags??[]).Select(t=>t.Rate.Name)));
            failures++;
        }
        if(failures>0)throw new Exception($"{failures} failed color checks");
        Console.WriteLine("PASS 24 Bag replays including preset filters, raw frames and visible labels");
    }
}
