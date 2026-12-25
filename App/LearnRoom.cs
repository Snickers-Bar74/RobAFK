using OpenCvSharp;
using System.Runtime.InteropServices;

namespace RobAFK;

// A teaching pass never emits input. Full frames remain in memory only for
// the duration of the pass. The room file contains crops and approach timings.
internal sealed class LearnRoom(string name,bool storage,Vision previous,bool walk=false,RoomMap? knownRoom=null):IDisposable
{
    internal sealed class Interaction(int time,Mat before):IDisposable
    {
        public readonly int At=time;
        public readonly Mat Before=before;
        public readonly List<Mat> During=[];
        public void Dispose(){Before.Dispose();foreach(var f in During)f.Dispose();}
    }
    readonly List<Interaction> stops=[];
    readonly List<(int At,Mat View)> trace=[];
    Mat? last,afterTransfer;
    Landmark? startView;
    public bool AtStart {get;private set;}
    int nextFrame,nextTrace,closedAt=-1;
    public int Count=>stops.Count;
    Reference? tableHeading,tableAction;
    Reference[]? storageSamples;
    int storageFrames,homeFrames,movingFrames;
    bool reusedStorage,leftStart;
    public bool AutoFinish=>walk&&CanFinish&&homeFrames>=4;
    int stable,absent,lastMovement,storageAt=-1;
    bool armed;
    string hint="";
    public bool WalkOnly=>walk;
    public int TableCount=>Count-(storageAt>=0?1:0);
    public bool SampleReady=>Count==1&&stops[0].During.Count==5;
    public string Help(int key)
    {
        if(!walk)return "";
        if(storageAt>=0)return closedAt<0?"Keep storage open for a second, then press Tab.":"Walk back to the starting view.";
        if(hint.Length>0)return hint;
        if(Count==0)return tableAction==null?$"Face the first Grow Table and press F{key}.":$"Pause at the first Harvest prompt. F{key} marks it manually.";
        string storageHint=storageSamples!=null?"Pause at the nightstand's Open prompt.":"Open storage with E.";
        if(Count>=6)return storage?storageHint:"Return to the starting view.";
        return $"Pause at the next table, or use F{key}."+(storage?" "+storageHint:"");
    }
    public bool CanFinish=>!walk||Count>0&&(!storage||storageAt>=0&&closedAt>storageAt);
    bool TableVisible(Mat frame)
        =>tableAction!=null&&(tableHeading==null||Vision.Find(frame,tableHeading).Found)&&
          Vision.Find(frame,tableAction) is {Found:true} or {Dim:true};
    void LoadHints(Mat frame)
    {
        bool Same(Reference r)=>r.Width==frame.Width&&r.Height==frame.Height;
        var old=knownRoom?.References.Where(Same).ToArray()??[];
        if(storage&&new[]{"inventory","bagTitle","bag","grid","container"}.All(k=>old.Any(r=>r.Key==k)))
            storageSamples=old.Where(r=>r.Key is "inventory" or "bagTitle" or "bag" or "grid" or "container").ToArray();
        tableAction=old.FirstOrDefault(r=>r.Key=="harvest");
        tableHeading=old.FirstOrDefault(r=>r.Key=="growMenu");
        var crop=previous.Load("harvest");
        if(crop==null||!Same(crop))return;
        using var image=Cv2.ImDecode(Convert.FromBase64String(crop.Png),ImreadModes.Grayscale);
        Reference? Part(string key,Rect rect)
        {
            var local=new Rect(rect.X-crop.X,rect.Y-crop.Y,rect.Width,rect.Height);
            if(local.X<0||local.Y<0||local.Right>image.Width||local.Bottom>image.Height)return null;
            try{return Crop(image,key,local,.7,12) with{Width=frame.Width,Height=frame.Height,X=rect.X,Y=rect.Y};}
            catch(ArgumentException){return null;}
        }
        tableAction??=Part("harvest",Box(frame,1064,655,66,23));
        tableHeading??=Part("table",Box(frame,1039,607,102,30));
    }
    public void MarkTable(int at)
    {
        if(!walk||last==null||storageAt>=0||Count>=6)return;
        if(Count>0&&at-stops[^1].At<1000)return;
        if(Count==0)
        {
            try{
                tableHeading=Crop(last,"table",Box(last,1039,607,102,30),.72,10);
                tableAction=Crop(last,"harvest",Box(last,1064,655,66,23),.68,12);
            }catch(ArgumentException){hint="Wait for the Grow Table menu before marking.";return;}
        }
        if(!TableVisible(last)){hint="Face the Harvest option and mark again.";return;}
        if(Count>0)
        {
            using var a=Landmark.Thumbnail(stops[^1].Before);
            using var b=Landmark.Thumbnail(last);
            var delta=Landmark.Learn(a).Locate(b);
            if(delta.Aligned&&delta.Score>.82){hint="That looks like the last table. Move to the next one.";return;}
        }
        stops.Add(new(at,last.Clone()));
        stable=absent=movingFrames=0;armed=false;hint="";
    }
    public bool Due(int at)=>at>=nextFrame;
    public void Observe(Mat frame,int at,bool moving=false)
    {
        nextFrame=at+110;
        if(last==null&&walk)LoadHints(frame);
        if(last!=null&&last.Size()!=frame.Size())throw new InvalidDataException("The game size changed. Learn again at a fixed resolution.");
        last?.Dispose();last=frame.Clone();
        if(at>=nextTrace)
        {
            var small=Landmark.Thumbnail(frame);
            trace.Add((at,small));nextTrace=at+330;
            startView??=Landmark.Learn(small);
            AtStart=startView.Locate(small).Aligned;
            if(!AtStart)leftStart=true;
            if(walk&&leftStart&&CanFinish&&AtStart&&!moving&&at-stops[^1].At>1800&&!TableVisible(frame))homeFrames++;
            else homeFrames=0;
        }
        if(walk&&storageAt<0)
        {
            if(moving){lastMovement=at;stable=0;storageFrames=0;if(++movingFrames>=3)armed=true;}
            if(storageSamples!=null&&Count>0&&!moving&&Vision.StoragePrompt(frame,storageSamples.First(r=>r.Key=="container")).Found)
            {
                if(++storageFrames>=5)
                {
                    storageAt=at;closedAt=at+1;reusedStorage=true;
                    stops.Add(new(at,frame.Clone()));
                }
                return;
            }
            storageFrames=0;
            if(Count>=6)return;
            if(!TableVisible(frame)){
                stable=0;
                if(++absent>=2)armed=true;
                return;
            }
            absent=0;
            if((armed||Count==0)&&at-lastMovement>260&&++stable>=4){
                stable=0;
                MarkTable(at);
            }
            return;
        }
        if(stops.Count==0||reusedStorage)return;
        var stop=stops[^1];
        int[] offsets=[600,1750,3300,4350,5500];
        if(stop.During.Count<offsets.Length&&at-stop.At>=offsets[stop.During.Count])
            stop.During.Add(frame.Clone());
    }
    public void Press(string key,int at)
    {
        if(walk)
        {
            if(key is "W" or "A" or "S" or "D"){lastMovement=at;stable=0;hint="";}
            if(storageAt<0){
                if(key!="E"||!storage||last==null||Count==0||TableVisible(last))return;
                var known=previous.Load("container");
                if(known!=null&&last.Width==known.Width&&last.Height==known.Height&&!Vision.Find(last,known).Found)
                {hint="Face the storage Open prompt before pressing E.";return;}
                storageAt=at;
                stops.Add(new(at,last.Clone()));
                return;
            }
        }
        if(key=="Tab"&&storage&&stops.Count>1)
        {
            closedAt=at;
            afterTransfer?.Dispose();afterTransfer=last?.Clone();
        }
        if(walk||key!="E" || last==null || stops.Count>=(storage?7:6))return;
        if(stops.Count>0&&at-stops[^1].At<2800)return;
        stops.Add(new(at,last.Clone()));
    }
    public void Dispose()
    {
        afterTransfer?.Dispose();last?.Dispose();foreach(var x in stops)x.Dispose();foreach(var v in trace)v.View.Dispose();
    }
    static Rect Box(Mat f,int x,int y,int w,int h)=>new(x*f.Width/1920,y*f.Height/1080,Math.Max(12,w*f.Width/1920),Math.Max(8,h*f.Height/1080));
    static Reference Crop(Mat f,string key,Rect box,double threshold,int margin=8)
        =>Vision.Make(f,key,box,margin,threshold);

    // If no bag icon was calibrated previously, learn from a stack that
    // disappears from the player's grid and is visible inside storage.
    Reference LearnBag(Mat opened,Reference grid,Reference inventory)
    {
        var saved=previous.Load("bag");
        if(saved!=null&&saved.Width==opened.Width&&saved.Height==opened.Height&&(walk||Vision.Bags(opened,grid,saved).Count>0))
            return saved;
        if(afterTransfer!=null&&Vision.Find(afterTransfer,inventory).Found)
        {
            var destination=Crop(afterTransfer,"grid",Box(opened,609,192,454,682),.9,0);
            var candidates=new List<(Reference Item,int Count)>();
            for(int row=0;row<9;row++)
            for(int col=0;col<6;col++)
            {
                var rect=Box(opened,1126+76*col,199+76*row,50,48);
                Reference icon;
                try{icon=Crop(opened,"bag",rect,.87,1);}catch(ArgumentException){continue;}
                if(Vision.Find(afterTransfer,icon).Found)continue;
                int count=Vision.Bags(opened,grid,icon).Count;
                if(count>=2&&Vision.Bags(afterTransfer,grid,icon).Count==0&&Vision.Bags(afterTransfer,destination,icon).Count>0)
                    candidates.Add((icon,count));
            }
            if(candidates.Count>0)return candidates.MaxBy(c=>c.Count).Item;
        }
        throw new InvalidDataException("Couldn't identify a transferred stack. Move only harvest bags, then wait a second before closing storage.");
    }

    // Find bright text that appears during the five-second hold, stays in
    // place while the bar fills, then disappears. Reject moving fill and HUD.
    internal static Reference Progress(Interaction[] samples)
    {
        var first=samples[0];
        if(samples.Any(s=>s.During.Count<4))throw new InvalidDataException("A harvest was too short. Let the full five-second bar finish at every table.");
        var scene=first.During[1];
        if(HarvestVisual.Label(scene) is {} label&&samples.All(s=>
            Vision.Find(s.Before,label).Score<.6&&s.During.Take(4).Count(f=>Vision.Find(f,label).Found)>=3&&
            (s.During.Count<5||!Vision.Find(s.During[4],label).Found)))return label;
        using var middle=new Mat();
        Cv2.Min(first.During[0],first.During[1],middle);
        Cv2.Min(middle,first.During[2],middle);
        Cv2.Min(middle,first.During[3],middle);
        using var diff=new Mat();
        Cv2.Subtract(middle,first.Before,diff);
        using var mask=new Mat();
        Cv2.Threshold(middle,mask,168,255,ThresholdTypes.Binary);
        Cv2.Threshold(diff,diff,60,255,ThresholdTypes.Binary);
        Cv2.BitwiseAnd(mask,diff,mask);
        using var tiny=Landmark.Thumbnail(mask);
        var data=new byte[tiny.Rows*tiny.Cols];
        Marshal.Copy(tiny.Data,data,0,data.Length);
        var candidates=new List<(int Score,int X,int Y)>();
        for(int y=42;y<204;y+=2)
        for(int x=139;x<=229;x+=4)
        {
            int count=0,edges=0;
            for(int j=y;j<y+8;j++)
            for(int i=x;i<x+34;i++){
                int p=j*400+i;
                if(data[p]<38)continue;
                count++;if(data[p-1]<38)edges++;
            }
            if(count>=9&&edges>=5)candidates.Add((count+edges*4-Math.Abs(x-183)/3,x,y));
        }
        foreach(var c in candidates.OrderByDescending(c=>c.Score).Take(60))
        {
            var rect=new Rect(c.X*scene.Width/400,c.Y*scene.Height/225,34*scene.Width/400,8*scene.Height/225);
            Reference candidate;
            try{candidate=Crop(scene,"progress",rect,.74,6);}catch(ArgumentException){continue;}
            if(samples.Any(s=>Vision.Find(s.Before,candidate).Score>.6))continue;
            if(samples.Any(s=>s.During.Count>=5 && Vision.Find(s.During[4],candidate).Found))continue;
            if(samples.All(s=>s.During.Take(4).Count(f=>Vision.Find(f,candidate).Found)>=3))return candidate;
        }
        throw new InvalidDataException("Could not isolate the progress label. Hold the camera still while harvesting and let each bar clear.");
    }
    public (Reference Prompt,Reference Bar,int Hold) HarvestSample(Step[] raw)
    {
        if(!SampleReady)throw new InvalidDataException("Wait for the harvest bar to finish.");
        var sample=stops[0];
        var prompt=Crop(sample.Before,"harvest",Box(sample.Before,1064,655,66,23),.74,12);
        if(!Vision.Find(sample.Before,prompt).Found)
            throw new InvalidDataException("The prompt was dim. Demonstrate one ripe table.");
        var bar=Progress([sample]);
        return (prompt,bar,Math.Clamp(raw.First(s=>s.Key=="E").Ms,120,5600));
    }
    public RoomMap Finish(Step[] raw)
    {
        int count=stops.Count-(storage?1:0);
        if(count is <1 or >6||last==null||trace.Count==0)throw new InvalidDataException("No complete table pass was observed.");
        if(storage&&closedAt<=stops[^1].At)throw new InvalidDataException("Open the container with E and close it with Tab before returning.");
        var tables=stops.Take(count).ToArray();
        var first=tables[0].Before;
        var hud=Crop(first,"hud",Box(first,913,986,125,28),.79,5);
        var prompt=Crop(first,"harvest",Box(first,1064,655,66,23),.74,12);
        if(!walk&&(tables.Any(t=>!Vision.Find(t.Before,prompt).Found)||!Vision.Find(first,hud).Found))
            throw new InvalidDataException("A table didn't show a bright Harvest prompt. Pause briefly at each ready table before pressing E.");
        var refs=new List<Reference>{hud,prompt};
        if(HarvestVisual.Menu(previous.Load("harvest")) is {} menu&&menu.Width==first.Width&&menu.Height==first.Height)
            refs.Add(menu);
        else if(knownRoom?.References.FirstOrDefault(r=>r.Key=="growMenu"&&r.Width==first.Width&&r.Height==first.Height) is {} heading)
            refs.Add(heading);
        if(!walk){
            try{refs.Add(Progress(tables));}
            catch(InvalidDataException){
                var prior=previous.Load("progress");
                prior=HarvestVisual.Compact(prior)??prior;
                if(prior==null||tables.Any(t=>t.During.Count<4||t.During.Take(4).Count(f=>Vision.Find(f,prior).Found)<3||Vision.Find(t.Before,prior).Found))throw;
                refs.Add(prior);
            }
        }else{
            var bright=knownRoom?.References.FirstOrDefault(r=>r.Key=="harvest")??previous.Load("harvest");
            var prior=knownRoom?.References.FirstOrDefault(r=>r.Key=="progress")??previous.Load("progress");
            bright=HarvestVisual.Compact(bright)??bright;
            prior=HarvestVisual.Compact(prior)??prior;
            if(bright!=null&&prior!=null&&bright.W<=first.Width/10&&prior.W<=first.Width/6&&bright.Width==first.Width&&bright.Height==first.Height&&
                prior.Width==first.Width&&prior.Height==first.Height&&Vision.Find(first,bright).Score>=.68){
                if(HarvestVisual.SamePrompt(bright,prompt))refs.Add(prompt with{Key="otherHarvest"});
                refs[1]=bright;refs.Add(prior);
            }
        }
        var initial=Landmark.Learn(trace[0].View);
        using var ending=Landmark.Thumbnail(last);
        if(!initial.Locate(ending).Aligned)throw new InvalidDataException("The return view differs from the start. Use the same corner and camera angle.");
        if(reusedStorage)
        {
            refs.AddRange(storageSamples!);
            try{refs.Add(Vision.Furniture(stops[^1].Before));}catch(InvalidDataException){}
        }
        else if(storage)
        {
            var stop=stops[^1];
            if(stop.During.Count==0)throw new InvalidDataException("Keep storage open for a second so its contents are visible.");
            var opened=stop.During[0];
            var container=Crop(stop.Before,"container",Box(first,1039,606,155,70),.8,12);
            try{refs.Add(Vision.Furniture(stop.Before));}catch(InvalidDataException){/* Prompt-only search. */}
            var inventory=Crop(opened,"inventory",Box(first,604,150,155,31),.88);
            var grid=Crop(opened,"grid",Box(first,1116,192,454,682),.9,0);
            var bag=LearnBag(opened,grid,inventory);
            if(Vision.Find(opened,container).Found||Vision.Find(stop.Before,inventory).Found||
                Vision.Find(first,container).Found||(!walk&&Vision.Bags(opened,grid,bag).Count==0))
                throw new InvalidDataException("Storage wasn't clear. Leave the open inventory still for a second with a harvest bag in your Bag.");
            refs.AddRange([container,inventory,grid,bag,Crop(opened,"bagTitle",Box(first,1109,151,41,30),.83,8)]);
        }

        var parts=new List<Step[]>();
        var legs=new List<PathLeg>();
        var all=Timeline.Build(new Route("teaching","",true,[raw,[]]));
        var events=all.Events;
        int begin=0;
        for(int i=0;i<=stops.Count;i++)
        {
            bool returning=i==stops.Count;
            int until=returning?all.Duration:stops[i].At;
            if(i>0)
            {
                int cutoff=storage&&returning?closedAt+(reusedStorage?0:50):stops[i-1].At+(walk?0:4400);
                begin=events.FirstOrDefault(e=>e.At>=cutoff&&e.At<until&&e.Down&&Motion(e))?.At??until;
                begin=Math.Max(cutoff,begin-80);
            }
            if(begin>until)throw new InvalidDataException("Wait for each harvest to finish before moving.");
            var recorder=new Recorder(true);
            foreach(var e in events.Where(e=>e.At>=begin&&e.At<until&&Motion(e)))
            {
                if(e.Key=="Move")recorder.Move(e.X,e.Y,e.At-begin);
                else recorder.Press(e.Key,e.Down,e.At-begin);
            }
            var steps=recorder.Cut(until-begin).ToList();
            if(!returning)
            {
                var up=events.FirstOrDefault(e=>e.At>until&&e.Key=="E"&&!e.Down);
                steps.Add(new("E",walk&&i<count?150:Math.Clamp((up?.At??(until+140))-until,120,5600)));
            }
            parts.Add(steps.ToArray());
            using var end=Landmark.Thumbnail(returning?last:stops[i].Before);
            var target=Landmark.Learn(end);
            if(target.Patches.Length<3)throw new InvalidDataException($"Not enough landmarks for section {i+1}. Face a detailed part of the room.");
            var marks=trace.Where(t=>t.At>begin+180&&t.At<until-180)
                .Select(t=>new Waypoint(t.At-begin,Landmark.Learn(t.View))).Where(x=>x.View.Patches.Length>=3).ToArray();
            legs.Add(new(target,marks));
        }
        var route=new Route(name,"Learned starting position",true,parts.ToArray(),Deposit:storage,Smart:new(true));
        return new(Guid.NewGuid(),route,refs.ToArray(),initial,legs.ToArray());
    }
    static bool Motion(Stroke e)=>e.Key is "W" or "A" or "S" or "D" or "Shift" or "Space" or "Ctrl" || (e.Key=="Move"&&Math.Abs(e.X)+Math.Abs(e.Y)>1);
}
