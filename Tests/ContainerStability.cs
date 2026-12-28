using OpenCvSharp;
using RobAFK;
using System.Drawing.Imaging;

internal static class ContainerStability
{
    static readonly PriceBook Book=PriceBook.Default;
    static readonly LootOptions[] Styles=[
        Book.Overlay,
        new(){Highlight=1,Align="Left",Size=15,Pulse=true},
        new(){Collection="Off",Highlight=0,Size=10,Opacity=35,Align="Right"}
    ];

    static Mat Region(Mat frame,Rectangle area)=>new(frame,new Rect(area.X,area.Y,area.Width,area.Height));

    // Use the same title for all fixtures so non-English screenshots exercise
    // the container recognition independently from the Bag heading.
    static Mat Fixture(string file)
    {
        using var image=Cv2.ImRead(file);
        var scene=new Mat(1080,1920,MatType.CV_8UC3,Scalar.All(45));
        if(image.Empty())throw new InvalidDataException($"Missing fixture: {file}");
        if((image.Width,image.Height) is (650,700) or (1428,875))
        {
            var pos=image.Width==650?new System.Drawing.Point(577,124):new System.Drawing.Point(366,112);
            using var patch=Region(scene,new Rectangle(pos.X,pos.Y,image.Width,image.Height));
            image.CopyTo(patch);
        }
        else if((image.Width,image.Height)==(1152,720))
        {
            // Safe capture has a 16:9 viewport extending past the left edge.
            using var padded=new Mat(668,1188,MatType.CV_8UC3,Scalar.All(45));
            using var inner=new Mat(image,new Rect(0,26,1152,668));
            using var dest=new Mat(padded,new Rect(36,0,1152,668));
            inner.CopyTo(dest);
            Cv2.Resize(padded,scene,scene.Size());
            // The only actual safe item is covered by a pointer. Exercise a
            // visible price there too using a known test stack in its place.
            using var gray=scene.CvtColor(ColorConversionCodes.BGR2GRAY);
            var grid=LootGrid.Container(gray,1116,192)??throw new Exception("Missing safe grid");
            using var cell=new Mat(scene,new Rect(grid.X,grid.Y,74,74));
            cell.SetTo(Scalar.All(53));
            using var sample=Book.Items[1].Decode();
            using var center=new Mat(cell,new Rect(10,17,54,36));
            Cv2.CvtColor(sample,center,ColorConversionCodes.GRAY2BGR);
            Cv2.Rectangle(cell,new Rect(0,65,74,9),new Scalar(109,57,98),-1);
        }
        else Cv2.Resize(image,scene,scene.Size());
        var title=BuiltInRoom.Default.Map.References.Single(r=>r.Key=="bagTitle");
        using var heading=Cv2.ImDecode(Convert.FromBase64String(title.Png),ImreadModes.Color);
        using var roi=new Mat(scene,new Rect(title.X,title.Y,title.W,title.H));
        heading.CopyTo(roi);
        return scene;
    }
    internal static Mat Paint(Mat source,Rectangle area,StackTag[] tags,LootOptions options,out OverlayBackground background,
        Mat? underlying=null,float pulse=1,SoloTotal[]? totals=null)
    {
        var bounds=tags.Select(t=>t.Slot).Concat((totals??[]).Select(t=>t.Bounds)).Aggregate(Rectangle.Union);
        var pixels=PriceOverlay.Render(bounds,tags,options.Size==15,options,pulse,totals);
        background=new OverlayBackground(underlying??source,area,bounds,tags,pixels);
        using var layer=Mat.FromPixelData(bounds.Height,bounds.Width,MatType.CV_8UC4,pixels);
        using var overlay=new Bitmap(bounds.Width,bounds.Height,(int)layer.Step(),PixelFormat.Format32bppPArgb,layer.Data);
        using var bgra=source.CvtColor(ColorConversionCodes.BGR2BGRA);
        using(var target=new Bitmap(bgra.Width,bgra.Height,(int)bgra.Step(),PixelFormat.Format32bppRgb,bgra.Data))
        using(var g=Graphics.FromImage(target))
        {
            g.DrawImageUnscaled(overlay,bounds.X-area.X,bounds.Y-area.Y);
        }
        return bgra.CvtColor(ColorConversionCodes.BGRA2BGR);
    }

    public static OverlayBackground CheckChanges(Mat frame,StackTag[] tags,OverlayBackground? previous,Action<bool,string> check)
    {
        var size=new System.Drawing.Size(frame.Width,frame.Height);
        var area=new Rectangle(System.Drawing.Point.Empty,size);
        using var clean=frame.Clone();
        previous?.Restore(frame,area);
        check(Cv2.Norm(frame,clean,NormTypes.INF)==0,"scrolling does not restore pixels at old positions");
        using var painted=Paint(clean,area,tags,Styles[1],out var background);
        using var untouched=painted.Clone();
        background.Restore(untouched,new Rectangle(1,0,size.Width,size.Height));
        check(Cv2.Norm(untouched,painted,NormTypes.INF)==0,"ignore a background captured at a different origin");
        background.Restore(painted,area);
        check(Cv2.Norm(clean,painted,NormTypes.INF)==0,"remove only our own painted pixels on unchanged slots");
        // Change only the quantity, then remove the stack. In both cases
        // the desktop still includes the old price.
        var item=tags.First(t=>t.Slot.Left<1100);
        for(int y=0;y<15;y++)
        for(int x=0;x<8;x++)
        {
            byte v=(byte)(50+37*" .:+=#".IndexOf(WorthReader.Font[y][2*9+x]));
            frame.Set(item.Slot.Top+53+y,item.Slot.Left+62+x,new Vec3b(v,v,v));
        }
        using var quantity=Paint(frame,area,tags,Styles[1],out _);
        background.Restore(quantity,area);
        check(StackReader.Read(quantity,Book)!.Tags.Any(t=>t.Slot==item.Slot&&t.Count==2),
            "a changed stack count updates on the next scan");
        using var cleared=Region(frame,item.Slot);
        cleared.SetTo(Scalar.All(44));
        using var changed=Paint(frame,area,tags,Styles[1],out _);
        background.Restore(changed,area);
        check(StackReader.Read(changed,Book)!.Tags.SequenceEqual(tags.Where(t=>t!=item)),
            "taking loot immediately clears its price and keeps the other labels");
        return background;
    }

    public static void Replay(string[] files)
    {
        int failures=0,checks=0;
        var matches=new StackMatches();
        foreach(var file in files)
        {
            using var scene=Fixture(file);
            foreach(int width in new[]{1280,1600,1920,2560,3840})
            {
                var bag=new BagLocation(Viewport.Options(new(width,width*9/16),new(1920,1080)).Single(),1116,192);
                var area=bag.CaptureArea(bag.Inventory);
                using var original=Region(scene,bag.Inventory);
                using var raw=original.Resize(new OpenCvSharp.Size(area.Width,area.Height));
                foreach(var look in new[]{Colour.Original,new Colour(40,8,3,-4)})
                {
                    using var clean=BagReplay.Filter(raw,look);
                    var initial=StackReader.ReadRegion(clean,bag,Book,look)!;
                    var first=initial.Tags;
                    if(!first.SequenceEqual(StackReader.ReadRegion(clean,bag,Book,look,matches)!.Tags))
                        throw new Exception($"Cached scan changed the first result in {file} at {width}px");
                    if(first.Length==0)throw new Exception($"No labels to check in {file}");
                    if(Path.GetFileName(file)=="jammer.jpg"&&!first.Any(t=>t.Slot.Left<width*.57))
                        throw new Exception($"Missing safe test stack at {width}px");
                    foreach(var style in Styles)
                    {
                        OverlayBackground? background=null;
                        foreach(float pulse in new[]{1f,0f,.5f})
                        {
                            using var painted=Paint(raw,area,first,style,out var current,clean,pulse,initial.Totals);
                            background??=current;
                            using var captured=BagReplay.Filter(painted,look);
                            background.Restore(captured,area);
                            var reading=StackReader.ReadRegion(captured,bag,Book,look,matches)!;
                            var next=reading.Tags;
                            checks++;
                            if(first.SequenceEqual(next)&&initial.Totals.SequenceEqual(reading.Totals))continue;
                            failures++;
                            Console.WriteLine($"{Path.GetFileName(file)} at {width} width, {style.Size}px: {first.Length} -> {next.Length} tags");
                        }
                    }
                }
            }
        }
        Console.WriteLine($"{failures} unstable of {checks} rescans");
        if(failures>0)throw new Exception("Container overlay changed the next scan");
    }
}
