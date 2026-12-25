using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenCvSharp;

namespace RobAFK;

// The observer never presses keys. Only the playback loop can act on a result.
internal sealed class WalkObserver
{
    internal record Request(PathLeg Leg,long Elapsed,int Duration,bool Storage,bool NeedPrompt,
        bool Moving,bool Recover,bool Initial,Landmark? Entry=null,bool ReturnIdle=false);
    internal record Result(long Taken,string Error="",bool Container=false,bool Arrived=false,
        byte[]? Scene=null,Alignment? Fit=null,int Offset=0);

    Task<Result>? pending;
    int generation,owner;
    public void Reset()=>generation++;
    public bool Busy=>pending!=null;

    public void Schedule(LiveVision eyes,long now,Request request)
    {
        if(pending!=null)return;
        owner=generation;
        long queued=Stopwatch.GetTimestamp();
        var snapshot=eyes.Snapshot();
        pending=Task.Run(()=>
        {
            try
            {
                long delay=(long)Stopwatch.GetElapsedTime(queued).TotalMilliseconds;
                if(Volatile.Read(ref generation)!=owner||delay>220)return new Result(now,"View delayed.");
                using var frame=snapshot.Frame();
                return Inspect(frame,snapshot,request,now+delay,request.Elapsed+delay);
            }
            catch(Exception ex){return new Result(now,ex.Message);}
        });
    }
    public Result? Take()
    {
        if(pending is not {IsCompletedSuccessfully:true})return null;
        var result=pending.Result;
        pending=null;
        return generation==owner?result:null;
    }

    static Result Inspect(Mat frame,LiveVision eyes,Request request,long taken,long elapsed)
    {
        if(!eyes.Check(frame,"hud").Found||eyes.Has("inventory")&&eyes.Check(frame,"inventory").Found)
            return new(taken,"Unexpected screen while moving. Close any menus.");
        if(request.Storage&&request.NeedPrompt&&eyes.Check(frame,"container").Found)
            return new(taken,Container:true);
        if(request.Initial)elapsed=0;
        var leg=request.Leg;
        using var thumb=Landmark.Thumbnail(frame);
        if(request.Initial&&request.Entry is {} entry&&!RouteLocator.Clear(entry.Locate(thumb,12)))
            return new(taken,"The starting view changed. Hold still and resume.");
        bool nearEnd=request.ReturnIdle||elapsed>=request.Duration/2&&request.Duration-elapsed<1050;
        if(!request.Initial&&nearEnd&&leg.End.Locate(thumb).Aligned&&
           (!request.NeedPrompt||!request.Storage&&eyes.Check(frame,"harvest") is {Found:true} or {Dim:true}))
            return new(taken,Arrived:true);
        if(request.Initial)return new(taken);
        var scene=request.Moving?Fingerprint(thumb):null;
        var nearest=leg.Waypoints.MinBy(w=>Math.Abs(w.At-elapsed));
        if(nearest==null||Math.Abs(nearest.At-elapsed)>210)return new(taken,Scene:scene);
        var fit=nearest.View.Locate(thumb);
        if(request.Recover&&!fit.Aligned)
        {
            var neighbor=leg.Waypoints.Where(w=>Math.Abs(w.At-elapsed) is >210 and <580)
                .Select(w=>(w.At,Fit:w.View.Locate(thumb))).Where(x=>x.Fit.Aligned&&x.Fit.Score>=.46)
                .OrderByDescending(x=>x.Fit.Score).FirstOrDefault();
            if(neighbor.Fit!=null&&neighbor.Fit.Score>fit.Score+.12)
                return new(taken,Scene:scene,Fit:neighbor.Fit,Offset:Math.Sign(neighbor.At-elapsed));
        }
        return new(taken,Scene:scene,Fit:fit);
    }

    // Compare scenery outside the avatar, prompt, minimap and bottom HUD.
    // Avoid learning and PNG-compressing seven temporary patches per frame.
    static byte[] Fingerprint(Mat thumb)
    {
        using var small=new Mat();
        Cv2.Resize(thumb,small,new OpenCvSharp.Size(64,36),0,0,InterpolationFlags.Area);
        byte[] pixels=new byte[64*36];
        Marshal.Copy(small.Data,pixels,0,pixels.Length);
        return pixels;
    }
    internal static bool Still(byte[] before,byte[] after)
    {
        int changes=0,edges=0;
        for(int y=5;y<28;y++)
        for(int x=2;x<61;x++)
        {
            if(x<12&&y<11||x>=19&&x<=43&&y>9)continue;
            int i=y*64+x;
            if(Math.Abs(before[i]-after[i])>5)changes++;
            if(Math.Abs(before[i]-before[i+1])>7)edges++;
        }
        return edges>=30&&changes<18;
    }
}
