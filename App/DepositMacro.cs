namespace RobAFK;

// Ordinary macros keep their original table and return timings. Only the
// deposit section is handed to the visual controller, never to both engines.
internal sealed class DepositMacro : ICycle
{
    readonly Timeline tables,returnPath;
    readonly Action<Stroke> emit;
    readonly SmartRun deposit;
    enum Phase { Tables, Storage, Return, End }
    Phase phase;
    long started;
    int cursor;
    public int Passed=>0;
    public int Failed=>deposit.Failed;
    public int Transferred=>deposit.Transferred;
    public bool Done=>phase==Phase.End;
    public string Problem=>deposit.Problem;
    public string Detail {get;private set;}="Starting";
    public DepositMacro(Route route,IRecognition vision,Action<Stroke> emit,int section)
    {
        this.emit=emit;
        tables=Timeline.Build(route with{Parts=section<0?route.Parts[..route.Tables]:[]});
        returnPath=Timeline.Build(route with{Parts=section<0?[route.Parts[^1]]:[]});
        deposit=new SmartRun(route,vision,emit,route.Tables,allowEmpty:true);
    }
    public void Start(long now)
    {
        phase=Phase.Tables;
        started=now;cursor=0;
        deposit.Start(now);
    }
    public int Tick(long now)
    {
        if(Done)return 50;
        if(phase==Phase.Storage)
        {
            int delay=deposit.Tick(now);
            Detail=deposit.Detail;
            if(!deposit.Done)return delay;
            phase=Phase.Return;started=now;cursor=0;
        }
        var line=phase==Phase.Tables?tables:returnPath;
        long elapsed=now-started;
        int part=Array.FindIndex(line.Ends,end=>end>elapsed);
        Detail=phase==Phase.Return?"Return":part<0?"Storage approach":$"Table {part+1}";
        while(cursor<line.Events.Count&&line.Events[cursor].At<=elapsed)emit(line.Events[cursor++]);
        if(elapsed>=line.Duration)
        {
            if(phase==Phase.Return)phase=Phase.End;
            else{phase=Phase.Storage;deposit.Start(now);}
            return 2;
        }
        return (int)Math.Clamp((cursor<line.Events.Count?line.Events[cursor].At:line.Duration)-elapsed,1,12);
    }
}
