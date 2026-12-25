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
    internal sealed record Spot(int Leg,Waypoint Point,bool Allowed);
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

    public RouteLocator(RoomMap room,Timeline[] paths,bool enabled)
    {
        if(!enabled){views=[];return;}
        var list=new List<Spot>();
        for(int leg=0;leg<room.Legs.Length;leg++)
        {
            foreach(var point in room.Legs[leg].Waypoints)
                list.Add(new(leg,point,point.View.Patches.Length>=4&&WalkCursor.CanJoin(paths[leg],point.At)));
            list.Add(new(leg,new(paths[leg].Duration,room.Legs[leg].End),false));
        }
        list.Add(new(-1,new(0,room.Start),false));
        views=list.Any(s=>s.Allowed)?list.ToArray():[];
    }
    internal static bool Clear(Alignment fit)=>fit.Aligned&&fit.Votes>=4&&fit.Score>=.62&&
        Math.Abs(fit.X)<=6&&Math.Abs(fit.Y)<=6;
    internal static Pick Choose(Spot? best,Alignment? fit,double second)
    {
        if(best==null||fit==null||!best.Allowed||!Clear(fit))return new(null,fit is {Score:>=.48});
        if(fit.Score-second<.105)return new(null,true);
        return new(best);
    }
    Pick Search(Mat thumb,int ticket)
    {
        using(thumb)
        {
            try
            {
                Spot? best=null;
                Alignment? top=null;
                double second=0;
                foreach(var spot in views)
                {
                    if(Volatile.Read(ref generation)!=ticket)return new(null);
                    var fit=spot.Point.View.Locate(thumb,12);
                    if(!fit.Aligned)continue;
                    if(top==null||fit.Score>top.Score)
                    {
                        second=top?.Score??0;top=fit;best=spot;
                    }
                    else second=Math.Max(second,fit.Score);
                }
                return Choose(best,top,second);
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
                    votes=ReferenceEquals(spot,previous)?votes+1:1;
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
