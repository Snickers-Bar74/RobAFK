using RobAFK;
using OpenCvSharp;

internal static class ExoticTests
{
    static Mat Bag()
    {
        var frame=new Mat(1080,1920,MatType.CV_8UC3,Scalar.All(58));
        var title=BuiltInRoom.Default.Map.References.Single(r=>r.Key=="bagTitle");
        using var header=Cv2.ImDecode(Convert.FromBase64String(title.Png),ImreadModes.Color);
        using var roi=new Mat(frame,new Rect(title.X,title.Y,title.W,title.H));
        header.CopyTo(roi);
        return frame;
    }
    public static void Run(string dir,Action<bool,string> check)
    {
        using var cell=new Mat(74,74,MatType.CV_8UC3,Scalar.All(45));
        string? Tier()
        {
            using var gray=cell.CvtColor(ColorConversionCodes.BGR2GRAY);
            return StackReader.Tier(gray,cell);
        }
        Cv2.Rectangle(cell,new Rect(0,20,74,8),new Scalar(40,43,90),-1);
        Cv2.Rectangle(cell,new Rect(0,67,74,7),new Scalar(51,51,152),-1);
        check(Tier()=="Exotic","red gradient identifies Exotic");
        Cv2.Rectangle(cell,new Rect(0,67,10,7),new Scalar(110,57,98),-1);
        check(Tier()==null,"inconsistent corners suppress a red price");
        Cv2.Rectangle(cell,new Rect(0,20,74,8),new Scalar(67,46,60),-1);
        Cv2.Rectangle(cell,new Rect(0,67,74,7),new Scalar(110,57,98),-1);
        check(Tier()=="Epic","purple gradient stays Epic");
        Cv2.Rectangle(cell,new Rect(0,67,74,7),Scalar.All(81),-1);
        check(Tier()==null,"similar grayscale intensity alone cannot trigger Exotic");
        check(PriceOverlay.Amount(60000,false)=="60K"&&PriceOverlay.Amount(1200,false)=="1.2K"&&
              PriceOverlay.Amount(1000000,false)=="1M"&&PriceOverlay.Amount(192160,false)=="192,160"&&
              PriceOverlay.Amount(60000,true)=="60,000","compact prices never round the amount");
        var file=Path.Combine(dir,"full-prices.json");
        File.WriteAllBytes(file,System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
            PriceBook.Default with{FullAmounts=true},Storage.Json));
        check(PriceBook.Load(file).FullAmounts,"full amount preference survives restart");
    }

    // Optional local replay. Each source crop is placed at the first Bag
    // slot so item recognition can be tested independently of localization.
    public static void Replay(string folder)
    {
        var book=PriceBook.Default;
        using var frame=Bag();
        foreach(var (name,box,key) in new (string,Rect,string)[]{
            ("ticket",new(184,372,74,74),"lottery_ticket_jackpot_1"),
            ("cargo",new(1155,167,227,227),"egg_faberge_1"),
            ("steameggs",new(685,510,150,150),"egg_faberge_1"),
            ("steameggs",new(837,510,150,150),"egg_faberge_1"),
            ("raw3862959648",new(761,192,74,74),"car_trinket_6"),
            ("raw3860575673",new(1268,344,74,150),"alcohol_15"),
            ("raw3861280887",new(990,342,74,150),"alcohol_15"),
            ("raw3864328254",new(761,426,74,74),"vip_key_4"),
            ("raw3864328254",new(761,502,74,74),"vip_key_4"),
            ("jammer",new(340,145,46,46),"auto_flipper_1")
        })
        {
            using var image=Cv2.ImRead(Path.Combine(folder,"agent",name+".jpg"));
            using var normalized=image.Width==2560?image.Resize(new OpenCvSharp.Size(1920,1080)):image.Clone();
            using var patch=new Mat(normalized,box);
            var rate=book.Items.Single(i=>i.Key==key);
            using var dest=new Mat(frame,new Rect(1116,192,rate.Cols*76-2,rate.Rows*76-2));
            using var bg=new Mat(frame,new Rect(1116,192,304,152));
            bg.SetTo(Scalar.All(58));
            Cv2.Resize(patch,dest,dest.Size(),0,0,InterpolationFlags.Cubic);
            using var gray=dest.CvtColor(ColorConversionCodes.BGR2GRAY);
            Console.WriteLine($"{name} tier {StackReader.Tier(gray,dest)}, icon {ItemCatalog.Identify(gray,"Exotic")}");
            foreach(int width in new[]{1920,1280,1600,2560,3840})
            {
                using var sized=frame.Resize(new OpenCvSharp.Size(width,width*9/16));
                var result=StackReader.Read(sized,book);
                if(result==null|| (name=="jammer"?result.Tags.Length!=0:
                    result.Tags.Length!=1||result.Tags[0].Rate.Key!=key||result.Tags[0].Value!=rate.Price))
                    throw new Exception($"Unexpected price for {name} at {width}px");
            }
            if(name=="ticket")
            {
                using var layout=Bag();
                using var place=new Mat(layout,new Rect(577,124,image.Width,image.Height));
                image.CopyTo(place);
                var result=StackReader.Read(layout,book);
                if(result?.Tags.Count(t=>t.Rate.Key==key&&t.Value==1000000)!=1)
                    throw new Exception("Small Nightstand ticket not recognized.");
            }
        }
        using var input=new BinaryReader(File.OpenRead(Path.Combine(folder,"exotics.bin")));
        int count=0,miss=0;
        foreach(var item in book.Items.Where(i=>i.Tier=="Exotic"))
        for(int v=0;v<2;v++)
        {
            var width=item.Cols*76-2;
            var height=item.Rows*76-2;
            var pixels=input.ReadBytes(width*height*3);
            using var cell=Mat.FromPixelData(height,width,MatType.CV_8UC3,pixels);
            using var bg=new Mat(frame,new Rect(1116,192,304,152));
            bg.SetTo(Scalar.All(58));
            using var dest=new Mat(frame,new Rect(1116,192,width,height));
            cell.CopyTo(dest);
            var view=StackReader.Read(frame,book)!;
            if(view.Tags.Length==0)miss++;
            else if(view.Tags.Length!=1||view.Tags[0].Rate.Key!=item.Key)throw new Exception("Incorrect label for "+item.Key);
            else count++;
        }
        if(miss>0)throw new Exception("Missing Exotic labels");
        Console.WriteLine($"Exotic mock slots {count} recognized, {miss} blank");
    }
}
