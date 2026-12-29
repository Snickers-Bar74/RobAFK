using System.Diagnostics;
using OpenCvSharp;
using RobAFK;

// Show what a resume would do from each saved failure picture. The picture is
// frozen, so only the first decision counts. Nothing here can reach the game:
// inputs go to a list and rooms are read from a temporary copy.
internal static class FailureReplay
{
    // Progress shown in the popup when each picture was taken.
    static readonly Dictionary<string,(int Mask,bool Carrying,string Expected)> known=new()
    {
        ["20261225-041811-129"]=(0,false,"Table 1"),
        ["20261225-042750-574"]=(0,false,"Table 1"),
        ["20261225-042938-162"]=(15,true,"Table 5"),
        ["20261225-043128-563"]=(63,true,"Storage"),
        ["20261225-053246-271"]=(0,false,"Storage"),
        ["20261225-060648-151"]=(7,true,"Table 4"),
        ["20261225-063922-921"]=(63,false,"Return"),
        ["20261225-070758-997"]=(0,false,"Table 2"),
        ["20261225-071031-848"]=(63,true,"Storage"),
        ["20261225-071127-121"]=(63,false,"Return"),
        ["20261225-081338-537"]=(63,true,"Storage"),
        ["20261225-081520-828"]=(63,false,"Return"),
        ["20261225-084611-064"]=(0,false,"Stop: maintenance"),
        ["20261225-100113-594"]=(0,false,"Walk to Table 1"),
        ["20261225-100413-525"]=(35,true,"Walk to Table 1"),
        ["20261225-100636-252"]=(60,true,"Storage"),
        ["20261225-103846-289"]=(0,false,"Walk to Table 1"),
        ["20261225-114350-176"]=(63,true,"Storage"),
        ["20261225-114502-972"]=(63,false,"Return"),
        ["20261225-183315-213"]=(0,false,"Stop: prison"),
        ["20261228-043417-231"]=(0,false,"Start"),
        ["20261228-043438-924"]=(0,false,"Table")
    };
    public static void Run(string profile,string? only=null)
    {
        var copy=Directory.CreateTempSubdirectory("RobAFK-failures-").FullName;
        foreach(var part in new[]{"Rooms","Vision"})
        {
            Directory.CreateDirectory(Path.Combine(copy,part));
            foreach(var file in Directory.EnumerateFiles(Path.Combine(profile,part),"*.json"))
                File.Copy(file,Path.Combine(copy,part,Path.GetFileName(file)));
        }
        var source=new Rooms(copy);
        var map=source.Map(source.Selected);
        Console.WriteLine($"Room {map.Route.Name}, {map.Route.Tables} tables, {map.Legs.Sum(l=>l.Waypoints.Length)} views");
        var shots=Directory.EnumerateFiles(Path.Combine(profile,"Vision","Failures"),"*.png").Order()
            .Where(f=>only==null||f.Contains(only)).ToArray();
        var lines=new string[shots.Length];
        Parallel.For(0,shots.Length,new ParallelOptions{MaxDegreeOfParallelism=2},i=>lines[i]=One(copy,map,shots[i]));
        foreach(var line in lines)Console.WriteLine(line);
    }
    // How far off can the camera be and still be steered to a saved place?
    public static void Sights(string profile)
    {
        var source=new Rooms(profile);
        var map=source.Map(source.Selected);
        var paths=map.Route.Parts.Select(p=>SmartRun.Smooth(Timeline.Build(map.Route with{
            Parts=[p.TakeWhile(s=>s.Key!="E").ToArray()]}))).ToArray();
        var places=new RouteLocator(map,paths,true).Landmarks;
        Console.WriteLine($"{places.Length} places");
        foreach(var shot in Directory.EnumerateFiles(Path.Combine(profile,"Vision","Failures"),"*.png").Order())
        {
            using var frame=Cv2.ImRead(shot,ImreadModes.Grayscale);
            var eyes=new LiveVision(new Vision(profile),()=>frame.Clone(),map);
            var results=new List<string>();
            var clock=Stopwatch.StartNew();
            foreach(int shift in new[]{-140,0,140})
            {
                using var moved=Shift(frame,shift);
                var s=LookAround.Find(moved,places,eyes.Has("furniture")?eyes.Template("furniture"):null);
                results.Add(s==null?"-":$"{(s.Place==null?"cabinet":s.Place.Home?"home":$"leg {s.Place.Leg+1}@{s.Place.Point.At}")} {s.Score:F2} {s.X},{s.Y}");
            }
            if(eyes.Has("furniture"))results.Add($"nightstand {StorageSearch.Locate(frame,eyes.Template("furniture"))?.ToString()??"none"}");
            Console.WriteLine($"{Path.GetFileNameWithoutExtension(shot)[9..15]} {clock.ElapsedMilliseconds/3}ms  {string.Join("  |  ",results)}");
        }
    }
    internal static Mat Shift(Mat frame,int shift,bool empty=false)
    {
        var moved=empty&&shift!=0?new Mat(frame.Size(),frame.Type(),Scalar.All(0)):frame.Clone();
        int w=frame.Width-Math.Abs(shift);
        if(shift==0||w<=0)return moved;
        using var from=new Mat(frame,new Rect(Math.Max(0,-shift),0,w,frame.Height));
        using var to=new Mat(moved,new Rect(Math.Max(0,shift),0,w,frame.Height));
        from.CopyTo(to);
        return moved;
    }
    static string One(string copy,RoomMap map,string shot)
    {
        string name=Path.GetFileNameWithoutExtension(shot);
        var (mask,carrying,expected)=known.GetValueOrDefault(name,(0,false,"?"));
        var own=Directory.CreateTempSubdirectory("RobAFK-failure-").FullName;
        Directory.CreateDirectory(Path.Combine(own,"Rooms"));
        foreach(var file in Directory.EnumerateFiles(Path.Combine(copy,"Rooms")))
            File.Copy(file,Path.Combine(own,"Rooms",Path.GetFileName(file)));
        var rooms=new Rooms(own);
        rooms.Mark(map.Id,mask,carrying);
        using var frame=Cv2.ImRead(shot,ImreadModes.Grayscale);
        using var thumb=Landmark.Thumbnail(frame);
        var eyes=new LiveVision(new Vision(copy),()=>frame.Clone(),map);
        var sent=new List<Stroke>();
        var route=map.Route with{Smart=new(true,0,0,0,false)};
        var pilot=new Autopilot(map with{Route=route},new(),rooms,eyes,sent.Add);
        var trace=new List<string>();
        var clock=Stopwatch.StartNew();
        pilot.Start(0);
        while(clock.ElapsedMilliseconds<6500&&pilot.Problem==""&&!pilot.Done&&sent.Count<4)
        {
            pilot.Tick(clock.ElapsedMilliseconds);
            if(trace.LastOrDefault()!=pilot.Detail)trace.Add(pilot.Detail);
            Thread.Sleep(4);
        }
        pilot.CancelSample();
        var home=map.Start.Home(thumb);
        var legs=map.Legs.Select((leg,n)=>(n,fit:leg.End.Locate(thumb,selectedTable:eyes.SelectedTable(frame,eyes.Check(frame,"harvest")))))
            .OrderByDescending(x=>x.fit.Score).Take(2).Select(x=>$"{map.Route.Label(x.n)} {x.fit.Score:F2}/{x.fit.Votes} {x.fit.X},{x.fit.Y}");
        return $"\n{name}  expected {expected}\n  {string.Join(" > ",trace.TakeLast(6))}\n  "+
            $"{(pilot.Problem.Length>0?"STOP "+pilot.Problem:"ok")} · input {string.Join(" ",sent.Take(4).Select(s=>s.Key+(s.Key=="Move"?$"({s.X},{s.Y})":s.Down?"+":"-")))}\n  "+
            $"home {home.Aligned} {home.Score:F2}/{home.Votes} {home.X},{home.Y} · {string.Join(" · ",legs)}";
    }
}
