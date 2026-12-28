using OpenCvSharp;
using RobAFK;
using System.Drawing.Imaging;

internal static class ContainerTests
{
    static void FillSlot(Mat frame,int x,int y)
    {
        using var cell=new Mat(frame,new Rect(x,y,74,74));
        cell.SetTo(Scalar.All(53));
        using var center=new Mat(cell,new Rect(10,17,54,36));
        using var sample=PriceBook.Default.Items[1].Decode();
        sample.CopyTo(center);
        Cv2.Rectangle(cell,new Rect(0,65,74,9),Scalar.All(75),-1);
    }

    internal static void Run(Action<bool,string> check)
    {
        using var frame=new Mat(1080,1920,MatType.CV_8UC1,Scalar.All(58));
        var book=PriceBook.Default;
        var title=BuiltInRoom.Default.Map.References.Single(r=>r.Key=="bagTitle");
        using var header=Cv2.ImDecode(Convert.FromBase64String(title.Png),ImreadModes.Grayscale);
        using var roi=new Mat(frame,new Rect(title.X,title.Y,title.W,title.H));
        header.CopyTo(roi);
        FillSlot(frame,1116,192);
        FillSlot(frame,1590,192);
        FillSlot(frame,609,192);
        check(StackReader.Read(frame,book)!.Tags.Single().Slot.Left==1116,"lone icons outside the Bag do not create container or equipment labels");
        foreach(var (dx,dy) in new[]{(0,0),(2,74),(0,14),(-3,45)})
        {
            int left=609+dx,top=192+dy,rows=dy==0?9:8;
            using var pane=new Mat(frame,new Rect(590,137,490,740));
            pane.SetTo(Scalar.All(58));
            Cv2.PutText(frame,"LOOT BOX",new OpenCvSharp.Point(610,173),HersheyFonts.HersheySimplex,.7,Scalar.White);
            for(int row=0;row<rows;row++)
            for(int col=0;col<6;col++)
                Cv2.Rectangle(frame,new Rect(left+76*col,top+76*row,74,74),Scalar.All(44),-1);
            FillSlot(frame,left,top);
            FillSlot(frame,left+380,top+76*(rows-1));
            var view=StackReader.Read(frame,book)!;
            check(view.Tags.Length==3&&view.Tags.Any(t=>t.Slot.Left==left&&t.Slot.Top==top)&&
                view.Tags.Any(t=>t.Slot.Left==left+380&&t.Slot.Top==top+76*(rows-1))&&
                view.Tags.Any(t=>t.Slot.Left==1116&&t.Slot.Top==192),
                $"generic box and player Bag align independently at offset {dx},{dy}");
            using var band=new Mat(frame,new Rect(0,120,1920,90));
            check(WorthReader.Read(band,new(1920,1080),out bool storage)==null&&!storage,
                "loot box does not register as owned storage");
        }
        roi.SetTo(Scalar.All(58));
        check(StackReader.Read(frame,book)==null,"closing the Bag also removes container labels");
    }

    // Optional replay of locally held inventory screenshots. No images are
    // bundled with the test executable.
    public static void Replay(string folder)
    {
        var book=PriceBook.Default;
        foreach(var (name,left,top) in new[]{("raw3861280887",611,266),("raw3862959648",609,192),
            ("raw3864328254",609,200),("steameggs",609,206)})
        {
            using var frame=Cv2.ImRead(Path.Combine(folder,name+".jpg"));
            using var gray=frame.CvtColor(ColorConversionCodes.BGR2GRAY);
            if(LootGrid.Container(gray,1116,192) is not {} grid||grid.X!=left||grid.Y!=top)
                throw new Exception("Unexpected panel alignment for "+name);
            Console.WriteLine($"PASS {name} grid {grid.X},{grid.Y} × {grid.Rows} rows");
        }
        using var van=Cv2.ImRead(Path.Combine(folder,"raw3861280887.jpg"));
        var stacks=StackReader.Read(van,book)!.Tags;
        var trunk=stacks.Where(t=>t.Slot.Left<1100).ToArray();
        if(trunk.Length!=13||trunk.Sum(t=>t.Value)!=263284||trunk.Count(book.Overlay.Mark)!=6)
            throw new Exception("Van inventory differs from the displayed total");
        Console.WriteLine($"PASS van trunk {trunk.Length} stacks, {trunk.Count(book.Overlay.Mark)} collection items, total {trunk.Sum(t=>t.Value)}");
        var effect=new Colour(40,8,3,-4);
        foreach(int width in new[]{1280,1600,1920,2560,3840})
        {
            using var resized=van.Resize(new OpenCvSharp.Size(width,width*9/16));
            using var tinted=BagReplay.Filter(resized,effect);
            foreach(var sample in new[]{resized,tinted})
            {
                var seen=StackReader.Read(sample,book,effect)!.Tags.Where(t=>t.Slot.Left<width*.57).ToArray();
                if(!seen.Select(t=>(t.Rate.Key,t.Count)).SequenceEqual(trunk.Select(t=>(t.Rate.Key,t.Count))))
                    throw new Exception($"Inconsistent trunk recognition at {width}px");
            }
            Console.WriteLine($"PASS {width}px trunk matches with and without Competitive");
        }
        using var original=new Bitmap(Path.Combine(folder,"raw3861280887.jpg"));
        using var display=new Bitmap(original.Width,original.Height);
        using(var g=Graphics.FromImage(display))
        {
            g.DrawImageUnscaled(original,0,0);
            PriceOverlay.Draw(g,stacks);
        }
        using var stream=new MemoryStream();
        display.Save(stream,ImageFormat.Png);
        using var labeled=Cv2.ImDecode(stream.ToArray(),ImreadModes.Color);
        if(!stacks.SequenceEqual(StackReader.Read(labeled,book)!.Tags))throw new Exception("Unstable labels on trunk");
        Console.WriteLine("PASS overlay remains stable on a second scan");
        using var safe=Cv2.ImRead(Path.Combine(folder,"jammer.jpg"));
        var band=WorthReader.Band(new(safe.Width,safe.Height));
        using var raw=new Mat(safe,new Rect(0,band.Top,band.Width,band.Height));
        using var strip=raw.CvtColor(ColorConversionCodes.BGR2GRAY);
        var location=StackReader.Locate(strip,new(safe.Width,safe.Height))!;
        var region=location.Inventory;
        var bounds=location.CaptureArea(region);
        using var crop=new Mat(safe,new Rect(bounds.X,bounds.Y,bounds.Width,bounds.Height));
        using var panel=crop.Resize(new OpenCvSharp.Size(region.Width,region.Height),0,0,InterpolationFlags.Cubic);
        using var mono=panel.CvtColor(ColorConversionCodes.BGR2GRAY);
        if(LootGrid.Container(mono,location.X-region.X,location.Y-region.Y)==null)
            throw new Exception("Safe grid not detected.");
        var heading=location.CaptureArea(location.Heading);
        using var headingCrop=new Mat(safe,new Rect(heading.Left,heading.Top,heading.Width,heading.Height));
        using var headingGray=headingCrop.CvtColor(ColorConversionCodes.BGR2GRAY);
        if(!StackReader.StillOpen(headingGray,location))throw new Exception("Lost the heading on the following scan.");
        Console.WriteLine("PASS safe grid behind tooltip at 1152x720");
    }
}
