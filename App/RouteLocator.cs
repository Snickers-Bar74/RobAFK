using OpenCvSharp;

namespace RobAFK;

// A saved intermediate view identifies an instant in the walk, not an
// interaction. Only navigation keys that span that instant can be restored.
internal sealed record WalkCursor(int At,int Next,string[] Held)
{
    internal static WalkCursor Seek(Timeline path,int at)
    {
        int next=0;
        var held=new HashSet<string>();
        while(next<path.Events.Count&&path.Events[next].At<at)
        {
            var e=path.Events[next++];
            if(e.Key is not ("W" or "A" or "S" or "D" or "Shift" or "Ctrl"))continue;
            if(e.Down)held.Add(e.Key);else held.Remove(e.Key);
        }
        return new(at,next,held.OrderBy(k=>k is "Shift" or "Ctrl"?0:1).ToArray());
    }

    internal static bool CanJoin(Timeline path,int at)
    {
        if(at<200||at>path.Duration-300)return false;
        int turn=0;
        bool remaining=false;
        foreach(var e in path.Events)
        {
            if(e.Key=="Space"&&Math.Abs(e.At-at)<350)return false;
            if(e.Key=="Move"&&Math.Abs(e.At-at)<=80)turn+=Math.Abs(e.X)+Math.Abs(e.Y);
            if(e.At>=at+90&&e.Key is "W" or "S" or "A" or "D")remaining=true;
        }
        return remaining&&turn<=44;
    }
}

// Search stationary thumbnails on one worker. The search has no access to
// input or capture. All views compete, even ones unsafe to resume from.
internal sealed class RouteLocator
{
    internal sealed record Spot(int Leg,Waypoint Point,bool Allowed)
    {
        public bool Home=>Leg==-1;
    }
    internal sealed record Pick(Spot? Spot,bool Ambiguous=false,string Error="");
    readonly Spot[] views;
    Task<Pick>? scan;
    int generation,owner,votes;
    long queued;
    Spot? previous;
    public bool Ambiguous{get;private set;}
    public bool Confirming=>previous!=null;
    public bool Searched{get;private set;}
    public bool Available=>views.Length>0;
    // Places a look around may aim at. Mid-turn views cannot be resumed from.
    public Spot[] Landmarks=>views.Where(v=>(v.Allowed||ends.Contains(v))&&v.Point.View.Patches.Length>=4).ToArray();
    readonly HashSet<Spot> ends=[];

    public RouteLocator(RoomMap room,Timeline[] paths,bool enabled)
    {
        if(!enabled){views=[];return;}
        var list=new List<Spot>();
        for(int leg=0;leg<room.Legs.Length;leg++)
        {
            var path=paths[leg];
            bool last=leg==paths.Length-1;
            foreach(var point in room.Legs[leg].Waypoints)
            {
                // Frames from the initial wait and the settled end of the
                // return describe one physical position. Never seek into a
                // stationary wait, or let those frames compete with home.
                bool home=leg==0&&!path.Events.Any(e=>e.At<=point.At)||
                    last&&point.At>=path.Events.LastOrDefault()?.At+350;
                list.Add(new(home?-1:leg,point,point.View.Patches.Length>=4&&(home||WalkCursor.CanJoin(path,point.At))));
            }
            var end=new Spot(last?-1:leg,new(path.Duration,room.Legs[leg].End),last);
            list.Add(end);ends.Add(end);
        }
        list.Add(new(-1,new(0,room.Start),true));
        views=list.Any(s=>s.Allowed&&!s.Home)?list.ToArray():[];
    }
    internal static bool Clear(Alignment fit)=>fit.Aligned&&fit.Votes>=4&&fit.Score>=.62&&
        Math.Abs(fit.X)<=6&&Math.Abs(fit.Y)<=6;
    internal static Pick Choose(Spot? best,Alignment? fit,double second)
    {
        if(best==null||fit==null||!best.Allowed||!Clear(fit))
            return new(null,fit is {Score:>=.48}&&second>0&&fit.Score-second<.105);
        if(fit.Score-second<.105)return new(null,true);
        return new(best);
    }
    internal static Pick Rank(IEnumerable<(Spot Spot,Alignment Fit)> candidates)
    {
        var ranked=candidates.Where(c=>c.Fit.Aligned).OrderByDescending(c=>c.Fit.Score).ToArray();
        if(ranked.Length==0)return new(null);
        var best=ranked[0];
        var second=ranked.Skip(1).Where(c=>!best.Spot.Home||!c.Spot.Home).Select(c=>c.Fit.Score).FirstOrDefault();
        return Choose(best.Spot,best.Fit,second);
    }
    Pick Search(Mat thumb,int ticket)
    {
        using(thumb)
        {
            try
            {
                var candidates=new List<(Spot,Alignment)>();
                foreach(var spot in views)
                {
                    if(Volatile.Read(ref generation)!=ticket)return new(null);
                    var fit=spot.Point.View.Locate(thumb,12);
                    if(fit.Aligned)candidates.Add((spot,fit));
                }
                return Rank(candidates);
            }
            catch(Exception ex){return new(null,Error:ex.Message);}
        }
    }
    public void Reset()
    {
        generation++;votes=0;previous=null;Ambiguous=Searched=false;
    }
    public Spot? Observe(Mat thumb,long now)
    {
        if(!Available)return null;
        if(scan!=null)
        {
            if(!scan.IsCompleted)return null;
            var result=scan.GetAwaiter().GetResult();
            scan=null;
            if(owner==generation)
            {
                if(result.Error.Length!=0)throw new InvalidDataException(result.Error);
                Searched=true;
                Ambiguous=result.Ambiguous;
                var spot=now-queued<=750?result.Spot:null;
                if(spot!=null&&Clear(spot.Point.View.Locate(thumb,12)))
                {
                    votes=ReferenceEquals(spot,previous)||spot.Home&&previous?.Home==true?votes+1:1;
                    previous=spot;
                    if(votes>=2)return spot;
                }
                else{previous=null;votes=0;}
            }
        }
        int ticket=owner=generation;
        queued=now;
        var copy=thumb.Clone();
        scan=Task.Run(()=>Search(copy,ticket));
        return null;
    }
}

// Turn the camera through one full circle, and once more after a short step
// back, until a saved place comes into view. This only aims the camera. It
// cannot press E, open anything or decide where the player is: the caller must
// still pass the strict checks of an ordinary resume.
internal sealed class LookAround(RouteLocator.Spot[] places,Reference? cabinet,bool toStorage,bool stepFirst,
    Func<Mat,bool> clear,Func<Mat,bool>? ready,Action<Stroke> send)
{
    // No place means the nightstand itself. Ready means a prompt the caller
    // can already identify is on screen, so the camera should stay put.
    internal sealed record Sight(RouteLocator.Spot? Place,int X,int Y,double Score,bool Ready=false);
    internal const int Turn=480,Stops=27,StepMs=260;
    const int chunk=40;
    Task<Sight?>? scan;
    int turnX,turnY,stops,aims;
    long next,release;
    bool stepped;
    public RouteLocator.Spot? Target{get;private set;}
    public bool AtCabinet{get;private set;}
    public bool Found{get;private set;}
    public bool Exhausted{get;private set;}
    public string Error{get;private set;}="";

    public void Start(long now)=>next=now+250;
    void Step(long now)
    {
        stepped=true;release=now+StepMs;
        send(new(0,"S",true));
    }
    internal static Sight? Find(Mat frame,RouteLocator.Spot[] places,Reference? cabinet,bool toStorage=false)
    {
        // A lost deposit starts over at the nightstand, which the storage
        // search can approach from further away than a resume would accept.
        if(toStorage&&Nightstand(.45,.70) is {} goal)return goal;
        using var thumb=Landmark.Thumbnail(frame);
        var best=places.Select(p=>(Place:p,Fit:p.Point.View.Locate(thumb)))
            .Where(f=>f.Fit.Reliable&&f.Fit.Votes>=4&&f.Fit.Score>=.45).OrderByDescending(f=>f.Fit.Score).FirstOrDefault();
        if(best.Fit!=null)return new(best.Place,best.Fit.X,best.Fit.Y,best.Fit.Score);
        return toStorage?null:Nightstand(.55,.66);
        Sight? Nightstand(double scale,double score)=>
            cabinet!=null&&StorageSearch.Locate(frame,cabinet) is {} t&&(t.Scale>=.55?t.Score>=.66:t.Scale>=scale&&t.Score>=score)
                ?new(null,t.X*400/640,t.Y*400/640,t.Score):null;
    }
    public int Tick(long now,Func<Mat> capture)
    {
        if(release!=0)
        {
            if(now<release)return 4;
            send(new(0,"S",false));release=0;next=now+260;return 8;
        }
        if(now<next)return 4;
        if(turnX!=0||turnY!=0)
        {
            int x=Math.Clamp(turnX,-chunk,chunk),y=Math.Clamp(turnY,-chunk,chunk);
            send(new(0,"Move",true,x,y));turnX-=x;turnY-=y;
            next=now+(turnX==0&&turnY==0?220:8);
            return 4;
        }
        if(scan==null)
        {
            var frame=capture();
            if(!clear(frame)){frame.Dispose();Error="Unexpected screen. Close menus first.";return 20;}
            if(stepFirst&&!stepped){frame.Dispose();Step(now);return 8;}
            scan=Task.Run(()=>{using(frame)return ready?.Invoke(frame)==true?new(null,0,0,1,true):
                Find(frame,places,cabinet,toStorage);});
            return 8;
        }
        if(!scan.IsCompleted)return 8;
        var sight=scan.GetAwaiter().GetResult();
        scan=null;
        if(sight!=null&&aims<8)
        {
            bool centred=sight.Place==null?Math.Abs(sight.X)<=24&&Math.Abs(sight.Y)<=20:
                Math.Abs(sight.X)<=5&&Math.Abs(sight.Y)<=5;
            if(centred){Target=sight.Place;AtCabinet=sight is {Place:null,Ready:false};Found=true;return 8;}
            // Correct about half of the offset each time. This settles on
            // the target at both lower and higher mouse sensitivities.
            aims++;turnX=Aim(sight.X,300);turnY=Aim(sight.Y,150);
            return 8;
        }
        aims=0;
        if(++stops>=Stops)
        {
            // The next capture rechecks the screen, then takes the step.
            stops=0;
            if(stepped)Exhausted=true;else stepFirst=true;
            return 8;
        }
        turnX=Turn;
        return 8;
    }
    static int Aim(int offset,int limit)=>Math.Abs(offset)<=2?0:Math.Clamp(offset*5,-limit,limit);
}
