using OpenCvSharp;
using RobAFK;

// A simulated room that keeps its own camera heading and only reacts to the
// inputs it is sent. The built-in map supplies the views, so no game or saved
// profile is needed. It checks when the pilot may look around, and that it
// never does so with something unfinished.
internal static class RecoveryTests
{
    // One thumbnail pixel is about ten mouse counts at the mapped field of view.
    const double countsPerPixel=9.8;
    const int pixelsPerCircle=1260;
    sealed class World
    {
        readonly Dictionary<Landmark,Mat> faces=new(ReferenceEqualityComparer.Instance);
        readonly Dictionary<string,Reference> data;
        readonly RoomMap map;
        readonly Timeline first;
        readonly object sync=new();
        public readonly List<(long At,Stroke Key)> Sent=[];
        public readonly HashSet<string> Held=[];
        public long Now;
        public int Yaw,WalksThatWork=int.MaxValue,WalksSeen;
        public bool Lost,HomeVisible=true,NeverHarvests;
        public Mat? Cover;
        public double Counts=countsPerPixel;
        // How far the camera is turned away from the corner, in thumbnail pixels.
        double Offset
        {
            get
            {
                int circle=(int)(Counts*pixelsPerCircle);
                return (((Yaw%circle)+circle+circle/2)%circle-circle/2)/Counts;
            }
        }
        // The recording already turns this much before its first step.
        readonly int leadIn;
        long walked=-1;
        bool atTable;
        public World(RoomMap map)
        {
            this.map=map;
            data=map.References.ToDictionary(r=>r.Key);
            first=SmartRun.Smooth(Timeline.Build(map.Route with{Parts=[map.Route.Parts[0].TakeWhile(s=>s.Key!="E").ToArray()]}));
            leadIn=first.Events.TakeWhile(s=>s.Key!="D").Where(s=>s.Key=="Move").Sum(s=>s.X);
        }
        public Mat Blank(bool hud)
        {
            var frame=Mat.Zeros(data["hud"].Height,data["hud"].Width,MatType.CV_8UC1).ToMat();
            if(hud)RoomReplay.Paste(frame,data["hud"]);
            return frame;
        }
        Mat Scene(Landmark? pose,int shift)
        {
            using var small=Mat.Zeros(225,400,MatType.CV_8UC1).ToMat();
            if(pose!=null)
            {
                if(!faces.TryGetValue(pose,out var face))
                {
                    face=Mat.Zeros(225,400,MatType.CV_8UC1).ToMat();
                    foreach(var patch in pose.Patches)RoomReplay.Paste(face,patch);
                    faces[pose]=face;
                }
                if(Math.Abs(shift)<360)
                {
                    using var moved=FailureReplay.Shift(face,shift,true);
                    moved.CopyTo(small);
                }
            }
            var frame=new Mat();
            Cv2.Resize(small,frame,new OpenCvSharp.Size(data["hud"].Width,data["hud"].Height),0,0,InterpolationFlags.Nearest);
            RoomReplay.Paste(frame,data["hud"]);
            return frame;
        }
        public Mat See()
        {
            lock(sync)
            {
                if(Cover!=null)return Cover.Clone();
                if(walked>=0&&!Lost)
                {
                    long elapsed=Now-walked;
                    if(elapsed<first.Events[^1].At+35)
                        return Scene(map.Legs[0].Waypoints.MinBy(p=>Math.Abs(p.At-elapsed))!.View,0);
                    atTable=true;
                    var table=Scene(map.Legs[0].End,0);
                    if(NeverHarvests&&Held.Contains("E"))return table;
                    if(data.TryGetValue("growMenu",out var menu))
                    {
                        RoomReplay.Paste(table,menu);
                        foreach(int y in new[]{649,684})Cv2.Rectangle(table,new Rect(1024,y-1,190,3),Scalar.White,-1);
                    }
                    RoomReplay.Paste(table,data["harvest"]);
                    return table;
                }
                if(!HomeVisible)return Scene(null,0);
                return Scene(map.Start,(int)Math.Round(-Offset));
            }
        }
        public void Send(Stroke e)
        {
            lock(sync)
            {
                Sent.Add((Now,e));
                if(e.Key=="Move"){Yaw+=e.X;return;}
                if(!e.Down){if(!Held.Remove(e.Key))throw new Exception("Released a key that was up "+e.Key);return;}
                if(!Held.Add(e.Key))throw new Exception("Pressed a held key "+e.Key);
                if(e.Key=="E"&&!atTable)throw new Exception("E away from a table");
                // The recorded walk opens with D. Whether it works depends on
                // where the simulated player stands and faces.
                if(e.Key=="D"&&walked<0&&HomeVisible)
                {
                    // Probes also tap D, but only while already lost.
                    if(Lost&&Looked&&Math.Abs(Offset-leadIn/Counts)<=12)Lost=false;
                    if(!Lost&&WalksSeen++<WalksThatWork)walked=Now-first.Events.First(s=>s.Key=="D").At;
                }
            }
        }
        public long LookedAt=-1;
        public bool Looked=>LookedAt>=0;
        public int Turned(long from=0)=>Sent.Where(s=>s.At>=from&&s.Key.Key=="Move").Sum(s=>Math.Abs(s.Key.X));
        public int Presses(string key)=>Sent.Count(s=>s.Key.Key==key&&s.Key.Down);
    }
    [System.Runtime.InteropServices.DllImport("winmm.dll")]static extern uint timeBeginPeriod(uint ms);
    [System.Runtime.InteropServices.DllImport("winmm.dll")]static extern uint timeEndPeriod(uint ms);

    static readonly SemaphoreSlim slots=new(3);
    static Task<(World World,Autopilot Pilot,Rooms Rooms,List<string> Steps)> Start(RoomMap map,Action<World> set,
        Func<World,Autopilot,bool> until,Action<World,Autopilot>? tick=null,Action<Rooms>? prepare=null,bool recover=true)=>Task.Factory.StartNew(()=>
    {
        slots.Wait();
        try{return Drive(map,set,until,tick,prepare,recover);}finally{slots.Release();}
    },TaskCreationOptions.LongRunning); // the pilot's own searches need the pool
    static (World World,Autopilot Pilot,Rooms Rooms,List<string> Steps) Drive(RoomMap map,Action<World> set,
        Func<World,Autopilot,bool> until,Action<World,Autopilot>? tick=null,Action<Rooms>? prepare=null,bool recover=true)
    {
        var folder=Directory.CreateTempSubdirectory("RobAFK-recovery-").FullName;
        var rooms=new Rooms(folder);
        rooms.Save(map);prepare?.Invoke(rooms);
        var world=new World(map);set(world);
        var pilot=new Autopilot(map with{Route=map.Route with{Smart=new(true,0,0,0,false)}},new(Recover:recover),rooms,
            new LiveVision(new Vision(folder),world.See,map),world.Send);
        var steps=new List<string>();
        pilot.Start(0);
        for(;world.Now<150000&&pilot.Problem==""&&!pilot.Done&&!until(world,pilot);world.Now+=10)
        {
            tick?.Invoke(world,pilot);
            pilot.Tick(world.Now);
            if(steps.LastOrDefault()!=pilot.Detail)
            {
                steps.Add(pilot.Detail);
                if(pilot.Detail.StartsWith("Looking around")&&!world.Looked)world.LookedAt=world.Now;
            }
            Thread.Sleep(1);
        }
        pilot.CancelSample();
        Console.WriteLine($"  {world.Now/1000.0:F1}s {string.Join(" > ",steps.Aggregate(new List<string>(),(l,s)=>{if(!l.Contains(s))l.Add(s);return l;}))} {pilot.Problem}");
        return (world,pilot,rooms,steps);
    }
    static int Looks(List<string> steps)=>steps.Count(s=>s.StartsWith("Looking around"));

    public static void Run(string folder,Action<bool,string> check)
    {
        var builtIn=new Rooms(folder);
        var map=builtIn.Map(builtIn.Selected) with{Id=Guid.NewGuid()};
        timeBeginPeriod(1);
        try
        {
            var reached=Start(map,w=>w.Lost=true,(w,_)=>w.Presses("E")>0);
            var unseen=Start(map,w=>w.Lost=true,(_,_)=>false,(w,_)=>{if(w.Looked)w.HomeVisible=false;});
            var again=Start(map,w=>{w.Lost=true;w.WalksThatWork=0;},(_,_)=>false);
            var switchedOff=Start(map,w=>w.Lost=true,(_,_)=>false,recover:false);
            var unknown=Start(map,w=>w.HomeVisible=false,(_,_)=>false);
            var speeds=new[]{5.5,17}.Select(c=>(Counts:c,Run:Start(map,w=>{w.Lost=true;w.Counts=c;},(w,_)=>w.Presses("E")>0))).ToArray();
            var spentRun=Start(map,w=>w.Lost=true,(_,_)=>false,(_,p)=>Set(p,"passLooks",6));
            var openRun=Start(map,w=>w.Lost=true,(_,_)=>false,(_,p)=>{if(p.Detail.Contains("navigating"))Set(p,"pendingTable",1);});
            var receiptRun=Start(map,w=>w.Lost=true,(_,_)=>false,prepare:r=>r.Mark(map.Id,63,true,new TransferReceipt(1,0)));
            var grey=Start(map,w=>w.NeverHarvests=true,(_,_)=>false);
            var covers=Covers(map).Select(c=>
            {
                long[] at=[0];
                return (c.Name,At:at,Run:Start(map,w=>w.Lost=true,(_,_)=>false,(w,p)=>
                {
                    if(at[0]==0&&w.Looked&&p.Detail.StartsWith("Looking around")&&
                       w.Sent.Count(s=>s.At>w.Now-400&&s.Key.Key=="Move")>6){at[0]=w.Now;w.Cover=c.Frame;}
                }));
            }).ToArray();

            var a=reached.Result;
            check(a.Pilot.Problem==""&&Looks(a.Steps)==1&&a.World.Presses("E")==1&&a.Rooms.Progress(map.Id).PendingTable==1,
                "facing the wrong way: looks around once, finds the corner, walks again and reaches Table 1");
            var b=unseen.Result;
            check(b.Pilot.Problem.Contains("Couldn't confirm the target")&&b.World.Held.Count==0&&b.World.Presses("E")==0&&
                Looks(b.Steps)==1&&b.World.Turned(b.World.LookedAt)<=2*LookAround.Turn*LookAround.Stops,
                "nothing familiar in two circles pauses with the original reason and all keys up");
            var c2=again.Result;
            check(c2.Pilot.Problem!=""&&Looks(c2.Steps)==2&&c2.World.Presses("E")==0&&c2.World.Held.Count==0,
                "getting lost again without progress stops after two tries");
            var off=switchedOff.Result;
            check(off.Pilot.Problem!=""&&Looks(off.Steps)==0,"recovery switched off never looks around");
            var fresh=unknown.Result;
            check(fresh.Pilot.Problem.Contains("starting view")&&fresh.World.Sent.Count==0,
                "starting somewhere unknown pauses without turning the camera");
            foreach(var (counts,run) in speeds)
            {
                var speed=run.Result;
                check(speed.Pilot.Problem==""&&speed.World.Presses("E")==1&&Looks(speed.Steps)>0,
                    $"finds the corner with a {(counts<countsPerPixel?"faster":"slower")} mouse");
            }
            var spent=spentRun.Result;
            check(spent.Pilot.Problem!=""&&Looks(spent.Steps)==0,"six look arounds in one pass is the most");
            var open=openRun.Result;
            check(open.Pilot.Problem!=""&&Looks(open.Steps)==0,"a harvest waiting for confirmation blocks looking around");
            var d=receiptRun.Result;
            check(d.Pilot.Problem!=""&&Looks(d.Steps)==0&&d.Rooms.Progress(map.Id).Transfer!=null,
                "an unfinished deposit pauses and keeps its record");
            var e=grey.Result;
            check(e.Pilot.Problem!=""&&e.World.Presses("E")==1&&Looks(e.Steps)==0&&e.Rooms.Progress(map.Id).PendingTable==1,
                "an unconfirmed harvest pauses and stays marked for checking");
            foreach(var (name,at,run) in covers)
            {
                var f=run.Result;
                check(at[0]>0&&f.Pilot.Problem!=""&&f.World.Turned(at[0]+150)==0&&f.World.Held.Count==0&&f.World.Presses("E")==0,
                    name+" during a look around stops it");
            }
            Focus(map,check);
            Nightstand(check);
        }
        finally{timeEndPeriod(1);}
    }
    static void Set(Autopilot pilot,string field,int value)=>
        typeof(Autopilot).GetField(field,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.SetValue(pilot,value);
    // A drawn cabinet stands somewhere behind the player.
    static void Nightstand(Action<bool,string> check)
    {
        using var cabinet=new Mat(300,260,MatType.CV_8UC1,Scalar.All(120));
        for(int i=0;i<3;i++)
        {
            Cv2.Rectangle(cabinet,new Rect(14,14+i*94,232,82),Scalar.All(170-i*25),-1);
            Cv2.Rectangle(cabinet,new Rect(14,14+i*94,232,82),Scalar.All(40),4);
            Cv2.Rectangle(cabinet,new Rect(90+i*20,44+i*94,60,14),Scalar.All(230),-1);
        }
        var sample=new Reference("furniture",1920,1080,830,480,260,300,0,.69,Convert.ToBase64String(cabinet.ToBytes(".png")));
        foreach(bool there in new[]{true,false})
        {
            int yaw=0,steps=0;long now=0;
            Mat See()
            {
                var frame=new Mat(1080,1920,MatType.CV_8UC1,Scalar.All(70));
                int x=830+(int)((6200-yaw)/countsPerPixel*4.8);
                if(there&&x>=0&&x+260<=1920)using(var spot=new Mat(frame,new Rect(x,480,260,300)))cabinet.CopyTo(spot);
                return frame;
            }
            var look=new LookAround([],sample,true,true,_=>true,null,s=>{if(s.Key=="Move")yaw+=s.X;else if(s.Key!="S")throw new Exception("Unexpected input "+s);else if(s.Down)steps++;});
            look.Start(0);
            for(;now<90000&&!look.Found&&!look.Exhausted;now+=10){look.Tick(now,See);Thread.Sleep(1);}
            check(there?look.AtCabinet&&steps==1&&Math.Abs(yaw-6200)/countsPerPixel<30:look.Exhausted&&!look.Found&&steps==1,
                there?"a lost deposit takes one step back and turns to the nightstand":"no nightstand in sight gives up after one circle");
        }
    }
    static IEnumerable<(string Name,Mat Frame)> Covers(RoomMap map)
    {
        var world=new World(map);
        yield return ("a missing game screen",world.Blank(false));
        var storage=world.Blank(true);
        RoomReplay.Paste(storage,map.References.First(r=>r.Key=="inventory"));
        yield return ("an open inventory",storage);
        var bag=world.Blank(true);
        RoomReplay.Paste(bag,map.References.First(r=>r.Key=="bagTitle"));
        yield return ("an open Bag",bag);
        var notice=world.Blank(true);
        int h=notice.Height,w=notice.Width;
        Cv2.Rectangle(notice,new Rect(0,h*410/1080,w,h*240/1080),Scalar.All(235),-1);
        Cv2.Rectangle(notice,new Rect(0,h*650/1080,w,h*60/1080),Scalar.All(20),-1);
        Cv2.Rectangle(notice,new Rect(w*780/1920,h*655/1080,w*360/1920,h*45/1080),Scalar.All(215),-1);
        if(!LiveVision.BlockingNotice(notice))throw new Exception("Test notice is not recognised");
        yield return ("a service notice",notice);
    }
    static void Focus(RoomMap map,Action<bool,string> check)
    {
        var folder=Directory.CreateTempSubdirectory("RobAFK-recovery-").FullName;
        var rooms=new Rooms(folder);rooms.Save(map);
        var world=new World(map){Lost=true};
        bool focus=true;
        var route=map.Route with{Smart=new(true,0,0,0,false)};
        var runner=new Runner(route,0,()=>focus,world.Send,false,"Space",once:true,vision:new LiveVision(new Vision(folder),world.See,map),
            room:map with{Route=route},settings:new PilotSettings(),rooms:rooms);
        long left=0;
        for(;world.Now<90000&&(left==0||world.Now<left+3000);world.Now+=10)
        {
            runner.Tick(world.Now);
            if(runner.Read(world.Now).Detail.StartsWith("Looking around"))
            {
                if(!world.Looked)world.LookedAt=world.Now;
                if(left==0&&world.Sent[^1] is {Key.Key:"Move"} last&&last.At==world.Now){left=world.Now;focus=false;}
            }
            Thread.Sleep(1);
        }
        check(left>0&&runner.Read(world.Now).Paused&&!world.Sent.Any(s=>s.At>left)&&world.Held.Count==0,
            "switching away from the game stops a look around at once");
        runner.Stop();
    }
}
