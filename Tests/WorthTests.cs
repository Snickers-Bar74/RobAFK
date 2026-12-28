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
        check(estimates.Length==2&&estimates[0].Payout==2259000&&estimates[1].Payout==822237&&
            estimates.All(t=>!t.VisibleOnly&&t.Bounds.Bottom<=138),"solo totals use full balances even without visible items");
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
