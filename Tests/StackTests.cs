using RobAFK;
using OpenCvSharp;

internal static class StackTests
{
    static void Heading(Mat frame,int dx=0)
    {
        var title=BuiltInRoom.Default.Map.References.Single(r=>r.Key=="bagTitle");
        using var label=Cv2.ImDecode(Convert.FromBase64String(title.Png),ImreadModes.Grayscale);
        using var region=new Mat(frame,new Rect(title.X+dx,title.Y,title.W,title.H));
        label.CopyTo(region);
    }

    static bool Header(Mat frame)
    {
        var size=new System.Drawing.Size(frame.Width,frame.Height);
        var region=WorthReader.Band(size);
        using var strip=new Mat(frame,new Rect(0,region.Y,frame.Width,region.Height));
        return StackReader.HasBag(strip,size);
    }

    public static void Run(string dir,Action<bool,string> check)
    {
        var book=PriceBook.Default;
        using var frame=new Mat(1080,1920,MatType.CV_8UC1,Scalar.All(44));
        check(!Header(frame)&&StackReader.Read(frame,book)==null,"closed inventory has no price labels");
        Heading(frame,-400);
        using var icon=book.Items[0].Decode();
        for(int i=0;i<3;i++)
        {
            using var slot=new Mat(frame,new Rect(716+76*i,192,74,74));
            using var center=new Mat(slot,new Rect(10,17,54,36));
            icon.CopyTo(center);
            Cv2.Rectangle(slot,new Rect(0,20,10,10),Scalar.All(new[]{47,53,79}[i]),-1);
            Cv2.Rectangle(slot,new Rect(0,68,74,6),Scalar.All(new[]{62,75,128}[i]),-1);
        }
        var tags=StackReader.Read(frame,book)!.Tags;
        var solo=StackReader.Read(frame,book)!.Totals.Single();
        check(solo.VisibleOnly&&solo.Base==18000&&solo.Payout==27000,"an unreadable heading falls back to visible stacks only");
        check(StackReader.Read(frame,book with{Overlay=new(){Solo=false}})!.Totals.Length==0,"solo overlay can be disabled");
        check(new SoloTotal(default,101,false).Payout==152,"half-dollar solo estimates round up once");
        var matches=new StackMatches();
        var size=new System.Drawing.Size(1920,1080);
        var bag=new BagLocation(Viewport.Options(size,size).Single(),716,192);
        var r=bag.Inventory;
        using var crop=new Mat(frame,new Rect(r.X,r.Y,r.Width,r.Height));
        StackTag[] Cached(PriceBook value)=>StackReader.ReadRegion(crop,bag,value,null,matches)!.Tags;
        check(Cached(book).SequenceEqual(tags)&&Cached(book).SequenceEqual(tags),"unchanged Bag reuses exact matches across rarities");
        check(Header(frame)&&tags.Select(t=>t.Value).SequenceEqual(new long[]{4000,6000,8000})&&tags[0].Slot.Left==716,
            "shifted personal Bag distinguishes three rarities with an identical icon");
        var updated=book.Update(book.Items[1],"Harvest Bag",6500) with{Enabled=true};
        var file=Path.Combine(dir,"stack-test.json");
        File.WriteAllBytes(file,System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(updated,Storage.Json));
        var saved=PriceBook.Load(file);
        check(Cached(saved)[1].Value==6500,"a price edit invalidates saved item matches");
        check(saved.Enabled&&StackReader.Read(frame,saved)!.Tags.Select(t=>t.Value).SequenceEqual(new long[]{4000,6500,8000}),
            "price edits persist and apply to just one tier");
        for(int y=0;y<15;y++)
        for(int x=0;x<8;x++)
            frame.Set(192+53+y,716+62+x,(byte)(50+37*" .:+=#".IndexOf(WorthReader.Font[y][2*9+x])));
        check(Cached(saved)[0].Value==8000,"a new quantity on a known item updates immediately");
        Cv2.Rectangle(frame,new Rect(716+62,192+53,8,15),Scalar.All(44),-1);
        Cv2.Rectangle(frame,new Rect(716,192+68,74,6),Scalar.All(69),-1);
        check(Cached(saved).Length==2,"cached matches cannot override a changed rarity");
        check(StackReader.Read(frame,book)!.Tags.Length==2,"ambiguous rarity suppresses the affected label");
        var limited=book with{Items=book.Items.Where(r=>r.Id!=book.Items[1].Id).ToArray()};
        var sample=StackReader.Read(frame,limited)!.Unknown.Single();
        var trained=limited.Update(sample,"New item",456);
        check(StackReader.Read(frame,trained)!.Tags[0].Value==456,"an unpriced icon can get a local unit price");
        File.WriteAllBytes(file,System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(trained,Storage.Json));
        check(PriceBook.Load(file).Items.Last()==trained.Items.Last(),"custom name, unit price, rarity and icon survive restart");
        using var cell=new Mat(74,74,MatType.CV_8UC1,Scalar.All(50));
        for(int digit=0;digit<=9;digit++)
        {
            for(int y=0;y<15;y++)
            for(int x=0;x<8;x++)
                cell.Set(53+y,62+x,(byte)(50+37*" .:+=#".IndexOf(WorthReader.Font[y][digit*9+x])));
            if(digit>0&&StackReader.Count(cell)!=digit)throw new Exception("Stack digit "+digit);
        }
        Cv2.Rectangle(cell,new Rect(62,53,8,15),Scalar.White,-1);
        check(StackReader.Count(cell)==null,"an obscured count is not treated as a single item");
    }

    // Optional local replay. No full screenshots are bundled with the test suite.
    public static void Replay(string root)
    {
        var file=Path.Combine(root,"ReferenceSetup","inventory.png");
        using var frame=Cv2.ImRead(file,ImreadModes.Grayscale);
        if(frame.Empty())throw new InvalidDataException("Missing reference inventory.");
        var initial=StackReader.Read(frame,PriceBook.Default)!;
        var baseline=initial.Tags;
        Console.WriteLine("Detected "+baseline.Length+" stacks");
        foreach(int width in new[]{1920,2560,1600,1280,3840})
        {
            using var scaled=frame.Resize(new OpenCvSharp.Size(width,width*9/16));
            var result=StackReader.Read(scaled,PriceBook.Default);
            if(result==null||!result.Totals.Select(t=>t.Payout).SequenceEqual(new long[]{2259000,822237}))
                throw new Exception($"Solo estimates differ at {width}px");
            if(!Header(scaled)||result==null||result.Unknown.Length!=0||result.Tags.Length!=51||
                result.Tags.Where(t=>t.Slot.Left>width*1100/1920).Sum(t=>t.Value)!=548158||
                result.Tags.Where(t=>t.Slot.Left<width*1100/1920).Sum(t=>t.Value)!=1506000||
                !result.Tags.Select(t=>(t.Count,t.Rate.Id)).SequenceEqual(baseline.Select(t=>(t.Count,t.Rate.Id))))
                throw new Exception($"Mismatched labels at {width}px");
            foreach(var (full,options) in new[]{
                (false,new LootOptions()),(true,new LootOptions()),
                (false,new LootOptions{PerSlot=true,Size=15,Align="Right",Highlight=1}),
                (true,new LootOptions{Size=10,Opacity=35,Align="Left"})})
            {
                using var display=new Bitmap(width,scaled.Height);
                using(var canvas=Graphics.FromImage(display))
                using(var source=new Bitmap(file))
                {
                    canvas.DrawImage(source,0,0,width,scaled.Height);
                    PriceOverlay.Draw(canvas,result.Tags,full,options);
                    foreach(var total in result.Totals)total.Draw(canvas);
                }
                using var buffer=new MemoryStream();
                display.Save(buffer,System.Drawing.Imaging.ImageFormat.Png);
                using var composited=Cv2.ImDecode(buffer.ToArray(),ImreadModes.Color);
                var again=StackReader.Read(composited,PriceBook.Default)!;
                if(!result.Tags.SequenceEqual(again.Tags)||!result.Totals.Select(t=>t.Payout).SequenceEqual(again.Totals.Select(t=>t.Payout)))
                    throw new Exception($"Overlay changed recognition at {width}px, size={options.Size}, full={full}");
                if(width==1280&&options.Size==12)
                {
                    using var grid=display.Clone(new Rectangle(390,85,670,510),display.PixelFormat);
                    var small=Path.Combine(Path.GetTempPath(),"RobAFK-720-"+full+"-"+Guid.NewGuid()+".png");
                    grid.Save(small,System.Drawing.Imaging.ImageFormat.Png);
                    Console.WriteLine(small);
                }
            }
            Console.WriteLine($"PASS {width}px all stack prices match and sum to both inventory totals");
        }
        using var preview=new Bitmap(1000,778);
        using var original=new Bitmap(file);
        using(var g=Graphics.FromImage(preview))
        {
            g.TranslateTransform(-590,-107);
            g.DrawImageUnscaled(original,0,0);
            PriceOverlay.Draw(g,baseline);
            foreach(var total in initial.Totals)total.Draw(g);
        }
        string path=Path.Combine(Path.GetTempPath(),"RobAFK-stacks-"+Guid.NewGuid()+".png");
        preview.Save(path,System.Drawing.Imaging.ImageFormat.Png);
        Console.WriteLine(path);
        foreach(var path2 in Directory.GetFiles(Path.Combine(root,"Vision","Failures"),"*.png"))
        {
            using var capture=Cv2.ImRead(path2,ImreadModes.Grayscale);
            var reading=StackReader.Read(capture,PriceBook.Default);
            if(reading==null)continue;
            Console.WriteLine(Path.GetFileName(path2)+" "+reading.Tags.Length+" stacks, bag "+reading.Tags.Where(t=>t.Slot.Left>1100).Sum(t=>t.Value));
        }
    }
}
