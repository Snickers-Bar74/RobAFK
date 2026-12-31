using System.Text.Json;

namespace RobAFK;

// What a key opens. Loot is a fan site's figure for what always spawns
// there, never a promise. Low and High stay null when only random loot does.
internal sealed record KeyRoom(string Key,string Name,string Place,int? Low=null,int? High=null,
    int Drills=0,string Tool="mini_drill",string Label="Always spawns")
{
    // Safe Keys are left out on purpose: they open a safe, not a room.
    public static readonly KeyRoom[] All=Load();
    static KeyRoom[] Load()
    {
        using var file=typeof(KeyRoom).Assembly.GetManifestResourceStream("RobAFK.Presets.KeyRooms.json")!;
        return JsonSerializer.Deserialize<KeyRoom[]>(file,Storage.Json)!;
    }
    public static Dictionary<string,string> Pictures()
    {
        const string prefix="RobAFK.KeyArt.";
        var assembly=typeof(KeyRoom).Assembly;
        return assembly.GetManifestResourceNames().Where(n=>n.StartsWith(prefix)).ToDictionary(
            n=>Path.GetFileNameWithoutExtension(n[prefix.Length..]),n=>{
                using var file=assembly.GetManifestResourceStream(n)!;
                byte[] bytes=new byte[checked((int)file.Length)];
                file.ReadExactly(bytes);
                return "data:image/webp;base64,"+Convert.ToBase64String(bytes);
            });
    }
}

// Below marks a key first seen after scrolling the Bag. A later look at the
// top rows says nothing about it.
internal sealed record HeldKey(string Key,int Count,bool Below=false);

internal sealed record KeyBag(DateTimeOffset? At,HeldKey[] Keys)
{
    public static readonly KeyBag Empty=new(null,[]);
    static readonly HashSet<string> known=KeyRoom.All.Select(r=>r.Key).ToHashSet();

    // This is only the last reading. The next look in the Bag replaces a lost
    // or damaged file, so never stop the app for it.
    public static KeyBag Load(string file)
    {
        try
        {
            if(!File.Exists(file))return Empty;
            var saved=JsonSerializer.Deserialize<KeyBag>(File.ReadAllBytes(file),Storage.Json);
            return saved?.Keys==null||saved.Keys.Any(k=>k==null||!known.Contains(k.Key)||k.Count is <1 or >99)||
                saved.Keys.DistinctBy(k=>k.Key).Count()!=saved.Keys.Length?Empty:saved;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){return Empty;}
    }
    public void Save(string file)
    {
        File.WriteAllBytes(file+".tmp",JsonSerializer.SerializeToUtf8Bytes(this,Storage.Json));
        File.Move(file+".tmp",file,true);
    }

    // The reader also covers an open container. Its grid sits left of the Bag.
    public static Dictionary<string,int> Find(StackTag[] tags,BagLocation bag)
    {
        double left=bag.View.Area.Left+(bag.X-10)*bag.View.Area.Width/1920d;
        return tags.Where(t=>t.Slot.Left>=left&&known.Contains(t.Rate.Key))
            .GroupBy(t=>t.Rate.Key).ToDictionary(g=>g.Key,g=>g.Sum(t=>Math.Max(1,t.Count)));
    }
}

// One opening of the Bag. A tooltip or a dragged item can cover a slot, so a
// new key needs two matching readings and a missing one needs much longer.
internal sealed class KeyWatch(KeyBag bag)
{
    internal const int Settle=300,Gone=2500,Closed=600;
    readonly Dictionary<string,long> missing=[];
    readonly HashSet<string> seen=[];
    Dictionary<string,int>? candidate;
    long first,started,last;
    bool open,scrolled,fresh;

    public KeyBag Bag {get;private set;}=bag;
    public bool Open=>open;
    // Set by Scan bag. The next steady reading replaces the whole list.
    public bool Fresh=>fresh;
    public void Scan(){fresh=true;Reset();}
    public void Cancel()=>fresh=false;

    void Reset()
    {
        open=scrolled=false;
        candidate=null;
        missing.Clear();seen.Clear();
    }

    // Lower rows, or slots hidden behind this popup. Either way a key that
    // isn't in the picture may still be in the Bag.
    public void Partial(){if(open)scrolled=true;}

    // Returns true when the list changed or a requested scan finished.
    public bool Read(Dictionary<string,int> keys,long now,DateTimeOffset at,bool scroll=false)
    {
        if(!open){Reset();open=true;started=now;}
        last=now;
        scrolled|=scroll;
        if(candidate==null||candidate.Count!=keys.Count||candidate.Any(k=>keys.GetValueOrDefault(k.Key)!=k.Value))
        {
            candidate=keys;first=now;
            return false;
        }
        if(now-first<Settle)return false;
        if(fresh)
        {
            fresh=false;
            seen.UnionWith(keys.Keys);
            Bag=new(at,[..keys.Select(k=>new HeldKey(k.Key,k.Value,scrolled))]);
            return true;
        }
        var next=Bag.Keys.ToList();
        foreach(var (key,count) in keys)
        {
            missing.Remove(key);
            int i=next.FindIndex(k=>k.Key==key);
            bool before=seen.Contains(key);
            seen.Add(key);
            if(i<0)next.Add(new(key,count,scrolled));
            // Two of one key can sit on both sides of the fold.
            else next[i]=new(key,scrolled?Math.Max(count,next[i].Count):count,next[i].Below&&(scrolled||before));
        }
        if(!scrolled)
            next.RemoveAll(k=>{
                if(k.Below||keys.ContainsKey(k.Key))return false;
                if(!missing.TryGetValue(k.Key,out long since)){missing[k.Key]=now;return false;}
                return now-since>=Gone;
            });
        return Update(next,at);
    }

    // A short look is enough to miss a key that was never in the Bag at all.
    public bool Close(DateTimeOffset at)
    {
        if(!open)return false;
        bool enough=!fresh&&!scrolled&&candidate!=null&&last-started>=Closed;
        var next=enough?Bag.Keys.Where(k=>k.Below||seen.Contains(k.Key)).ToList():null;
        Reset();
        return next!=null&&Update(next,at);
    }
    public bool Stale(long now)=>open&&now-last>400;

    bool Update(List<HeldKey> next,DateTimeOffset at)
    {
        if(next.SequenceEqual(Bag.Keys))return false;
        Bag=new(at,[..next]);
        return true;
    }
}

sealed partial class Popup
{
    readonly string keysFile;
    readonly KeyWatch keyWatch;
    long keyDeadline,nextKeyRead;
    bool readingKeys,followKeys,keyWheel;

    object KeyState()=>new{held=keyWatch.Bag.Keys,at=keyWatch.Bag.At,scanning=keyWatch.Fresh};
    void PostKeys(string message="")=>Post(new{type="bagKeys",bagKeys=KeyState(),message});

    void KeysChanged()
    {
        try{keyWatch.Bag.Save(keysFile);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        PostKeys();
    }

    void ScanKeys(bool start)
    {
        if(!start){EndKeyScan();return;}
        if(!game.Select())throw new InvalidOperationException("Open ROB RUN first, then scan your bag.");
        keyWatch.Scan();
        followKeys=true;
        keyDeadline=Now+60000;
        nextKeyRead=0;
        UncoverBag();
        PostKeys();
        game.Activate();
    }
    void EndKeyScan(string message="")
    {
        bool waiting=keyWatch.Fresh;
        keyWatch.Cancel();
        if(followKeys){followKeys=false;RestoreCorner();}
        if(keyWheel)
        {
            keyWheel=false;
            if(capture==null&&!scrollListening)Input.ListenForScroll(0);
        }
        if(waiting)PostKeys(message);
    }

    // The popup stays on top. Step aside so it doesn't cover the slots.
    void UncoverBag()
    {
        if(game is not RobRun client||client.ScreenBounds is not {} area)return;
        var slots=BuiltInRoom.Default.Map.References.Where(r=>r.Key is "grid" or "bagTitle").ToArray();
        var next=ClearPosition(PanelBounds,Screen.FromRectangle(PanelBounds).WorkingArea,area,slots,true);
        if(next==PanelBounds.Location)return;
        restoreCorner??=new Point(Right,Bottom);
        Location=new(next.X,next.Y+panelHeight-Height);
    }

    // Bounds is the game on screen.
    void KeysSeen(StackView view,BagLocation bag,Rectangle bounds,bool scroll)
    {
        var area=bag.View.Area;
        double scale=area.Width/1920d;
        var grid=new Rectangle(bounds.X+area.X+(int)(bag.X*scale),bounds.Y+area.Y+(int)(bag.Y*scale),(int)(454*scale),(int)(682*scale));
        bool covered=Visible&&WindowState!=FormWindowState.Minimized&&PanelBounds.IntersectsWith(grid);
        if(keyWatch.Read(KeyBag.Find(view.Tags,bag),Now,DateTimeOffset.UtcNow,scroll||covered))KeysChanged();
    }

    // Stack prices already read an open Bag, and that costs nothing extra.
    // Only look here when they are off and a scan was asked for.
    void KeyTick(long now)
    {
        if(keyWatch.Stale(now))
        {
            bool done=!keyWatch.Fresh;
            if(keyWatch.Close(DateTimeOffset.UtcNow))KeysChanged();
            if(done)EndKeyScan();
        }
        if(!followKeys)return;
        if(Busy){EndKeyScan();return;}
        if(keyWatch.Fresh&&now>keyDeadline)
        {
            EndKeyScan("Couldn’t see your bag. Open it in ROB RUN, keep the mouse off the items and scan again.");
            return;
        }
        bool covered=prices.Enabled&&!priceFailed&&!pricesHidden;
        if(covered||readingKeys||now<nextKeyRead||game is not RobRun||quitting)return;
        nextKeyRead=now+200;
        if(!keyWheel&&!scrollListening&&capture==null)keyWheel=Input.ListenForScroll(Handle);
        ReadKeys();
    }

    async void ReadKeys()
    {
        readingKeys=true;
        try
        {
            var target=Input.ForegroundGame(Input.GetForegroundWindow());
            if(!Input.Focused(target)||GameFrame.ScreenBounds(target.Window) is not {} bounds)return;
            var effect=displayFilter.Active;
            var found=await Task.Run(()=>{
                using var header=GameFrame.Grab(target,WorthReader.Band(bounds.Size));
                if(StackReader.Locate(header,bounds.Size) is not {} bag)return default;
                using var frame=GameFrame.Grab(target,bag.CaptureArea(bag.Inventory),color:true);
                return (View:StackReader.ReadRegion(frame,bag,PriceBook.Default,effect),Bag:bag);
            });
            if(found.View==null||quitting||IsDisposed||!followKeys)return;
            KeysSeen(found.View,found.Bag,bounds,false);
        }
        catch(Exception ex) when(CaptureError(ex)||ex is System.ComponentModel.Win32Exception){}
        finally{readingKeys=false;}
    }
}
