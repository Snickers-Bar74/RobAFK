using OpenCvSharp;
using System.Diagnostics;

namespace RobAFK;

// Follow the cabinet in the scene. Use HUD text only as a stop condition.
// A cabinet-shaped patch can steer a search but can never authorize E.
internal sealed class StorageSearch(LiveVision eyes,Action<Stroke> send,int retries)
{
    internal readonly record struct Target(double Score,int X,int Y,double Scale);
    // The search ends before E is pressed, so these two only mean lost.
    const string timedOut="Storage search timed out. Line up at the nightstand.",
        notFound="No confirmed Open prompt. Check your nightstand position or recalibrate Container prompt.";
    internal static bool Lost(string error)=>error.EndsWith(timedOut,StringComparison.Ordinal)||
        error.EndsWith(notFound,StringComparison.Ordinal);
    readonly int budget=Math.Clamp(retries*4,0,24);
    int attempts,stable,turns,scanIndex,forwardSteps;
    Target? candidate,lastTurn;
    int ineffectiveTurns;
    int lateralSteps;
    long began,next,release;
    string? heldKey;
    public string Detail {get;private set;}="Looking for storage";
    public bool Found {get;private set;}
    public string? Error {get;private set;}

    public void Start(long now)
    {
        began=now;next=now+100;release=0;heldKey=null;
        attempts=stable=turns=scanIndex=forwardSteps=0;
        candidate=lastTurn=null;ineffectiveTurns=lateralSteps=0;
        Found=false;Error=null;Detail="Looking for storage";
    }
    static Mat Edges(Mat gray)
    {
        var result=new Mat();
        Cv2.GaussianBlur(gray,result,new OpenCvSharp.Size(3,3),.8);
        Cv2.Canny(result,result,12,32);
        Cv2.GaussianBlur(result,result,new OpenCvSharp.Size(5,5),1.25);
        return result;
    }
    internal static Target? Locate(Mat frame,Reference sample)
    {
        if(frame.Width!=sample.Width||frame.Height!=sample.Height)return null;
        const int width=640;
        double ratio=(double)width/frame.Width;
        using var raw=Cv2.ImDecode(Convert.FromBase64String(sample.Png),ImreadModes.Grayscale);
        using var small=new Mat();
        Cv2.Resize(frame,small,new OpenCvSharp.Size(width,(int)Math.Round(frame.Height*ratio)),0,0,InterpolationFlags.Area);
        var area=new Rect(32,small.Height/7,width-64,small.Height*2/3);
        using var scene=new Mat(small,area);
        using var edges=Edges(scene);
        using var patch=new Mat();
        using var scores=new Mat();
        Target? best=null;
        foreach(double scale in new[]{1.0,.9,1.12,.8,1.26,.68,.56,.45})
        {
            int w=(int)Math.Round(raw.Width*ratio*scale),h=(int)Math.Round(raw.Height*ratio*scale);
            if(w<20||h<9||w>=area.Width||h>=area.Height)continue;
            Cv2.Resize(raw,patch,new OpenCvSharp.Size(w,h),0,0,InterpolationFlags.Area);
            using var outline=Edges(patch);
            Cv2.MeanStdDev(outline,out _,out var dev);
            if(dev.Val0<6)continue;
            Cv2.MatchTemplate(edges,outline,scores,TemplateMatchModes.CCoeffNormed);
            Cv2.MinMaxLoc(scores,out _,out double peak,out _,out var pt);
            if(peak<.44)continue;
            using var region=new Mat(scene,new Rect(pt.X,pt.Y,w,h));
            using var brightness=new Mat();
            Cv2.MatchTemplate(region,patch,brightness,TemplateMatchModes.CCoeffNormed);
            double texture=brightness.At<float>(0,0);
            if(texture<.45)continue;
            double score=.60*peak+.40*texture;
            if(score<.54||best is {} old&&score<=old.Score)continue;
            // Project where the reticle was relative to the learned top edge.
            int x=area.X+pt.X+(int)Math.Round((sample.Width/2-sample.X)*ratio*scale)-small.Width/2;
            int y=area.Y+pt.Y+(int)Math.Round((sample.Height/2-sample.Y)*ratio*scale)-small.Height/2;
            best=new Target(score,x,y,scale);
        }
        return best;
    }
    internal static bool Nearby(Mat frame,LiveVision eyes)
    {
        if(!eyes.Has("furniture"))return false;
        var cabinet=eyes.Template("furniture");
        if(Vision.Find(frame,cabinet with{Margin=160}).Score<.69)return false;
        return Locate(frame,cabinet) is {Score:>=.64,Scale:>=.55,X:>=-72 and <=72,Y:>=-60 and <=60};
    }
    void Step(string key,int ms,long now)
    {
        send(new(0,key,true));heldKey=key;release=now+ms;
        Detail="Lining up with storage";
    }
    void Turn(int x,int y,long now)
    {
        send(new(0,"Move",true,x,y));next=now+165;
        Detail="Aiming at storage";
    }
    public int Tick(long now)
    {
        if(heldKey!=null)
        {
            if(now<release)return 4;
            send(new(0,heldKey,false));heldKey=null;next=now+105;
            return 10;
        }
        if(now<next)return 10;
        if(now-began>12500){Error=timedOut;return 20;}
        long captureStart=Stopwatch.GetTimestamp();
        using var frame=eyes.Frame();
        if(!eyes.Check(frame,"hud").Found||eyes.Check(frame,"inventory").Found)
        {Error="Unexpected screen during storage search.";return 20;}
        if(eyes.Check(frame,"container").Found)
        {
            Detail="Confirming Open";candidate=null;
            Found=++stable>=2;next=now+110;return 10;
        }
        stable=0;
        if(now-began<440){next=now+80;return 10;}
        if(attempts>=budget){Error=notFound;return 20;}
        Target? view=eyes.Has("furniture")?Locate(frame,eyes.Template("furniture")):null;
        // Compute step duration from the actual command, excluding time spent
        // searching different scales. Never steer from a stale observation.
        long cost=(long)Stopwatch.GetElapsedTime(captureStart).TotalMilliseconds;
        now+=cost;
        if(cost>260){candidate=null;next=now+65;return 10;}
        if(view is {} t)
        {
            if(candidate is not {} prior||Math.Abs(t.X-prior.X)>14||
               Math.Abs(t.Y-prior.Y)>12||Math.Abs(t.Scale-prior.Scale)>.16)
            {
                candidate=t;Detail="Confirming nightstand";next=now+75;return 10;
            }
            candidate=null;attempts++;
            if(lastTurn is {} previous)
            {
                int before=Math.Abs(previous.X)+Math.Abs(previous.Y);
                ineffectiveTurns=Math.Abs(t.X)+Math.Abs(t.Y)>=before-4?ineffectiveTurns+1:0;
                lastTurn=null;
            }
            // A distant cabinet projects above the reticle. Approach it
            // before fine aiming, then measure again from the new position.
            if(t.Scale<=.68&&t.Score>=.64&&Math.Abs(t.X) is >52 and <=110&&
                Math.Abs(t.Y)<55&&lateralSteps<3)
            {
                // Keep the recorded heading when the cabinet is across
                // the aisle. Make one small lateral step and measure again.
                lateralSteps++;Step(t.X>0?"D":"A",Math.Clamp(Math.Abs(t.X)*2,85,190),now);
            }
            else if(t.Scale<=.80&&t.Score>=.62&&Math.Abs(t.X)<=52&&Math.Abs(t.Y)<=52&&forwardSteps<5)
            {
                forwardSteps++;Step("W",t.Scale<=.56?210:t.Scale<=.68?145:90,now);
            }
            else if((Math.Abs(t.X)>25||Math.Abs(t.Y)>24)&&turns<5&&ineffectiveTurns<2)
            {
                turns++;lastTurn=t;
                Turn(Math.Clamp(t.X*2,-130,130),Math.Clamp(t.Y*2,-85,85),now);
            }
            else if(Math.Abs(t.X)>35||Math.Abs(t.Y)>34)Scan(now);
            else if(t.Scale<.91 && forwardSteps<5)
            {
                forwardSteps++;Step("W",t.Scale<.68?155:85,now);
            }
            else if(t.Scale>1.15)Step("S",75,now);
            else if(Math.Abs(t.X)>16)Step(t.X>0?"D":"A",65,now);
            else Scan(now);
        }
        else{candidate=lastTurn=null;attempts++;Scan(now);}
        return 5;
    }
    void Scan(long now)
    {
        // Offsets return to centre between probes, bounding blind movement.
        switch(scanIndex++%12)
        {
            case 0:Turn(-65,0,now);break;
            case 1:Turn(130,0,now);break;
            case 2:Turn(-65,0,now);break;
            case 3:Step("W",95,now);break;
            case 4:Step("S",95,now);break;
            case 5:Step("A",90,now);break;
            case 6:Step("D",180,now);break;
            case 7:Step("A",90,now);break;
            case 8:Turn(0,48,now);break;
            case 9:Turn(0,-96,now);break;
            case 10:Turn(0,48,now);break;
            case 11:Step("S",75,now);break;
        }
    }
}
