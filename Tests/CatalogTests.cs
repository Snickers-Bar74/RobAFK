using RobAFK;
using OpenCvSharp;
internal static class CatalogTests
{
    public static void Run(string dir,Action<bool,string> check)
    {
        var items=PriceBook.Default.Items;
        var sets=LootCollections.Sets;
        var requirements=sets.Values.SelectMany(x=>x).ToArray();
        check(sets.Count==34&&requirements.Length==116&&requirements.Select(r=>r.Key).Distinct().Count()==108&&
            requirements.All(r=>r.Value>0&&items.Count(i=>i.Key==r.Key)==1),"collection requirements map to unique catalog variants");
        check(sets["Basic Collection 1"]["alcohol_box_1"]==10&&sets["Additional Collection 1"]["alcohol_box_1"]==10&&
            sets["Special Collection 9"]["alcohol_10"]==4,"shared items and quantities preserved");
        var laptop=new StackTag(new(0,0,150,74),1,items.Single(r=>r.Key=="laptop_4"));
        var options=new LootOptions{PerSlot=true,Minimum=20000,Highlight=20000,Collection="Unique Collection 2"};
        check(laptop.Spaces==2&&options.Text(laptop,true)=="14,778/slot"&&!options.ShowPrice(laptop)&&
            !options.Valuable(laptop)&&options.Mark(laptop),"per-slot thresholds do not hide a collection fold");
        check(!(options with{Collection="Off"}).Mark(laptop)&&!(options with{Collection="Unique Collection 1"}).Mark(laptop)&&
            (options with{Highlight=14778}).Valuable(laptop),"collection scope and minimum highlight are inclusive");
        var noCount=laptop with{Count=0};
        check(options.Mark(noCount)&&!new LootOptions().ShowPrice(noCount),"unreadable counts allow only a collection fold");
        bool rejected=false;
        try{(options with{Epic="unknown"}).Validate();}catch(InvalidDataException){rejected=true;}
        check(rejected,"invalid custom colors are rejected before drawing");
        using(var canvas=new Bitmap(150,74))
        {
            using var g=Graphics.FromImage(canvas);
            PriceOverlay.Draw(g,[laptop],false,options);
            check(canvas.GetPixel(138,2).G>200&&canvas.GetPixel(15,60).A==0&&canvas.GetPixel(74,7).A==0,"collection fold renders independently of the price");
        }
        var defaults=new LootOptions();
        check(defaults is {Size:13.5f,Align:"Left",Highlight:0,Legendary:"#F4C452"},"Plain ink uses the left edge and rarity colors");
        var legacyOptions=defaults with {Size=12,Align="Center",Epic="#123456",Highlight=50000};
        check(legacyOptions.UpgradeLabels()==(defaults with{Epic="#123456"}),"upgrading the old label style preserves custom colors");
        var ink=PriceOverlay.Render(laptop.Slot,[laptop],false,defaults,1);
        bool Painted(int x,int y)=>ink[(y*150+x)*4+3]!=0;
        check(Enumerable.Range(0,150*74).All(i=>i/150<22||!Painted(i%150,i/150))&&
            !Painted(0,0)&&!Painted(70,6)&&Painted(138,2)&&ink.Where((_,i)=>i%4==3).Count(a=>a>0)>350,
            "prices and checked corners leave the quantity, rarity samples and center clear");
        check(items.Length==512&&items.DistinctBy(i=>i.Key).Count()==512&&items.DistinctBy(i=>i.Id).Count()==512&&
            items.All(i=>i.Price>0&&i.Max is >=1 and <=999)&&items.Count(i=>i.Tier=="Exotic")==23,
            "priced item variants have unique IDs and valid stack limits");
        check(ItemCatalog.Entries.All(i=>i.Signature.Length==(i.Cols*i.Rows==1?64:256)),
            "all catalog signatures are complete");
        int Unit(string key)=>items.Single(i=>i.Key==key).Price;
        check(Unit("painkiller_1")==200&&Unit("painkiller_2")==640&&Unit("apscalar_m1")==46000&&
            Unit("grenade_launcher_shell_1")==200000,"tier-specific and weapon prices use 0.7.4 fence values");
        string path=Path.Combine(dir,"legacy-prices.json");
        var legacy=new PriceBook(true,items.Take(10).Select(i=>i with{Price=123,Key=""}).ToArray());
        File.WriteAllBytes(path,System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(legacy,Storage.Json));
        var expanded=PriceBook.Load(path);
        check(expanded.Enabled&&expanded.Items.Length==512&&expanded.Items.Take(10).All(i=>i.Price==123)&&
            expanded.Items.Skip(10).SequenceEqual(items.Skip(10)),"legacy price overrides survive catalog expansion");
    }

    // Optional local fixtures contain one normalized grayscale slot per
    // catalog entry in order, with dimensions derived from its footprint.
    public static void Replay(string file,bool collectionsOnly=false)
    {
        using var reader=new BinaryReader(File.OpenRead(file));
        var results=new Dictionary<string,int>();
        using var frame=new Mat(1080,1920,MatType.CV_8UC1,Scalar.All(58));
        var title=BuiltInRoom.Default.Map.References.Single(r=>r.Key=="bagTitle");
        using var header=Cv2.ImDecode(Convert.FromBase64String(title.Png),ImreadModes.Grayscale);
        using var roi=new Mat(frame,new Rect(title.X,title.Y,title.W,title.H));
        header.CopyTo(roi);
        using var bg=new Mat(frame,new Rect(1116,192,304,152));
        foreach(var item in PriceBook.Default.Items)
        {
            if(collectionsOnly&&!LootCollections.Matches(item.Key,"All"))continue;
            var width=item.Cols*76-2;
            var height=item.Rows*76-2;
            var pixels=reader.ReadBytes(width*height);
            using var cell=Mat.FromPixelData(height,width,MatType.CV_8UC1,pixels);
            bg.SetTo(Scalar.All(58));
            using var dest=new Mat(frame,new Rect(1116,192,width,height));
            cell.CopyTo(dest);
            var view=StackReader.Read(frame,PriceBook.Default)!;
            if(collectionsOnly&&view.Tags.Length==1&&!PriceBook.Default.Overlay.Mark(view.Tags[0]))
                throw new Exception($"Collection marker missing on {item.Key}");
            string result=view.Tags.Length==0?"unknown":
                view.Tags.Length==1&&view.Tags[0].Rate.Key==item.Key&&view.Tags[0].Count==1?"correct":"wrong";
            if(result!="correct")Console.WriteLine($"{result} {item.Key} vs {string.Join(",",view.Tags.Select(t=>t.Rate.Key))} {item.Tier} read {StackReader.Tier(cell)} icon {ItemCatalog.Identify(cell,item.Tier)} count {StackReader.Count(cell)} max {item.Max}");
            results[result]=results.GetValueOrDefault(result)+1;
        }
        foreach(var pair in results)Console.WriteLine(pair);
        if(results.ContainsKey("wrong")||results.GetValueOrDefault("correct")<(collectionsOnly?108:400))
            throw new Exception("Unexpected catalog match or low coverage.");
    }
}
