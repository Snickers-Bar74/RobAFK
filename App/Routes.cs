using System.Text.Json;
using System.Text.Json.Serialization;

namespace RobAFK;

public record Step(string Key, int Ms, int Overlap = 0, int[][]? Points = null);
public record SmartOptions(bool Enabled=false,int Retries=3,int Nudge=70,int Turn=18,bool Screenshot=true);
public record Route(string Name, string Note, bool Motion, Step[][] Parts,
    double Minutes = 30, int Delay = 5, int Limit = 0,bool Deposit=false,SmartOptions? Smart=null,bool AutoDeposit=false)
{
    [JsonIgnore] public int Tables=>Parts.Length-(Deposit?2:1);
    public string Label(int i)=>i==Parts.Length-1?"Return":i==Tables?"Deposit":$"Table {i+1}";
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 80 || Note.Length > 200 ||
            Tables is < 1 or > 6 || Minutes is < 0.1 or > 1440 ||
            Smart is {Retries:<0 or >6} or {Nudge:<0 or >250} or {Turn:<0 or >100} ||
            Delay is < -1 or > 86400 || Limit is < 0 or > 9999)
            throw new InvalidDataException("Check your route name, timing and table count.");
        Timeline.Build(this);
    }
}

public record Library(Route[] Routes, int Active, bool Afk, int[] Keys, string Jump, int Version = 1)
{
    public string? Theme {get;init;}
    public bool Winter {get;init;}=true;
    public bool Snowfall {get;init;}=true;
    public static Library Empty => new([], 0, false, [5,6,7,8,9], "Space");
    public void Check()
    {
        if (Version != 1 || Active < 0 || Active >= Math.Max(1,Routes.Length) ||
            Keys.Length != 5 || Keys.Distinct().Count()!=5 || Keys.Any(k => k < 1 || k > 11) ||
            !Input.Keys.ContainsKey(Jump))
            throw new InvalidDataException("Use five different hotkeys from F1 to F11 and a valid jump key.");
        foreach(var route in Routes) route.Validate();
    }
}

internal sealed class Storage(string folder)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) {
        DefaultIgnoreCondition=JsonIgnoreCondition.WhenWritingNull
    };
    readonly string file=Path.Combine(folder,"routes.json");
    public Library Load()
    {
        var lib=File.Exists(file)?JsonSerializer.Deserialize<Library>(File.ReadAllBytes(file),Json) ?? throw new InvalidDataException():Library.Empty;
        lib.Check();
        // A running older version may still save its in-memory library. Merge
        // staged route copies on the next launch, after acquiring the mutex.
        var incoming=Path.Combine(folder,"PendingRoutes");
        if(Directory.Exists(incoming))
        foreach(var path in Directory.GetFiles(incoming,"*.json"))
        {
            try
            {
                var route=JsonSerializer.Deserialize<Route>(File.ReadAllBytes(path),Json);
                if(route==null)continue;
                route.Validate();
                if(!lib.Routes.Any(r=>JsonSerializer.Serialize(r,Json)==JsonSerializer.Serialize(route,Json)))
                {
                    var next=lib with{Routes=[..lib.Routes,route]};
                    Save(next);
                    lib=next;
                }
                File.Move(path,path+".imported",true);
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or NullReferenceException)
            { System.Diagnostics.Debug.WriteLine(e.Message); }
        }
        return lib;
    }
    public void Save(Library library)
    {
        library.Check();
        Directory.CreateDirectory(folder);
        var temp=file+".new";
        using (var stream=File.Create(temp))
        {
            JsonSerializer.Serialize(stream,library,Json);
            stream.Flush(true);
        }
        if(File.Exists(file)) File.Replace(temp,file,file+".bak");
        else File.Move(temp,file);
    }
}

// Starts are relative to the furthest end so far. An overlap keeps simultaneous
// movement, interaction and camera input intact when another step is edited.
internal record Stroke(int At, string Key, bool Down, int X=0, int Y=0)
{
    public Size ClientSize{get;init;}
}
internal record Timeline(List<Stroke> Events, int[] Ends, int Duration)
{
    public static Timeline Build(Route route)
    {
        var events=new List<Stroke>();
        var ends=new List<int>();
        int cursor=0;
        foreach(var part in route.Parts)
        {
            int section=cursor;
            foreach(var s in part)
            {
                if(s.Ms is <1 or >3600000 || s.Overlap<0 || !Input.All.Contains(s.Key))
                    throw new InvalidDataException("Invalid action or duration.");
                int start=Math.Max(section,cursor-s.Overlap),end=start+s.Ms;
                cursor=Math.Max(cursor,end);
                if(cursor>14400000 || events.Count>1000000) throw new InvalidDataException("Route too long. Split it into smaller routes.");
                if(s.Key=="Move")
                {
                    if(s.Points is not {Length:>0}) throw new InvalidDataException("Missing mouse path.");
                    foreach(var p in s.Points)
                    {
                        if(p.Length!=3 || p[0]<0 || p[0]>3600000) throw new InvalidDataException("Invalid mouse path.");
                        events.Add(new(start+Math.Min(p[0],s.Ms),s.Key,true,p[1],p[2]));
                    }
                }
                else if(s.Key!="Wait")
                {
                    events.Add(new(start,s.Key,true));
                    if(!s.Key.StartsWith("Wheel")) events.Add(new(end,s.Key,false));
                }
            }
            ends.Add(cursor);
        }
        return new(events.OrderBy(e=>e.At).ToList(),ends.ToArray(),cursor);
    }
}

internal sealed class Recorder(bool motion)
{
    public Action<string,int>? KeyPressed {get;init;}
    sealed class Segment(int at,string key)
    {
        public int Start=at, End=at+1;
        public string Key=key;
        public List<int[]>? Points;
    }
    readonly List<Segment> segments=[];
    readonly Dictionary<string,Segment> held=[];
    public bool Walking=>held.Keys.Any(k=>k is "W" or "A" or "S" or "D");
    Segment? path;
    public void Press(string key,bool down,int at)
    {
        if(down)
        {
            if(held.ContainsKey(key))return;
            KeyPressed?.Invoke(key,at);
            var s=new Segment(at,key);
            segments.Add(s);
            if(!key.StartsWith("Wheel"))held.Add(key,s);
        }
        else if(held.Remove(key,out var s))s.End=Math.Max(at,s.Start+1);
    }
    public void Move(int dx,int dy,int at)
    {
        if(!motion || (dx==0 && dy==0))return;
        if(path==null || at-path.End>80 || at-path.Start>=2000)
        {
            path=new Segment(at,"Move"){Points=[]};
            segments.Add(path);
        }
        var list=path.Points!;
        if(list.Count>0 && at-path.Start-list[^1][0]<2)
        {
            list[^1][1]+=dx;
            list[^1][2]+=dy;
        }
        else list.Add([at-path.Start,dx,dy]);
        path.End=at+1;
    }
    public Step[] Cut(int at,bool continuing=false)
    {
        var pending=held.Keys.ToArray();
        foreach(var key in pending)Press(key,false,at);
        int cursor=0;
        var result=new List<Step>();
        foreach(var s in segments)
        {
            if(s.Start>cursor)result.Add(new("Wait",s.Start-cursor));
            result.Add(new(s.Key,s.End-s.Start,Math.Max(0,cursor-s.Start),s.Points?.ToArray()));
            cursor=Math.Max(cursor,s.End);
        }
        if(at>cursor)result.Add(new("Wait",at-cursor));
        segments.Clear();
        path=null;
        if(continuing)foreach(var key in pending)Press(key,true,0);
        return result.ToArray();
    }
}
