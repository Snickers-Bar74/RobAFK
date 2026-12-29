using RobAFK;
using OpenCvSharp;

internal static class WorthTests
{
    static Balances? Read(Mat frame)
    {
        var size=new System.Drawing.Size(frame.Width,frame.Height);
        var band=WorthReader.Band(size);
        using var strip=new Mat(frame,new Rect(0,band.Y,frame.Width,band.Height));
        return WorthReader.Read(strip,size,out _);
    }

    public static void Replay(string path,Balances? expected,Action<bool,string> check)
    {
        using var frame=Cv2.ImRead(path,ImreadModes.Grayscale);
        if(frame.Empty())throw new InvalidDataException("Missing inventory frame.");
        foreach(int width in new[]{1920,2560,1600,1280,3840})
        {
            using var resized=frame.Resize(new OpenCvSharp.Size(width,width*9/16));
            check(Read(resized)==expected,$"{width}px inventory equals {expected}");
        }
    }

    static void Draw(Mat frame,int right,string amount)
    {
        foreach(char c in amount.Reverse())
        {
            if(c=='.')
            {
                right-=4;
                Cv2.Rectangle(frame,new Rect(right+1,168,2,3),Scalar.White,-1);
                continue;
            }
            right-=8;
            int glyph=c=='$'?10:c-'0';
            for(int y=0;y<15;y++)
            for(int x=0;x<8;x++)
                frame.Set(157+y,right+x,(byte)(54+29*" .:+=#".IndexOf(WorthReader.Font[y][glyph*9+x])));
        }
    }

    public static void Run(string dir,Action<bool,string> check)
    {
        using var frame=new Mat(1080,1920,MatType.CV_8UC1,Scalar.All(54));
        Draw(frame,1064,"$1.506.000");
        Draw(frame,1545,"$548.158");
        check(Read(frame)==null,"dollar amounts alone cannot identify the inventory");
        foreach(var r in BuiltInRoom.Default.Map.References.Where(r=>r.Key is "inventory" or "bagTitle"))
        {
            using var title=Cv2.ImDecode(Convert.FromBase64String(r.Png),ImreadModes.Grayscale);
            using var area=new Mat(frame,new Rect(r.X,r.Y,r.W,r.H));
            title.CopyTo(area);
        }
        var pair=new Balances(548158,1506000);
        check(Read(frame)==pair,"both headings and grouped dollar amounts are read together");
        var estimates=StackReader.Read(frame,PriceBook.Default)!.Totals;
        check(estimates.Length==2&&estimates.All(t=>t.Payout==0)&&
            estimates.All(t=>!t.VisibleOnly&&t.Bounds.Top>=173&&t.Bounds.Bottom<192),"unidentified balances do not count toward Solo proceeds");
        using(var color=frame.CvtColor(ColorConversionCodes.GRAY2BGR))
        using(var painted=ContainerStability.Paint(color,new Rectangle(0,0,1920,1080),[],new(),out _,totals:estimates))
        using(var gray=painted.CvtColor(ColorConversionCodes.BGR2GRAY))
            check(Read(gray)==pair&&StackReader.Read(painted,PriceBook.Default)!.Totals.SequenceEqual(estimates),
                "Solo ink under both balances leaves the headings and native amounts readable");
        var bag=new BagLocation(Viewport.Options(new(1920,1080),new(1920,1080)).Single(),1116,192);
        var region=bag.Inventory;
        using var inventory=new Mat(frame,new Rect(region.X,region.Y,region.Width,region.Height));
        var loot=PriceBook.Default.Items.Single(i=>i.Key=="bush_drugs_1");
        string[] excluded=["armor_plate_1","armor_plate_2","afak_1","injector_1","injector_2",
            "painkiller_1","painkiller_2","rifle_ammo_1","mp_ammo_1","pistol_ammo_1","shotgun_ammo_1",
            "grenade_launcher_shell_1","flash_grenade_1","vest1_m1","vest5_m1"];
        check(excluded.All(key=>!SoloTotal.Qualifies(ItemCatalog.Entries.Single(i=>i.Key==key)))&&
            new[]{"bush_drugs_1","police_badge_1","money_workbench_speedup_1","vial_2"}.All(key=>
                SoloTotal.Qualifies(ItemCatalog.Entries.Single(i=>i.Key==key))),
            "armor, healing supplies and ammunition are exempt while trade goods still qualify");
        var gear=PriceBook.Default.Items.Single(i=>i.Key=="armor_plate_1");
        var ammo=PriceBook.Default.Items.Single(i=>i.Key=="rifle_ammo_1");
        var heal=PriceBook.Default.Items.Single(i=>i.Key=="painkiller_1");
        var money=new ItemRate("local-money","Cash","Uncommon",25000,1,"");
        var mixed=SoloTotal.Read(inventory,bag,true,[
            new(new(1116,192,74,74),1,money),
            new(new(1192,192,74,74),2,loot with{Price=999999}),
            new(new(1268,192,74,74),5,gear),
            new(new(1344,192,74,74),60,ammo),
            new(new(1420,192,74,74),3,heal),
            new(new(609,192,74,74),1,money),
            new(new(685,192,74,74),0,loot)]);
        check(mixed[0].Payout==0&&mixed[1].Payout==12000&&
            SoloTotal.Combined(mixed,pair)==8000,"only known loot counts toward Solo proceeds, independently per panel");
        check(SoloTotal.Combined(mixed,new(100,200))==null,"ignore grid scans from a different balance");
        check(new WorthPoint(DateTimeOffset.Now,pair,false).SoloPayout==null,
            "older snapshots without a loot breakdown do not assume all loot");
        check(new WorthPoint(DateTimeOffset.Now,new(25000,10000),true,10000).SoloPayout==15000&&
            new WorthPoint(DateTimeOffset.Now,new(25000,0),true,0).SoloPayout==0,
            "cash contributes zero in mixed and cash-only inventories");
        Cv2.Rectangle(frame,new Rect(1537,155,8,19),Scalar.Black,-1);
        check(Read(frame)==null,"one obscured balance rejects the whole reading");

        var scan=new WorthScan();
        var moved=new Balances(0,pair.Total);
        check(!scan.Ready(pair,0)&&!scan.Ready(pair,160)&&!scan.Ready(null,410)&&
            !scan.Ready(pair,520)&&!scan.Ready(moved,920)&&scan.Ready(moved,1300)&&
            !scan.Ready(moved,4000),"only stable paired readings qualify");
        var file=Path.Combine(dir,"worth-test.json");
        var now=DateTimeOffset.UtcNow;
        var state=WorthHistory.Load(file);
        check(!state.Enabled&&state.Points.Length==0,"new profiles start with auto-scan off");
        state=state.Record(pair,now,false).Record(moved,now.AddSeconds(1),false);
        check(state.Points.Single().Values==moved&&moved.Total==2054158,"transfers update the breakdown without inflating net worth");
        for(int i=0;i<260;i++)state=state.Record(new(i,0),now.AddMinutes(i),true);
        (state with{Enabled=true}).Save(file);
        var saved=WorthHistory.Load(file);
        check(saved.Enabled&&saved.Points.Length==250&&saved.Points[0].Values.Total==10&&
            saved.Points.SequenceEqual(state.Points),"local history retains the latest 250 changes across restarts");
    }
}
