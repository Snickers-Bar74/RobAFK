using System.Text.Json;

namespace RobAFK;

internal sealed record WorthPoint(DateTimeOffset At,Balances Values,bool Manual,long? Eligible=null)
{
    public long? SoloPayout=>Eligible is long loot?SoloTotal.Estimate(loot):null;
}
internal sealed record WorthHistory(bool Enabled,WorthPoint[] Points)
{
    public const int Limit=250;
    public static WorthHistory Load(string file)
    {
        if(!File.Exists(file))return new(false,[]);
        var state=JsonSerializer.Deserialize<WorthHistory>(File.ReadAllBytes(file),Storage.Json);
        if(state?.Points==null || state.Points.Length>Limit ||
            state.Points.Any(p=>p?.Values?.Valid()!=true||p.At==default||p.Eligible<0||p.Eligible>p.Values.Total))
            throw new InvalidDataException("Invalid history.");
        return state;
    }

    public WorthHistory Record(Balances values,DateTimeOffset at,bool manual,long? eligible=null)
    {
        if(!values.Valid()||eligible<0||eligible>values.Total)throw new ArgumentOutOfRangeException(nameof(values));
        var point=new WorthPoint(at,values,manual,eligible);
        var last=Points.LastOrDefault();
        // Moving items changes the breakdown, but not the trend.
        if(last?.Values.Total==values.Total)
            return this with{Points=[..Points[..^1],point]};
        return this with{Points=[..Points.TakeLast(Limit-1),point]};
    }

    public void Save(string file)
    {
        File.WriteAllBytes(file+".tmp",JsonSerializer.SerializeToUtf8Bytes(this,Storage.Json));
        File.Move(file+".tmp",file,true);
    }
}

internal sealed class WorthScan
{
    Balances? candidate;
    long first;
    public bool Ready(Balances? pair,long now)
    {
        if(pair==null||pair!=candidate||now-first>2000)
        {
            candidate=pair;first=now;
            return false;
        }
        return now-first>=300;
    }
}

sealed partial class Popup
{
    readonly string worthFile;
    WorthHistory worth=new(false,[]);
    WorthScan scan=new();
    bool readingWorth;
    long nextRead;
    string worthWarning="";

    void LoadWorth()
    {
        try{worth=WorthHistory.Load(worthFile);}
        catch(Exception ex) when(ex is IOException or JsonException or InvalidDataException or UnauthorizedAccessException)
        {
            worthWarning="Couldn’t load net-worth.json. The original file will be backed up when you save.";
        }
    }

    void SendWorth(bool manualSaved=false)=>Post(new{type="worth",worth,worthWarning,manualSaved});
    void SaveWorth(WorthHistory next,bool manualSaved=false)
    {
        if(worthWarning.Length>0 && File.Exists(worthFile))
            File.Copy(worthFile,worthFile+"."+DateTime.UtcNow.Ticks+".bak");
        next.Save(worthFile);
        worth=next;
        worthWarning="";
        SendWorth(manualSaved);
    }

    void WorthAction(JsonElement msg)
    {
        scan=new();
        var op=msg.GetProperty("op").GetString();
        var next=op switch
        {
            "toggle"=>worth with{Enabled=msg.GetProperty("enabled").GetBoolean()},
            "clear"=>new WorthHistory(false,[]),
            "add"=>ManualSnapshot(msg),
            _=>throw new InvalidDataException("Unknown net worth action.")
        };
        SaveWorth(next,manualSaved:op=="add");
    }

    WorthHistory ManualSnapshot(JsonElement msg)
    {
        var values=new Balances(msg.GetProperty("bag").GetInt64(),msg.GetProperty("nightstand").GetInt64());
        long? eligible=null;
        if(msg.TryGetProperty("excluded",out var field)&&field.ValueKind!=JsonValueKind.Null)
        {
            if(!field.TryGetInt64(out long excluded)||excluded<0||excluded>values.Total)
                throw new InvalidDataException("Excluded value cannot exceed the combined balance.");
            eligible=values.Total-excluded;
        }
        return worth.Record(values,DateTimeOffset.UtcNow,true,eligible);
    }

    // Independent of the playback worker. Never select a new input target, send
    // game commands or interrupt a route if the view changes during a scan.
    async void WorthTick(long now)
    {
        if(!worth.Enabled||readingWorth||now<nextRead||game is not RobRun||quitting)return;
        nextRead=now+550;
        var current=scan;
        readingWorth=true;
        try
        {
            var target=Input.ForegroundGame(Input.GetForegroundWindow());
            if(!Input.Focused(target)||GameFrame.ScreenBounds(target.Window) is not {} bounds)
            {
                current.Ready(null,now);
                return;
            }
            var result=await Task.Run(()=>{
                using var strip=GameFrame.Grab(target,WorthReader.Band(bounds.Size));
                var values=WorthReader.Read(strip,bounds.Size,out var open);
                var bag=values==null?null:StackReader.Locate(strip,bounds.Size);
                return (values,open,bag);
            });
            if(quitting||IsDisposed||current!=scan)return;
            if(result.open)nextRead=Now+175;
            if(!current.Ready(result.values,now))return;
            var at=DateTimeOffset.UtcNow;
            if(worth.Points.LastOrDefault() is {} last && last.Values==result.values &&
                at-last.At<TimeSpan.FromMinutes(1))return;
            long? eligible=null;
            if(prices.Overlay.Solo&&result.bag is {} bag)
            {
                // Only sample the grids when committing a stable balance.
                var background=priceOverlay?.Background;
                var effect=displayFilter.Active;
                eligible=await Task.Run(()=>{
                    var area=bag.CaptureArea(bag.Inventory);
                    using var frame=GameFrame.Grab(target,area,color:true);
                    background?.Restore(frame,area);
                    var view=StackReader.ReadRegion(frame,bag,PriceBook.Default,effect);
                    return view==null?null:SoloTotal.Combined(view.Totals,result.values!);
                });
                if(quitting||IsDisposed||current!=scan)return;
            }
            SaveWorth(worth.Record(result.values!,at,false,eligible));
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            worth=worth with{Enabled=false};
            worthWarning="Couldn’t save net worth. Auto-scan paused. Check access to the RobAFK folder.";
            if(!quitting&&!IsDisposed)SendWorth();
        }
        catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception
            or OpenCvSharp.OpenCVException or System.Runtime.InteropServices.ExternalException or ArgumentException)
        {
            current.Ready(null,now);
        }
        finally{readingWorth=false;}
    }
}
