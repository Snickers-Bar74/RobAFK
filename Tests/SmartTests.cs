using RobAFK;
using OpenCvSharp;
using Point=System.Drawing.Point;

sealed class FakeScene : IRecognition
{
    public HashSet<string> Active=["start","hud","harvest"];
    public bool Has(string key)=>true;
    public Dictionary<string,Match> Read(params string[] keys)=>keys.Distinct().ToDictionary(k=>k,k=>new Match(1,0,0,Active.Contains(k)));
    public int Shots;
    public string Failure(){Shots++;return "test.png";}
    public List<Point> Slots=[new Point(1150,220)];
    public List<Point> Bags()=>Slots;
}
internal static class SmartTests
{
    public static void Run(Action<bool,string> check)
    {
        static bool ObserveBar(Func<int,int> read,int end=4950,int blankStart=-2000)
        {
            var evidence=new HarvestEvidence();
            for(int at=180;at<=end;at+=120)
                evidence.Observe(at,at<blankStart||at>blankStart+950,read(at),false);
            evidence.Observe(end+120,false,0,true);
            evidence.Observe(end+240,false,0,true);
            return evidence.Observe(end+360,false,0,true);
        }
        check(ObserveBar(t=>t/50)&&ObserveBar(t=>0),"moving bar or sustained label confirms a full harvest");
        check(!ObserveBar(t=>t/50,3100)&&!ObserveBar(t=>Math.Min(t/50,64))&&!ObserveBar(t=>24)&&
            !ObserveBar(t=>t/50,4950,1600),"interrupted, frozen and incomplete bars stay pending");
        using var indicator=Mat.Zeros(1080,1920,MatType.CV_8UC1).ToMat();
        Cv2.Rectangle(indicator,new Rect(860,895,11,5),Scalar.All(234),-1);
        check(HarvestVisual.Fill(indicator)==6,"an eleven-pixel prefix gives six percent on the 1080p HUD");
        Cv2.Rectangle(indicator,new Rect(860,880,120,35),Scalar.All(230),-1);
        check(HarvestVisual.Fill(indicator)==0,"a bright background is not a bar");
        var gridRef=new Reference("grid",1920,1080,1116,192,454,682,0,.9,"");
        var workArea=new Rectangle(0,0,1920,1040);
        var gameArea=new Rectangle(0,0,1920,1080);
        var overlay=new Rectangle(1484,826,408,180);
        var shiftedPopup=RobAFK.Popup.ClearPosition(overlay,workArea,gameArea,[gridRef],true);
        check(!new Rectangle(shiftedPopup,overlay.Size).IntersectsWith(new Rectangle(1116,192,454,682))&&
            RobAFK.Popup.ClearPosition(overlay,workArea,gameArea,[gridRef],false)==overlay.Location,
            "avoid the player bag when depositing and preserve clear popup positions");
        var pathSample=new Timeline([new(0,"W",true),new(80,"Move",true,30,-4),new(100,"Shift",true),
            new(155,"A",true),new(320,"A",false),new(440,"Shift",false),new(900,"W",false)],[],1000);
        var joined=WalkCursor.Seek(pathSample,400);
        check(joined.Held.SequenceEqual(["Shift","W"])&&joined.Next==5&&WalkCursor.CanJoin(pathSample,400),
            "joining a walk restores active controls without replaying a turn or a released key");
        var sharp=pathSample with{Events=pathSample.Events.Append(new Stroke(400,"Move",true,140,0)).ToList()};
        check(!WalkCursor.CanJoin(sharp,400)&&!WalkCursor.CanJoin(pathSample,890),"skip fast turns and ending waits");
        var spot=new RouteLocator.Spot(1,new Waypoint(400,new Landmark([])),true);
        var sceneFit=new Alignment(true,2,-1,.79,6);
        check(RouteLocator.Choose(spot,sceneFit,.50).Spot==spot&&
            RouteLocator.Choose(spot,sceneFit,.71).Ambiguous&&
            RouteLocator.Choose(spot,sceneFit with{Votes=3},.40).Spot==null&&
            RouteLocator.Choose(spot with{Allowed=false},sceneFit,.40).Spot==null,
            "rejoin only a distinct navigable view supported by multiple patches");
        var home=spot with{Leg=-1};
        var resting=home with{Point=home.Point with{At=8700}};
        check(RouteLocator.Rank([(home,sceneFit),(resting,sceneFit)]).Spot?.Home==true&&
            RouteLocator.Rank([(home,sceneFit),(resting,sceneFit),(spot,sceneFit)]).Ambiguous&&
            !RouteLocator.Choose(spot with{Allowed=false},sceneFit,0).Ambiguous,
            "stationary corner frames count once and genuinely competing route positions still pause");
        var both=BagLayout.Read(gridRef,[new Point(1150,223),new Point(1530,830)]);
        var first=BagLayout.Read(gridRef,[new Point(1150,223)],1UL<<53);
        var last=BagLayout.Read(gridRef,[new Point(1530,830)]);
        check(both.Mask==(1UL|1UL<<53),"bag layout keeps the first and last player slots distinct");
        TransferReceipt? saved=null;
        var transfer=new TransferLog(null,value=>saved=value);
        transfer.Prepare(both.Mask,53);
        check(saved!=null&&saved.Matches(both.Mask)&&saved.Matches(first.Mask)&&!saved.Matches(last.Mask),
            "an unchanged slot count cannot hide a different missing stack");
        var interrupted=new TransferLog(saved,value=>saved=value);
        check(!interrupted.Ready(first with{Empty=0},0)&&!interrupted.Ready(first with{Empty=0},400)&&
            !interrupted.Ready(first with{Empty=0},800),"a covered slot cannot confirm a pending transfer");
        check(!interrupted.Ready(first,0)&&!interrupted.Ready(first,400)&&interrupted.Ready(first,800)&&
            saved is {Before:1,Target:0},"resuming a finished click confirms it without clicking again");
        interrupted.Prepare(first.Mask,0);
        interrupted.Confirm(0);
        check(saved is {Empty:true}&&!saved.Matches(first.Mask),"the empty bag is saved before the inventory closes");
        var original=System.Text.Json.JsonSerializer.Deserialize<ResumePoint>(
            """{"collected":3,"carrying":true,"savedAt":123}""",Storage.Json);
        check(original is {Collected:3,Carrying:true,Transfer:null,PendingTable:0},"older room progress remains readable");
        check(new[]{0,1,2,3,20}.Select(n=>Runner.RetryDelay(1800000,n))
            .SequenceEqual(new long[]{120000,120000,240000,480000,480000})&&
            Runner.RetryDelay(60000,3)==60000,"growth rechecks back off and respect short intervals");
        byte[] scenery=Enumerable.Range(0,64*36).Select(i=>(byte)(i%2==0?32:128)).ToArray();
        byte[] changed=(byte[])scenery.Clone();
        for(int y=12;y<26;y++)for(int x=21;x<42;x++)changed[y*64+x]=250;
        check(WalkObserver.Still(scenery,changed),"player animation alone is not scenery movement");
        for(int y=12;y<26;y++)for(int x=4;x<15;x++)changed[y*64+x]=250;
        check(!WalkObserver.Still(scenery,changed)&&!WalkObserver.Still(new byte[64*36],new byte[64*36]),
            "movement and featureless views do not trigger obstacle recovery");
        using var image=Mat.Zeros(240,420,MatType.CV_8UC1).ToMat();
        Cv2.PutText(image,"Harvest",new OpenCvSharp.Point(20,80),HersheyFonts.HersheySimplex,1,Scalar.White,2);
        var sample=Vision.Make(image,"harvest",new Rect(15,50,140,40),30,.86);
        using var dark=image*0.5;
        using var dim=dark.ToMat();
        check(Vision.Find(image,sample).Found&&!Vision.Find(dim,sample).Found,"dim harvest rejected despite matching shape");
        using var shifted=Mat.Zeros(240,420,MatType.CV_8UC1).ToMat();
        Cv2.PutText(shifted,"Harvest",new OpenCvSharp.Point(33,80),HersheyFonts.HersheySimplex,1,Scalar.White,2);
        check(Vision.Find(shifted,sample) is {Found:true,Dx:13},"shifted reference match");
        var motion=SmartRun.Smooth(new([new(0,"Move",true,242,-91),new(15,"Move",true,23,-11),new(150,"Move",true,-1)],[],260));
        check(motion.Events.Count==10&&motion.Events.Sum(s=>s.X)==265&&motion.Events.Sum(s=>s.Y)==-102,"camera smoothing preserves real movement and filters one-count jitter");
        var r=new Route("x","y",true,[[new("W",100),new("E",145),new("Wait",5000),new("A",100),new("E",120),new("Wait",5000),new("W",100),new("E",130),new("G",400),new("Tab",80),new("S",150)],[]]);
        var split=Checkpoints.Split(r);
        check(split.Tables==2&&split.Deposit&&split.Parts[3].First().Key=="S"&&Timeline.Build(split).Events.SequenceEqual(Timeline.Build(r).Events),"split table, deposit and return without changing playback");
        var route=new Route("x","y",false,[[new("W",100),new("E",125)],[new("S",100)]],Delay:0,Limit:1,Smart:new(true));
        var scene=new FakeScene();
        var log=new List<Stroke>();
        Runner Create(Route rr)=>new(rr,0,()=>true,log.Add,false,"Space",vision:scene);
        var runner=Create(route);
        int now=0;
        void RunFor(int ms){int end=now+ms;for(;now<end;now+=10)runner.Tick(now);}
        RunFor(900);
        scene.Active=["hud","progress"];RunFor(4950);
        check(!log.Any(e=>e.Key=="S"),"waits throughout harvest");
        scene.Active=["hud","start"];RunFor(2000);
        check(runner.Read(now) is {Phase:"done",Passed:1,Failed:0},"one harvest verified and return landmark matched");
        log.Clear();now=0;scene.Active=["hud","start"];runner=Create(route);RunFor(7000);
        check(runner.Read(now) is {Paused:true,Failed:1}&&scene.Shots==1&&!log.Any(e=>e.Key=="E")&&log.Count(e=>e.Key=="Move")==2&&log.Sum(e=>e.X)==0,"missing prompt retries, movement and camera correction, screenshot and pause");
        now=0;log.Clear();scene.Active=["hud","start","harvest"];runner=Create(route);RunFor(950);scene.Active=["hud","progress"];RunFor(850);scene.Active=["hud"];RunFor(500);
        check(runner.Read(now).Failed==1&&!log.Any(e=>e.Key=="S"),"interrupted harvest stops before return");
        now=0;log.Clear();scene.Active=["hud","start","harvest"];runner=Create(route);RunFor(900);scene.Active=["hud","progress"];RunFor(5000);scene.Active=["hud"];RunFor(3200);
        check(runner.Read(now) is {Paused:true,Completed:0},"does not loop at the wrong start");
        now=0;log.Clear();scene.Active=["hud","inventory","start"];runner=Create(route);RunFor(900);
        check(log.Count==0&&runner.Read(now).Paused,"unexpected inventory blocks movement");
        var dep=split with{Smart=new(true)};
        Runner Deposit()=>new(dep,0,()=>true,log.Add,false,"Space",once:true,vision:scene,section:2);
        now=0;log.Clear();scene.Active=["hud","container"];runner=Deposit();RunFor(5680);
        scene.Active=["inventory"];RunFor(900);scene.Slots.Clear();RunFor(900);
        scene.Active=["hud"];RunFor(1100);
        check(log.Any(x=>x.Key=="VerifyCursor")&&log.Count(x=>x.Key=="Left click")==2&&log.Count(x=>x.Key=="Ctrl")==2&&runner.Read(now) is {Phase:"done",Transferred:1},"deposit requires inventory and verifies stack count and closing");
        now=0;log.Clear();scene.Active=["hud","container"];scene.Slots=[new(10,10)];runner=Deposit();RunFor(5650);scene.Active=["inventory"];RunFor(4200);
        check(runner.Read(now).Paused&&log.Count(e=>e.Key=="Left click"&&e.Down)==1,"full storage stops after one unchanged transfer");
        now=0;log.Clear();scene.Active=["hud"];runner=Create(route);RunFor(4000);
        check(runner.Read(now).Paused&&log.Count==0,"no actions before starting landmark");
    }
}
