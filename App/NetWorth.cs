using System.Text.Json;

namespace RobAFK;

internal sealed record WorthPoint(DateTimeOffset At,Balances Values,bool Manual);
internal sealed record WorthHistory(bool Enabled,WorthPoint[] Points)
{
    public const int Limit=250;
    public static WorthHistory Load(string file)
    {
        if(!File.Exists(file))return new(false,[]);
        var state=JsonSerializer.Deserialize<WorthHistory>(File.ReadAllBytes(file),Storage.Json);
        if(state?.Points==null || state.Points.Length>Limit ||
            state.Points.Any(p=>p?.Values?.Valid()!=true||p.At==default))
            throw new InvalidDataException("Invalid history.");
        return state;
    }

    public WorthHistory Record(Balances values,DateTimeOffset at,bool manual)
    {
        if(!values.Valid())throw new ArgumentOutOfRangeException(nameof(values));
        var point=new WorthPoint(at,values,manual);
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

    void SendWorth()=>Post(new{type="worth",worth,worthWarning});
    void SaveWorth(WorthHistory next)
    {
        if(worthWarning.Length>0 && File.Exists(worthFile))
            File.Copy(worthFile,worthFile+"."+DateTime.UtcNow.Ticks+".bak");
        next.Save(worthFile);
        worth=next;
        worthWarning="";
        SendWorth();
    }

    void WorthAction(JsonElement msg)
    {
        scan=new();
        var next=msg.GetProperty("op").GetString() switch
        {
            "toggle"=>worth with{Enabled=msg.GetProperty("enabled").GetBoolean()},
            "clear"=>new WorthHistory(false,[]),
            "add"=>worth.Record(new(msg.GetProperty("bag").GetInt64(),msg.GetProperty("nightstand").GetInt64()),DateTimeOffset.UtcNow,true),
            _=>throw new InvalidDataException("Unknown net worth action.")
        };
        SaveWorth(next);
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
                return (values,open);
            });
            if(quitting||IsDisposed||current!=scan)return;
            if(result.open)nextRead=Now+175;
            if(!current.Ready(result.values,now))return;
            var at=DateTimeOffset.UtcNow;
            if(worth.Points.LastOrDefault() is {} last && last.Values==result.values &&
                at-last.At<TimeSpan.FromMinutes(1))return;
            SaveWorth(worth.Record(result.values!,at,false));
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
