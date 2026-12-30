using System.Diagnostics;
using OpenCvSharp;
using RobAFK;
internal static class InventoryTiming
{
    public static void Check(Action<bool,string> check)
    {
        var size=new System.Drawing.Size(1920,1080);
        var location=new BagLocation(Viewport.Options(size,size).Single(),1116,192);
        var watch=new InventoryWatch();
        watch.StartedProbe(0);
        check(!watch.ProbeDue(39)&&watch.ProbeDue(40)&&!watch.StartItems(80),"closed inventory only polls the heading");
        watch.StartedProbe(80);
        watch.KeyChange(81,1);
        check(watch.ProbeDue(81)&&!watch.StartItems(81),"Tab wakes the heading check without assuming the Bag opened");
        watch.StartedProbe(81);
        watch.Opened(location,82);
        int first=watch.Revision;
        check(watch.StartItems(82)&&!watch.StartItems(95)&&!watch.KeyChange(97,1)&&watch.ProbeDue(97)&&watch.StartItems(97),
            "opening immediately scans and quickly retries while items appear");
        watch.KeyChange(98,0);
        check(watch.KeyChange(99,2)&&first!=watch.Revision&&watch.Bag==null&&!watch.ProbeDue(100),
            "Escape invalidates an unfinished scan and suppresses the outgoing frame");
        watch.KeyChange(110,0);
        watch.KeyChange(111,4);
        check(watch.ProbeDue(111),"a new interaction bypasses the close delay");
        watch.Opened(location,112);
        int second=watch.Revision;
        watch.Closed(121);
        check(second!=watch.Revision&&watch.Bag==null&&!watch.StartItems(122),"visual close cancels a late item result");
        watch.Opened(location,123);
        check(watch.StartItems(600)&&!watch.StartItems(639)&&watch.StartItems(640),"settled item scans back off to 40 ms");
        watch.StartedProbe(640);
        var beforeScroll=watch.Revision;
        watch.Scroll(642);
        check(beforeScroll!=watch.Revision&&watch.ProbeDue(642)&&watch.StartItems(642),
            "wheel invalidates the pre-scroll result and bypasses the settled interval");
        var scrolling=watch.Revision;
        watch.Scroll(649);
        check(scrolling==watch.Revision&&watch.StartItems(656)&&!watch.StartItems(669)&&watch.StartItems(670),
            "a continuous wheel burst does not starve scans");
        watch.Reset();
        watch.Scroll(671);
        check(watch.Bag==null&&watch.Matches==null&&watch.ProbeDue(671)&&!watch.StartItems(671),
            "focus and resize clear the heading and item cache, and scrolling cannot reopen them");
        watch.Opened(location,672);
        int steady=watch.Revision;
        watch.StartItems(672);
        check(!watch.Missed(680)&&watch.StartItems(680)&&watch.Bag!=null&&watch.Revision==steady,
            "one unreadable heading rechecks the items and keeps the Bag open");
        watch.Confirmed();
        check(!watch.Missed(790)&&!watch.Missed(860)&&watch.Missed(880)&&!watch.Missed(1000,true),
            "a confirmed Bag restarts the close delay, and repeated misses still close it");
        watch.Reset();
        watch.KeyChange(680,4);
        watch.StartedProbe(1200);
        check(watch.ProbeDue(1214),"holding E keeps the opening check fast through a long interaction");

        var title=BuiltInRoom.Default.Map.References.Single(r=>r.Key=="bagTitle");
        using var header=Cv2.ImDecode(Convert.FromBase64String(title.Png),ImreadModes.Grayscale);
        foreach(int shift in new[]{0,-400})
        foreach(var window in new[]{size,new(1280,720),new(2560,1440),new(1600,900),new(3840,2160),new(2560,1080),new(1920,1200)})
        {
            using var original=new Mat(1080,1920,MatType.CV_8UC1,Scalar.All(52));
            using var heading=new Mat(original,new Rect(title.X+shift,title.Y,title.W,title.H));
            header.CopyTo(heading);
            var fit=Viewport.Options(window,size)[0];
            using var frame=new Mat(window.Height,window.Width,MatType.CV_8UC1,Scalar.All(30));
            Mat Crop(Rectangle r)=>new(frame,new Rect(r.Left,r.Top,r.Width,r.Height));
            using var inner=Crop(fit.Area);
            Cv2.Resize(original,inner,inner.Size());
            using var band=Crop(WorthReader.Band(window));
            var found=StackReader.Locate(band,window)??throw new Exception($"Missing Bag at {window}");
            using var patch=Crop(found.CaptureArea(found.Heading));
            using var items=Crop(found.CaptureArea(found.Inventory));
            if(!StackReader.StillOpen(patch,found)||StackReader.ReadRegion(items,found,PriceBook.Default)==null)
                throw new Exception($"Cropped Bag missed at {window}");
            patch.SetTo(Scalar.All(52));
            if(StackReader.StillOpen(patch,found)||StackReader.ReadRegion(items,found,PriceBook.Default)!=null)
                throw new Exception($"Stale Bag at {window}");
        }
        check(true,"heading and item crops follow both Bag positions and reject closed menus at seven sizes");
    }
    static void Bench(string name,Action run)
    {
        for(int i=0;i<6;i++)run();
        var times=new double[40];
        for(int i=0;i<times.Length;i++)
        {
            long start=Stopwatch.GetTimestamp();
            run();
            times[i]=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
        Array.Sort(times);
        Console.WriteLine($"{name}: median {times[20]:F2} ms, p95 {times[37]:F2} ms");
    }
    public static void Run(string file)
    {
        using var raw=Cv2.ImRead(file);
        if(raw.Empty())throw new InvalidDataException();
        using var frame=new Mat(1080,1920,MatType.CV_8UC3,Scalar.All(45));
        using var dst=new Mat(frame,raw.Width==807?new Rect(951,94,807,641):new Rect(0,0,1920,1080));
        raw.CopyTo(dst);
        var size=new System.Drawing.Size(frame.Width,frame.Height);
        var band=WorthReader.Band(size);
        using var src=new Mat(frame,new Rect(0,band.Y,frame.Width,band.Height));
        using var header=src.CvtColor(ColorConversionCodes.BGR2GRAY);
        var book=PriceBook.Default;
        var effect=new Colour(40,8,3,-4);
        var tags=StackReader.Read(frame,book,effect)!.Tags;
        Console.WriteLine($"{tags.Length} stacks");
        Bench("header",()=>StackReader.HasBag(header,size));
        var bag=StackReader.Locate(header,size)!;
        var area=bag.CaptureArea(bag.Heading);
        using var crop=new Mat(frame,new Rect(area.X,area.Y,area.Width,area.Height));
        using var patch=crop.CvtColor(ColorConversionCodes.BGR2GRAY);
        Bench("close check",()=>StackReader.StillOpen(patch,bag));
        area=bag.CaptureArea(bag.Inventory);
        using var inventory=new Mat(frame,new Rect(area.X,area.Y,area.Width,area.Height));
        Bench("open grid only",()=>StackReader.ReadRegion(inventory,bag,book,effect));
        Bench("first scan",()=>StackReader.ReadRegion(inventory,bag,book,effect,new StackMatches()));
        var matches=new StackMatches();
        Bench("repeat scan",()=>StackReader.ReadRegion(inventory,bag,book,effect,matches));
        if(bag.X>=507&&size.Width==1920&&size.Height==1080)
        {
            // Move the container by a row without changing the Bag, then
            // alternate between those two images to exercise real scroll work.
            using var scrolled=inventory.Clone();
            int x=bag.X-507-bag.Inventory.X,y=bag.Y-bag.Inventory.Y;
            using var rows=new Mat(inventory,new Rect(x,y+76,454,606));
            using var shifted=new Mat(scrolled,new Rect(x,y,454,606));
            rows.CopyTo(shifted);
            using var last=new Mat(scrolled,new Rect(x,y+608,454,74));
            last.SetTo(Scalar.All(44));
            var expected=StackReader.ReadRegion(scrolled,bag,book,effect)!.Tags;
            if(expected.SequenceEqual(tags)||!expected.SequenceEqual(StackReader.ReadRegion(scrolled,bag,book,effect,matches)!.Tags)
                ||!tags.SequenceEqual(StackReader.ReadRegion(inventory,bag,book,effect,matches)!.Tags))
                throw new Exception("Scrolling changed cached recognition");
            bool alternate=false;
            Bench("scroll without cache",()=>StackReader.ReadRegion((alternate=!alternate)?inventory:scrolled,bag,book,effect));
            Bench("scroll with cache",()=>StackReader.ReadRegion((alternate=!alternate)?inventory:scrolled,bag,book,effect,matches));
        }
        if(tags.Length>0)
        {
            using var labeled=ContainerStability.Paint(inventory,area,tags,book.Overlay,out var background);
            Bench("overlay cleanup",()=>background.Restore(labeled,area));
        }
        Bench("items",()=>StackReader.Read(frame,book,effect));
        using var image=new Bitmap(1000,750);
        using var canvas=Graphics.FromImage(image);
        canvas.TranslateTransform(-590,-135);
        Bench("draw",()=>PriceOverlay.Draw(canvas,tags));
    }
}
