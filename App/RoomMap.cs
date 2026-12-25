using OpenCvSharp;
using System.Text.Json;

namespace RobAFK;

internal record PilotSettings(double Minutes=30,bool Afk=false,bool Deposit=true,bool Recover=true,int Limit=1,int Delay=5,bool WaitForAll=true)
{
    public void Validate()
    {
        if(Minutes is <0.1 or >1440 || Limit is <0 or >9999 || Delay is < -1 or >86400)
            throw new InvalidDataException("Check the interval, start delay and run limit.");
    }
}
internal record RoomMap(Guid Id,Route Route,Reference[] References,Landmark Start,PathLeg[] Legs);
internal record PathLeg(Landmark End,Waypoint[] Waypoints);
internal record Waypoint(int At,Landmark View);
// A room-specific approach from alongside the starting wall. The compass
// must move by the calibrated amount before a single sidestep is allowed.
internal record CornerApproach(Reference Compass,Reference Post,Reference Cabinet,int Turn,int CompassShift,int SideMs)
{
    public bool Matches(Mat frame,bool turned=false)
    {
        if(frame.Width!=Compass.Width||frame.Height!=Compass.Height||
           Turn is < -600 or >600||SideMs is < -450 or >450||CompassShift is < -75 or >75||
           Turn==0||SideMs==0||Math.Abs(CompassShift)<20)return false;
        var heading=Vision.Find(frame,Compass with{X=Compass.X+(turned?CompassShift:0)});
        if(!heading.Found)return false;
        if(turned)return Vision.Find(frame,Post with{Margin=105}).Found;
        var post=Vision.Find(frame,Post);
        if(!post.Found)return false;
        var cabinet=Vision.Find(frame,Cabinet);
        return cabinet.Found&&Math.Abs(post.Dx-cabinet.Dx)<=22&&Math.Abs(post.Dy-cabinet.Dy)<=18;
    }
}
internal record ReturnObstacle(Reference Pot,Reference Wall)
{
    public bool Matches(Mat frame)
    {
        if(frame.Width!=Pot.Width||frame.Height!=Pot.Height)return false;
        var first=Vision.Find(frame,Pot);
        if(!first.Found)return false;
        var second=Vision.Find(frame,Wall);
        bool strong=first.Score>=.84&&second.Score>=.86;
        return second.Found&&Math.Abs(first.Dx-second.Dx)<=(strong?44:32)&&Math.Abs(first.Dy-second.Dy)<=(strong?40:24);
    }
}
internal record ResumePoint(int Collected,bool Carrying,long SavedAt,TransferReceipt? Transfer=null,int PendingTable=0);
internal record RoomSummary(Guid Id,string Name,int Tables,bool Storage,PilotSettings Settings,int Collected,bool Carrying,
    bool NeedsHarvest=false,bool InStorage=false,bool Unloaded=false,int PendingTable=0,bool LocalStart=false)
{
    public bool BuiltIn=>Id==BuiltInRoom.Id;
}

internal sealed class Rooms(string folder)
{
    readonly string root=Path.Combine(folder,"Rooms");
    string FileName(Guid id,string suffix)=>Path.Combine(root,id.ToString("N")+suffix+".json");
    T? Read<T>(Guid id,string suffix) where T:class
    {
        var file=FileName(id,suffix);
        return File.Exists(file)?JsonSerializer.Deserialize<T>(File.ReadAllBytes(file),Storage.Json):null;
    }
    void Write(Guid id,string suffix,object data)
    {
        Directory.CreateDirectory(root);
        var file=FileName(id,suffix);
        File.WriteAllBytes(file+".new",JsonSerializer.SerializeToUtf8Bytes(data,Storage.Json));
        File.Move(file+".new",file,true);
    }
    public void Save(RoomMap map)
    {
        map.Route.Validate();
        if(map.Legs.Length!=map.Route.Parts.Length)throw new InvalidDataException("Room sections do not match.");
        Write(map.Id,".map",map);
        Write(map.Id,".room",new RoomSummary(map.Id,map.Route.Name,map.Route.Tables,map.Route.Deposit,
            new(Deposit:map.Route.Deposit),0,false,!map.References.Any(r=>r.Key=="progress")));
        Select(map.Id);
    }
    public void AttachHarvest(Guid id,Reference prompt,Reference bar,int hold)
    {
        var room=Get(id);
        var map=Map(id);
        var old=map.References.First(r=>r.Key=="harvest");
        if(old.Width!=prompt.Width||old.Height!=prompt.Height)
            throw new InvalidDataException("Switch back to the resolution used to map this room.");
        var references=map.References.Where(r=>r.Key is not ("harvest" or "progress" or "otherHarvest")).ToList();
        references.Add(prompt);references.Add(bar);
        var alternate=map.References.FirstOrDefault(r=>r.Key=="otherHarvest")??old;
        if(HarvestVisual.SamePrompt(prompt,alternate))references.Add(alternate with{Key="otherHarvest"});
        var parts=map.Route.Parts.Select((p,i)=>i>=map.Route.Tables?p:
            p.Select(s=>s.Key=="E"?s with{Ms=hold}:s).ToArray()).ToArray();
        var route=map.Route with{Parts=parts};
        route.Validate();
        Write(id,".map",map with{Route=route,References=references.ToArray()});
        Write(id,".room",room with{NeedsHarvest=false});
    }
    public void Select(Guid id)
    {
        _=Get(id);
        Write(Guid.Empty,".selection",new[]{id});
    }
    public Guid? SavedSelection=>Read<Guid[]>(Guid.Empty,".selection")?.FirstOrDefault();
    public Guid Selected=>SavedSelection??BuiltInRoom.Id;
    public RoomSummary Get(Guid id)=>Read<RoomSummary>(id,".room")??
        (id==BuiltInRoom.Id?BuiltInRoom.Summary:throw new InvalidDataException("Learn a room first."));
    public RoomMap Map(Guid id)=>Read<RoomMap>(id,".map")??
        (id==BuiltInRoom.Id?BuiltInRoom.Default.Map:throw new InvalidDataException("Room data missing. Learn this room again."));
    public ResumePoint Progress(Guid id)=>Read<ResumePoint>(id,".progress")??new(0,false,0);
    internal ReturnObstacle? Obstacle(Guid id)=>Read<ReturnObstacle>(id,".return")??
        (id==BuiltInRoom.Id?BuiltInRoom.Default.Obstacle:null);
    internal CornerApproach? Corner(Guid id)=>Read<CornerApproach>(id,".corner")??
        (id==BuiltInRoom.Id?BuiltInRoom.Default.Corner:null);
    internal void SaveCorner(Guid id,CornerApproach corner)=>Write(id,".corner",corner);
    internal Landmark? LocalStart(Guid id)=>Read<Landmark>(id,".start");
    internal void SaveStart(Guid id,Landmark start)=>Write(id,".start",start);
    internal void ForgetStart(Guid id)=>File.Delete(FileName(id,".start"));
    public Dictionary<int,Landmark> ExtraViews(Guid id)=>Read<Dictionary<int,Landmark>>(id,".views")??
        (id==BuiltInRoom.Id?new(BuiltInRoom.Default.Views):[]);
    public void RememberView(Guid id,int table,Landmark mark)
    {
        if(table<0||table>=Get(id).Tables||mark.Patches.Length<5)throw new InvalidDataException("Table landmarks unclear.");
        var views=ExtraViews(id);views[table]=mark;Write(id,".views",views);
    }
    internal void SaveObstacle(Guid id,ReturnObstacle marker)=>Write(id,".return",marker);
    public void Mark(Guid id,int mask,bool carrying,TransferReceipt? transfer=null,int pendingTable=0)=>
        Write(id,".progress",new ResumePoint(mask,carrying,DateTimeOffset.UtcNow.ToUnixTimeSeconds(),transfer,pendingTable));
    public void ConfirmTable(Guid id,int table)
    {
        var saved=Progress(id);
        if(table<1||table>Get(id).Tables||saved.PendingTable!=table||saved.Transfer!=null)
            throw new InvalidOperationException("This table is no longer awaiting confirmation.");
        Mark(id,saved.Collected|(1<<(table-1)),true);
    }
    public void ResolveStorage(Guid id,bool emptied)
    {
        var saved=Progress(id);
        if(!saved.Carrying||!Get(id).Storage||(!emptied&&saved.Transfer==null))
            throw new InvalidOperationException("No unfinished deposit for this room.");
        Mark(id,saved.Collected,!emptied,null,saved.PendingTable);
    }
    public void Configure(Guid id,PilotSettings settings)
    {
        settings.Validate();
        var room=Get(id);
        Write(id,".room",room with {Settings=settings with{Deposit=room.Storage&&settings.Deposit}});
    }
    public List<RoomSummary> All()
    {
        var result=new List<RoomSummary>();
        var ids=new List<Guid>();
        if(Directory.Exists(root))
            foreach(var file in Directory.EnumerateFiles(root,"*.room.json").OrderByDescending(File.GetLastWriteTimeUtc))
                if(Guid.TryParse(fileName(file),out var id)&&id!=BuiltInRoom.Id)ids.Add(id);
        ids.Add(BuiltInRoom.Id);
        foreach(var id in ids)
        {
            var progress=Progress(id);
            result.Add(Get(id) with{Collected=progress.Collected,Carrying=progress.Carrying,LocalStart=File.Exists(FileName(id,".start")),
                InStorage=progress.Transfer!=null,Unloaded=progress.Transfer?.Empty==true,PendingTable=progress.PendingTable});
        }
        return result;
        static string fileName(string path)=>Path.GetFileName(path).Split('.')[0];
    }
}

internal record Alignment(bool Reliable,int X,int Y,double Score,int Votes=0,bool AtPrompt=false)
{
    public bool Aligned=>Reliable&&(AtPrompt||Math.Abs(X)<=12&&Math.Abs(Y)<=11);
}

// A vote from several separated pieces of the scenery is more useful than
// matching a single table, the player's backpack or fixed HUD elements.
internal record Landmark(Reference[] Patches)
{
    public static Mat Thumbnail(Mat frame)
    {
        var result=new Mat();
        Cv2.Resize(frame,result,new OpenCvSharp.Size(400,225),0,0,InterpolationFlags.Area);
        return result;
    }
    public static Landmark Learn(Mat small,bool corner=false)
    {
        var choices=new List<(double Quality,Rect Box)>();
        for(int y=25;y<=150;y+=22)
        for(int x=12;x<=345;x+=32)
        {
            if(x<60&&y<57||x>93&&x<191&&y>68||x>=176&&x<265&&y>=85)continue;
            if(corner&&y>=113&&(x<90||x>260))continue;
            var box=new Rect(x,y,44,32);
            using var crop=new Mat(small,box);
            Cv2.MeanStdDev(crop,out _,out var deviation);
            if(deviation.Val0<8)continue;
            choices.Add((Math.Min(55,deviation.Val0)+(y<90?12:0),box));
        }
        var best=new List<Reference>();
        foreach(var candidate in choices.OrderByDescending(c=>c.Quality))
        {
            var b=candidate.Box;
            if(best.Any(p=>Math.Abs(p.X-b.X)<64&&Math.Abs(p.Y-b.Y)<44))continue;
            best.Add(Vision.Make(small,"scenery",b,52,.65));
            if(best.Count>=7)break;
        }
        return new(best.ToArray());
    }
    public Alignment Home(Mat small)
    {
        var usual=Locate(small);
        if(usual.Aligned)return usual;
        // Wall seams can slide vertically as the camera settles. Require
        // strong support across the room and a consistent horizontal offset.
        var hits=Patches.Select(p=>(p.X,Hit:Vision.Find(small,p)))
            .Where(p=>p.Hit.Score>=.85&&Math.Abs(p.Hit.Dx)<=12&&Math.Abs(p.Hit.Dy)<=19).ToArray();
        var group=hits.Select(h=>hits.Where(p=>p.Hit.Dx>=h.Hit.Dx&&p.Hit.Dx<=h.Hit.Dx+5).ToArray())
            .Where(g=>g.Length>=3&&g.Max(p=>p.X)-g.Min(p=>p.X)>100&&
                      g.Average(p=>p.Hit.Score)>=.90&&g.Count(p=>Math.Abs(p.Hit.Dy)<=9)>=2)
            .OrderByDescending(g=>g.Length).FirstOrDefault();
        if(group==null)return usual;
        int mid=group.Length/2;
        return new(true,group.Select(p=>p.Hit.Dx).Order().ElementAt(mid),
            group.Select(p=>p.Hit.Dy).Order().ElementAt(mid),
            group.Sum(p=>p.Hit.Score)/Patches.Length,group.Length);
    }
    public Alignment Locate(Mat small,int? radius=null,bool selectedTable=false)
    {
        var matches=Patches.Select(p=>Vision.Find(small,radius.HasValue?p with{Margin=radius.Value}:p)).Where(m=>m.Found).ToArray();
        var cluster=matches.Select(m=>matches.Where(n=>Math.Abs(n.Dx-m.Dx)<=9&&Math.Abs(n.Dy-m.Dy)<=8).ToArray())
            .OrderByDescending(c=>c.Length).ThenByDescending(c=>c.Sum(x=>x.Score)).FirstOrDefault();
        if(cluster==null)return new(false,0,0,0);
        // A change in distance shifts nearby plants vertically more than
        // the wall behind them. Only allow split depths at an active,
        // highlighted Grow Table, never for navigation or a bare prompt.
        if(selectedTable)
        {
            var group=matches.Where(m=>Math.Abs(m.Dx)<=36&&Math.Abs(m.Dy)<=36&&m.Score>=.69)
                .OrderBy(m=>m.Dx).ToArray();
            var support=group.SelectMany(m=>new[]{10,24}.Select(span=>group
                    .Where(p=>p.Dx>=m.Dx&&p.Dx<=m.Dx+span&&(span==10||p.Score>=.74)).ToArray()))
                .Where(g=>g.Length>=4&&g.Max(p=>p.Dy)-g.Min(p=>p.Dy)<=32&&
                    g.Average(p=>p.Score)>=(g[^1].Dx-g[0].Dx<=10?.755:.78))
                .OrderByDescending(g=>g.Sum(p=>p.Score)).FirstOrDefault();
            if(support!=null&&support.Length>=cluster.Length)
                return new(true,support[support.Length/2].Dx,support.Select(p=>p.Dy).Order().ElementAt(support.Length/2),
                    support.Sum(p=>p.Score)/Patches.Length,support.Length,true);
        }
        int mid=cluster.Length/2;
        return new(cluster.Length>=3,cluster.Select(m=>m.Dx).Order().ElementAt(mid),cluster.Select(m=>m.Dy).Order().ElementAt(mid),
            cluster.Sum(m=>m.Score)/Math.Max(1,Patches.Length),cluster.Length);
    }
}
